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
    readonly Rest rest = new(); public string Via = "", Made = ""; public Action<string>? Trace, Waiting;

    HttpRequestMessage To(string path, HttpContent? body) { var r = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, Net.Groq + path) { Content = body }; r.Headers.Authorization = new("Bearer", key() ?? throw new BrainException("Add your Groq key in Settings to use Groq.")); return r; }
    /// <summary>Opens the connection early so the first step does not pay for it.</summary>
    public async Task Warm() { if (key() == null) return; try { using var q = To("models", null); using var _ = await http.SendAsync(q); } catch (Exception e) when (e is HttpRequestException or TaskCanceledException or FormatException) { } }

    /// <summary>A large page would use up a minute's allowance at once. What is out of view goes first, then the end.</summary>
    static string Fit(string s)
    {
        if (s.Length <= 11000) return s; var l = s.Split('\n').Where(x => !x.EndsWith(" ~")).ToList(); s = string.Join('\n', l);
        return (s.Length <= 10900 ? s : s[..s.LastIndexOf('\n', 10900)]) + "\n(more controls not listed, use find)";
    }

    public async Task<string> Next(string rules, List<(string User, string Act)> turns, string message, byte[]? picture, CancellationToken ct)
    {
        var said = new JsonArray { Msg("system", rules + "\nHere you have no act function: reply with the bare action lines and nothing else.") };
        foreach (var (u, a) in Brain.Story(turns, 6)) { said.Add(Msg("user", u)); said.Add(Msg("assistant", a)); }
        int code = 0; bool day = false; var ids = Models.Select(m => m.Id).ToArray(); var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int round = 0; ; round++)
        {
            foreach (var m in Models)
            {
                if (rest.Left(m.Id) > 0) { code = 429; day |= rest.Day(m.Id); continue; }
                var all = (JsonArray)said.DeepClone(); var text = Fit(message);
                all.Add(picture != null && m.Sees
                    ? new JsonObject { ["role"] = "user", ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }, new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = "data:image/jpeg;base64," + Convert.ToBase64String(picture) } }) }
                    : Msg("user", text + (picture != null ? "\n(no picture available, use the listed controls)" : "")));
                var body = new JsonObject { ["model"] = m.Id, ["temperature"] = 0, ["max_completion_tokens"] = 700, ["reasoning_effort"] = m.Effort, ["messages"] = all };
                try
                {
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(6000);
                    using var q = To("chat/completions", new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")); Meter.Count(Meter.Ask.Main); using var a = await http.SendAsync(q, limit.Token); code = (int)a.StatusCode;
                    var j = await a.Content.ReadAsStringAsync(limit.Token);
                    if (code == 401) throw new BrainException("Groq did not accept the key. Check it in Settings.");
                    if (code is 429 or 413) { code = 429; var r = Net.Refusal(a, j); rest.Set(m.Id, r); day |= r.Day; Trace?.Invoke($"(groq {m.Id} is out of allowance for {r.Seconds:0} s)"); continue; }
                    if (!a.IsSuccessStatusCode) { Trace?.Invoke($"(groq {m.Id} {code}: {Eyes.Clip(j, 200)})"); continue; }
                    var t = Said(j); if (t != "") { Via = "groq " + m.Id.Split('/')[1]; return t; }
                }
                catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException && !ct.IsCancellationRequested) { if (code == 200) code = 0; Trace?.Invoke($"(groq {m.Id}: {e.Message})"); }
            }
            if (code == 0 && round < 3 && sw.ElapsedMilliseconds < 12000) { Waiting?.Invoke("No connection, trying again"); await Task.Delay(1000 * (round + 1), ct); continue; }
            double wait = rest.Soonest(ids); if (code != 429 || round > 1 || wait > 25) break;
            Waiting?.Invoke($"Free AI limit reached, going on in {Math.Ceiling(wait):0} s"); await Task.Delay((int)(wait * 1000) + 150, ct);
        }
        double left = rest.Soonest(ids);
        throw new BrainException(code switch { 429 => day && left > 600 ? "Today's free Groq allowance is used up. It comes back tomorrow. You can click Groq to switch to Gemini." : $"Groq's free allowance is used up for about {(left < 90 ? $"{Math.Max(1, left):0} seconds" : $"{left / 60:0} minutes")}. Wait, or click Groq to switch to Gemini.", 0 => "No connection to Groq. Check your internet.", 200 => "Groq sent no usable answer. Try again in a moment.", _ => "Groq is not answering right now. Try again, or switch to Gemini." });
    }
    /// <summary>The words of an answer, without its thoughts and without a last line that was cut off.</summary>
    static string Said(string json) { var j = Net.Parse(json); return Net.Whole(Regex.Replace(j.Str("choices", 0, "message", "content") ?? "", @"(?s)<think>.*?(</think>|$)", "").Trim(), j.Str("choices", 0, "finish_reason") == "length"); }
    /// <summary>One short yes or no from the smallest model. Null when it does not answer in time.</summary>
    public async Task<bool?> Quick(string rules, string request, CancellationToken ct)
    {
        const string id = "openai/gpt-oss-20b"; if (key() == null || rest.Left(id) > 0) return null;
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(2000); Meter.Count(Meter.Ask.Check); using var q = To("chat/completions", new StringContent(new JsonObject { ["model"] = id, ["temperature"] = 0, ["max_completion_tokens"] = 200, ["reasoning_effort"] = "low", ["messages"] = new JsonArray(Msg("system", rules + " Reply with one word: yes or no."), Msg("user", request)) }.ToJsonString(), Encoding.UTF8, "application/json"));
            using var a = await http.SendAsync(q, limit.Token); var j = await a.Content.ReadAsStringAsync(limit.Token); if ((int)a.StatusCode == 429) rest.Set(id, Net.Refusal(a, j)); if (!a.IsSuccessStatusCode) return null;
            var t = Said(j).ToLowerInvariant(); return t.StartsWith("yes") ? true : t.StartsWith("no") ? false : null;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException && !ct.IsCancellationRequested) { return null; }
    }
    /// <summary>A longer single answer: drawings and game programs. A picture needs the model that can see.</summary>
    public async Task<string> Make(string rules, string request, byte[]? picture, CancellationToken ct, string? effort = null)
    {
        int code = 0;
        foreach (var m in Models.OrderBy(m => picture != null ? (m.Sees ? 0 : 1) : m.Id.Contains("120b") ? 0 : 1))
        {
            if (rest.Left(m.Id) > 0) { code = 429; continue; }
            var user = picture != null && m.Sees ? new JsonObject { ["role"] = "user", ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = request }, new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = "data:image/jpeg;base64," + Convert.ToBase64String(picture) } }) } : Msg("user", request);
            var body = new JsonObject { ["model"] = m.Id, ["max_completion_tokens"] = 4200, ["reasoning_effort"] = effort != null && m.Effort == "low" ? effort : m.Effort, ["messages"] = new JsonArray(Msg("system", rules), user) };
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(25000); using var q = To("chat/completions", new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")); using var a = await http.SendAsync(q, limit.Token); code = (int)a.StatusCode; var j = await a.Content.ReadAsStringAsync(limit.Token);
                if (code is 429 or 413) { rest.Set(m.Id, Net.Refusal(a, j)); continue; } if (!a.IsSuccessStatusCode) continue;
                var t = Regex.Replace(Net.Parse(j).Str("choices", 0, "message", "content") ?? "", @"(?s)<think>.*?</think>", "").Trim(); if (t != "") { Made = m.Id; return t; }
            }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException && !ct.IsCancellationRequested) { }
        }
        throw new BrainException(code is 429 or 413 ? "Groq's free allowance is used up for the moment. Wait a minute, or switch to Gemini." : "Groq is not answering right now. Try again, or switch to Gemini.");
    }
    static JsonObject Msg(string role, string text) => new() { ["role"] = role, ["content"] = text };
}
