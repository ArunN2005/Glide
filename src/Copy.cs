using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Glide;

/// <summary>Copying a picture that is on screen into the open drawing program: find it, trace it, then compare and repair.</summary>
sealed partial class Hands
{
    [GeneratedRegex(@"(?i)aad?haar|government of|govt\.? of|passport|permanent account|income tax|driving licen[cs]e|election commission|identity card|\bbank\b|authori[sz]ed signatory|signature")] private static partial Regex Papers();
    [GeneratedRegex(@"(?i)^edit colou?rs$")] private static partial Regex Mixer();
    static readonly Regex Pens = new(@"(?i)^(brush(es)?|pencil|pen|draw(ing)?|freehand|free ?draw|marker)( tool)?\b");

    sealed record Subject1(IntPtr Hwnd, Native.RECT R, uint[] Px, int W, int H);

    /// <summary>The picture to copy: in the window beside or behind the drawing program. It is copied on this PC; only when the window does not say where the picture is does the model get a look, to point at it.</summary>
    async Task<Subject1> Subject(IntPtr easel, string what, CancellationToken ct)
    {
        IntPtr src = 0; foreach (var w in Native.TopWindows()) if (w != easel && Native.IsWork(w) && eyes.Allowed(w) && !Guard.OffLimits(Native.App(w))) { src = w; break; }
        if (src == 0) throw No("there is no other window with a picture. Open the picture first, then try again");
        var s = eyes.Look(src); if (s.Secret || Risky(src)) throw No(Sensitive.Why);
        List<Node> Seen() { var win = Native.Bounds(src); return eyes.Pictures(src).Select(n => { n.R = Cut(n.R, win); return n; }).Where(n => n.R.W >= 80 && n.R.H >= 80).OrderByDescending(n => (long)n.R.W * n.R.H).ToList(); }
        var list = Seen(); Native.RECT? at = null; var words = Regex.Matches(what.ToLowerInvariant(), @"\p{L}{3,}").Select(m => m.Value).Where(w => w is not ("the" or "this" or "that" or "picture" or "image" or "photo" or "drawing" or "exactly" or "copy" or "paint")).ToList();
        if (words.Count > 0) at = list.FirstOrDefault(n => words.Any(w => n.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))?.R;
        if (at == null && list.Count > 0 && (list.Count == 1 || (long)list[1].R.W * list[1].R.H < (long)list[0].R.W * list[0].R.H * .45)) at = list[0].R;
        // The picture has to be uncovered for a moment to be seen.
        bool Covered(Native.RECT r) { for (int i = 1; i < 6; i++) for (int j = 1; j < 6; j++) if (Native.GetAncestor(Native.WindowFromPoint(new() { X = r.L + r.W * i / 6, Y = r.T + r.H * j / 6 }), 2) != src) return true; return false; }
        if (Covered(at ?? Native.Bounds(src))) { Native.Activate(src); await Task.Delay(260, ct); }
        if (at == null)
        {
            // Several pictures, or one the program does not announce: let the model say where it is.
            stage.Status("Finding the picture"); var win = Native.Bounds(src); var shot = eyes.Shot(src); win = shot.Area;
            try
            {
                var t = await Craft("You find one picture inside a screenshot. Reply only with its box as four numbers 0-1000: left top right bottom. Tight around the picture itself, without captions, buttons or window frame. Reply none if there is no picture.", what == "" ? "The main picture on this screen." : "The picture the user means: " + what, shot.Jpeg, false, ct);
                var n = Regex.Matches(t, @"\d+").Select(m => Math.Min(1000, int.Parse(m.Value))).ToArray(); if (n.Length >= 4 && n[2] - n[0] > 30 && n[3] - n[1] > 30) { var box = new Native.RECT { L = win.L + win.W * n[0] / 1000, T = win.T + win.H * n[1] / 1000, R = win.L + win.W * n[2] / 1000, B = win.T + win.H * n[3] / 1000 }; at = list.Select(p => (P: p.R, S: Share(p.R, box))).Where(p => p.S > .5).OrderByDescending(p => p.S).Select(p => (Native.RECT?)p.P).FirstOrDefault() ?? box; }
            }
            catch (BrainException) { }
            if (at == null && list.Count > 0) at = list[0].R; if (at == null) { Native.Activate(easel); throw No("no picture found in \"" + Eyes.Clip(Native.Title(src), 60) + "\". Bring the picture into view, or say which one"); }
        }
        var r = at.Value; using var f = new Frame(r); f.Grab();
        foreach (var l in Ocr.Read(f, 0, 0, f.W, f.H)) if (Private.Holds(l.Text) || Papers().IsMatch(l.Text)) { Native.Activate(easel); throw No("that picture looks like an identity, bank or signed document, so Glide will not copy it"); }
        return new(src, r, f.Pixels(), f.W, f.H);
    }
    /// <summary>The brush outline follows the pointer and would look like something already drawn.</summary>
    async Task Aside(IntPtr h, CancellationToken ct) { var b = Native.Bounds(h); Native.SetCursorPos(b.L + b.W / 2, b.T + 12); await Task.Delay(160, ct); }
    static Native.RECT Cut(Native.RECT a, Native.RECT b) => new() { L = Math.Max(a.L, b.L), T = Math.Max(a.T, b.T), R = Math.Max(Math.Max(a.L, b.L), Math.Min(a.R, b.R)), B = Math.Max(Math.Max(a.T, b.T), Math.Min(a.B, b.B)) };
    static double Share(Native.RECT a, Native.RECT b) { var c = Cut(a, b); double i = (double)c.W * c.H; return i / (a.W * (double)a.H + b.W * (double)b.H - i); }

    /// <summary>The window to draw in. The user may well be in front of the picture instead.</summary>
    IntPtr Easel()
    {
        bool Draws(Snap s) => s.Nodes.Any(n => n.Interactive && !n.Off && Pens.IsMatch(n.Name)); var h = Active(); if (Draws(Now)) return h;
        foreach (var w in Native.TopWindows()) if (w != h && Native.IsWork(w) && eyes.Allowed(w) && Native.App(w) == "mspaint") { Native.Activate(w); Now = eyes.Look(w); if (Draws(Now)) { work = w; return w; } }
        throw No("open the drawing program first, for example open Paint, then copy");
    }

    async Task<string> Trace2(string what, bool simple, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew(); var h = Easel(); stage.Status("Looking at the picture"); var pic = await Subject(h, what, ct); if (!Native.Activate(h)) throw No("the drawing window went away"); await Task.Delay(150, ct); Now = eyes.Look(h);
        await TakePen(ct); var field = Field(h); await Aside(h, ct); using var f = new Frame(field); f.Grab(); var b = f.Blank(); if (b.W < 120 || b.H < 100) throw No("there is no empty space to draw in. Start a new canvas first");
        var size = Sizer(); double zoom = Zoom(); var mixer = Now.Nodes.FirstOrDefault(n => n.Interactive && n.Enabled && !n.Off && Mixer().IsMatch(n.Name)); uint paper = f[b.L + b.W / 2, b.T + b.H / 2];
        const int pad = 6; double k = Math.Min((b.W - pad * 2) / (double)pic.W, (b.H - pad * 2) / (double)pic.H); int w = (int)(pic.W * k), t = (int)(pic.H * k); var area = new Native.RECT { L = field.L + b.L + (b.W - w) / 2, T = field.T + b.T + (b.H - t) / 2 }; area.R = area.L + w; area.B = area.T + t;
        var swatches = mixer != null ? [] : Palette(h, f, area); if (mixer == null && swatches.Count == 0) swatches = [new("", 0x000000, null, 0, 0)];
        // One cell of the plan is one screen pixel, unless the canvas is very large.
        double cell = Math.Max(1, Math.Sqrt(w * (double)t / 420000)); int gw = (int)(w / cell), gh = (int)(t / cell); stage.Status("Studying the picture");
        var gauge = size == null ? [] : await Gauge(size, zoom, ct); double[] Brushes(double most) => size == null ? [5] : new double[] { 62, 34, 19, 11, 6, 3.4, 2 }.Where(b => b <= most).Select(b => gauge.MinBy(g => Math.Abs(g.Px - b)).Px).Distinct().ToArray(); var brushes = Brushes(99); if (simple && size != null) brushes = brushes.Where(b => b >= 5).ToArray(); Tracer tr = null!; List<Tracer.Dab> plan = [];
        await Task.Run(() => { tr = new(Frame.Scale(pic.Px, pic.W, pic.H, gw, gh), gw, gh, paper, mixer != null ? null : swatches.Select(s => s.Rgb).ToList(), simple ? 9 : 22, simple); plan = tr.Plan(brushes, cell, simple ? 14000 : 56000, mixer != null ? 760 : 60); }, ct);
        Trace?.Invoke($"  (copy: picture {pic.W}x{pic.H} onto {w}x{t}, {tr.Colors.Count - 1} colours, {plan.Count} strokes, about {tr.Millis / 1000:0} s, planned after {sw.Elapsed.TotalSeconds:0.0} s)");
        if (plan.Count == 0) throw No("that picture is blank");
        int held = -1; double wide = -1; bool tested = false; string? stopped = null; string label = "Copying the picture"; stage.Through(true); stage.Status(label); Native.timeBeginPeriod(1); double match = 0, wrong = 0;
        try
        {
            for (int round = 0; round < 2 && stopped == null; round++)
            {
                if (round > 0) { if (wrong < .04 || simple) break; plan = await Task.Run(() => tr.Plan(Brushes(12), cell, 11000, mixer != null ? 760 : 60, Look2()), ct); if (plan.Count == 0) break; stage.Status("Fixing the details"); label = "Fixing the details"; }
                foreach (var s in plan)
                {
                    ct.ThrowIfCancellationRequested(); if (Interrupt() != null) { stopped = "stopped part way through the copy: the user has a new instruction"; break; }
                    if (Native.UserIdle < 300) { stage.Status("Waiting while you take over"); while (Native.UserIdle < 900) await Task.Delay(50, ct); Native.Activate(h); stage.Status(label); }
                    if (Native.GetForegroundWindow() != h) { Native.Activate(h); await Task.Delay(60, ct); if (Native.GetForegroundWindow() != h) throw No("the drawing window went away"); }
                    if (held != s.Label) { await Task.Delay(40, ct); held = s.Label; var c = tr.Colors[s.Label]; if (mixer != null) await Mix(mixer, c, h, ct); else if (swatches.Count > 1) { var p = swatches.First(p => p.Rgb == c); if (p.Node == null || !eyes.Pattern(p.Node, "invoke")) { Native.Snap(p.X, p.Y); await Task.Delay(35, ct); } else await Task.Delay(12, ct); } }
                    if (size != null && wide != s.Width) { await Task.Delay(30, ct); Wide(size, s.Width, gauge); wide = s.Width; await Task.Delay(35, ct); }
                    if (!tested) { f.Grab(); f.Remember(); }
                    var pts = s.Points.Select(p => new System.Windows.Point(area.L + (p.X + .5) * cell, area.T + (p.Y + .5) * cell)).ToList(); await Task.Run(() => Sweep(pts, ct), ct);
                    if (!tested) { tested = true; await Task.Delay(120, ct); f.Grab(); if (f.Changed(4, 0, 0, f.W, f.H, 6).Count == 0) throw No("nothing appeared on the canvas. Choose a brush first, or click into the drawing area"); }
                }
                { var seen = Look2(); match = tr.Match(seen); wrong = tr.Wrong(seen); Trace?.Invoke($"  (after round {round + 1}: {plan.Count} strokes, {match:0}% alike, {wrong * 100:0.0}% missed, {sw.Elapsed.TotalSeconds:0.0} s)"); }
            }
        }
        finally { Native.Button(false); Native.timeEndPeriod(1); stage.Through(false); }
        if (stopped != null) return stopped; Confirmed = true; Now = eyes.Look(h);
        if (match < 75 && wrong > .3) { Confirmed = false; Shortfall = "I tried to copy the picture, but it did not come out right on this canvas. Paint works best for this."; return "the copy came out badly"; }
        return "ok, the picture is copied onto the canvas";

        // What is really on the canvas now, at the size of the plan. The pointer steps aside first.
        uint[] Look2() { Native.SetCursorPos(area.L + w / 2, Math.Max(field.T + 4, Native.Bounds(h).T + 12)); Thread.Sleep(220); using var g = new Frame(area); g.Grab(); return Frame.Scale(g.Pixels(), g.W, g.H, gw, gh); }
    }

    /// <summary>
    /// Mixes an exact colour in Paint's own colour window, by keyboard. Reading that window's full list of controls freezes Paint, so only the focused field is ever asked for.
    /// </summary>
    async Task Mix(Node button, uint c, IntPtr h, CancellationToken ct)
    {
        for (int go = 0; go < 2; go++)
        {
            var sw = Stopwatch.StartNew(); Native.Snap(button.Center.X, button.Center.Y); bool open = false; string at = "";
            while (sw.ElapsedMilliseconds < 2500 && !(open = (at = eyes.Focused()?.AutoId ?? "") is "ColorSpectrum" or "ThirdDimensionSlider" or "HexTextBox")) await Task.Delay(12, CancellationToken.None);
            if (open)
            {
                for (int i = 0; i < 4 && at != "HexTextBox"; i++) { Native.Combo(0x09); await Task.Delay(20, CancellationToken.None); for (int j = 0; j < 10 && (eyes.Focused()?.AutoId ?? "") == at; j++) await Task.Delay(10, CancellationToken.None); at = eyes.Focused()?.AutoId ?? ""; }
                if (at == "HexTextBox" && Native.GetForegroundWindow() == h)
                {
                    Native.Combo(0x11, 0x41); await Native.Text(Frame.Hex(c), false, true, CancellationToken.None); await Task.Delay(15, CancellationToken.None); Native.Combo(0x0D); var t = Stopwatch.StartNew();
                    while (t.ElapsedMilliseconds < 1800) { await Task.Delay(12, CancellationToken.None); if ((eyes.Focused()?.AutoId ?? "") is not ("ColorSpectrum" or "ThirdDimensionSlider" or "HexTextBox")) {
                        // The window fades out after it closes, and strokes made before that still get the old colour.
                        var one = Now.Nodes.FirstOrDefault(n => n.Name.StartsWith("Color 1") || n.Name.StartsWith("Colour 1")); if (one != null) { using var f = new Frame(one.R); t.Restart(); while (t.ElapsedMilliseconds < 900 && Frame.Far(f.Fresh(f.W / 2, f.H / 2), c) > 4) await Task.Delay(10, CancellationToken.None); }
                        await Task.Delay(45, ct); return;
                    } }
                }
                Native.Combo(0x1B); await Task.Delay(400, CancellationToken.None);
            }
            ct.ThrowIfCancellationRequested();
        }
        throw No("Paint's colour window did not answer");
    }
    static List<(double At, double Px)>? gauged; static string gaugedFor = "";
    /// <summary>A slider's position is not the brush width: in Paint, 60 paints 97 pixels wide. The program says the real width itself, so it is asked once.</summary>
    async Task<List<(double At, double Px)>> Gauge(Node size, double zoom, CancellationToken ct)
    {
        if (gauged == null || gaugedFor != Now.App)
        {
            var l = new List<(double, double)>(); foreach (var v in new[] { 1, 2, 3, 5, 7, 9, 11, 14, 17, 20, 24, 28, 33, 38, 43, 49, 56 })
            {
                if (!eyes.Pattern(size, "range", v.ToString())) break; await Task.Delay(8, ct); var m = Regex.Match(eyes.Refresh(size)?.Value ?? "", @"^\s*([\d.]+)\s*(px|pixel)", RegexOptions.IgnoreCase); l.Add((v, m.Success ? double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : v));
            }
            gauged = l.Count > 0 ? l : [(1, 1), (90, 90)]; gaugedFor = Now.App; Trace?.Invoke("  (brush: " + string.Join(' ', gauged.Select(g => $"{g.At}={g.Px}")) + ")");
        }
        return gauged.Select(g => (g.At, g.Px * zoom)).ToList();
    }
    /// <summary>Sets the brush to a width in screen pixels.</summary>
    void Wide(Node size, double px, List<(double At, double Px)> g)
    {
        int i = g.FindIndex(x => x.Px >= px); double at = i < 0 ? g[^1].At : i == 0 ? g[0].At : g[i - 1].At + (g[i].At - g[i - 1].At) * (px - g[i - 1].Px) / Math.Max(.01, g[i].Px - g[i - 1].Px);
        eyes.Pattern(size, "range", Math.Round(at).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
    Node? Sizer() => Now.Nodes.FirstOrDefault(n => n.Role == "slider" && !n.Off && Regex.IsMatch(n.Name, @"(?i)^(brush |stroke |pen |line )?(size|thickness|width|weight)$"));
    /// <summary>Brush sizes count in picture pixels, so a zoomed canvas needs a different number for the same width on screen.</summary>
    double Zoom() { var m = Regex.Match(Now.Nodes.FirstOrDefault(n => n.Role == "slider" && n.Name == "Zoom")?.Value ?? "", @"[\d.]+"); return m.Success && double.TryParse(m.Value, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 ? v / 100 : 1; }
    async Task TakePen(CancellationToken ct)
    {
        var pen = Now.Nodes.Where(n => n.Interactive && !n.Off && Pens.IsMatch(n.Name)).OrderBy(n => Regex.IsMatch(n.Name, "(?i)^brush") ? 0 : 1).FirstOrDefault(); if (pen == null || pen.State.Contains("[selected]") || pen.State.Contains("[on]")) return;
        if (!eyes.Pattern(pen, "invoke")) { var (x, y) = pen.Center; Native.Mouse(x, y); } await Task.Delay(150, ct); Now = eyes.Look();
    }
}
