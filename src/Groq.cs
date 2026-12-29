using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Glide;

/// <summary>
/// The other engine. Groq keeps no session, so every step carries the rules, a short history and the whole current screen.
/// Free limits are counted per model, so a model that is out of allowance hands over to the next one at once.
/// </summary>
sealed class Groq(HttpClient http, Func<string?> key)
{
    static readonly (string Id, string Effort, bool Sees)[] Models = [("qwen/qwen3.8-27b", "none", true), ("openai/gpt-oss-120b", "low", false), ("openai/gpt-oss-20b", "low", false)];
    readonly Dictionary<string, long> rest = []; readonly MemoryStream voice = new(); string context = "";
    public string Via = "", Made = ""; public Action<string>? Trace;

    HttpRequestMessage To(string path, HttpContent? body) { var r = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, "https://api.groq.com/openai/v1/" + path) { Content = body }; r.Headers.Authorization = new("Bearer", key() ?? throw new BrainException("Add your Groq key in Settings to use Groq.")); return r; }
    /// <summary>Opens the connection early so the first step does not pay for it.</summary>
    public async Task Warm() { if (key() == null) return; try { using var q = To("models", null); using var _ = await http.SendAsync(q); } catch (Exception e) when (e is HttpRequestException or TaskCanceledException or FormatException) { } }

    static string Brief(string turn) { int i = turn.IndexOf("SCREEN\n", StringComparison.Ordinal); return (i < 0 ? turn : turn[..i]).Trim(); }
    static string Fit(string s) => s.Length <= 11000 ? s : s[..s.LastIndexOf('\n', 10900)] + "\n(more controls not listed, use find)";

    public async Task<string> Next(string rules, List<(string User, string Act)> turns, string message, byte[]? picture, CancellationToken ct)
    {
        var said = new JsonArray { Msg("system", rules + "\nHere you have no act function: reply with the bare action lines and nothing else.") };
        int from = Math.Max(0, turns.Count - 6), goal = turns.FindLastIndex(t => t.User.StartsWith("USER"));
        if (goal >= 0 && goal < from) said.Add(Msg("user", Brief(turns[goal].User)));
        for (int i = from; i < turns.Count; i++) { var u = Brief(turns[i].User); said.Add(Msg("user", u == "" ? "(next screen)" : Eyes.Clip(u, 900))); said.Add(Msg("assistant", turns[i].Act)); }
        double soonest = double.MaxValue; int code = 0;
        for (int round = 0; round < 2; round++)
        {
            foreach (var m in Models)
            {
                double wait = (rest.GetValueOrDefault(m.Id) - Environment.TickCount64) / 1000.0; if (wait > 0) { soonest = Math.Min(soonest, wait); code = 429; continue; }
                var all = (JsonArray)said.DeepClone(); var text = Fit(message);
                all.Add(picture != null && m.Sees
                    ? new JsonObject { ["role"] = "user", ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }, new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = "data:image/jpeg;base64," + Convert.ToBase64String(picture) } }) }
                    : Msg("user", text + (picture != null ? "\n(no picture available, use the listed controls)" : "")));
                var body = new JsonObject { ["model"] = m.Id, ["temperature"] = 0, ["max_completion_tokens"] = 700, ["reasoning_effort"] = m.Effort, ["messages"] = all };
                try
                {
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(6000);
                    using var q = To("chat/completions", new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")); using var a = await http.SendAsync(q, limit.Token); code = (int)a.StatusCode;
                    var j = await a.Content.ReadAsStringAsync(limit.Token);
                    if (code == 401) throw new BrainException("Groq did not accept the key. Check it in Settings.");
                    if (code is 429 or 413) { var s = a.Headers.RetryAfter?.Delta?.TotalSeconds ?? 20; rest[m.Id] = Environment.TickCount64 + (long)(s * 1000); soonest = Math.Min(soonest, s); Trace?.Invoke($"(groq {m.Id} is out of allowance for {s:0} s)"); continue; }
                    if (!a.IsSuccessStatusCode) { Trace?.Invoke($"(groq {m.Id} {code}: {Eyes.Clip(j, 200)})"); continue; }
                    var t = Regex.Replace(JsonNode.Parse(j)?["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? "", @"(?s)<think>.*?</think>", "").Trim();
                    if (t != "") { Via = "groq " + m.Id.Split('/')[1]; return t; }
                }
                catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested) { Trace?.Invoke($"(groq {m.Id}: {e.Message})"); }
            }
            if (soonest > 8) break;
            await Task.Delay((int)(soonest * 1000) + 100, ct); soonest = double.MaxValue;
        }
        throw new BrainException(code switch { 429 or 413 => $"Groq's free allowance is used up for about {(soonest < 90 ? $"{soonest:0} seconds" : $"{soonest / 60:0} minutes")}. Wait, or click Groq to switch to Gemini.", 0 => "No connection to Groq. Check your internet.", _ => "Groq is not answering right now. Try again, or switch to Gemini." });
    }
    /// <summary>A longer single answer: drawings and game programs. A picture needs the model that can see.</summary>
    public async Task<string> Make(string rules, string request, byte[]? picture, CancellationToken ct, string? effort = null)
    {
        int code = 0;
        foreach (var m in Models.OrderBy(m => picture != null ? (m.Sees ? 0 : 1) : m.Id.Contains("120b") ? 0 : 1))
        {
            if (rest.GetValueOrDefault(m.Id) > Environment.TickCount64) { code = 429; continue; }
            var user = picture != null && m.Sees ? new JsonObject { ["role"] = "user", ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = request }, new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = "data:image/jpeg;base64," + Convert.ToBase64String(picture) } }) } : Msg("user", request);
            var body = new JsonObject { ["model"] = m.Id, ["max_completion_tokens"] = 4200, ["reasoning_effort"] = effort != null && m.Effort == "low" ? effort : m.Effort, ["messages"] = new JsonArray(Msg("system", rules), user) };
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(25000); using var q = To("chat/completions", new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")); using var a = await http.SendAsync(q, limit.Token); code = (int)a.StatusCode; var j = await a.Content.ReadAsStringAsync(limit.Token);
                if (code is 429 or 413) { rest[m.Id] = Environment.TickCount64 + (long)((a.Headers.RetryAfter?.Delta?.TotalSeconds ?? 20) * 1000); continue; } if (!a.IsSuccessStatusCode) continue;
                var t = Regex.Replace(JsonNode.Parse(j)?["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? "", @"(?s)<think>.*?</think>", "").Trim(); if (t != "") { Made = m.Id; return t; }
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested) { }
        }
        throw new BrainException(code is 429 or 413 ? "Groq's free allowance is used up for the moment. Wait a minute, or switch to Gemini." : "Groq is not answering right now. Try again, or switch to Gemini.");
    }
    static JsonObject Msg(string role, string text) => new() { ["role"] = role, ["content"] = text };

    // ---- voice: recorded while speaking, written down in one request at the pause ----------------------------

    public void Begin(string ctx) { context = ctx; voice.SetLength(0); }
    public void Hear(byte[] pcm) => voice.Write(pcm);
    public async Task<(string Text, string Message)> Heard(CancellationToken ct)
    {
        var pcm = voice.ToArray(); using var wav = new MemoryStream(); using (var w = new BinaryWriter(wav, Encoding.ASCII, true))
        { w.Write("RIFF"u8); w.Write(36 + pcm.Length); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(16000); w.Write(32000); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(pcm.Length); w.Write(pcm); }
        var file = new ByteArrayContent(wav.ToArray()); file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        using var form = new MultipartFormDataContent { { file, "file", "speech.wav" }, { new StringContent("whisper-large-v3-turbo"), "model" }, { new StringContent("0"), "temperature" } };
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(9000);
        try
        {
            using var q = To("audio/transcriptions", form); using var a = await http.SendAsync(q, limit.Token);
            if ((int)a.StatusCode == 429) throw new BrainException("Groq's free voice allowance is used up for now. Type instead, or switch to Gemini.");
            if (!a.IsSuccessStatusCode) throw new BrainException("Groq could not write down what you said. Please try again.");
            var text = JsonNode.Parse(await a.Content.ReadAsStringAsync(limit.Token))?["text"]?.GetValue<string>().Trim() ?? "";
            if (!text.Any(char.IsLetter)) throw new BrainException("I did not catch that. Please say it again.");
            return (text, $"USER (spoken, names may be misheard): {text}\n{context}");
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested) { throw new BrainException("Groq did not answer. Please say that again."); }
    }
}
