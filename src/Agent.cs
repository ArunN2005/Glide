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
    static readonly bool Shortcuts = Environment.GetEnvironmentVariable("GLIDE_NOINSTANT") != "1";
    /// <summary>How sure the checker must be about a claim made before the result was seen. Stricter than for one made afterwards.</summary>
    const double Sure = .8;

    /// <summary>The user wants to be told something, so "Done." is never an ending.</summary>
    [GeneratedRegex(@"\?|\b(what|which|who|whose|when|where|why|how (much|many|long|far|old|big|tall|often)|tell me|let me know|work out|calculate|compute|find out|figure out|solve|count|compare|convert|translate|summari[sz]e|percent|plus|minus|times|divided by)\b|\d\s*[-+*/x×÷%^]\s*\d", RegexOptions.IgnoreCase)] private static partial Regex Asks();
    [GeneratedRegex(@"^(?:\W|please|can you|could you|glide)*(open|close|click|type|write|play|pause|resume|scroll|go|add|remove|delete|send|draw|copy|put|make|create|set|turn|choose|select|tick|fill|save|download|search|start|move|rename)\b", RegexOptions.IgnoreCase)] private static partial Regex Order();
    [GeneratedRegex(@"^\W*(i('m| am| have|'ve)? )?(all |it'?s )?(done|finished|completed?|ok(ay)?|ready)( (it|that|this|the task|as requested|for you))*\W*$", RegexOptions.IgnoreCase)] private static partial Regex Bare();
    public static void SelfTest()
    {
        int bad = 0; foreach (var (t, w) in new[] { ("open Calculator and work out 347 times 89", true), ("find 18 percent of 2450", true), ("12*7", true), ("which book is cheapest", true), ("open the travel section", false), ("pause it", false), ("draw a cat in Paint", false), ("go to page 3 of the stories", false) }) if (Asks().IsMatch(t) != w) { bad++; Console.WriteLine("FAIL asks: " + t); }
        foreach (var (t, w) in new[] { ("Done.", true), ("I have completed it.", true), ("All done!", true), ("30,883", false), ("Done: 441", false), ("It is ready at 5 pm", false) }) if (Bare().IsMatch(t) != w) { bad++; Console.WriteLine("FAIL bare: " + t); }
        Console.WriteLine($"endings {14 - bad}/14");
    }

    public void Stop() { lock (door) { steer = null; run?.Cancel(); } }
    /// <summary>
    /// Redirects a running task instead of restarting it. False when none is running, or when it has just ended: then the words are a request of their own.
    /// Two changes in quick succession are both kept, and a card that waits for a click is withdrawn, because it asks about a step that may no longer be wanted.
    /// </summary>
    public bool Steer(string text, bool doubtful = false)
    {
        lock (door) { if (run is not { IsCancellationRequested: false } || over) return false; steer = steer == null ? text : steer + ". Then: " + text; if (doubtful) core.Guard.Doubtful = true; }
        stage.Status("Changing course"); stage.Withdraw(); return true;
    }
    /// <summary>The task may end only if nothing new was said meanwhile. From then on a new instruction is a task of its own, so none is ever lost in between.</summary>
    bool Ending() { lock (door) { if (steer != null) return false; return over = true; } }
    readonly object door = new(); bool over; (string Goal, bool Asked, long At) open;
    /// <summary>What is going on, for judging what someone says.</summary>
    public Moment Now { get { bool busy = Busy; long ago = Environment.TickCount64 - open.At; return new(busy, busy ? hands.Goal : "", !busy && open.Asked && ago < 90000, stage.Reviewing, !busy && open.Goal != "" && ago < 300000); } }
    /// <summary>"Yes" or "continue" belongs to the task it answers. Anything that is a request of its own starts afresh and drags nothing along.</summary>
    string Whole(string said)
    {
        var (goal, asked, at) = open; long ago = Environment.TickCount64 - at; if (goal == "") return said;
        if (Meant.GoesOn(said) && ago < 300000) return goal;
        return asked && ago < 180000 && Meant.Judge(said, new()) != Ear.Act && Quick.Answer(said) == null ? goal + ". Then: " + said : said;
    }

    /// <summary>Asking before the page has settled. Off: measured on real sites, 11 of 13 such answers had to be thrown away, and each one used up free allowance. Kept for comparing.</summary>
    static readonly bool Preload = Environment.GetEnvironmentVariable("GLIDE_PRELOAD") == "1";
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
    /// <summary>Part of this request is done already. What was approved and tried so far still counts.</summary>
    bool begun;
    public string Opening(string? goal) { if (begun) hands.Glance(); else if (!hands.JustLooked) hands.Fresh(); var before = aside; aside = ""; return $"{(goal == null ? "" : "USER: " + goal + "\n")}{before}time {DateTime.Now:ddd d MMM yyyy HH:mm}\n{hands.Past.Brief(hands.Now.Hwnd, hands.Now.Title)}{Screen(true)}"; }

    /// <summary>Spoken: the words went through a microphone, so names may be misspelt. Doubtful: it is not certain that they were meant for Glide.</summary>
    public Task<Outcome> Do(string said, bool spoken = false, bool doubtful = false) { var goal = Whole(said); bool on = goal != said; return Loop(goal, spoken, doubtful, (ct) => brain.Next(Opening((spoken ? "(spoken, names may be misheard) " : "") + goal + (on && goal == open.Goal ? "\n(The user says: go on with this.)" : "")), hands.Now.Thin && !hands.Risky(hands.Now.Hwnd) && !hands.Now.Outside && hands.Now.App is not ("" or "explorer") && !Guard.OffLimits(hands.Now.App) ? core.Eyes.Shot(hands.Now.Hwnd).Jpeg : null, ct)); }

    async Task<Outcome> Loop(string goal, bool spoken, bool doubtful, Func<CancellationToken, Task<string>> first)
    {
        run?.Cancel(); await gate.WaitAsync(); CancellationTokenSource cts; lock (door) { cts = run = new CancellationTokenSource(); steer = null; over = begun = false; core.Guard.Doubtful = doubtful; hands.Goal = goal; }
        var ct = cts.Token; var sw = Stopwatch.StartNew(); int steps = 0; double think = 0; brain.Waiting = stage.Status;
        var meter = hands.Meter; meter.Reset(); string kind = "model";
        Outcome End(string t, bool ok, bool ask = false)
        {
            lock (door) over = true;
            var o = new Outcome(t, ok, ask, sw.Elapsed.TotalSeconds, steps, think); open = ok ? ("", false, 0) : (goal, ask, Environment.TickCount64); Trace?.Invoke($"  [time: {meter.Line(o.Seconds)}]\n  [{Meter.Asked}]");
            hands.Past.Did(hands.Goal != "" ? hands.Goal : goal, t); if (Record && t != "Stopped.") meter.Save(brain.UseGroq ? "Groq" : "Gemini", kind, o); return o;
        }
        try
        {
            hands.Interrupt = () => steer != null ? "(stopped here: the user has a new instruction)" : null;
            stage.Status("Looking"); int idle = 0, screenBefore = 0; string prior = ""; var did = new System.Text.StringBuilder(); int doubts = 0; var objected = new HashSet<string>(); var been = new Dictionary<string, int>();
            if (Shortcuts)
            {
                if (Quick.Answer(goal) is { } answer) { kind = "instant"; steps = -1; Trace?.Invoke("  [instant] answered on this PC"); return End(answer, true); }
                bool tabs = Quick.Tabs(goal); hands.Fresh(tabs); hands.Early = null; hands.Goal = goal; hands.Sought = Quick.Sought(goal);
                if (Quick.For(goal, hands.Now, core.Apps) is { } q)
                {
                    kind = "instant"; steps = -1; Trace?.Invoke("  [instant] " + q.Lines.Replace("\n", " | ")); var r = await hands.Run(q.Lines, ct);
                    if (hands.Question is { } ask && Ending()) return End(ask, false, true);
                    var end = r.Split('\n')[^1]; aside += $"(A moment ago the user asked \"{Eyes.Clip(goal, 90)}\" and it was done.)\n";
                    if (!r.Contains("FAILED") && (end.Contains("-> ok") || end.Contains("nothing moved")) && Ending()) { if (end.Contains("-> ok")) return End(q.Said, true); if (end.Contains("nothing moved")) return End("That is as far as it goes.", true); }
                    kind = "model"; steps = 0; aside = ""; if (tabs) hands.Fresh();
                }
                else if (Quick.Halves(goal) is var (one, two) && Quick.For(one, hands.Now, core.Apps) is { } a)
                {
                    Trace?.Invoke("  [instant, first half] " + a.Lines.Replace("\n", " | ")); var r = await hands.Run(a.Lines, ct); if (hands.Question is { } ask && Ending()) return End(ask, false, true);
                    if (!r.Contains("FAILED") && (r.Contains("-> ok") || r.Contains("nothing moved")) && steer == null)
                    {
                        did.AppendLine(r); hands.Glance(); begun = true;
                        if (Quick.For(two, hands.Now, core.Apps) is { } b)
                        {
                            Trace?.Invoke("  [instant, second half] " + b.Lines.Replace("\n", " | ")); var r2 = await hands.Run(b.Lines, ct); if (hands.Question is { } ask2 && Ending()) return End(ask2, false, true); did.AppendLine(r2);
                            if (!r2.Contains("FAILED") && r2.Split('\n')[^1].Contains("-> ok") && Ending()) { kind = "instant"; steps = -1; aside += $"(A moment ago the user asked \"{Eyes.Clip(goal, 90)}\" and it was done.)\n"; return End(a.Said + " " + b.Said, true); }
                            r += "\n" + r2;
                        }
                        aside = $"(Done already, do not do it again: {Eyes.Clip(one, 160)}. Still to do: {Eyes.Clip(two, 300)}\n{Private.Clean(Eyes.Clip(r, 500))})\n"; hands.Finished = hands.Claim = null;
                    }
                }
            }
            string lines; using (meter.Time("thinking")) lines = await first(ct); hands.Early = Preload ? (l, s) => Glimpse(l, s, ct) : null; think = brain.LastMs;
            for (; steps < 60 && sw.Elapsed.TotalMinutes < 10; steps++)
            {
                Trace?.Invoke($"  [{brain.Via} {brain.LastMs:0} ms] {lines.Replace("\n", " | ")}");
                hands.Goal = goal;
                screenBefore = hands.Now.Hash;
                var log = Private.Clean(await hands.Run(lines, ct));
                did.AppendLine(log);
                if (hands.Shortfall is { } sorry && Ending()) { hands.Shortfall = null; await brain.Close("The user was told it came out badly."); return End(sorry, false); }
                string Said = spoken ? "(Spoken aloud. The transcript may misspell names; accept a name that sounds alike.) " : "";
                bool asks = Asks().IsMatch(hands.Goal); var said = hands.Finished ?? hands.Claim;
                // Told apart on this PC: what the screen contradicts, and an ending without any step. Each is sent back once.
                if (said != null && !hands.Confirmed && steer == null && (Proof.Against(said, hands.Now, did.ToString()) ?? (!asks && hands.Finished != null && Proof.Idle(did.ToString()) && Order().IsMatch(hands.Goal) ? "nothing has been done yet" : null)) is { } wrong && objected.Add(wrong)) { hands.Finished = hands.Claim = null; log += "\ndone -> REJECTED: " + wrong + "."; Trace?.Invoke($"  (not true: {wrong})"); }
                if (asks && steer == null && hands.Finished is { } empty && (Bare().IsMatch(empty) || Proof.Hollow(hands.Goal, empty)) && ++doubts <= 2) { hands.Finished = null; log = "done -> REJECTED: the user cannot see the result from that. Read it from the screen and finish with done ANSWER, where ANSWER contains the actual result."; Trace?.Invoke("  (no answer given)"); }
                if (hands.Finished is { } f && steer == null)
                {
                    double? p = null;
                    if (hands.Confirmed) p = 1;
                    else using (meter.Time("check")) p = await core.Guard.Proven(Said + hands.Goal, f, did.ToString(), Private.Clean(hands.Now.Full())); Trace?.Invoke($"  [check {p:0.00}]");
                    if ((p is null or > .4) && Ending()) { await brain.Close("ok"); return End(f + (p == null && asks && Proof.Unseen(f, did + hands.Goal + hands.Now.Full()) ? " (I could not check this figure against the screen.)" : ""), true); }
                    if (steer == null && ++doubts > 2 && Ending()) { await brain.Close("stopped"); return End("I could not confirm this worked. " + f, false); }
                    hands.Finished = null; log = "done -> REJECTED by an independent check: the actions and screen do not show that every part of the request happened. Do the missing part, then finish. If it is impossible, use ask and say why." + (hands.Approved != "" ? $" Already done with the user's approval, never repeat it: {hands.Approved}." : "");
                }
                // The model expected its last step to finish the job. One check of the settled screen decides, without asking the model again. An answer it has not seen yet never counts.
                if (hands.Claim is { } c && steer == null)
                {
                    double? p = hands.Confirmed ? 1 : null; if (!asks && p == null) using (meter.Time("check")) p = await core.Guard.Proven(Said + hands.Goal, c, did.ToString(), Private.Clean(hands.Now.Full()));
                    Trace?.Invoke(asks ? "  (claimed early, but an answer is wanted)" : $"  [claim {p:0.00}]"); if (!asks && p >= (hands.Approved != "" ? .4 : Sure) && Ending()) { await brain.Close("ok"); return End(c, true); }
                    if (hands.Approved != "") log += $"\n(Already done with the user's approval: {hands.Approved}. Do not do that again in any way, not with another button or key either. If no confirmation is visible, finish with done and say so.)";
                }
                if (hands.Question is { } q && Ending()) { await brain.Close("The user will answer next."); return End(q, false, true); }
                hands.Finished = hands.Question = null; var wait = Stopwatch.StartNew();
                // No-progress budget, separate from ordinary failures: same screen and same idea means it is stuck.
                var deed = screenBefore + "|" + lines; bool rut = (been[deed] = been.GetValueOrDefault(deed) + 1) > 1; // going back and forth between two screens is no progress either
                idle = rut || hands.Now.Hash == screenBefore && (lines == prior || log.Contains("FAILED") || log.Contains("already failed") || log.Contains("not done again")) ? idle + 1 : 0; prior = lines;
                if (idle >= 5 && Ending()) { await brain.Close("stopped"); return End("I got stuck on this screen. " + Reason(log), false); }
                var extra = ""; if (steer is { } s) { lock (door) { s = steer ?? s; steer = null; } goal += ". Then: " + s; hands.Sought = null; extra = "USER: " + s + "\n(This changes or adds to the task. The newest instruction wins.)\n"; }
                if (idle >= 2) extra += "You are not making progress. Try a clearly different approach, or look.\n";
                stage.Status("Thinking"); using var thinking = meter.Time("thinking");
                string? ready = null; var late = "";
                if (guess is { } g)
                {
                    guess = null; bool good = extra == "" && hands.Picture == null && Holds(g, hands.Now, log);
                                        try { ready = await g.Reply; } catch (Exception e) when (e is BrainException || e is OperationCanceledException && !ct.IsCancellationRequested) { }
                    if (good && ready != null) Hits++; else { if (ready != null) late = "(None of those actions were performed: the screen was still changing. Decide again from what follows.)\n"; ready = null; Misses++; }
                    Trace?.Invoke(ready != null ? $"  (preloaded, waited {wait.ElapsedMilliseconds} ms)" : $"  (preload dropped after {wait.ElapsedMilliseconds} ms)");
                }
                if (ready == null)
                {
                    var reply = brain.Next($"{extra}{late}{log}\n\n{Screen(false)}", hands.Picture, ct, () => $"{extra}{late}{log}\n\n{Screen(true)}"); _ = reply.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                    ready = await reply;
                }
                lines = ready; thinking.Dispose();
                // Keep watching while the model decides. A button that turned into something else meanwhile (Pause into Resume) must not be pressed on old information.
                for (int again = 0; again < 2 && steer == null && Changed(lines) is { } what; again++)
                {
                    Trace?.Invoke($"  (not performed, {what})");
                    lines = await brain.Next($"(None of that was performed: {what} while you were deciding. Decide again; the step before may already have worked.)\n{Screen(false)}", null, ct, () => $"(None of that was performed: {what} while you were deciding. Decide again; the step before may already have worked.)\n{Screen(true)}");
                }
                think += wait.Elapsed.TotalMilliseconds;
            }
            await brain.Close("stopped"); return End("This is taking too long, so I stopped. Tell me to continue if it looks right so far.", false);
        }
        catch (OperationCanceledException) { await brain.Close("The user stopped the task."); return End("Stopped.", false); }
        catch (BrainException e) { return End(e.Message, false); }
        // Whatever goes wrong inside, the user gets a sentence and Glide stays usable.
        catch (Exception e) when (e is not OutOfMemoryException) { Trace?.Invoke("  (unexpected: " + e + ")"); await brain.Close("stopped"); return End("Something went wrong inside Glide, so I stopped. Look at the screen before you ask again.", false); }
        finally { guess?.Life.Cancel(); guess = null; hands.Early = null; stage.Clear(); lock (door) if (run == cts) run = null; gate.Release(); }
    }
    static string Reason(string log) { var i = log.LastIndexOf("FAILED: ", StringComparison.Ordinal); return i < 0 ? "" : "The last step failed: " + log[(i + 8)..].Split('\n')[0].Replace(" Remaining steps skipped.", ""); }
}
