using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Glide;

/// <summary>The bigger things Glide can do in one step: draw, play, explain on screen, keep watch, and go back to where it was.</summary>
sealed partial class Hands
{
    public History Past = new();
    /// <summary>One careful answer from the model, outside the conversation: rules, request, optional picture.</summary>
    public Func<string, string, byte[]?, bool, CancellationToken, Task<string>> Craft = (_, _, _, _, _) => throw new BrainException("no model");
    public Func<string, string, Action<string>, CancellationToken, Task> Sketch = (_, _, _, _) => Task.CompletedTask;
    public Func<string, string, CancellationToken, Task<double?>> Judge = (_, _, _) => Task.FromResult<double?>(null);
    int pointing;
    /// <summary>The last step checked its own result by looking at the screen, so its word counts for more than the page's text.</summary>
    public bool Confirmed;
    /// <summary>Something was finished but came out badly. The user is told exactly that, whatever the model would say.</summary>
    public string? Shortfall;

    void Visit() { if (!Now.Outside && !Now.Secret) Past.Visit(Now, eyes.Address(Now)); }

    // ---- explaining on screen ---------------------------------------------------------------------------------

    /// <summary>The page a mark belongs to, so it can leave together with it.</summary>
    Spot At(Node? n) { var bar = eyes.AddressBar(Now); return new(Now.Hwnd, Now.Title, bar, bar == null ? "" : eyes.Address(Now), n); }
    async Task<Native.RECT> Show(Node n, CancellationToken ct)
    {
        var f = eyes.Refresh(n) ?? n; if (eyes.Offscreen(n)) { eyes.Pattern(n, "scroll"); await Task.Delay(140, ct); f = eyes.Refresh(n) ?? n; }
        return f.R;
    }
    Native.RECT InPicture(string a, string b, string? c = null, string? d = null)
    {
        if (pictureArea.W == 0) throw No("use look first"); var r = pictureArea; int X(string s) => r.L + r.W * Math.Min(1000, int.Parse(s)) / 1000; int Y(string s) => r.T + r.H * Math.Min(1000, int.Parse(s)) / 1000;
        int x = X(a), y = Y(b); return c == null ? new() { L = x - 16, T = y - 16, R = x + 16, B = y + 16 } : new() { L = Math.Min(x, X(c)), T = Math.Min(y, Y(d!)), R = Math.Max(x, X(c)), B = Math.Max(y, Y(d!)) };
    }
    async Task<string> Explain(string verb, string arg, CancellationToken ct)
    {
        if (verb == "clear") { stage.Wipe(); pointing = 0; return "ok"; }
        if (verb == "say") { var m = Regex.Match(arg, @"^#?(\d+)\s+(.+)$", RegexOptions.Singleline); Node? n = m.Success ? Now.Nodes.FirstOrDefault(x => x.Id == int.Parse(m.Groups[1].Value)) : null; stage.Card((n != null ? m.Groups[2].Value : arg).Replace("\\n", "\n").Trim('"'), n == null ? null : await Show(n, ct), n == null ? null : At(n)); return "ok, shown on screen"; }
        if (verb == "point") { var n = Target(arg, out var text); var r = await Show(n, ct); stage.Point(r, text, ++pointing, true, At(n)); return "ok, the user can see it"; }
        var p = Regex.Match(arg, verb == "box" ? @"^(\d+)[ ,]+(\d+)[ ,]+(\d+)[ ,]+(\d+)\s*(.*)$" : @"^(\d+)[ ,]+(\d+)\s*(.*)$", RegexOptions.Singleline); if (!p.Success) throw No("needs positions within the last picture");
        if (verb == "box") stage.Point(InPicture(p.Groups[1].Value, p.Groups[2].Value, p.Groups[3].Value, p.Groups[4].Value), p.Groups[5].Value.Trim('"'), ++pointing, true, At(null)); else stage.Point(InPicture(p.Groups[1].Value, p.Groups[2].Value), p.Groups[3].Value.Trim('"'), ++pointing, false, At(null));
        return "ok, the user can see it";
    }
    /// <summary>Teaching: waits for the person to do the step themselves, then looks again.</summary>
    async Task<string> TheirTurn(CancellationToken ct)
    {
        using var _ = Meter.Time("user"); int edits = Native.UserEdits; var before = eyes.Look(); stage.Status("Your turn"); stage.Linger(125); var sw = Stopwatch.StartNew();
        while (Native.UserEdits == edits && sw.Elapsed.TotalSeconds < 120) { if (Interrupt() != null) return "interrupted"; await Task.Delay(60, ct); }
        if (Native.UserEdits == edits) return "the user has not done it after two minutes"; await Task.Delay(250, ct); await Settle(before, 900, ct); seen = Native.UserEdits; work = Now.Hwnd; stage.Wipe(); pointing = 0; return "ok, the user did something, see the screen";
    }
    public Lookout Out = null!;
    /// <summary>For "when X happens, do Y": the task itself waits, then carries on.</summary>
    async Task<string> Watch(string what, CancellationToken ct)
    {
        stage.Status("Watching for " + Eyes.Clip(what, 40)); if (Now.Secret) throw No(Sensitive.Why); var r = await Lookout.Screen(eyes, Now.Hwnd, what, (w, s) => Judge(w, s, ct), () => Interrupt() != null ? "interrupted" : null, Trace, ct); Now = eyes.Look();
        return r.StartsWith("It happened") || r.StartsWith("It's there") ? "ok, " + r : r;
    }
    /// <summary>For "tell me when X": waits in the background, so the user can go on using Glide.</summary>
    string Notify(string what)
    {
        if (Now.Secret && !Regex.IsMatch(what, @"^(in \d|download)")) throw No(Sensitive.Why); var r = Out.Start(what, Now.Hwnd); if (r.StartsWith("FAILED")) throw No(r.Replace("FAILED: ", "")); Confirmed = true; return "ok, watching in the background. The user will be told, so finish now";
    }

    /// <summary>For windows that list almost nothing: the words visible in them, read from the pixels.</summary>
    public string Glimpse(Snap s)
    {
        if (s.Secret || s.Outside || s.Hwnd == 0 || !Native.IsWindow(s.Hwnd)) return "";
        try { using var f = new Frame(Native.Bounds(s.Hwnd)); f.Grab(); var l = Ocr.Read(f, 0, 0, f.W, f.H).Take(45).ToList(); return l.Count == 0 ? "" : "\nWORDS SEEN, with positions for clickat after look:\n" + string.Join('\n', l.Select(n => $"\"{Private.Clean(n.Text)}\" at {n.X * 1000 / f.W:0} {n.Y * 1000 / f.H:0}")); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { return ""; }
    }

    // ---- going back -------------------------------------------------------------------------------------------

    async Task<string> Back(string arg, CancellationToken ct)
    {
        if (!int.TryParse(Regex.Match(arg, @"\d+").Value, out var id) || Past.Find(id) is not { } p) throw No("no such place in the list of places visited");
        stage.Status("Going back to " + Eyes.Clip(p.Title, 40));
        if (p.Url == "") { if (Native.IsWindow(p.Hwnd) && Native.Activate(p.Hwnd)) { await Task.Delay(80, ct); Now = eyes.Look(); return "ok"; } return await Open(p.App, ct); }
        // The page is often still open in a tab. That is quicker, and keeps its scroll position and anything typed.
        foreach (var w in Windows().Where(w => Eyes.IsBrowser(Native.App(w)) && eyes.Allowed(w)).OrderBy(w => w == p.Hwnd ? 0 : 1).Take(4))
        {
            var s = eyes.Look(w); var tabs = eyes.Labels(w).Where(n => n.Role == "tab" && History.Tidy(n.Name).StartsWith(p.Title.Length > 60 ? p.Title[..60] : p.Title, StringComparison.OrdinalIgnoreCase)).ToList(); if (tabs.Count == 0) continue;
            Native.Activate(w); if (!eyes.Pattern(tabs[0], "invoke")) { var (x, y) = tabs[0].Center; Native.Mouse(x, y); } await Task.Delay(120, ct); await Settle(s, 700, ct);
            if (eyes.Address(Now) == p.Url || History.Tidy(Now.Title) == p.Title) return "ok, back on " + Eyes.Clip(p.Title, 60);
        }
        return await Go(p.Url, ct);
    }

    // ---- drawing ----------------------------------------------------------------------------------------------

    Native.RECT Field(IntPtr h)
    {
        var b = Native.Bounds(h); var s = System.Windows.Forms.Screen.FromHandle(h).WorkingArea; var d = Now.Nodes.Where(n => n.Role == "document" && n.R.W > 200 && n.R.H > 150).OrderByDescending(n => (long)n.R.W * n.R.H).FirstOrDefault(); if (d != null && Eyes.IsBrowser(Now.App)) { b = d.R; b.R -= (int)(16 * Native.Scale(b.L, b.T)); } // the scroll bar is not part of the page
        return new() { L = Math.Max(b.L, s.Left), T = Math.Max(b.T, s.Top), R = Math.Min(b.R, s.Right), B = Math.Min(b.B, s.Bottom) };
    }
    List<Art.Paint> Palette(IntPtr h, Frame f, Native.RECT blank)
    {
        var l = new List<Art.Paint>();
        foreach (var n in Now.Nodes.Where(n => n.Interactive && !n.Off && n.R.W is > 6 and < 90 && n.R.H is > 6 and < 90)) if (Art.Names.TryGetValue(Regex.Replace(n.Name, @"(?i)^(colou?r|swatch)[: ]+|\s+colou?r$", "").Trim(), out var c)) l.Add(new(n.Name.ToLowerInvariant(), Real(f, n.R, c), n, n.Center.X, n.Center.Y));
        if (l.Count >= 4) return l; l.Clear();
        // Swatches named by their colour code. Drawing sites keep a second set for fills, which would turn every line into a blob: only the row of the pen counts.
        var coded = Now.Nodes.Where(n => n.Interactive && !n.Off && Regex.IsMatch(n.Name, "^#[0-9a-fA-F]{6}$") && n.R.W is > 6 and < 90).ToList();
        if (coded.Count > 0)
        {
            var pen = Now.Nodes.FirstOrDefault(n => !n.Off && Regex.IsMatch(n.Name, "(?i)^(stroke|pen|line|outline)( colou?r)?$") && coded.Any(c => Math.Abs(c.Center.Y - n.Center.Y) < 14)); int row = pen?.Center.Y ?? coded.Min(n => n.Center.Y);
            l.AddRange(coded.Where(n => Math.Abs(n.Center.Y - row) < 14).Select(n => new Art.Paint("", Frame.Parse(n.Name), n, n.Center.X, n.Center.Y)).DistinctBy(p => p.Rgb)); if (l.Count >= 3) return l; l.Clear();
        }
        // No names to go by: look for a set of small flat squares or dots of equal size, which is what a palette looks like.
        var bg = f.Ground(0, 0, f.W, f.H); var spots = new List<Frame.Blob>(); var tried = new HashSet<uint>();
        for (int y = 4; y < f.H; y += 9) for (int x = 4; x < f.W; x += 9)
            {
                int sx = f.Area.L + x, sy = f.Area.T + y; if (sx >= blank.L && sx < blank.R && sy >= blank.T && sy < blank.B) continue; var c = f[x, y]; if (Frame.Far(c, f[x + 3, y]) > 2 || Frame.Far(c, f[x, y + 3]) > 2 || !tried.Add(c) || tried.Count > 160) continue;
                spots.AddRange(f.Like(c, 3, 0, 0, f.W, f.H, 90).Where(b => b.W is >= 10 and <= 60 && b.H is >= 10 and <= 60 && Math.Abs(b.W - b.H) <= Math.Max(4, b.W / 4) && b.N > b.W * b.H * .6));
            }
        var set = spots.GroupBy(b => (b.W + 1) / 3).OrderByDescending(g => g.Select(b => b.Color).Distinct().Count()).FirstOrDefault(); if (set == null) return l;
        foreach (var b in set.GroupBy(b => b.Color).Select(g => g.First())) l.Add(new("", b.Color, null, f.Area.L + (int)b.X, f.Area.T + (int)b.Y));
        return l.Count >= 5 ? l : [];
    }
    /// <summary>The swatch's own pixels tell its true colour better than its name.</summary>
    static uint Real(Frame f, Native.RECT r, uint named) { int x = r.Center.X - f.Area.L, y = r.Center.Y - f.Area.T; var c = f[x, y]; return Frame.Far(c, f[x + 2, y]) < 4 && Frame.Far(c, f[x, y + 2]) < 4 && Frame.Far(c, named) < 90 ? c : named; }

    async Task<string> Draw(string what, CancellationToken ct)
    {
        var h = Active(); if (what == "") throw No("say what to draw"); stage.Status("Planning the drawing"); var sw = Stopwatch.StartNew();
        if (Regex.IsMatch(what, @"\b(signature|sign my|initials)\b", RegexOptions.IgnoreCase)) throw No("Glide does not draw signatures. Ask the user to sign themselves.");
        Native.RECT area; Match m = Regex.Match(what, @"^(\d+)[ ,]+(\d+)[ ,]+(\d+)[ ,]+(\d+)\s+(.+)$"); Native.RECT? given = m.Success && pictureArea.W > 0 ? InPicture(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value) : null; if (m.Success) what = m.Groups[5].Value;
        // Hold the brush, if the program lists one that is not already in hand.
        await TakePen(ct);
        await Aside(h, ct); var field = Field(h); using var f = new Frame(field); List<Art.Paint> colours; double vw, vh; var size = Sizer();
        f.Grab(); if (given is { } g) area = g; else { var b = f.Blank(); if (b.W < 120 || b.H < 100) throw No("there is no empty space to draw in. Start a new canvas first, or say where with draw X1 Y1 X2 Y2 WHAT after look"); area = new() { L = field.L + b.L, T = field.T + b.T, R = field.L + b.R, B = field.T + b.B }; }
        int pad = Math.Max(10, Math.Min(area.W, area.H) / 28); area = new() { L = area.L + pad, T = area.T + pad, R = area.R - pad, B = area.B - pad }; colours = Palette(h, f, area); vw = 1000; vh = Math.Round(1000.0 * area.H / area.W);
        if (vh > 1400) { int cut = (int)((area.H - area.W * 1.4) / 2); area.T += cut; area.B -= cut; vh = 1400; } else if (vh < 420) { int cut = (int)((area.W - area.H / .42) / 2); area.L += cut; area.R -= cut; vh = 420; }
        var gauge = size == null ? [] : await Gauge(size, Zoom(), ct); // after the look at the canvas: Paint shows the new size in the middle of it
        // The plan arrives shape by shape, and each shape is drawn as soon as it is known.
        var plan = System.Threading.Channels.Channel.CreateUnbounded<string>(); Exception? trouble = null; double first = 0; int shapes = 0, count = 0; var laid = new List<Art.Stroke>(); double yours = 0, planned = 0, tint = 0, sizing = 0; bool fine = size == null && Eyes.IsBrowser(Now.App); using var quit = CancellationTokenSource.CreateLinkedTokenSource(ct); quit.CancelAfter(45000); // what is not planned by then is left out: a finished simple picture beats an endless wait
        var planner = Task.Run(async () =>
        {
            try { if (what.StartsWith('<')) plan.Writer.TryWrite(what); else { var text = ""; var done = new List<string>(); await Sketch(Art.Brief(vw, vh, colours, size != null), "Draw: " + what, t => { text += t; foreach (var e in Art.Take(ref text)) { if (first == 0) first = sw.Elapsed.TotalSeconds; plan.Writer.TryWrite(e); done.Add(e); } }, quit.Token);
                // Now and then a plan stops before the main thing is in it. Ask once for the rest.
                if (done.Count < 9 && sw.Elapsed.TotalSeconds < 20) { text = ""; await Sketch(Art.Brief(vw, vh, colours, size != null), $"Draw: {what}\nThese shapes are already drawn:\n{string.Join('\n', done)}\nReply with only the shapes that are still missing, on top of these. If nothing is missing reply with nothing.", t => { text += t; foreach (var e in Art.Take(ref text)) plan.Writer.TryWrite(e); }, quit.Token); } } }
            catch (Exception e) when (e is BrainException or OperationCanceledException) { trouble = e; } finally { planned = sw.Elapsed.TotalSeconds; plan.Writer.TryComplete(); }
        });
        Active(); stage.Through(true); stage.Status("Drawing " + Eyes.Clip(what, 36)); uint? held = null; double wide = -1; bool tested = false; Native.timeBeginPeriod(1);
        try
        {
            await foreach (var shape in plan.Reader.ReadAllAsync(ct)) { shapes++; foreach (var s in fine ? Art.Plan(shape, vw, vh, area, colours, 5).SelectMany(Art.Corners) : Art.Plan(shape, vw, vh, area, colours, size != null ? null : 5))
            {
                count++;
                ct.ThrowIfCancellationRequested(); if (Interrupt() != null) return "stopped part way through the drawing: the user has a new instruction";
                if (Native.UserIdle < 300) { using var _ = Meter.Time("user"); var w = Stopwatch.StartNew(); stage.Status("Waiting while you take over"); while (Native.UserIdle < 900) await Task.Delay(50, ct); Native.Activate(h); stage.Status("Drawing " + Eyes.Clip(what, 36)); yours += w.Elapsed.TotalSeconds; }
                if (Native.GetForegroundWindow() != h) { Native.Activate(h); await Task.Delay(60, ct); if (Native.GetForegroundWindow() != h) throw No("the drawing window went away"); }
                var lap = Stopwatch.StartNew();
                if (colours.Count > 0 && held != s.Color) { var c = colours.First(p => p.Rgb == s.Color); if (c.Node == null || !eyes.Pattern(c.Node, "invoke")) { Native.Snap(c.X, c.Y); await Task.Delay(35, ct); } else await Task.Delay(12, ct); held = s.Color; tint += lap.Elapsed.TotalSeconds; lap.Restart(); }
                if (size != null && Math.Abs(wide - s.Width) > Math.Max(1, s.Width * .12)) { await Task.Delay(18, ct); Wide(size, s.Width, gauge); wide = s.Width; await Task.Delay(22, ct); sizing += lap.Elapsed.TotalSeconds; }
                bool plain = true; if (!tested) { f.Grab(); f.Remember(); plain = s.Points.Any(q => Frame.Far(f[(int)q.X - f.Area.L, (int)q.Y - f.Area.T], s.Color) > 40); } // blue on blue proves nothing
                await Task.Run(() => Sweep(s.Points, ct, fine ? 26 : 90), ct); laid.Add(s);
                if (!tested && plain && s.Color != 0xFFFFFF) { tested = true; await Task.Delay(120, ct); f.Grab(); if (f.Changed(24, 0, 0, f.W, f.H, 12).Count == 0) throw No("nothing appeared on the canvas. Choose a brush or pencil tool first, or click into the drawing area"); }
            } }
        }
        finally { quit.Cancel(); Native.Button(false); Native.timeEndPeriod(1); stage.Through(false); }
        await planner; if (count == 0) throw trouble is BrainException b2 ? b2 : No("could not plan that drawing, try describing it differently");
        Trace?.Invoke($"  (drawing: {shapes} shapes, {count} strokes, {colours.Count} colours, area {area.W}x{area.H}, first shape known after {first:0.0} s, whole plan after {planned:0.0} s, user had the mouse {yours:0.0} s, colours {tint:0.0} s, brush sizes {sizing:0.0} s, finished after {sw.Elapsed.TotalSeconds:0.0} s)");
        // Look at the canvas before calling it done: is the ink where it was meant to be, and nowhere else?
        await Aside(h, ct); f.Grab(); var (there, stray) = Art.Compare(f, laid); Trace?.Invoke($"  (looked: {there * 100:0}% of it is there, {stray * 100:0}% stray)");
        if (there < .62 || stray > .6) { Now = eyes.Look(); Shortfall = $"I drew it, but it came out distorted here: only about {there * 100:0}% looks the way I planned. Paint usually gives a much better result."; return "the drawing came out distorted"; }
        Confirmed = true; Now = eyes.Look(); return $"ok, the drawing is finished: {Eyes.Clip(what, 120)}";
    }
    /// <summary>One stroke at a pace programs can follow. Long straight runs need only their ends; curves get every point.</summary>
    public static double PointMs = 2.2;
    static void Sweep(List<System.Windows.Point> p, CancellationToken ct, double stride = 90)
    {
        void Rest(double ms) { var t = Stopwatch.GetTimestamp(); while (true) { double left = ms - Stopwatch.GetElapsedTime(t).TotalMilliseconds; if (left <= 0) return; if (left > 2) Thread.Sleep(1); else Thread.SpinWait(40); } }
        Native.Glide(p[0].X, p[0].Y); Rest(5); Native.Button(true); Rest(4);
        try
        {
            var at = p[0]; if (p.Count == 1) { Native.Glide(at.X + 1, at.Y); Rest(3); }
            for (int i = 1; i < p.Count; i++)
            {
                ct.ThrowIfCancellationRequested(); var d = p[i] - at; double len = d.Length; if (len < 1.2 && i < p.Count - 1) continue;
                int parts = Math.Max(1, (int)Math.Ceiling(len / stride)); for (int j = 1; j <= parts; j++) { Native.Glide(at.X + d.X * j / parts, at.Y + d.Y * j / parts); Rest(PointMs); } at = p[i];
            }
            if (stride < 60) { for (int i = 0; i < 4; i++) { Native.Glide(at.X + i % 2, at.Y); Rest(7); } } // smoothed lines trail behind the pointer: let them arrive
            Rest(4);
        }
        finally { Native.Button(false); Rest(3); }
    }

    // ---- playing ------------------------------------------------------------------------------------------------

    static string Shelf => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Glide", "skills");
    /// <summary>A program that worked is kept, so the same game starts at once next time.</summary>
    static string Slot(string place, string goal) => Path.Combine(Shelf, Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(place + "|" + Regex.Replace(goal.ToLowerInvariant(), @"\W+", " ").Trim())))[..20] + ".js");

    /// <summary>A picture with anything that looks like a password or card number blacked out.</summary>
    byte[] Picture2(IntPtr h, Native.RECT area, int side) { if (eyes.Look(h).Secret) throw No(Sensitive.Why); using var f = new Frame(area); f.Grab(); f.Hide(eyes.Private(h)); return f.Jpeg(side); }

    async Task<string> Play(string goal, CancellationToken ct)
    {
        var h = Active(); if (goal == "") throw No("say what to achieve"); var area = Field(h); if (area.W < 120 || area.H < 100) throw No("the window is too small"); var url = eyes.Address(Now); var place = url != "" ? Regex.Replace(url, @"[?#].*$", "") : Now.App; var slot = Slot(place, Goal != "" ? Goal : goal); string rules = ""; var past = new StringBuilder(); string final = ""; var sw = Stopwatch.StartNew();
        stage.Through(true);
        try
        {
            for (int round = 0; round < 5 && sw.Elapsed.TotalMinutes < 6; round++)
            {
                if (Interrupt() is { } why) return why; string code; bool known = round == 0 && File.Exists(slot);
                if (Environment.GetEnvironmentVariable("GLIDE_PROGRAM") is { Length: > 0 } given) { if (round > 0) return final; code = File.ReadAllText(given); } // tests only
                else if (known) code = File.ReadAllText(slot);
                else
                {
                    stage.Status(round == 0 ? "Working out how to play" : "Improving my approach"); byte[] pic = Picture2(h, area, 1100);
                    var seen = string.Join('\n', eyes.Labels(h).Where(n => n.R.W > 0 && n.Center.X >= area.L && n.Center.X <= area.R && n.Center.Y >= area.T && n.Center.Y <= area.B).Take(70).Select(n => $"{n.Role} \"{Private.Clean(Eyes.Clip(n.Name, 90))}\" at {(n.Center.X - area.L) * 1000 / area.W},{(n.Center.Y - area.T) * 1000 / area.H}"));
                    using var thinking = Meter.Time("thinking");
                    // One model looks at the picture and knows the game, the other writes the program.
                    if (round == 0) rules = Eyes.Clip(await Craft("You explain a game or test on screen to a programmer who cannot see it. Plain text, at most 130 words: what it is and its rules; what is on screen now and where (positions 0-1000 across and down); what has to be clicked or pressed to begin; what then appears in each round, with colours, and the right response; how it ends. Use what you know about this game. Do not write code.", $"Goal: {(Goal != "" ? Goal : goal)}\nPage: {Private.Clean(Now.Title)}", pic, false, ct), 1100);
                    code = Player.Code(await Craft(Player.Guide, $"GOAL: {goal}{(Goal != "" && Goal != goal ? "\nThe user's own words: " + Goal : "")}\nPage or app: {Private.Clean(Now.Title)}\nReadable now:\n{(seen == "" ? "(nothing, use pixels)" : seen)}\nShapes that stand out: {Player.Scene(area)}\nABOUT THE GAME: {rules}{past}", pic, true, ct)); Trace?.Invoke("  (about: " + rules + ")");
                }
                Trace?.Invoke($"  (program, {(known ? "remembered" : "round " + (round + 1))}, {code.Length} characters)\n{code}"); stage.Status("Playing"); if (Native.GetForegroundWindow() != h) Native.Activate(h); await Task.Delay(40, ct);
                var player = new Player(eyes, area, h, (q, jpg, c) => Craft("Answer from the picture in as few words as possible. No explanation.", q, jpg, false, c), stage.Status);
                var (ok, broken, text) = await Task.Run(() => player.Run(code, 90, ct), ct); Trace?.Invoke($"  (ended: {text}; {player.Clicks} clicks)\n{player.Log}");
                if (Native.UserIdle < 900) return "the user took over, so the game was stopped"; Now = eyes.Look();
                // The program's own word is not enough: a fresh look at the screen has to agree, and says what it sees.
                if (ok)
                {
                    stage.Status("Checking the result"); await Task.Delay(450, ct); byte[] after; after = Picture2(h, area, 900);
                    var view = (await Craft("You check whether a game or task on screen is finished. Reply with one line: YES and the result or score shown, or NO and what the screen shows instead. A final result, score or finished board counts as YES even if the score could be better, unless the user asked for a certain score.", $"The user asked: {(Goal != "" ? Goal : goal)}\nThe program that played says: {text}\nIts notes: {Eyes.Clip(player.Log, 500)}", after, false, ct)).Trim(); Trace?.Invoke("  (screen check: " + Eyes.Clip(view, 200) + ")");
                    if (view.StartsWith("NO", StringComparison.OrdinalIgnoreCase)) { ok = false; text += ". But the screen says otherwise: " + Eyes.Clip(view, 300); } else text += ". On screen: " + Eyes.Clip(Regex.Replace(view, @"^\s*YES\W*", "", RegexOptions.IgnoreCase), 300);
                }
                if (ok) { Confirmed = true; try { Directory.CreateDirectory(Shelf); File.WriteAllText(slot, code); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } return $"ok: {Private.Clean(text)}{(player.Log == "" ? "" : "\nnotes: " + Eyes.Clip(Private.Clean(player.Log), 500))}"; }
                if (known) { try { File.Delete(slot); } catch (IOException) { } }
                final = text; past.Append($"\n\nYOUR PROGRAM {round + 1}:\n{code}\nRESULT: {text}\nLOG:\n{Eyes.Clip(Private.Clean(player.Log), 900)}\nThe picture shows the screen now. Write a corrected program that continues from here. Change the method if the last one could not work.");
            }
            throw No("could not manage it after several tries: " + final);
        }
        finally { stage.Through(false); }
    }
}
