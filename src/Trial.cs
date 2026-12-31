using System.Diagnostics;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace Glide;

/// <summary>Tests only: talks to the fake AI of tests/fake.mjs and prints what came back and how long it took. Needs no window, mouse or key.</summary>
static class Trial
{
    /// <summary>Reads one JSON step per line: {"next":"text","whole":"text","cancel":ms} {"sketch":"text"} {"craft":"text"} {"hear":ms} {"proven":"goal"} {"meant":"text"} {"judge":"text","busy":true} {"wait":ms} {"engine":"groq"} {"close":"note"}.</summary>
    public static async Task<int> Run()
    {
        if (!Net.Pretending) { Console.WriteLine("needs GLIDE_TEST_SERVER with an address on this PC"); return 2; }
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) }; var groq = new Groq(http, () => Net.Key("Groq")); var brain = new Brain(http, () => Net.Key("Gemini"), groq) { Trace = t => Console.WriteLine("  trace " + Eyes.Clip(t, 300)), Waiting = t => Console.WriteLine("  waiting " + t) }; var guard = new Guard(http, () => Net.Key("Gemini")); using var ears = new Ears(http, Net.Key) { Trace = t => Console.WriteLine("  trace " + t) };
        await brain.Warm(); Console.WriteLine("ready");
        while (Console.ReadLine() is { } line)
        {
            var j = Net.Parse(line); if (j == null) continue; var sw = Stopwatch.StartNew(); string got; using var ct = new CancellationTokenSource(); if (j.Num("cancel") is { } ms) ct.CancelAfter((int)ms);
            try
            {
                if (j.Str("next") is { } n) got = (await brain.Next(n, null, ct.Token, j.Str("whole") is { } full ? () => full : null)).Replace("\n", " | ") + " via " + brain.Via;
                else if (j.Str("sketch") is { } s) { var all = ""; double first = 0; await brain.Sketch("rules", s, p => { if (first == 0) first = sw.ElapsedMilliseconds; all += p; }, ct.Token); got = $"{all} first {first:0}"; }
                else if (j.Str("craft") is { } c) got = await brain.Craft("rules", c, null, false, ct.Token);
                else if (j.Num("hear") is { } h) { ears.UseGroq = brain.UseGroq; if (j.Yes("warm")) await ears.Warm(); await ears.Begin(ct.Token); for (int i = 0; i < h / 20; i++) await ears.Hear(new byte[640], ct.Token); got = await ears.End(ct.Token) is { } t ? "live: " + t : "again: " + await ears.Again(ears.Sound(), ct.Token); }
                else if (j.Str("proven") is { } g) got = $"{await guard.Proven(g, "done", "x", "y"):0.00}";
                else if (j.Str("meant") is { } m) got = $"{await guard.ForGlide(m, j.Str("task") ?? ""):0.00}";
                else if (j.Str("judge") is { } u) got = Meant.Judge(u, new(j.Yes("busy"), j.Yes("busy") ? "play Dark season 1 episode 3" : "")).ToString();
                else if (j.Str("split") is { } v) got = $"{Quick.Halves(v)?.ToString() ?? "whole"} | search: {Quick.Sought(v) ?? "no"} | prompt {Brain.Size(v)}";
                else if (j.Str("quick") is { } y) got = $"{await groq.Quick("rules", y, ct.Token)}";
                else if (j.Num("wait") is { } w) { await Task.Delay((int)w); got = "waited"; }
                else if (j.Str("engine") is { } e) { brain.UseGroq = e == "groq"; got = "ok"; }
                else if (j.Str("close") is { } o) { await brain.Close(o); got = "ok"; }
                else got = "?";
            }
            catch (OperationCanceledException) { got = "CANCELLED"; }
            catch (BrainException e) { got = "SAYS " + e.Message; }
            Console.WriteLine($"= {got} [{sw.ElapsedMilliseconds} ms]");
        }
        return 0;
    }
}
