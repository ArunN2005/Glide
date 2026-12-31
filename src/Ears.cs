using System.Globalization;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Glide;

/// <summary>
/// Turns speech into text on a line of its own, apart from the one that runs the task. So a task goes on while someone speaks,
/// and nothing that was said in the room reaches the model that acts unless it was meant for Glide.
/// Gemini: a live transcription line, and an ordinary request if that line fails. Groq: Whisper, one request per sentence.
/// The sound is held in memory for one sentence and never written anywhere.
/// </summary>
sealed class Ears(HttpClient http, Func<string, string?> key) : IDisposable
{
    public const string LiveModel = "gemini-transcribe-live-1", FileModel = "gemini-transcribe-1"; static readonly string[] Whispers = ["whisper-large-v3", "whisper-large-v3-turbo"];
    public bool UseGroq; public Action<string>? Trace; public event Action<string>? Partly;
    Wire? wire; Task? opening; long tired, born; readonly MemoryStream pcm = new(); readonly List<byte> chunk = []; bool streaming; readonly Rest rest = new();
    /// <summary>The words as understood so far, while someone is still speaking.</summary>
    public string Sofar { get; private set; } = "";

    // ---- what to expect ------------------------------------------------------------------------------------------
    /// <summary>English as spoken in India may switch to Hindi in mid-sentence. Elsewhere the language of Windows is expected, English too.</summary>
    public static string[] Languages(string culture, string region) => region == "IN" ? ["en-IN", "hi-IN"] : culture.StartsWith("en") ? [culture is "en-GB" ? "en-GB" : "en-US"] : [];
    static string[] Mine() { try { return Languages(CultureInfo.CurrentCulture.Name, RegionInfo.CurrentRegion.TwoLetterISORegionName); } catch (ArgumentException) { return []; } }
    static readonly string[] Vocabulary = ["Glide", "Gemini", "Groq", "YouTube", "Gmail", "WhatsApp", "Wikipedia", "GitHub", "Google Maps", "Google Docs", "Google Drive", "Netflix", "Spotify", "Hotstar", "Prime Video", "Instagram", "LinkedIn", "Reddit", "ChatGPT", "Claude", "Paint", "Notepad", "Excel", "PowerPoint", "Calculator", "Chrome", "Edge", "VS Code", "Excalidraw", "OpenStreetMap"];
    static JsonArray List(IEnumerable<string> l) => new([.. l.Select(x => (JsonNode)x)]);

    // ---- one sentence --------------------------------------------------------------------------------------------
    /// <summary>Opens the line, or renews it before the ten minutes are over that the service allows. Does nothing when it is fine.</summary>
    public Task Warm()
    {
        if (UseGroq || wire is { Open: true, Leaving: false } && Environment.TickCount64 - born < 540000 || Environment.TickCount64 < tired || key("Gemini") is not { } k) return Task.CompletedTask; if (opening is { IsCompleted: false }) return opening;
        return opening = Task.Run(async () =>
        {
            var old = wire; wire = null; old?.Dispose();
            var w = await Wire.Connect(k, new JsonObject
            {
                ["model"] = "models/" + LiveModel, ["generationConfig"] = new JsonObject { ["responseModalities"] = new JsonArray("TEXT") },
                ["realtimeInputConfig"] = new JsonObject { ["automaticActivityDetection"] = new JsonObject { ["disabled"] = true } },
                ["inputAudioTranscription"] = new JsonObject { ["languageCodes"] = List(Mine()), ["customVocabulary"] = List(Vocabulary) },
            }, Interim, 5000);
            if (w.Open) { wire = w; born = Environment.TickCount64; } else { tired = Environment.TickCount64 + (Regex.IsMatch(w.Refused, "quota|429|exhausted", RegexOptions.IgnoreCase) ? 45000 : 6000); Trace?.Invoke("(live transcription unavailable: " + Eyes.Clip(w.Refused, 160) + ")"); }
        });
    }
    void Interim(JsonObject m) { if (m.Str("serverContent", "interimInputTranscription", "text") is { Length: > 0 } t) { Sofar = t.Trim(); Partly?.Invoke(Sofar); } }

    public async Task Begin(CancellationToken ct)
    {
        pcm.SetLength(0); chunk.Clear(); Sofar = ""; streaming = false; if (UseGroq) return;
        if (wire is not { Open: true, Leaving: false } && Warm() is { IsCompleted: false } w) await Task.WhenAny(w, Task.Delay(300, ct));
        if (wire is not { Open: true } on) return; while (on.TryRead(out _)) { }
        try { await on.Send(new JsonObject { ["realtimeInput"] = new JsonObject { ["activityStart"] = new JsonObject() } }, ct, 1500); streaming = true; } catch (WebSocketException) { }
    }
    public async Task Hear(byte[] frame, CancellationToken ct)
    {
        pcm.Write(frame); if (!streaming) return; chunk.AddRange(frame); if (chunk.Count >= 3200) await Flush(ct); // a tenth of a second at a time, as the service likes it
    }
    async Task Flush(CancellationToken ct)
    {
        if (!streaming || chunk.Count == 0) return; var b = Convert.ToBase64String([.. chunk]); chunk.Clear();
        try { await wire!.Send(new JsonObject { ["realtimeInput"] = new JsonObject { ["audio"] = new JsonObject { ["mimeType"] = "audio/pcm;rate=16000", ["data"] = b } } }, ct, 1500); } catch (WebSocketException) { streaming = false; }
    }
    /// <summary>What was said, from the live line. Empty when it was no speech, null when the line failed: then ask Again with the sound itself.</summary>
    public async Task<string?> End(CancellationToken ct, int limit = 3000)
    {
        await Flush(ct); if (!streaming || wire is not { } w) return null; var said = new StringBuilder(); bool over = false;
        using var time = CancellationTokenSource.CreateLinkedTokenSource(ct); time.CancelAfter(limit);
        try
        {
            await w.Send(new JsonObject { ["realtimeInput"] = new JsonObject { ["activityEnd"] = new JsonObject() } }, ct, 1500);
            while (true)
            {
                var m = await w.Read(time.Token); if (m.Str("serverContent", "inputTranscription", "text") is { Length: > 0 } t) { said.Append(t); time.CancelAfter(400); }
                if (m.Yes("serverContent", "turnComplete") || m.Yes("serverContent", "generationComplete")) { if (said.Length > 0) break; over = true; time.CancelAfter(500); }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { if (said.Length == 0 && (!over || Sofar != "")) { Drop(); return null; } if (said.Length > 0) { Drop(); _ = Warm(); return said.ToString().Trim(); } } // words, but no end: more may come late, and must not land in the next sentence. An end without a word was noise
        catch (WebSocketException) { if (said.Length == 0) { Drop(); return null; } }
        if (w.Leaving) { Drop(); _ = Warm(); } return said.ToString().Trim();
    }
    void Drop() { streaming = false; var w = wire; wire = null; w?.Dispose(); }
    /// <summary>The sound of the sentence just heard, for asking again.</summary>
    public byte[] Sound() => pcm.ToArray();

    // ---- the slower way ------------------------------------------------------------------------------------------
    static byte[] Wav(byte[] pcm)
    {
        using var wav = new MemoryStream(); using (var w = new BinaryWriter(wav, Encoding.ASCII, true))
        { w.Write("RIFF"u8); w.Write(36 + pcm.Length); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(16000); w.Write(32000); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(pcm.Length); w.Write(pcm); }
        return wav.ToArray();
    }
    /// <summary>One request with the whole sentence. Throws BrainException with words for the user when it cannot be had.</summary>
    public async Task<string> Again(byte[] sound, CancellationToken ct) => UseGroq ? await Whisper(Wav(sound), ct) : await File(Wav(sound), ct);

    async Task<string> File(byte[] wav, CancellationToken ct)
    {
        if (key("Gemini") is not { } k) throw new BrainException("Add your Gemini key in Settings to get started."); if (rest.Left(FileModel) > 0) throw new BrainException(rest.Day(FileModel) ? "Today's free allowance for speech is used up. You can still type." : "The free allowance for speech is used up for a moment. Please type, or say it again in a minute.");
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(8000);
            // store: false, so the service does not keep the recording as part of a conversation.
            using var q = new HttpRequestMessage(HttpMethod.Post, Net.Google + "/v1beta/interactions") { Content = new StringContent(new JsonObject { ["model"] = FileModel, ["store"] = false, ["input"] = new JsonArray(new JsonObject { ["type"] = "audio", ["data"] = Convert.ToBase64String(wav), ["mime_type"] = "audio/wav" }), ["generation_config"] = new JsonObject { ["transcription_config"] = new JsonObject { ["language_codes"] = List(Mine()), ["custom_vocabulary"] = List(Vocabulary) } } }.ToJsonString(), Encoding.UTF8, "application/json") };
            q.Headers.Add("x-goog-api-key", k); using var a = await http.SendAsync(q, limit.Token); var j = await a.Content.ReadAsStringAsync(limit.Token);
            if ((int)a.StatusCode == 429) { rest.Set(FileModel, Net.Refusal(a, j)); return await File(wav, ct); }
            if (!a.IsSuccessStatusCode) { Trace?.Invoke($"({FileModel} {(int)a.StatusCode})"); throw new BrainException("Gemini could not write down what you said. Please say it again, or type."); }
            return string.Concat((Net.Parse(j).At("steps") as JsonArray)?.SelectMany(s => s.At("content") as JsonArray ?? []).Select(c => c.Str("text")) ?? []).Trim();
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException && !ct.IsCancellationRequested) { throw new BrainException("Gemini did not answer. Please say that again."); }
    }
    async Task<string> Whisper(byte[] wav, CancellationToken ct)
    {
        if (key("Groq") is not { } k) throw new BrainException("Add your Groq key in Settings to use Groq."); int code = 0;
        foreach (var model in Whispers)
        {
            if (rest.Left(model) > 0) { code = 429; continue; }
            try
            {
                var file = new ByteArrayContent(wav); file.Headers.ContentType = new("audio/wav"); using var form = new MultipartFormDataContent { { file, "file", "speech.wav" }, { new StringContent(model), "model" }, { new StringContent("0"), "temperature" }, { new StringContent("verbose_json"), "response_format" }, { new StringContent("A person tells the computer assistant Glide what to do. " + string.Join(", ", Vocabulary) + "."), "prompt" } };
                // Left to guess from two seconds of accented English, Whisper often answers in another language.
                if (Mine() is [var first, ..] && first.StartsWith("en")) form.Add(new StringContent("en"), "language");
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(7000); using var q = new HttpRequestMessage(HttpMethod.Post, Net.Groq + "audio/transcriptions") { Content = form }; q.Headers.Authorization = new("Bearer", k);
                using var a = await http.SendAsync(q, limit.Token); code = (int)a.StatusCode; var j = await a.Content.ReadAsStringAsync(limit.Token);
                if (code == 401) throw new BrainException("Groq did not accept the key. Check it in Settings."); if (code == 429) { rest.Set(model, Net.Refusal(a, j)); continue; } if (!a.IsSuccessStatusCode) continue;
                return Heard(Net.Parse(j));
            }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException && !ct.IsCancellationRequested) { code = 0; }
        }
        throw new BrainException(code switch { 429 => Whispers.All(rest.Day) ? "Today's free Groq allowance for speech is used up. Type instead, or click Groq to switch to Gemini." : "Groq's free voice allowance is used up for a moment. Type instead, or click Groq to switch to Gemini.", 0 => "Groq did not answer. Please say that again.", _ => "Groq could not write down what you said. Please try again." });
    }
    /// <summary>Whisper invents words for noise. It also says how sure it is, so what it was not sure of is left out.</summary>
    public static string Heard(JsonNode? j)
    {
        var t = j.At("segments") is JsonArray { Count: > 0 } l ? string.Concat(l.Where(s => !(s.Num("no_speech_prob") > .6 && s.Num("avg_logprob") < -.7 || s.Num("avg_logprob") < -1.6 || s.Num("compression_ratio") > 3)).Select(s => s.Str("text"))) : j.Str("text") ?? "";
        t = t.Trim(); return t.StartsWith("A person tells the computer assistant") || Regex.IsMatch(t, @"^\W*(thanks for watching|thank you for watching|subtitles by .*|you)\W*$", RegexOptions.IgnoreCase) ? "" : t;
    }
    public void Dispose() => Drop();

    public static void SelfTest()
    {
        int bad = 0; void Is(bool ok, string what) { if (!ok) { bad++; Console.WriteLine("FAIL ears: " + what); } }
        Is(Heard(Net.Parse("""{"text":"x","segments":[{"text":" open YouTube","avg_logprob":-0.2,"no_speech_prob":0.01},{"text":" Thank you.","avg_logprob":-1.1,"no_speech_prob":0.9}]}""")) == "open YouTube", "keeps speech, drops noise");
        Is(Heard(Net.Parse("""{"text":" Thanks for watching!"}""")) == "", "invented words"); Is(Heard(Net.Parse("""{"text":7,"segments":"no"}""")) == "", "wrong types"); Is(Heard(null) == "", "nothing at all");
        Is(Languages("en-US", "IN") is ["en-IN", "hi-IN"], "India"); Is(Languages("de-DE", "DE").Length == 0, "Germany"); Is(Languages("en-AU", "AU") is ["en-US"], "Australia");
        // The ears on this PC: speech opens a sentence, a steady fan does not, and neither does a click.
        var rnd = new Random(7); byte[] Noise(int ms, double level, bool speech = false) { var b = new byte[ms * 32]; for (int i = 0; i < b.Length / 2; i++) { double a = level * (speech ? .35 + .65 * Math.Abs(Math.Sin(i / 2400.0)) : 1), v = speech ? Math.Sin(i * .12) * a * 1.4 : (rnd.NextDouble() * 2 - 1) * a * 1.7; BitConverter.TryWriteBytes(b.AsSpan(i * 2), (short)Math.Clamp(v, -32000, 32000)); } return b; }
        (int Begun, int Ended, int Paused) Run(params byte[][] parts) { int b = 0, e = 0, p = 0; var v = new Vad(() => b++, _ => { }, () => e++, () => p++); foreach (var x in parts) v.Feed(x); return (b, e, p); }
        Is(Run(Noise(1000, 40), Noise(1500, 3000, true), Noise(1200, 40)) is (1, 1, 1), "a sentence in a quiet room"); Is(Run(Noise(1000, 40), Noise(60, 9000), Noise(1500, 40)).Begun == 0, "a click");
        var fan = Run(Noise(20000, 700)); Is(fan.Begun <= 1 && fan.Begun == fan.Ended, $"a fan alone {fan}"); var both = Run(Noise(6000, 700), Noise(1500, 6000, true), Noise(2500, 700)); Is(both.Ended >= 1 && both.Begun == both.Ended, $"speech over a fan {both}");
        Is(Run(Noise(500, 40), Noise(1200, 3000, true), Noise(300, 40), Noise(1200, 3000, true), Noise(900, 40)) is (1, 1, 2), "a short pause does not end it");
        var two = Run(Noise(500, 0), Noise(900, 6000, true), Noise(700, 0), Noise(900, 6000, true), Noise(900, 0)); Is(two is (2, 2, 2), $"two sentences {two}");
        Console.WriteLine($"ears {13 - bad}/13");
    }
}
