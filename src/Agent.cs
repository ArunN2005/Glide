using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Glide;

sealed record Outcome(string Text, bool Ok, bool Asking, double Seconds, int Steps, double ThinkMs);

/// <summary>The task loop: see, think, act, see again. New instructions can arrive at any moment and redirect it.</summary>
sealed partial class Agent(Core core, IStage stage)
{
    readonly Hands hands = core.Hands; readonly Brain brain = core.Brain; CancellationTokenSource? run; string? steer; readonly SemaphoreSlim gate = new(1, 1); Snap? sent;
    public bool Busy => run != null; public Action<string>? Trace; string aside = "";
    /// <summary>On in the app, so its owner can see where time goes. Tests leave it off.</summary>
    public bool Record;
    static readonly bool Shortcuts = Environment.GetEnvironmentVariable("GLIDE_NOINSTANT") != "1", Early = Environment.GetEnvironmentVariable("GLIDE_NOEARLY") != "1";
    /// <summary>How sure the checker must be to end a task before the model says so. Much stricter than for a claim the model makes itself.</summary>
    const double Sure = .9; public const string Finished = "Everything requested is done, and the user did not ask to be told or shown anything.";

    /// <summary>The user wants to be told something, so "Done." is never an ending.</summary>
    [GeneratedRegex(@"\?|\b(what|which|who|whose|when|where|why|how (much|many|long|far|old|big|tall|often)|tell me|let me know|work out|calculate|compute|find out|figure out|solve|count|compare|convert|translate|summari[sz]e|percent|plus|minus|times|divided by)\b|\d\s*[-+*/x×÷%^]\s*\d", RegexOptions.IgnoreCase)] private static partial Regex Asks();
    [GeneratedRegex(@"^\W*(i('m| am| have|'ve)? )?(all |it'?s )?(done|finished|completed?|ok(ay)?|ready)( (it|that|this|the task|as requested|for you))*\W*$", RegexOptions.IgnoreCase)] private static partial Regex Bare();
    public static void SelfTest()
    {
        int bad = 0; foreach (var (t, w) in new[] { ("open Calculator and work out 347 times 89", true), ("find 18 percent of 2450", true), ("12*7", true), ("which book is cheapest", true), ("open the travel section", false), ("pause it", false), ("draw a cat in Paint", false), ("go to page 3 of the stories", false) }) if (Asks().IsMatch(t) != w) { bad++; Console.WriteLine("FAIL asks: " + t); }
        foreach (var (t, w) in new[] { ("Done.", true), ("I have completed it.", true), ("All done!", true), ("30,883", false), ("Done: 441", false), ("It is ready at 5 pm", false) }) if (Bare().IsMatch(t) != w) { bad++; Console.WriteLine("FAIL bare: " + t); }
        Console.WriteLine($"endings {14 - bad}/14");
    }

    public void Stop() { steer = null; run?.Cancel(); }
    /// <summary>Redirects a running task instead of restarting it.</summary>
    public void Steer(string text) => steer = text;

    /// <summary>Preloading can be switched off to compare speeds.</summary>
    static readonly bool Preload = Environment.GetEnvironmentVariable("GLIDE_NOPRELOAD") != "1";
    sealed record Guess(Task<string> Reply, Snap Seen, CancellationTokenSource Life); Guess? guess; public int Hits, Misses;

    /// <summary>Sends the first glimpse of the new screen, so the model thinks while the page is still settling.</summary>
    void Glimpse(string log, Snap s, CancellationToken ct)
    {
        if (steer != null || brain.UseGroq || Guard.OffLimits(s.App)) return; // Groq's free allowance is too small to spend on guesses
        var life = CancellationTokenSource.CreateLinkedTokenSource(ct); var text = $"{Private.Clean(log)}\n\n{Screen(false, s)}";
        var reply = brain.Next(text, null, life.Token); _ = reply.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted); guess = new(reply, s, life);
    }
    /// <summary>The early answer counts only if the step went as assumed and the settled screen lists exactly what the model was shown.</summary>
    static bool Holds(Guess g, Snap now, string log) => now.Hwnd == g.Seen.Hwnd && now.Hash == g.Seen.Hash && log.TrimEnd().Split('\n')[^1] is var l && l.Contains(" -> ok") && !l.Contains("FAILED") && !log.Contains("the user ");

    string? Changed(string lines)
    {
        if (sent is not { } seen) return null; hands.Glance(); if (hands.Now.Hwnd != seen.Hwnd || hands.Now.Hash == seen.Hash) return null;
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(lines, @"(?m)^\s*(?:click|double|right|type|set) #?(\d+)"))
        {
            int id = int.Parse(m.Groups[1].Value); var a = seen.Nodes.FirstOrDefault(n => n.Id == id); var b = hands.Now.Nodes.FirstOrDefault(n => n.Id == id);
            if (a != null && b != null && (a.Name != b.Name || a.State != b.State)) return Private.Clean($"control {id} changed from \"{a.Name}\" {a.State} to \"{b.Name}\" {b.State}");
        }
        return null;
    }

    string Screen(bool full, Snap? at = null)
    {
        var s = at ?? hands.Now; if (Guard.OffLimits(s.App)) return "SCREEN\nwindow (private, Glide does not read this one)\nother open apps: " + hands.OpenApps();
        // Glide's idle session reads nothing: this runs only while a task is active.
        var text = "SCREEN\n" + (full || brain.UseGroq ? s.Full() : s.Since(sent)); sent = s;
        return Private.Clean(text) + (full ? "\nother open apps: " + hands.OpenApps() : "") + (s.Thin ? "\n(few controls are readable here; look may help)" + hands.Glimpse(s) : "");
    }
    public string Opening(string? goal) { hands.Fresh(); var before = aside; aside = ""; return $"{(goal == null ? "" : "USER: " + goal + "\n")}{before}time {DateTime.Now:ddd d MMM yyyy HH:mm}\n{hands.Past.Brief(hands.Now.Hwnd, hands.Now.Title)}{Screen(true)}"; }

    public Task<Outcome> Do(string goal) => Loop(goal, (ct) => brain.Next(Opening(goal), hands.Now.Thin && !hands.Risky(hands.Now.Hwnd) && !hands.Now.Outside && hands.Now.App is not ("" or "explorer") && !Guard.OffLimits(hands.Now.App) ? core.Eyes.Shot(hands.Now.Hwnd).Jpeg : null, ct));
    /// <summary>The instruction was already streamed as audio; only the reply is outstanding.</summary>
    public Task<Outcome> Continue(Func<string> heard, Func<CancellationToken, Task<string>> first) => Loop("", first, heard);

    async Task<Outcome> Loop(string goal, Func<CancellationToken, Task<string>> first, Func<string>? heard = null)
    {
        run?.Cancel(); await gate.WaitAsync();
        var cts = run = new CancellationTokenSource(); var ct = cts.Token; var sw = Stopwatch.StartNew(); steer = null; int steps = 0; double think = 0;
        var meter = hands.Meter; meter.Reset(); string kind = "model";
        Outcome End(string t, bool ok, bool ask = false)
        {
            var o = new Outcome(t, ok, ask, sw.Elapsed.TotalSeconds, steps, think); Trace?.Invoke($"  [time: {meter.Line(o.Seconds)}]");
            hands.Past.Did(hands.Goal != "" ? hands.Goal : goal, t); if (Record && t != "Stopped.") meter.Save(brain.UseGroq ? "Groq" : "Gemini", kind, o); return o;
        }
        try
        {
            hands.Interrupt = () => steer != null ? "(stopped here: the user has a new instruction)" : null;
            stage.Status("Looking"); int idle = 0, screenBefore = 0; string prior = ""; var did = new System.Text.StringBuilder(); int doubts = 0;
            if (heard == null && Shortcuts)
            {
                bool tabs = Quick.Tabs(goal); hands.Fresh(tabs); hands.Early = null; hands.Goal = goal;
                if (Quick.For(goal, hands.Now, core.Apps) is { } q)
                {
                    kind = "instant"; steps = -1; Trace?.Invoke("  [instant] " + q.Lines.Replace("\n", " | ")); var r = await hands.Run(q.Lines, ct);
                    if (hands.Question is { } ask) return End(ask, false, true);
                    var end = r.Split('\n')[^1]; aside += $"(A moment ago the user asked \"{Eyes.Clip(goal, 90)}\" and it was done.)\n";
                    if (steer == null && !r.Contains("FAILED")) { if (end.Contains("-> ok")) return End(q.Said, true); if (end.Contains("nothing moved")) return End("That is as far as it goes.", true); }
                    kind = "model"; steps = 0; aside = ""; if (tabs) hands.Fresh();
                }
            }
            string lines; using (meter.Time("thinking")) lines = await first(ct); hands.Early = Preload ? (l, s) => Glimpse(l, s, ct) : null; Task<double?>? proof = null; int proofAt = 0; think = brain.LastMs;
            for (; steps < 60 && sw.Elapsed.TotalMinutes < 10; steps++)
            {
                Trace?.Invoke($"  [{brain.Via} {brain.LastMs:0} ms] {lines.Replace("\n", " | ")}");
                hands.Goal = heard?.Invoke() is { Length: > 0 } h ? h : goal;
                screenBefore = hands.Now.Hash;
                var log = Private.Clean(await hands.Run(lines, ct));
                did.AppendLine(log);
                if (hands.Shortfall is { } sorry && steer == null) { hands.Shortfall = null; await brain.Close("The user was told it came out badly."); return End(sorry, false); }
                bool asks = Asks().IsMatch(hands.Goal);
                if (asks && steer == null && hands.Finished is { } empty && Bare().IsMatch(empty) && ++doubts <= 2) { hands.Finished = null; log = "done -> REJECTED: the user cannot see the result from that. Read it from the screen and finish with done ANSWER, where ANSWER contains the actual result."; Trace?.Invoke("  (no answer given)"); }
                if (hands.Finished is { } f && steer == null)
                {
                    // Checked against the same settled screen while the model was answering. A doubtful result is asked again with the actual claim.
                    double? p = null; using (meter.Time("check")) if (!asks && proof != null && proofAt == hands.Now.Hash) p = await proof; proof = null;
                    if (hands.Confirmed) p = 1;
                    if (p is null or <= .6) using (meter.Time("check")) p = await core.Guard.Proven((heard != null ? "(Spoken aloud. The transcript may misspell names; accept a name that sounds alike.) " : "") + hands.Goal, f, did.ToString(), Private.Clean(hands.Now.Full())); Trace?.Invoke($"  [check {p:0.00}]");
                    if (p is null or > .4) { await brain.Close("ok"); return End(f, true); }
                    if (++doubts > 2) { await brain.Close("stopped"); return End("I could not confirm this worked. " + f, false); }
                    hands.Finished = null; log = "done -> REJECTED by an independent check: the actions and screen do not show that every part of the request happened. Do the missing part, then finish. If it is impossible, use ask and say why.";
                }
                if (hands.Question is { } q && steer == null) { await brain.Close("The user will answer next."); return End(q, false, true); }
                hands.Finished = hands.Question = null; var wait = Stopwatch.StartNew();
                proof = Preload && !log.Contains("FAILED") && !log.Contains("REJECTED") && steer == null ? core.Guard.Proven(heard != null ? "(Spoken aloud. The transcript may misspell names; accept a name that sounds alike.) " + hands.Goal : hands.Goal, Finished, did.ToString(), Private.Clean(hands.Now.Full())) : null; proofAt = hands.Now.Hash;
                // No-progress budget, separate from ordinary failures: same screen and same idea means it is stuck.
                idle = hands.Now.Hash == screenBefore && (lines == prior || log.Contains("FAILED") || log.Contains("already failed")) ? idle + 1 : 0; prior = lines;
                if (idle >= 5) { await brain.Close("stopped"); return End("I got stuck on this screen. " + Reason(log), false); }
                var extra = ""; if (steer is { } s) { goal = goal == "" ? s : goal + ". Then: " + s; extra = "USER: " + s + "\n(This changes or adds to the task. The newest instruction wins.)\n"; steer = null; heard = null; }
                if (idle >= 2) extra += "You are not making progress. Try a clearly different approach, or look.\n";
                stage.Status("Thinking"); using var thinking = meter.Time("thinking"); var proving = Stopwatch.StartNew();
                string? ready = null; var late = "";
                if (guess is { } g)
                {
                    guess = null; bool good = extra == "" && hands.Picture == null && Holds(g, hands.Now, log);
                    if (good && await Over(g.Reply)) return End("Done.", true);
                    try { ready = await g.Reply; } catch (Exception e) when (e is BrainException || e is OperationCanceledException && !ct.IsCancellationRequested) { }
                    if (good && ready != null) Hits++; else { if (ready != null) late = "(None of those actions were performed: the screen was still changing. Decide again from what follows.)\n"; ready = null; Misses++; }
                    Trace?.Invoke(ready != null ? $"  (preloaded, waited {wait.ElapsedMilliseconds} ms)" : $"  (preload dropped after {wait.ElapsedMilliseconds} ms)");
                }
                if (ready == null)
                {
                    var reply = brain.Next($"{extra}{late}{log}\n\n{Screen(false)}", hands.Picture, ct); _ = reply.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                    if (extra == "" && hands.Picture == null && await Over(reply)) return End("Done.", true); ready = await reply;
                }
                lines = ready; thinking.Dispose();
                // The checker looks at the settled screen while the model thinks. If it is sure first, there is nothing left to ask.
                async Task<bool> Over(Task<string> reply)
                {
                    if (asks || proof == null || !log.TrimEnd().Split('\n')[^1].Contains(" -> ok")) return false;
                    var won = await Task.WhenAny(reply, proof) == proof; var p = won ? await proof : null;
                    Trace?.Invoke(won ? $"  (checker first, {p:0.00} after {proving.ElapsedMilliseconds} ms)" : $"  (model first, {proving.ElapsedMilliseconds} ms)");
                    if (!Early || p is not >= Sure || steer != null || reply.IsCompleted) return false;
                    hands.Glance(); if (hands.Now.Hash != proofAt) return false;
                    brain.Discard(reply, "The task was already finished."); return true;
                }
                // Keep watching while the model decides. A button that turned into something else meanwhile (Pause into Resume) must not be pressed on old information.
                for (int again = 0; again < 2 && steer == null && Changed(lines) is { } what; again++)
                {
                    Trace?.Invoke($"  (not performed, {what})");
                    lines = await brain.Next($"(None of that was performed: {what} while you were deciding. Decide again; the step before may already have worked.)\n{Screen(false)}", null, ct);
                }
                think += wait.Elapsed.TotalMilliseconds;
            }
            await brain.Close("stopped"); return End("This is taking too long, so I stopped. Tell me to continue if it looks right so far.", false);
        }
        catch (OperationCanceledException) { await brain.Close("The user stopped the task."); return End("Stopped.", false); }
        catch (BrainException e) { return End(e.Message, false); }
        finally { guess?.Life.Cancel(); guess = null; hands.Early = null; stage.Clear(); if (run == cts) run = null; gate.Release(); }
    }
    static string Reason(string log) { var i = log.LastIndexOf("FAILED: ", StringComparison.Ordinal); return i < 0 ? "" : "The last step failed: " + log[(i + 8)..].Split('\n')[0].Replace(" Remaining steps skipped.", ""); }
}
