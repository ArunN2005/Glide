using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace Glide;

/// <summary>Where the AI services are, and how to read what they send without trusting its shape.</summary>
static class Net
{
    // Tests only. The app itself never calls Rehearse, and an address that is not this very PC is ignored. No real key is ever sent there.
    static Uri? pretend;
    public static bool Pretending => pretend != null;
    public static void Rehearse(string? address) { if (Uri.TryCreate(address, UriKind.Absolute, out var u) && u.Scheme == "http" && u.IsLoopback && u.UserInfo == "") pretend = u; }
    public static string Google => pretend == null ? "https://generativelanguage.googleapis.com" : pretend.GetLeftPart(UriPartial.Authority);
    public static string Socket => (pretend == null ? "wss://generativelanguage.googleapis.com" : "ws://" + pretend.Authority) + "/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent";
    public static string Groq => (pretend == null ? "https://api.groq.com" : pretend.GetLeftPart(UriPartial.Authority)) + "/openai/v1/";
    public static string? Key(string who) => pretend == null ? Native.LoadKey(who) : (Environment.GetEnvironmentVariable("GLIDE_TEST_KEYS") ?? "Gemini,Groq").Split(',').Contains(who) ? "test" : null;

    // Anything may be missing, of another type, or cut off half way. Then the answer is null, never an exception.
    public static JsonNode? At(this JsonNode? n, params object[] path) { foreach (var p in path) n = p is string k ? n is JsonObject o && o.TryGetPropertyValue(k, out var v) ? v : null : n is JsonArray a && p is int i && i < a.Count ? a[i] : null; return n; }
    public static string? Str(this JsonNode? n, params object[] path) => n.At(path) is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    public static bool Yes(this JsonNode? n, params object[] path) => n.At(path) is JsonValue v && v.TryGetValue<bool>(out var b) && b;
    public static double? Num(this JsonNode? n, params object[] path) => n.At(path) is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;
    public static JsonObject? Parse(ReadOnlySpan<byte> json) { try { return JsonNode.Parse(json) as JsonObject; } catch (Exception e) when (e is JsonException or ArgumentException) { return null; } }
    public static JsonObject? Parse(string json) => Parse(Encoding.UTF8.GetBytes(json));
    /// <summary>The words of an ordinary Gemini answer, without its thoughts. Cut says that it was broken off for length.</summary>
    public static (string Text, bool Cut) Words(JsonNode? j) => (string.Concat((j.At("candidates", 0, "content", "parts") as JsonArray)?.Where(p => !p.Yes("thought")).Select(p => p.Str("text")) ?? []), j.Str("candidates", 0, "finishReason") == "MAX_TOKENS");
    /// <summary>An answer that was broken off may end in half an action. Only its whole lines count.</summary>
    public static string Whole(string lines, bool cut) { if (!cut) return lines; int i = lines.TrimEnd().LastIndexOf('\n'); return i < 0 ? "" : lines[..i]; }

    /// <summary>How long a refused service asks to be left alone, and whether the whole day's allowance is gone.</summary>
    public static (double Seconds, bool Day) Refusal(HttpResponseMessage r, string body)
    {
        double s = r.Headers.RetryAfter?.Delta?.TotalSeconds ?? (r.Headers.RetryAfter?.Date is { } at ? (at - DateTimeOffset.UtcNow).TotalSeconds : -1);
        if (Parse(body).At("error", "details") is JsonArray d) foreach (var x in d) if (x.Str("retryDelay") is { } w && double.TryParse(w.TrimEnd('s'), System.Globalization.CultureInfo.InvariantCulture, out var v)) s = Math.Max(s, v);
        bool day = System.Text.RegularExpressions.Regex.IsMatch(body, "PerDay|per day|\\bRPD\\b|\\bTPD\\b"); return (Math.Clamp(s < 0 ? 20 : s, 1, 86400), day || s > 1800);
    }
}

/// <summary>Which models are out of allowance, and until when. The limits are counted per model.</summary>
sealed class Rest
{
    readonly Dictionary<string, (long Until, bool Day)> l = [];
    public void Set(string model, (double Seconds, bool Day) r) { lock (l) l[model] = (Environment.TickCount64 + (long)(Math.Max(r.Seconds, r.Day ? 900 : 0) * 1000), r.Day); }
    public double Left(string model) { lock (l) return l.TryGetValue(model, out var r) ? Math.Max(0, (r.Until - Environment.TickCount64) / 1000.0) : 0; }
    public bool Day(string model) { lock (l) return l.TryGetValue(model, out var r) && r.Day && r.Until > Environment.TickCount64; }
    /// <summary>The wait until the first of these answers again. Zero when one can be asked now.</summary>
    public double Soonest(IEnumerable<string> models) => models.Select(Left).DefaultIfEmpty(0).Min();
}

/// <summary>
/// One WebSocket. Every send and every read has a limit. A connection that failed, stalled or still owes an answer is dropped for good:
/// what arrives late on it can then never be taken for the answer to a later question.
/// </summary>
sealed class Wire : IDisposable
{
    readonly ClientWebSocket s = new(); readonly Channel<JsonObject> box = Channel.CreateUnbounded<JsonObject>(); readonly SemaphoreSlim sending = new(1, 1); readonly CancellationTokenSource life = new(); readonly Action<JsonObject>? peek; volatile bool ready;
    const int Most = 8 << 20;
    public long LastHeard = Environment.TickCount64; public string Refused = ""; public bool Leaving;
    public bool Open => ready && !life.IsCancellationRequested && s.State == WebSocketState.Open;
    Wire(Action<JsonObject>? peek) => this.peek = peek;

    /// <summary>Never throws. A wire that did not come up says why in Refused.</summary>
    public static async Task<Wire> Connect(string key, JsonObject setup, Action<JsonObject>? peek = null, int ms = 6000)
    {
        var w = new Wire(peek); w.s.Options.SetRequestHeader("x-goog-api-key", key); w.s.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(w.life.Token); limit.CancelAfter(ms);
            await w.s.ConnectAsync(new(Net.Socket), limit.Token); _ = w.Receive(); await w.Push(new JsonObject { ["setup"] = setup }, limit.Token);
            while (true) { var m = await w.box.Reader.ReadAsync(limit.Token); if (m.At("setupComplete") != null) { w.ready = true; return w; } if (m.At("error") != null || m.At("closed") != null) { w.Refused = m.ToJsonString(); break; } }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ChannelClosedException or InvalidOperationException or IOException or HttpRequestException) { w.Refused = e is OperationCanceledException ? "no answer in time" : e.Message; }
        w.Dispose(); return w;
    }
    async Task Receive()
    {
        var buf = new byte[1 << 16]; using var ms = new MemoryStream();
        try
        {
            while (s.State == WebSocketState.Open)
            {
                ms.SetLength(0); WebSocketReceiveResult r;
                do { r = await s.ReceiveAsync(buf, life.Token); ms.Write(buf, 0, r.Count); if (ms.Length > Most) throw new IOException("message too large"); } while (!r.EndOfMessage);
                if (r.MessageType == WebSocketMessageType.Close) { box.Writer.TryWrite(new JsonObject { ["closed"] = s.CloseStatusDescription ?? "" }); break; }
                LastHeard = Environment.TickCount64; if (Net.Parse(ms.GetBuffer().AsSpan(0, (int)ms.Length)) is not { } n) continue; // one garbled message is no reason to lose the rest
                if (n.At("goAway") != null) { Leaving = true; continue; }
                peek?.Invoke(n); box.Writer.TryWrite(n);
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or IOException) { }
        ready = false; box.Writer.TryComplete();
    }
    async Task Push(JsonNode n, CancellationToken ct)
    {
        var b = Encoding.UTF8.GetBytes(n.ToJsonString()); await sending.WaitAsync(ct);
        try { await s.SendAsync(b, WebSocketMessageType.Text, true, ct); } finally { sending.Release(); }
    }
    /// <summary>A half-open connection swallows what is sent until its buffers are full, then blocks for minutes. This gives up long before.</summary>
    public async Task Send(JsonNode n, CancellationToken ct, int ms = 3000)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct, life.Token); limit.CancelAfter(ms);
        try { await Push(n, limit.Token); }
        catch (Exception e) when (e is WebSocketException or InvalidOperationException or ObjectDisposedException or IOException or OperationCanceledException) { Dispose(); ct.ThrowIfCancellationRequested(); throw new WebSocketException("could not send: " + e.Message); }
    }
    public async Task<JsonObject> Read(CancellationToken ct) { try { var m = await box.Reader.ReadAsync(ct); if (m.At("closed") != null) { Dispose(); throw new WebSocketException("closed: " + m.Str("closed")); } return m; } catch (ChannelClosedException) { throw new WebSocketException("the connection is gone"); } }
    public bool TryRead(out JsonObject m) => box.Reader.TryRead(out m!);
    public void Dispose() { ready = false; try { life.Cancel(); s.Abort(); } catch (ObjectDisposedException) { } box.Writer.TryComplete(); }
}
