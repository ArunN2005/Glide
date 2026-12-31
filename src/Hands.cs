using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Glide;

/// <summary>What the person sees while Glide works. The headless test runner uses the no-op version.</summary>
interface IStage
{
    Task Travel(int x, int y, string label) => Task.CompletedTask;
    void Press(int x, int y) { }
    void Ring(Native.RECT r, string text, Spot at) { }
    void Clear() { }
    void Status(string text) { }
    void Note(string text) { }
    /// <summary>Something the user was waiting for has happened, perhaps long after they asked.</summary>
    void Alert(string text) { }
    void MakeRoom(Native.RECT r) { }
    /// <summary>The person is writing in Glide's own bar, so the keyboard is theirs.</summary>
    bool Writing => false;
    /// <summary>Arrow, frame and label at a place on screen.</summary>
    void Point(Native.RECT r, string text, int number, bool frame, Spot at) { }
    /// <summary>A written reply on screen, beside something or near Glide's bar.</summary>
    void Card(string text, Native.RECT? near, Spot? at) { }
    /// <summary>Keeps what is pointed at on screen while the person does the step.</summary>
    void Linger(double seconds) { }
    void Wipe() { }
    void Style(string back, string text) { }
    /// <summary>Lets clicks pass through Glide's own bar while it draws or plays.</summary>
    void Through(bool on) { }
    /// <summary>A card is on screen and waits for a click.</summary>
    bool Reviewing => false;
    /// <summary>Takes that card away. The step it asked about is not done.</summary>
    void Withdraw() { }
    Task<bool> Review(string what, CancellationToken ct) => Task.FromResult(false);
}
sealed class Quiet : IStage { }

/// <summary>Runs a batch of action lines locally. Every step re-checks its target and reports what actually happened.</summary>
sealed partial class Hands(Eyes eyes, Guard guard, IStage stage, Apps apps)
{
    public readonly Meter Meter = new();
    async Task Travel(int x, int y, string label) { using var _ = Meter.Time("pointer"); await stage.Travel(x, y, label); }
    public Snap Now = new(); public byte[]? Picture; Native.RECT pictureArea;
    public string? Finished, Question;
    public string Goal = "";
    /// <summary>Set when the person speaks or types a new instruction: stop at the next step boundary.</summary>
    public Func<string?> Interrupt = () => null;
    readonly HashSet<string> failed = []; readonly Dictionary<string, int> tries = []; readonly HashSet<string> once = [];
    /// <summary>Set when the request is a search and nothing more: its words. Results is true once results with those words are on screen.</summary>
    public string? Sought; public bool Results; bool searched;
    [GeneratedRegex(@"^\s*([a-z]+)\s*(.*)$", RegexOptions.IgnoreCase)] private static partial Regex Cmd();

    sealed class Stop(string why) : Exception(why);
    static Stop No(string why) => new(why);

    public void Fresh(bool light = false) { this.light = light; failed.Clear(); tries.Clear(); once.Clear(); told.Clear(); approved.Clear(); settled.Clear(); written = 0; ended = ""; Results = searched = false; Confirmed = false; Shortfall = null; Finished = Question = null; pointing = 0; Now = light ? eyes.Sketch() : eyes.Look(); Visit(); work = Now.Hwnd; worked = Now.App; seen = Native.UserEdits; looked = light ? 0 : Environment.TickCount64; }
    /// <summary>The screen was read a moment ago for this very request and nothing has been done since, so it need not be read again.</summary>
    public bool JustLooked => Environment.TickCount64 - looked < 500 && Native.UserEdits == seen && Eyes.Front() == Now.Hwnd; long looked;

    /// <summary>
    /// The window this task is happening in. If the person clicks over to something else, Glide goes back to its own window when they pause,
    /// instead of reading or acting on whatever they just opened.
    /// </summary>
    IntPtr work; int seen;
    /// <summary>The window of the task is gone and another program is in front. What was planned was planned for the old one.</summary>
    bool Gone(StringBuilder log)
    {
        if (work == IntPtr.Zero || Native.IsWindow(work) || worked == "") return false; Now = eyes.Look(); var now = Now.App; bool other = Now.Hwnd != work && now != worked; work = Now.Hwnd; if (!other) return false;
        log.AppendLine($"(the {worked} window of this task was closed. In front now is another one, {(Now.Outside || Now.Secret ? "which Glide leaves alone" : now)}. Do not act in it unless the request is about it)"); return true;
    }
    string worked = "";
    bool Return()
    {
        bool away = Now.Hwnd != work && work != IntPtr.Zero && Native.IsWindow(work) && Native.Pid(Now.Hwnd) != Native.Pid(work) && (Now.Outside || Native.UserEdits != seen);
        seen = Native.UserEdits; if (!away) { if (!Now.Outside) { work = Now.Hwnd; worked = Now.App; } return false; }
        Native.Activate(work); Now = eyes.Look(); return true;
    }

    public void Glance() => Now = eyes.Look();

    public async Task<string> Run(string lines, CancellationToken ct)
    {
        looked = 0; var log = new StringBuilder(); bool acted = false; Picture = null; Claim = null; var asked = Question;
        var steps = Split(lines);
        for (int i = 0; i < steps.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var m = Cmd().Match(steps[i]); if (!m.Success) { log.AppendLine($"{steps[i]} -> not an action"); continue; }
            string verb = m.Groups[1].Value.ToLowerInvariant(), arg = m.Groups[2].Value.Trim();
            if (Interrupt() is { } why) { log.AppendLine(why); break; }
            await GiveWay(log, ct); if (Question != asked || Gone(log)) break; if (Return()) log.AppendLine("(the user looked at another window; this is the task window again)");
            // Success is only claimable from a screen seen after the last action, never in the same breath.
            if (verb == "done" && acted) { if (arg != "") Claim = arg; log.AppendLine("done -> not proven by the screen yet. Look at it below: do what is missing, or finish now with the true result."); break; }
            // A step that failed on this exact screen will fail again. Demand a different approach.
            var mark = verb + " " + arg + "@" + Now.Hash;
            if (failed.Contains(mark)) { log.AppendLine($"{steps[i]} -> already failed on this same screen, try a different way"); break; }
            // A picture is not drawn twice, three tabs do not become six: one request, one time.
            bool single = verb is "draw" or "copy" or "redraw" or "play" or "tabs" or "notify"; if (single && once.Contains(verb + " " + arg)) { log.AppendLine($"{steps[i]} -> not done again: this was already done in this task, and it worked. Go on with the rest, or finish with done"); Trace?.Invoke($"    {steps[i]}  ->  not repeated"); break; }
            // Neither does repeating what had no effect, or asking again for what was just given.
            var same = verb + " " + arg + "@" + Now.Gist; if (tries.GetValueOrDefault(same) >= Enough(verb, arg)) { log.AppendLine($"{steps[i]} -> not done again: on this same screen it already {(verb is "read" or "find" or "look" ? "gave you all it can, see above" : "had no effect")}. {Instead(verb)}"); Trace?.Invoke($"    {steps[i]}  ->  not repeated"); break; }
            // The search has been sent off. What would now be opened was not asked for, unless there is nothing to show and the way there goes on.
            if (Sought != null && searched && (verb is "click" or "double" or "clickat" or "go" or "tabs" or "open") && !Clears(arg))
            { for (var w = Stopwatch.StartNew(); !(Results = Shows(Sought)) && w.ElapsedMilliseconds < 2500 && Interrupt() == null; Now = eyes.Look()) await Task.Delay(80, ct); if (Results) { Trace?.Invoke($"    {steps[i]}  ->  not asked for"); break; } }
            if (verb is not ("done" or "say" or "note" or "look" or "read" or "point" or "clear")) Confirmed = false;
            if (verb is not ("scroll" or "find" or "look" or "note")) ended = "";
            var sw = Stopwatch.StartNew(); touched = null;
            // While the last step's result is still settling, let the model start on the first screen that shows it.
            string step = steps[i], sofar = log.ToString(); bool ahead = i == steps.Count - 1 && verb is "click" or "double" or "enter" or "key" or "open" or "go" or "switch" or "scroll";
            early = ahead && i == steps.Count - 1 && Early is { } go ? s => { early = null; if (!s.Outside && !s.IsBlank && steer() == null) go($"{sofar}{step}{(touched != null ? $" ({touched})" : "")} -> ok", s); } : null;
            try
            {
                int seenAs = Now.Gist; var r = await Within(verb, own => Step(verb, arg, i == steps.Count - 1 || i == steps.Count - 2 && steps[^1].StartsWith("done "), own), ct);
                if (Now.Gist == seenAs && (verb is "read" or "find" or "look" or "wait" || r.Contains("nothing visible changed") || r.StartsWith("nothing moved"))) tries[same] = tries.GetValueOrDefault(same) + 1;
                Trace?.Invoke($"    {steps[i]}  ->  {Eyes.Clip(r, 160)}  ({sw.ElapsedMilliseconds} ms)");
                log.AppendLine($"{steps[i]}{(touched != null ? $" ({touched})" : "")} -> {r}");
                if (verb is "click" or "double" or "enter" or "open" or "go" or "switch" or "back" or "key") Visit();
                if (single && r.StartsWith("ok")) once.Add(verb + " " + arg);
                if (Sought != null && r.StartsWith("ok") && (verb == "go" || written > 0 && (verb is "enter" or "click"))) { searched |= verb != "click" || Regex.IsMatch(touched ?? "", "^(button|splitbutton|image) \"(|go|search.*|find.*|submit|ok|enter|suche.*|buscar.*|rechercher.*)\"$", RegexOptions.IgnoreCase); Results |= Shows(Sought); }
                acted |= verb is not ("say" or "arrow" or "box" or "clear" or "style" or "note" or "point" or "read" or "find" or "look");
                if (Finished == null && Question == null && Gone(log)) break;
                if (Return()) log.AppendLine("(the user looked at another window; this is the task window again)");
                if (Finished != null || Question != null) break;
            }
            catch (Stop s)
            {
                if (!s.Message.StartsWith("Careful") && !Now.Outside) failed.Add(mark);
                Trace?.Invoke($"    {steps[i]}  ->  FAILED {s.Message}  ({sw.ElapsedMilliseconds} ms)");
                log.AppendLine($"{steps[i]} -> FAILED: {s.Message}" + (i < steps.Count - 1 ? " Remaining steps skipped." : ""));
                break;
            }
        }
        // A plain search ends when its results are on the screen. No model has to be asked whether that is so.
        if (Results && Finished == null && Question == null && Interrupt() == null) { Finished = $"Here are the results for \"{Sought}\"."; Confirmed = true; }
        return log.ToString().TrimEnd();
    }
    static int Enough(string verb, string arg) => verb switch { "read" or "find" => 2, "look" or "wait" => 3, _ => 1 };
    static string Instead(string verb) => verb switch { "scroll" => "To get text from this page use read, or find WORDS", "read" or "find" or "look" => "Answer from it, or go somewhere else", "wait" => "It may never come: look for another way, or say what is missing", _ => "If the page is still loading use wait TEXT, otherwise take another control or another way" };
    /// <summary>Getting a cookie banner or a pop-up out of the way is part of every request.</summary>
    bool Clears(string arg) => Regex.IsMatch(Regex.Match(arg, @"^#?(\d+)").Groups[1].Value is { Length: > 0 } id ? Now.Nodes.FirstOrDefault(n => n.Id == int.Parse(id))?.Name ?? "" : arg.Trim('"'), @"^(reject|decline|refuse|deny|close|dismiss|skip|no,? thanks|not now|maybe later|only necessary|necessary only|essential only|continue without|got it)\b", RegexOptions.IgnoreCase);
    /// <summary>Does the screen show something with the words that were searched for, outside the box they were typed in?</summary>
    bool Shows(string words)
    {
        var w = Regex.Matches(words.ToLowerInvariant(), @"[\p{L}\p{N}]{3,}").Select(m => m.Value).ToList(); if (w.Count == 0 || Now.IsBlank || Now.Outside || Now.Secret) return false;
        bool Has(string s) => w.Count(x => s.Contains(x.Length > 5 ? x[..5] : x, StringComparison.OrdinalIgnoreCase)) * 2 > w.Count; return Has(Now.Title) || Now.Nodes.Count(n => !n.Editable && n.Role is "link" or "text" or "item" or "button" or "header" && !n.Editable && Has(n.Name)) >= 2;
    }

    // ---- limits ----------------------------------------------------------------------------------------------------
    static int Limit(string verb) => verb switch { "draw" or "copy" or "redraw" or "play" => 420, "watch" => 4 * 3600 + 60, "tabs" => 60, "side" or "stack" or "go" or "open" or "back" => 35, "wait" => 150, _ => 20 };
    /// <summary>
    /// No step may hang. Another program that does not answer can block a call for ever, so the step runs on its own and is given up when its time is over.
    /// Time the person takes does not count. A step that was given up can press nothing more, wherever it still is.
    /// </summary>
    async Task<string> Within(string verb, Func<CancellationToken, Task<string>> step, CancellationToken ct)
    {
        var own = CancellationTokenSource.CreateLinkedTokenSource(ct); int limit = Patience ?? Limit(verb); var t = Task.Run(async () => { Native.Leash.Value = own.Token; return await step(own.Token); }, CancellationToken.None); double used = 0; var sw = Stopwatch.StartNew(); double at = 0;
        while (!t.IsCompleted)
        {
            await Task.WhenAny(t, Task.Delay(100, CancellationToken.None)); double now = sw.Elapsed.TotalSeconds; if (!Meter.Human) used += now - at; at = now; if (t.IsCompleted) break;
            if (!ct.IsCancellationRequested && used < limit) continue;
            own.Cancel(); await Task.WhenAny(t, Task.Delay(1200, CancellationToken.None)); if (t.IsCompletedSuccessfully && !ct.IsCancellationRequested) return await t; _ = t.ContinueWith(x => x.Exception, TaskContinuationOptions.OnlyOnFaulted);
            ct.ThrowIfCancellationRequested(); Trace?.Invoke($"  (gave up on {verb} after {used:0.0} s)"); throw No($"no answer from the program within {limit} seconds, so this step was given up. It may be busy or may have hung. Look at the screen; part of it may have been done");
        }
        own.Dispose(); return await t;
    }
    /// <summary>Tests only: a shorter limit for every step.</summary>
    static readonly int? Patience = int.TryParse(Environment.GetEnvironmentVariable("GLIDE_PATIENCE"), out var p) && Net.Pretending ? p : null;
    public Action<string>? Trace; string? touched;
    /// <summary>What the model said would be true once its steps were done. Nobody has checked it yet.</summary>
    public string? Claim;
    /// <summary>Called at most once per batch, with the log so far and a screen that may still change.</summary>
    public Action<string, Snap>? Early; Action<Snap>? early; string? steer() => Interrupt();

    // Exact shapes only. Any other line after "type" is more of the text being typed, so a poem cannot turn into clicks.
    [GeneratedRegex(@"^(enter|look|read|wait|copy|redraw|pause|resume|unwatch|(notify|copy|redraw|wait|find|note|ask|done|open|go|switch|draw|play|say|watch|back|style|arrow|box) \S.*|tabs (\d|\S+\.\S).*|tab (\d+|next|previous|first|last|[""\u201c].*)|close (this|others|last \d+|\d+|[""\u201c]).*|(side|stack) .+\|.+|clear|(click|double|right|type|set|point|scroll) (#?\d|[""\u201c]).*|clickat \d.*|drag \d.*|scroll (up|down).*|key [\w+=,./;\[\]`-]+)$")] private static partial Regex Shape();
    [GeneratedRegex(@"^type (#?\d+|[""\u201c][^""\u201d]+[""\u201d]) ")] private static partial Regex TypeLine();
    public static List<string> Split(string lines)
    {
        var res = new List<string>(); int gap = 0;
        foreach (var raw in lines.Replace("\r", "").Split('\n'))
        {
            var l = raw.Trim().Trim('`').Trim(); if (l == "") { gap++; continue; }
            if (res.Count > 0 && TypeLine().IsMatch(res[^1]) && !Shape().IsMatch(l)) res[^1] += new string('\n', gap + 1) + l;
            else if (res.Count < 24) res.Add(l);
            gap = 0;
        }
        return res;
    }

    /// <summary>True when the window shows something that looks like a password or card. Pictures cannot be filtered, so none is taken.</summary>
    public bool Risky(IntPtr h) => eyes.Look(h).Secret || Private.Holds(eyes.Look(h).Full()) || Private.Holds(eyes.Text(h, 8000));

    // ---- the person's own documents ---------------------------------------------------------------------------

    /// <summary>What Glide itself last wrote, by document. Anything else in a document belongs to the person.</summary>
    readonly Dictionary<string, string> mine = []; readonly HashSet<string> told = [];
    bool Document(Node? n) => n is { Role: "document", Editable: true } && !Eyes.IsBrowser(Now.App);
    bool Theirs(Node n) { var now = Flat(eyes.Value(n) ?? ""); return now != "" && !(mine.TryGetValue(n.Key, out var m) && m == now); }

    /// <summary>The person's hands come first. Wait until they pause, then look again instead of giving up.</summary>
    async Task GiveWay(StringBuilder log, CancellationToken ct)
    {
        if (Native.UserIdle > 900 && !stage.Writing) { TakeBack(); return; }
        using var _ = Meter.Time("user"); int edits = Native.UserEdits; stage.Status("Waiting while you take over"); bool told = false;
        var sw = Stopwatch.StartNew(); while ((Native.UserIdle < 900 || stage.Writing) && Interrupt() == null && sw.Elapsed.TotalMinutes < 5) await Task.Delay(40, ct);
        if (sw.Elapsed.TotalMinutes >= 5) { Question = "You have been using the PC yourself for five minutes, so I left the task there. Say continue when I should go on."; return; }
        TakeBack();
        if (Native.UserEdits != edits || eyes.Look().Hwnd != Now.Hwnd) told = true;
        if (told) { Now = eyes.Look(); log.AppendLine("(the user briefly took over and may have changed something)"); }
    }

    void TakeBack() { if (Native.Pid(Native.GetForegroundWindow()) == Native.Me && Now.Hwnd != IntPtr.Zero && Native.IsWindow(Now.Hwnd)) Native.Activate(Now.Hwnd); }

    async Task<string> Step(string verb, string arg, bool last, CancellationToken ct)
    {
        switch (verb)
        {
            case "done" when Regex.IsMatch(arg, @"^ask\b", RegexOptions.IgnoreCase): Question = arg[3..].Trim(); return "ok";
            case "done": Finished = arg == "" ? "Done." : arg; return "ok";
            case "ask": Question = arg; return "ok";
            case "note": stage.Note(arg); return "ok";
            case "open": return await Open(arg, ct);
            case "go": return await Go(arg, ct);
            case "switch": return await Switch(arg, ct);
            case "click" or "double" or "right":
                {
                    var (n, _) = await Expect(arg, ct); // reading Paint's colour window freezes Paint for good, along with any unsaved picture
                    if (Now.App == "mspaint" && Mixer().IsMatch(n.Name)) throw No("Glide cannot use that window step by step. draw and copy choose colours by themselves");
                    return await Click(verb, n, last, ct);
                }
            case "type": { var (n, text) = await Expect(arg, ct); return await Type(n, text, last, ct); }
            case "set": { var n = Target(arg, out var v); return eyes.Pattern(n, "range", v) ? "ok" : throw No("not an adjustable control"); }
            case "enter": return await Enter(last, ct);
            case "key": return await Key(arg, last, ct);
            case "scroll":
                // The far end is the far end: going there twice in a row only burns time and requests.
                if (arg.Contains("far") && arg == ended) throw No("you are already at that end. To get text from this page use read, or find WORDS"); ended = arg.Contains("far") ? arg : ""; return await Scroll(arg, ct);
            case "tabs": return await OpenTabs(arg, ct);
            case "tab": return await ToTab(arg, ct);
            case "close": return await CloseTabs(arg, ct);
            case "side" or "stack": return await Arrange(arg, verb == "stack", ct);
            case "pause" or "resume": return await Player2(verb == "pause", ct);
            case "wait" when arg.Trim('"').Equals("user", StringComparison.OrdinalIgnoreCase): return await TheirTurn(ct);
            case "wait": return await Wait(arg, ct);
            case "find": return Find(arg);
            case "read": return "text: " + eyes.Text(Active(), 6000);
            case "look": Shoot(); return "picture attached. For clickat use x y from 0 to 1000 within the picture.";
            case "clickat": return await ClickAt(arg, last, ct);
            case "drag": return await Drag(arg, ct);
            case "draw": return await Draw(arg, ct);
            case "copy": return await Trace2(arg, false, ct);
            case "redraw": return await Trace2(arg, true, ct);
            case "play": return await Play(arg, ct);
            case "back": return await Back(arg, ct);
            case "watch": return await Watch(arg, ct);
            case "notify": return Notify(arg);
            case "unwatch": Out.Stop(); Confirmed = true; return "ok, no longer watching";
            case "say" or "arrow" or "box" or "clear" or "point": return await Explain(verb, arg, ct);
            case "style": { var p = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (p.Length == 0) throw No("needs a background colour"); stage.Style(p[0], p.Length > 1 ? p[1] : ""); return "ok"; }
            case "circle":
                {
                    var n = Target(arg, out var text); var f = eyes.Refresh(n) ?? n;
                    if (eyes.Offscreen(n)) { eyes.Pattern(n, "scroll"); await Task.Delay(120, ct); f = eyes.Refresh(n) ?? n; }
                    stage.Ring(f.R, text, At(n)); return "ok, highlighted for the user";
                }
            default: throw No($"unknown action \"{verb}\"");
        }
    }

    IntPtr Active()
    {
        var h = Native.GetForegroundWindow();
        if (Native.Pid(h) == Native.Me) h = Now.Hwnd;
        if (!eyes.Allowed(h)) throw No("that window is outside the allowed test scope");
        if (Now.Secret && Now.Hwnd == h || Sensitive.Window(Native.App(h), Native.Title(h), "")) throw No(Sensitive.Why);
        if (Guard.OffLimits(Native.App(h))) throw No("Glide does not operate terminals, password managers or system security windows");
        // Something came to the front that nobody has looked at yet. What was planned for the old window must not land in it.
        if (h != Now.Hwnd && Now.Hwnd != IntPtr.Zero && Native.Pid(h) != Native.Pid(Now.Hwnd) && Native.GetAncestor(h, 3) != Native.GetAncestor(Now.Hwnd, 3)) { var was = Now.App; Now = eyes.Look(); throw No($"Careful: another window came to the front, {(Now.Outside || Now.Secret ? "a private one" : $"{Now.App} \"{Eyes.Clip(Now.Title, 50)}\"")}. Nothing was done in it. If it is in the way close it, or use switch {was} to go back"); }
        return h;
    }

    /// <summary>
    /// A number names a control on screen. A quoted label names one the model expects to appear, which lets it plan past the current page.
    /// It must resolve to exactly one control; anything ambiguous goes back to the model instead of being guessed.
    /// </summary>
    async Task<(Node N, string Text)> Expect(string arg, CancellationToken ct)
    {
        var m = Regex.Match(arg, "^[\"\u201c](.+?)[\"\u201d]\\s*(.*)$", RegexOptions.Singleline);
        if (!m.Success) { var t = Target(arg, out var r); return (t, r); }
        string want = Flat(m.Groups[1].Value); var sw = Stopwatch.StartNew(); List<Node> hit = []; Node? near = null;
        bool Starts(string name) => name.StartsWith(want, StringComparison.OrdinalIgnoreCase) && (name.Length == want.Length || !char.IsLetterOrDigit(name[want.Length]));
        long moved = 0; int shape = Now.Shape; // a page that is still loading earns more patience than one that has gone quiet
        while (sw.ElapsedMilliseconds < 5000 && sw.ElapsedMilliseconds - moved < 1500)
        {
            if (Now.Shape != shape) { shape = Now.Shape; moved = sw.ElapsedMilliseconds; }
            var pool = Now.Nodes.Where(n => n.Interactive && n.Enabled).ToList();
            hit = pool.Where(n => n.Name.Equals(want, StringComparison.OrdinalIgnoreCase)).ToList();
            if (hit.Count == 0) hit = pool.Where(n => Starts(n.Name)).ToList();
            if (hit.Count > 1 && hit.Count(n => !n.Off) == 1) hit = hit.Where(n => !n.Off).ToList();
            if (hit.Count == 1 && !hit[0].Name.Equals(want, StringComparison.OrdinalIgnoreCase) && !Proof.SameLabel(want, hit[0].Name, Goal, hit[0].Editable)) near = hit[0]; // the right one may still be loading
            else if (hit.Count == 1) return (hit[0], m.Groups[2].Value.Replace("\\n", "\n"));
            if (hit.Count > 1) break;
            if (Interrupt() != null) break;
            await Task.Delay(50, ct); Now = eyes.Look();
        }
        throw No(hit.Count == 1 && near != null ? $"nothing is called exactly \"{want}\". The nearest is {near.Id} \"{near.Name}\". Use that number only if it really is what the user wants" : hit.Count > 1 ? $"{hit.Count} controls match \"{want}\": " + string.Join(", ", hit.Take(6).Select(n => n.Id)) : $"nothing called \"{want}\" appeared");
    }

    readonly Dictionary<int, Node> extra = [];
    public Node? Found(string text) => extra.Values.LastOrDefault(n => n.Line.Contains(text));
    Node Target(string arg, out string rest)
    {
        var m = Regex.Match(arg, @"^#?(\d+)\s*(.*)$", RegexOptions.Singleline);
        if (!m.Success) throw No("needs a control number from the screen");
        rest = m.Groups[2].Value; int id = int.Parse(m.Groups[1].Value);
        if (rest.Length > 1 && rest[0] == '"' && rest[^1] == '"') rest = rest[1..^1];
        rest = rest.Replace("\\n", "\n");
        var n = Now.Nodes.FirstOrDefault(x => x.Id == id) ?? extra.GetValueOrDefault(id) ?? throw No($"no control {id} on screen");
        if (eyes.Refresh(n) is { } live) return !Proof.Renamed(n, live) ? live : throw No($"Careful: control {id} no longer says \"{Eyes.Clip(n.Name, 40)}\" but \"{Eyes.Clip(live.Name, 40)}\". Look again before choosing");
        // The interface rebuilt itself. Accept a replacement only when exactly one control matches.
        Now = eyes.Look();
        var same = Now.Nodes.Where(x => x.Role == n.Role && x.Name == n.Name && x.AutoId == n.AutoId).ToList();
        return same.Count == 1 ? same[0] : throw No($"control {id} is gone");
    }

    // ---- pointing ------------------------------------------------------------------------------------------

    async Task<string> Click(string verb, Node n, bool last, CancellationToken ct)
    {
        Active(); touched = $"{n.Role} \"{n.Name}\"";
        if (!n.Enabled) throw No("that control is disabled");
        // Cookie banners: take the privacy-preserving option whenever the page offers one.
        if (Regex.IsMatch(n.Name, @"(?i)^(accept|allow|agree)( to)?( all)?( cookies)?( (&|and) (close|continue))?$") && Now.Nodes.Any(x => Regex.IsMatch(x.Name, "(?i)cookie|privacy")) && Now.Nodes.FirstOrDefault(x => x.Interactive && Regex.IsMatch(x.Name, @"(?i)^(reject|decline|refuse|deny|only necessary|necessary only|essential only|continue without)\b")) is { } decline)
            throw No($"decline the cookies instead, with control {decline.Id}");
        if (verb != "right" && Proof.Twin(Goal, n, Now.Nodes) is { } meant && told.Add("twin " + n.Key)) throw No($"Careful: \"{n.Name}\" is not what the request names, but control {meant.Id} \"{meant.Name}\" is. Take that one, or repeat this step if you are sure");
        var check = guard.Check(verb, n, Now, Goal, "");
        bool invoked = false; int x = 0, y = 0; var approved = n.Name;
        for (int attempt = 0; ; attempt++)
        {
            if (n.R.W < 1 || n.Off || eyes.Offscreen(n) || OutOfWindow(n)) { eyes.Pattern(n, "scroll"); await Task.Delay(140, ct); n = eyes.Refresh(n) ?? throw No("control is gone"); }
            (x, y) = n.Center; stage.MakeRoom(n.R);
            stage.Status(Say(verb, n));
            await Travel(x, y, n.Name);
            var live = eyes.Refresh(n) ?? throw No("control vanished before the click"); if (Proof.Renamed(n, live)) throw No($"Careful: it now says \"{Eyes.Clip(live.Name, 40)}\" instead of \"{Eyes.Clip(n.Name, 40)}\", so it was not clicked. Look again");
            if (attempt < 4 && (restless || Math.Abs(live.Center.X - x) + Math.Abs(live.Center.Y - y) > 3))
            {
                // It is sliding or the page is still laying out. Wait for it to hold still, then go there.
                n = await HoldStill(live, ct); restless = false; continue;
            }
            n = live; break;
        }
        bool asked = await Cleared(check, n.R, ct);
        // Answering the approval card is itself mouse movement. Let the hand settle, then carry on with what was approved.
        for (int i = 0; asked && i < 40 && Native.UserIdle < 300; i++) await Task.Delay(50, ct);
        if (asked) n = eyes.Refresh(n) ?? throw No("the control vanished while waiting for approval");
        if (asked && n.Name != approved) throw No("the control changed while waiting for approval");
        (x, y) = n.Center;
        bool onTop = n.R.W > 0 && eyes.Hits(n, x, y);
        if (Native.UserIdle < 250)
        {
            if (asked) throw No("the user is using the mouse, so the approved step was not done");
            var note = new StringBuilder(); await GiveWay(note, ct); if (Return() || note.Length > 0) throw No("Careful: the user took over for a moment. Check the screen, then continue.");
            return await Click(verb, eyes.Refresh(n) ?? throw No("control is gone"), last, ct);
        }
        var before = Now;
        stage.Press(x, y);
        if (!onTop && n.Editable && verb == "click" && eyes.Pattern(n, "focus")) invoked = true; // a text field needs the cursor, not the mouse
        else if (!onTop) { if (!eyes.Pattern(n, "invoke")) throw No("something is covering that control"); invoked = true; }
        else if (!Native.Mouse(x, y, verb == "right" ? "right" : "left", verb == "double" ? 2 : 1)) throw No("Windows blocked the click");
        bool changed = await Settle(before, last ? 900 : 260, ct, n.Editable); // a button that only took the keyboard did nothing yet
        // Browsers report positions late. If the control turns out to have been somewhere else, do not claim a hit.
        if (!invoked && !n.Editable && verb == "click" && eyes.Refresh(n) is { } after && after.R.W == n.R.W && !eyes.Offscreen(after) && Math.Abs(after.R.L - n.R.L) + Math.Abs(after.R.T - n.R.T) > 12 && Now.Hash == before.Hash)
        { await HoldStill(after, ct); Now = eyes.Look(); throw No("the control was moving, so the click may have missed. It has settled now, look before trying again."); }
        if (!last) return invoked ? "ok (activated directly)" : "ok";
        return changed ? "ok" : "clicked, nothing visible changed yet";
    }

    async Task<Node> HoldStill(Node n, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew(); int held = 0; // browsers report positions late, so ask for a sustained pause
        while (sw.ElapsedMilliseconds < 2000 && held < 4) { await Task.Delay(30, ct); var next = eyes.Refresh(n); if (next == null) break; held = next.R.L == n.R.L && next.R.T == n.R.T ? held + 1 : 0; n = next; }
        return n;
    }
    static bool OutOfWindow(Node n) { var b = Native.Bounds(n.Hwnd); var (x, y) = n.Center; return x <= b.L || x >= b.R || y <= b.T || y >= b.B; }

    async Task<bool> Cleared(Task<(Verdict V, string Why)> check, Native.RECT r, CancellationToken ct)
    {
        (Verdict V, string Why) got; using (Meter.Time("safety")) got = await check; var (v, why) = got;
        if (v == Verdict.Never) throw No(why);
        if (v != Verdict.Ask) return false;
        // Something the user allowed once is never done twice in the same task, however unsure the screen looks afterwards.
        if (approved.Contains(why)) throw No(settled.TryGetValue(Guard.Kind(why), out var before) && before != written ? $"Glide does such a step only once in a task ({why}), and it was done before you wrote the new text. So this second one is NOT done. Finish, and say plainly which part is done and which the user still has to ask for" : $"you already did this once with the user's approval ({why}). Never repeat it. If the screen does not show the result, finish and say it was done but the page shows no confirmation");
        if (Settled(Guard.Kind(why))) throw No($"the user already approved this and it was done ({Approved}). Nothing new was written since, so this would do it a second time. Finish and say it was done, even if the page shows no confirmation");
        stage.Ring(r, "", At(null));
        bool ok; using (Meter.Time("approval")) ok = await stage.Review(why, ct); stage.Clear();
        if (!ok) { Question = $"I stopped before I could {why}. You can do that step yourself, or tell me what to change."; throw No("the user did not approve this step"); }
        Active(); approved.Add(why); settled[Guard.Kind(why)] = written; return true;
    }
    readonly HashSet<string> approved = []; readonly Dictionary<string, int> settled = []; int written;
    /// <summary>Sending or buying was approved and done, and nothing has been typed since. Doing it again by another button or key would only double it.</summary>
    bool Settled(string kind) => kind != "" && settled.TryGetValue(kind, out var then) && then == written;
    /// <summary>What the user allowed during this task.</summary>
    public string Approved => string.Join("; ", approved);
    static string Say(string verb, Node n) => (verb == "right" ? "Right-clicking " : verb == "double" ? "Opening " : "Clicking ") + (n.Name != "" ? Eyes.Clip(n.Name, 44) : "the " + n.Role);

    async Task<string> ClickAt(string arg, bool last, CancellationToken ct)
    {
        var m = Regex.Match(arg, @"^(\d+)[ ,]+(\d+)\s*(.*)$");
        if (!m.Success || pictureArea.W == 0) throw No("use look first, then clickat x y what");
        var h = Active(); var r = Native.Bounds(h);
        if (r.L != pictureArea.L || r.T != pictureArea.T || r.W != pictureArea.W || r.H != pictureArea.H) throw No("the window moved since the picture, look again");
        int x = r.L + r.W * Math.Min(1000, int.Parse(m.Groups[1].Value)) / 1000, y = r.T + r.H * Math.Min(1000, int.Parse(m.Groups[2].Value)) / 1000;
        var check = guard.Check("clickat", null, Now, Goal, m.Groups[3].Value is { Length: > 0 } w ? w : "an unnamed spot");
        stage.Status("Clicking " + m.Groups[3].Value); await Travel(x, y, ""); await Cleared(check, new() { L = x - 20, T = y - 20, R = x + 20, B = y + 20 }, ct);
        if (Native.GetAncestor(Native.WindowFromPoint(new() { X = x, Y = y }), 2) != h) throw No("another window covers that spot");
        var before = Now; stage.Press(x, y);
        if (!Native.Mouse(x, y)) throw No("Windows blocked the click");
        await Settle(before, 700, ct); if (last) Shoot(); return "clicked";
    }
    async Task<string> Drag(string arg, CancellationToken ct)
    {
        var p = Regex.Matches(arg, @"\d+").Select(x => int.Parse(x.Value)).ToArray();
        if (p.Length < 4 || pictureArea.W == 0 || p.Take(4).Any(v => v > 1000)) throw No("use look first, then drag x1 y1 x2 y2");
        var h = Active(); var r = pictureArea; var b = Native.Bounds(h); if (b.L != r.L || b.T != r.T || b.W != r.W || b.H != r.H) throw No("the window moved since the picture, look again");
        int X(int v) => r.L + r.W * v / 1000; int Y(int v) => r.T + r.H * v / 1000;
        stage.Status("Dragging"); await Travel(X(p[0]), Y(p[1]), "");
        var before = Now; Native.Drag(X(p[0]), Y(p[1]), X(p[2]), Y(p[3])); await Settle(before, 400, ct); return "dragged";
    }
    void Shoot() { var h = Active(); if (Risky(h)) throw No("this window shows something that looks like a password or card number, so Glide will not send a picture of it. Use the listed controls."); (Picture, pictureArea) = eyes.Shot(h); }

    // ---- typing --------------------------------------------------------------------------------------------

    /// <summary>
    /// Works on anything that leads to a text field: the field itself, a wrapper, a collapsed icon that expands, or a combobox
    /// that hands focus to a nested edit. The test is always where the keyboard focus lands, never what the control is called.
    /// </summary>
    async Task<string> Type(Node n, string text, bool last, CancellationToken ct)
    {
        var h = Active(); if (text == "") throw No("nothing to type");
        if (Guard.SecretField(n)) throw No("that is a private field. Ask the user to fill it in.");
        var before = Now; var f = eyes.Focused();
        if (!(f is { Editable: true } && f.Key == n.Key))
        {
            var known = Now.Nodes.Where(x => x.Editable).Select(x => x.Key).ToHashSet();
            if (n.Editable && n.Role == "document") { stage.Status("Typing"); eyes.Pattern(n, "focus"); await Task.Delay(30, ct); }
            else await Click("click", n, false, ct);
            f = await LandedIn(n, known, 1400, ct);
            if (f == null) throw No("no text field opened or took focus after clicking that control");
        }
        if (Guard.SecretField(f)) throw No("that is a private field. Ask the user to fill it in.");
        if (Native.ModifierHeld()) throw No("a modifier key is being held down");
        if (Native.GetForegroundWindow() != Native.GetAncestor(f.Hwnd, 2) && Native.GetForegroundWindow() != h) throw No("the window changed");
        bool doc = Document(f), theirs = doc && Theirs(f), multi = f.Role == "document" || text.Contains('\n');
        // Editors often reopen the last file. Adding to it is only right when that is what was asked for.
        if (theirs && told.Add(f.Key)) throw No("Careful: this document already holds the user's own text. For something new, press key ctrl+n first. Only if the user asked to add to this document, repeat the same step.");
        if (theirs && eyes.Selection(f)) await Cleared(Task.FromResult((Verdict.Ask, "replace the selected text in your document")), f.R, ct);
        string had = doc ? Flat(eyes.Value(f) ?? "") : "";
        stage.Status("Typing " + Eyes.Clip(text, 40));
        // Replace what a single-line field holds; keep what a document holds.
        if (!multi && !string.IsNullOrEmpty(eyes.Value(f))) { Native.Combo(0x11, 0x41); await Task.Delay(25, ct); if (eyes.Focused()?.Key != f.Key) throw No("focus moved while selecting the old text"); }
        if (!await Native.Text(text, Eyes.IsBrowser(Now.App), !Eyes.IsBrowser(Now.App), ct)) throw No("Windows blocked typing");
        // Read the value back. Typing is only "ok" once the field says so.
        string got = ""; var sw = Stopwatch.StartNew();
        string want = Flat(text);
        while (sw.ElapsedMilliseconds < 700 + text.Length)
        {
            got = Flat(eyes.Value(f) ?? ""); if (multi ? got.Contains(want) : got == want) break;
            // An autocomplete may keep the typed prefix and append its own guess, or swap the element for a new one.
            var g = eyes.Focused(); if (g is { Editable: true } && g.Key != f.Key) f = g;
            await Task.Delay(20, ct);
        }
        if (doc && !theirs) mine[f.Key] = got;
        if (doc && !got.Contains(want)) throw No("Careful: the document did not take the text exactly as typed. Read it before going on.");
        written++; lastField = f; if (last) await Settle(before, 350, ct); else Now = eyes.Look();
        if (got == want || got.Contains(want)) return "ok, field now holds the text";
        return got == "" ? "typed, but the field does not report its text; check the screen" : $"typed, but the field now holds \"{Eyes.Clip(got, 60)}\"";
    }
    Node? lastField;
    static string Flat(string s) => Regex.Replace(s, @"\s+", " ").Trim();

    /// <summary>Waits for keyboard focus to reach an editable control that belongs to the one we clicked.</summary>
    async Task<Node?> LandedIn(Node n, HashSet<string> known, int ms, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew(); bool nudged = false;
        while (sw.ElapsedMilliseconds < ms)
        {
            var f = eyes.Focused();
            // Accept the control itself, something overlapping it, or a field that did not exist before the click.
            if (f is { Editable: true } && (f.Key == n.Key || Overlap(f.R, n.R) || !known.Contains(f.Key))) return f;
            if (!nudged && sw.ElapsedMilliseconds > 260)
            {
                nudged = true; Now = eyes.Look();
                // It opened but did not focus. If exactly one new field appeared, or one sits inside the target, focus that.
                var fresh = Now.Nodes.Where(x => x.Editable && !known.Contains(x.Key)).ToList();
                if (fresh.Count != 1) fresh = Now.Nodes.Where(x => x.Editable && x.Key != n.Key && Overlap(x.R, n.R)).ToList();
                if (fresh.Count == 1) { eyes.Pattern(fresh[0], "focus"); if (eyes.Focused()?.Key != fresh[0].Key) { var (x, y) = fresh[0].Center; if (eyes.Hits(fresh[0], x, y)) Native.Mouse(x, y); } }
                else if (n.Editable) eyes.Pattern(n, "focus");
            }
            await Task.Delay(15, ct);
        }
        return null;
    }
    static bool Overlap(Native.RECT a, Native.RECT b) => a.L < b.R && b.L < a.R && a.T < b.B && b.T < a.B;

    async Task<string> Enter(bool last, CancellationToken ct)
    {
        Active(); var f = eyes.Focused();
        if (f is { Password: true }) throw No("private field. Ask the user to continue.");
        if (f != null && !Guard.IsLookup(f) && Settled("send")) throw No($"the user already approved this and it was done ({Approved}). Enter would send it again. Finish and say it was done, even if the page shows no confirmation");
        await Cleared(guard.Check("enter", f, Now, Goal, ""), f?.R ?? default, ct);
        if (f != null && eyes.Focused()?.Key != f.Key) throw No("focus moved before Enter");
        if (Native.ModifierHeld()) throw No("a modifier key is being held down");
        var before = Now; stage.Status("Pressing Enter"); Native.Combo(0x0D);
        return await Settle(before, last ? 1200 : 700, ct) ? "ok" : "pressed, nothing visible changed yet";
    }

    /// <summary>Pause and play share one button, so pressing it blindly can undo itself. This looks at what the button offers, and again afterwards.</summary>
    async Task<string> Player2(bool pause, CancellationToken ct)
    {
        Active(); stage.Status(pause ? "Pausing" : "Playing"); var sw = Stopwatch.StartNew(); int pressed = 0; bool seen = false;
        while (sw.ElapsedMilliseconds < 7000)
        {
            ct.ThrowIfCancellationRequested(); if (Interrupt() != null) return "interrupted"; Now = eyes.Look();
            var b = Now.Nodes.Where(n => n.Role == "button" && n.Enabled && Proof.Offers(n.Name) != null).ToList();
            if (b.Count == 0) { await Task.Delay(120, ct); continue; } seen = true; var n = b.OrderBy(x => x.Off ? 1 : 0).First(); bool playing = Proof.Offers(n.Name) == true;
            if (playing != pause)
            {
                // Players start and stop a moment late, so the state has to hold.
                await Task.Delay(450, ct); Now = eyes.Look(); if (Now.Nodes.Where(x => x.Role == "button").Any(x => Proof.Offers(x.Name) == true) == pause) continue;
                return pause ? "ok, it is paused: the button offers Play" : "ok, it is playing: the button offers Pause";
            }
            if (pressed++ >= 3) break; if (!eyes.Pattern(n, "invoke")) { var (x, y) = n.Center; if (n.Off || !eyes.Hits(n, x, y)) throw No("something is covering the player's button"); Native.Mouse(x, y); }
            var t = Stopwatch.StartNew(); while (t.ElapsedMilliseconds < 1100 && (eyes.Refresh(n)?.Name ?? "") == n.Name) await Task.Delay(50, ct);
        }
        throw No(seen ? "the player did not change" : "no player with a pause or play button on this page");
    }
    string ended = "";
    async Task<string> Key(string arg, bool last, CancellationToken ct)
    {
        Active(); var combo = arg.Split(' ', 2)[0].ToLowerInvariant();
        if (combo is "enter" or "return") return await Enter(last, ct);
        var keys = Native.ParseCombo(combo) ?? throw No($"unknown key \"{combo}\"");
        if (keys.Contains((ushort)0x5B) && combo is not ("win+d" or "win+left" or "win+right" or "win+up" or "win+down")) throw No("Windows-key shortcuts are off limits. Use open instead.");
        // In a document the person wrote, removing text is their decision.
        if (combo is "delete" or "backspace" or "ctrl+x" or "ctrl+v" or "ctrl+backspace" or "ctrl+delete" or "ctrl+z" or "ctrl+h" && eyes.Focused() is { } d && Document(d) && Theirs(d))
            await Cleared(Task.FromResult((Verdict.Ask, $"change text you already had in this document ({combo})")), d.R, ct);
        // Only shortcuts that can lose work or commit something need a second look.
        if (combo is "alt+f4" or "ctrl+enter" or "shift+delete" or "ctrl+shift+delete" or "delete" or "ctrl+w" or "ctrl+shift+w")
            await Cleared(guard.Check("key", eyes.Focused(), Now, Goal, combo), default, ct);
        if (Native.ModifierHeld()) throw No("a modifier key is being held down");
        var before = Now; stage.Status("Pressing " + combo); Native.Combo(keys);
        await Settle(before, last ? 700 : 250, ct); return "ok";
    }

    async Task<string> Scroll(string arg, CancellationToken ct)
    {
        var h = Active(); var before = Now; int n = arg.Contains("up") ? 1 : -1;
        var m = Regex.Match(arg, @"^\d+"); var r = Native.Bounds(h); int x = r.L + r.W / 2, y = r.T + r.H * 6 / 10;
        if (m.Success) { var t = Target(arg, out _); if (!arg.Contains("up") && !arg.Contains("down")) { eyes.Pattern(t, "scroll"); await Settle(before, 400, ct); return "ok, brought into view"; } (x, y) = t.Center; }
        stage.Status(n > 0 ? "Scrolling up" : "Scrolling down");
        Native.Wheel(x, y, n * (arg.Contains("far") ? 24 : 6));
        return await Settle(before, 700, ct) ? "ok" : "nothing moved, probably at the end";
    }

    // ---- windows ---------------------------------------------------------------------------------------------

    async Task<string> Open(string name, CancellationToken ct)
    {
        var a = apps.Match(name) ?? throw No($"no installed app matches \"{name}\"");
        if (Guard.OffLimits(a.Exe) || a.Blocked) throw No("Glide does not open terminals or system security tools");
        stage.Status("Opening " + a.Name); var old = Native.GetForegroundWindow();
        var existing = Windows().FirstOrDefault(w => apps.IsWindowOf(a, w));
        if (existing != default && !Regex.IsMatch(name, @"\bnew\b", RegexOptions.IgnoreCase)) { Native.Activate(existing); Now = eyes.Look(existing); return $"ok, {a.Name} was already open" + Reopened(); }
        var had = Windows().ToHashSet(); apps.Launch(a);
        var sw = Stopwatch.StartNew(); IntPtr w = default;
        while (sw.ElapsedMilliseconds < 9000)
        {
            await Task.Delay(50, ct);
            w = Windows().FirstOrDefault(x => !had.Contains(x));
            var fg = Native.GetForegroundWindow(); if (w == default && fg != old && apps.IsWindowOf(a, fg)) w = fg;
            if (w != default) break;
        }
        if (w == default) throw No($"{a.Name} did not show a window within 9 seconds");
        Native.Activate(w); await Steady(w, 2500, ct); return "ok" + Reopened();
    }
    string Reopened() => Now.Nodes.FirstOrDefault(Document) is { } d && Theirs(d) ? ", showing a document the user already had. For something new press key ctrl+n" : "";
    static List<IntPtr> Windows() => Native.TopWindows().Where(h => Native.Pid(h) != Native.Me && Native.Title(h) != "" && Native.Bounds(h) is { W: > 90, H: > 60 } && Native.Class(h) is not ("Progman" or "WorkerW" or "Shell_TrayWnd")).ToList();
    /// <summary>Background windows by app name only. Their titles stay on this PC.</summary>
    public string OpenApps() => string.Join(", ", Windows().Where(eyes.Allowed).Select(Native.App).Where(a => a != "" && !Guard.OffLimits(a)).Distinct().Take(16));

    async Task<string> Switch(string name, CancellationToken ct)
    {
        var w = Windows().Where(h => h != Now.Hwnd && eyes.Allowed(h)).FirstOrDefault(h => Native.App(h).Contains(name, StringComparison.OrdinalIgnoreCase) || Native.Title(h).Contains(name, StringComparison.OrdinalIgnoreCase) || apps.Match(name) is { } a && apps.IsWindowOf(a, h));
        if (w == default) throw No($"no open window matches \"{name}\"");
        if (Guard.OffLimits(Native.App(w))) throw No("that window is off limits");
        if (!Native.Activate(w)) throw No("Windows refused to bring it forward");
        await Task.Delay(60, ct); Now = eyes.Look(); return "ok";
    }

    async Task<string> Go(string arg, CancellationToken ct)
    {
        var parts = arg.Split(' ', 2, StringSplitOptions.TrimEntries); var url = parts[0]; var which = parts.Length > 1 ? parts[1].ToLowerInvariant() : "";
        if (!Regex.IsMatch(url, @"^https?://", RegexOptions.IgnoreCase)) url = (Regex.IsMatch(url, @"^(localhost|127\.)") ? "http://" : "https://") + url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.UserInfo != "" || u.Scheme is not ("http" or "https")) throw No("not a web address");
        stage.Status("Opening " + u.Host);
        // Use the person's own browser and session. Bring one forward if it is open, otherwise start their default.
        var h = Native.GetForegroundWindow(); string want = which.Contains("edge") ? "msedge" : which.Contains("chrome") ? "chrome" : which.Contains("firefox") ? "firefox" : "";
        bool Fits(IntPtr w) { var a = Native.App(w); return eyes.Allowed(w) && (want != "" ? a == want : Eyes.IsBrowser(a)); }
        if (!Fits(h)) { var b = Windows().FirstOrDefault(Fits); if (b != default && Native.Activate(b)) { h = b; await Task.Delay(80, ct); } else h = default; }
        if (h == default)
        {
            if (eyes.Scope != null) throw No("no browser inside the test scope");
            var had = Windows().ToHashSet(); apps.Browse(u.AbsoluteUri, want);
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 9000) { await Task.Delay(60, ct); if (Eyes.IsBrowser(Native.App(Native.GetForegroundWindow()))) break; var w = Windows().FirstOrDefault(x => !had.Contains(x) && Eyes.IsBrowser(Native.App(x))); if (w != default) { Native.Activate(w); break; } }
            await Steady(Native.GetForegroundWindow(), 6000, ct); return "ok, opened " + Now.Title;
        }
        Now = eyes.Look(h); var before = Now;
        bool blank = Regex.IsMatch(Now.Title, @"^(new tab|untitled|about:blank)", RegexOptions.IgnoreCase) || Empty(h);
        var here = Now.Nodes.FirstOrDefault(n => n.Role == "document"); // never clobber the page someone is reading
        if (Now.Secret || !blank && here != null) { Native.Combo(0x11, 0x54); await Task.Delay(160, ct); }
        Native.Combo(0x11, 0x4C);
        Node? f = null; for (int i = 0; i < 40; i++) { f = eyes.Focused(); if (f is { Editable: true }) break; await Task.Delay(20, ct); }
        if (f is not { Editable: true } || Native.GetForegroundWindow() != h) throw No("the address bar did not take focus");
        Native.Combo(0x11, 0x41); await Native.Text(u.AbsoluteUri, false, false, ct); Native.Combo(0x2E); await Task.Delay(25, ct); Native.Combo(0x0D);
        await Settle(before, 2500, ct); await Steady(h, 6000, ct); return "ok, page is " + Eyes.Clip(Now.Title, 80);
    }

    // ---- waiting ---------------------------------------------------------------------------------------------

    /// <summary>Returns as soon as the interface has reacted and gone still, instead of sleeping a fixed time.</summary>
    async Task<bool> Settle(Snap before, int max, CancellationToken ct, bool focus = true)
    {
        using var _ = Meter.Time("page"); var sw = Stopwatch.StartNew(); Snap prev = before; bool changed = false; int still = 0, calm = 0;
        await Task.Delay(30, ct);
        while (true)
        {
            var s = eyes.Look();
            // A clock that ticks is not an answer to a click, so figures alone count only after a moment.
            if (s.Hwnd != before.Hwnd || s.Gist != before.Gist || s.Layout != before.Layout || focus && s.Focus?.Key != before.Focus?.Key || s.Sight != before.Sight && sw.ElapsedMilliseconds > 300) changed = true;
            still = s.Hash == prev.Hash && s.Layout == prev.Layout && s.Hwnd == prev.Hwnd ? still + 1 : 0; calm = s.Hwnd == prev.Hwnd && s.Shape == prev.Shape ? calm + 1 : 0; prev = Now = s; restless = still == 0;
            // Still, or nothing moves any more but a clock, an advert or a video.
            if (changed && (still >= 1 || calm >= 4)) { early = null; return true; }
            if (changed) early?.Invoke(s);
            if (sw.ElapsedMilliseconds > (changed ? max * 2 : max)) return changed;
            await Task.Delay(35, ct);
        }
    }
    bool restless;
    async Task Steady(IntPtr h, int max, CancellationToken ct)
    {
        using var _ = Meter.Time("page"); var sw = Stopwatch.StartNew(); int still = 0; Snap prev = Now;
        while (sw.ElapsedMilliseconds < max)
        {
            await Task.Delay(70, ct); var s = eyes.Look(); still = s.Shape == prev.Shape && s.Hwnd == prev.Hwnd && s.Nodes.Count > 8 ? still + 1 : 0; prev = Now = s;
            if (still >= 1) early?.Invoke(s);
            if (still >= 3) return;
        }
    }
    async Task<string> Wait(string arg, CancellationToken ct)
    {
        using var _ = Meter.Time("page"); var before = Now; var sw = Stopwatch.StartNew();
        // "exactly" is only for a pause the person asked for. It still ends early when they speak up or stop.
        if (Regex.Match(arg, @"^(\d+(?:\.\d+)?)\s*s?\w*\s+exactly$", RegexOptions.IgnoreCase) is { Success: true } timed)
        {
            double secs = Math.Min(120, double.Parse(timed.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)); stage.Status($"Pausing {secs:0.#} seconds, as you asked");
            while (sw.Elapsed.TotalSeconds < secs) { if (Interrupt() != null) return "interrupted"; await Task.Delay(60, ct); }
            Now = eyes.Look(); return "ok";
        }
        // Models like to add "wait 5" out of habit. Watch the screen instead, and carry on the moment it changes or proves to be still.
        bool plain = arg == "" || Regex.IsMatch(arg, @"^\d+(\.\d+)?\s*s?\w*$"); arg = plain ? "" : arg.Trim('"'); int limit = plain ? 1200 : 5000;
        stage.Status(plain ? "Checking the screen" : "Looking for " + Eyes.Clip(arg, 40));
        while (sw.ElapsedMilliseconds < limit)
        {
            var s = Now = eyes.Look();
            if (plain ? s.Hash != before.Hash : s.Title.Contains(arg, StringComparison.OrdinalIgnoreCase) || s.Nodes.Any(n => n.Name.Contains(arg, StringComparison.OrdinalIgnoreCase))) { await Settle(s, 250, ct); return "ok"; }
            if (Interrupt() != null) return "interrupted"; await Task.Delay(60, ct);
        }
        return plain ? "the screen is still and ready, no need to wait" : $"\"{arg}\" did not appear in 5 seconds";
    }
    string Find(string text)
    {
        var l = eyes.Find(Active(), text.Trim('"')); foreach (var n in l) extra[n.Id] = n;
        return l.Count == 0 ? "no match in this window" : "matches (usable, they scroll into view when clicked):\n" + string.Join('\n', l.Select(n => n.Line));
    }
}
