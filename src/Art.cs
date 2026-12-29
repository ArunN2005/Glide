using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Media;
using Point = System.Windows.Point;

namespace Glide;

/// <summary>Turns a picture described as SVG shapes into brush strokes a person could make: fills as back-and-forth sweeps, then outlines on top.</summary>
static partial class Art
{
    public sealed record Stroke(uint Color, double Width, List<Point> Points);
    public sealed record Paint(string Name, uint Rgb, Node? Node, int X, int Y);
    sealed record Shape(Geometry G, uint? Fill, uint? Line, double Width);
    [GeneratedRegex(@"<(path|circle|ellipse|line|polyline|polygon|rect)\b([^>]*)>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Tag();

    public static readonly Dictionary<string, uint> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = 0x000000, ["white"] = 0xFFFFFF, ["gray"] = 0x7F7F7F, ["grey"] = 0x7F7F7F, ["dark gray"] = 0x404040, ["light gray"] = 0xC3C3C3, ["dark red"] = 0x880015, ["red"] = 0xED1C24, ["orange"] = 0xFF7F27, ["yellow"] = 0xFFF200, ["green"] = 0x22B14C, ["dark green"] = 0x0B6623,
        ["light green"] = 0x90EE90, ["turquoise"] = 0x00A2E8, ["indigo"] = 0x3F48CC, ["purple"] = 0xA349A4, ["brown"] = 0xB97A57, ["rose"] = 0xFFAEC9, ["pink"] = 0xFFAEC9, ["gold"] = 0xFFC90E, ["light yellow"] = 0xEFE4B0, ["lime"] = 0xB5E61D, ["light turquoise"] = 0x99D9EA, ["blue-gray"] = 0x7092BE, ["lavender"] = 0xC8BFE7, ["blue"] = 0x1E50E6, ["dark blue"] = 0x0A1E8C, ["light blue"] = 0x8CC8FF, ["cyan"] = 0x00C8DC, ["magenta"] = 0xE6009A, ["teal"] = 0x008080, ["navy"] = 0x000080, ["beige"] = 0xF5F5DC, ["maroon"] = 0x800000, ["violet"] = 0x8F00FF,
    };

    public static string Brief(double w, double h, List<Paint> palette, bool sized) => $"""
        You are a skilled illustrator planning a drawing that will be made with a real brush in a paint program.
        Reply ONLY with SVG elements for viewBox 0 0 {w:0} {h:0}. Allowed: <path>, <circle>, <ellipse>, <line>, <polyline>, <polygon>, <rect>. Every element needs explicit fill and stroke (fill="none" or stroke="none" when unused){(sized ? " and stroke-width" : "")}. No groups, transforms, gradients, opacity, text or comments.
        {(palette.Count > 0 ? "Use only these colours, by hex: " + string.Join(", ", palette.Select(p => $"{p.Name} {Frame.Hex(p.Rgb)}")) + "." : "There is one brush colour only: use fill=\"none\" and stroke=\"#000000\" everywhere, as clean line art.")}
        Make it instantly recognisable, well proportioned and centred, filling most of the space. Order shapes back to front. Later shapes cover earlier ones, so let body parts overlap instead of leaving gaps, and keep small details (eyes, nose, windows) on top.
        Use smooth curves (C, Q, A) for living things. Outline main shapes in a dark colour 4 to 8 wide. {(sized ? "Between 10 and 34 elements: enough detail to look good, no more." : "The brush is thin and time is short: never fill a background, sky or ground, fill only the subject, and use at most 16 elements.")}
        Think like a cartoonist: pick the pose that shows the subject best, keep symmetric parts exactly symmetric around one centre line, and give each part its typical shape (cat ears are pointed triangles on top of the head, eyes have a dark pupil at least 14 across with a white highlight, legs join the body, car wheels sit under the body on the road). Every part touches or overlaps what it belongs to.
        One subject on its own: no background rectangle, no floor, leave the paper white. A scene: fill sky and ground with colour first, then distant things, then the subject in front.
        """;

    static string? Attr(string a, string name)
    {
        var m = Regex.Match(a, $@"(?<![\w-]){name}\s*=\s*[""']([^""']*)[""']", RegexOptions.IgnoreCase); if (m.Success) return m.Groups[1].Value;
        m = Regex.Match(a, $@"style\s*=\s*[""'][^""']*(?<![\w-]){name}\s*:\s*([^;""']+)", RegexOptions.IgnoreCase); return m.Success ? m.Groups[1].Value : null;
    }
    static double Num(string a, string n, double or = 0) => double.TryParse(Regex.Match(Attr(a, n) ?? "", @"-?[\d.]+").Value, CultureInfo.InvariantCulture, out var v) ? v : or;
    static uint? Ink(string? c) => c == null || c.Trim().ToLowerInvariant() is "none" or "transparent" or "" ? null : Names.TryGetValue(c.Trim(), out var v) && !c.Contains('#') ? v : Frame.Parse(c);

    /// <summary>Takes finished shapes off the front of text that is still arriving.</summary>
    public static List<string> Take(ref string text) { var l = new List<string>(); int end = 0; foreach (Match m in Tag().Matches(text)) { l.Add(m.Value); end = m.Index + m.Length; } text = text[end..]; return l; }
    static List<Shape> Read(string svg)
    {
        var l = new List<Shape>();
        foreach (Match m in Tag().Matches(svg))
        {
            string a = m.Groups[2].Value; Geometry? g = null;
            try
            {
                switch (m.Groups[1].Value.ToLowerInvariant())
                {
                    case "path": g = Geometry.Parse(Attr(a, "d") ?? ""); break;
                    case "circle": g = new EllipseGeometry(new Point(Num(a, "cx"), Num(a, "cy")), Num(a, "r"), Num(a, "r")); break;
                    case "ellipse": g = new EllipseGeometry(new Point(Num(a, "cx"), Num(a, "cy")), Num(a, "rx"), Num(a, "ry")); break;
                    case "line": g = new LineGeometry(new Point(Num(a, "x1"), Num(a, "y1")), new Point(Num(a, "x2"), Num(a, "y2"))); break;
                    case "rect": g = new RectangleGeometry(new System.Windows.Rect(Num(a, "x"), Num(a, "y"), Math.Max(1, Num(a, "width")), Math.Max(1, Num(a, "height"))), Num(a, "rx"), Num(a, "ry", Num(a, "rx"))); break;
                    default: var p = Regex.Matches(Attr(a, "points") ?? "", @"-?[\d.]+").Select(x => double.Parse(x.Value, CultureInfo.InvariantCulture)).ToArray(); if (p.Length < 4) break; bool shut = m.Groups[1].Value.Equals("polygon", StringComparison.OrdinalIgnoreCase); g = Geometry.Parse("M" + string.Join(" L", p.Chunk(2).Where(c => c.Length == 2).Select(c => FormattableString.Invariant($"{c[0]},{c[1]}"))) + (shut ? "Z" : "")); break;
                }
            }
            catch (FormatException) { }
            if (g == null || g.Bounds.IsEmpty) continue;
            var fill = Attr(a, "fill"); l.Add(new(g, fill == null ? null : Ink(fill), Ink(Attr(a, "stroke")), Num(a, "stroke-width", 5)));
        }
        return l;
    }
    static uint Nearest(uint c, List<Paint> p) => p.Count == 0 ? 0 : p.MinBy(x => { double r = (int)(x.Rgb >> 16 & 255) - (int)(c >> 16 & 255), g = (int)(x.Rgb >> 8 & 255) - (int)(c >> 8 & 255), b = (int)(x.Rgb & 255) - (int)(c & 255); return 2 * r * r + 4 * g * g + 3 * b * b; })!.Rgb;

    /// <param name="brush">Fixed brush width in pixels when the program offers no size control.</param>
    public static List<Stroke> Plan(string svg, double vw, double vh, Native.RECT area, List<Paint> palette, double? brush)
    {
        double k = Math.Min(area.W / vw, area.H / vh), ox = area.L + (area.W - vw * k) / 2, oy = area.T + (area.H - vh * k) / 2; var all = new List<Stroke>();
        foreach (var s in Read(svg))
        {
            var g = s.G.Clone(); g.Transform = new MatrixTransform(k, 0, 0, k, ox, oy); var flat = g.GetFlattenedPathGeometry(.5, ToleranceType.Absolute); var line = Math.Clamp(s.Width * k, 2, 30);
            if (s.Fill is { } f && palette.Count > 0 && !(brush != null && flat.Bounds.Width * flat.Bounds.Height > area.W * (double)area.H * .34)) { var c = Nearest(f, palette); all.AddRange(Fill(flat, c, brush ?? Bristle(Math.Min(flat.Bounds.Width, flat.Bounds.Height)))); }
            var ink = s.Line ?? (palette.Count == 0 ? s.Fill : null);
            if (ink is { } e) foreach (var p in Contours(flat)) all.Add(new(palette.Count > 0 ? Nearest(e, palette) : 0, brush ?? line, p));
        }
        return all;
    }
    /// <summary>Drawing sites smooth every line, which rounds off corners. Lifting the pen at a sharp corner keeps it.</summary>
    public static IEnumerable<Stroke> Corners(Stroke s)
    {
        var run = new List<Point> { s.Points[0] };
        for (int i = 1; i < s.Points.Count; i++) { run.Add(s.Points[i]); if (i + 1 >= s.Points.Count) break; var a = s.Points[i] - s.Points[i - 1]; var b = s.Points[i + 1] - s.Points[i]; if (a.Length > 9 && b.Length > 9 && Math.Abs(System.Windows.Vector.AngleBetween(a, b)) > 48) { yield return s with { Points = run }; run = [s.Points[i]]; } }
        yield return s with { Points = run };
    }
    /// <summary>Compares the canvas with the strokes that were meant to be on it: the share that is there, and how much ink landed elsewhere. A few pixels either way do not count.</summary>
    public static (double There, double Stray) Compare(Frame f, List<Stroke> laid)
    {
        using var bmp = new System.Drawing.Bitmap(f.W, f.H, System.Drawing.Imaging.PixelFormat.Format32bppArgb); using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            foreach (var s in laid)
            {
                using var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(255, (int)(s.Color >> 16 & 255), (int)(s.Color >> 8 & 255), (int)(s.Color & 255)), (float)s.Width) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
                var p = s.Points.Select(q => new System.Drawing.PointF((float)(q.X - f.Area.L), (float)(q.Y - f.Area.T))).ToList(); if (p.Count == 1) p.Add(new(p[0].X + .6f, p[0].Y)); g.DrawLines(pen, p.ToArray());
            }
        }
        var d = bmp.LockBits(new(0, 0, f.W, f.H), System.Drawing.Imaging.ImageLockMode.ReadOnly, bmp.PixelFormat); var want = new int[f.W * f.H]; System.Runtime.InteropServices.Marshal.Copy(d.Scan0, want, 0, want.Length); bmp.UnlockBits(d);
        const int r = 6; int ink = 0, hit = 0, stray = 0, l = Math.Max(r, (int)(laid.Min(s => s.Points.Min(p => p.X)) - f.Area.L) - 50), t = Math.Max(r, (int)(laid.Min(s => s.Points.Min(p => p.Y)) - f.Area.T) - 50), rr = Math.Min(f.W - r, (int)(laid.Max(s => s.Points.Max(p => p.X)) - f.Area.L) + 50), b = Math.Min(f.H - r, (int)(laid.Max(s => s.Points.Max(p => p.Y)) - f.Area.T) + 50);
        for (int y = t; y < b; y += 3) for (int x = l; x < rr; x += 3)
            {
                int w = want[y * f.W + x]; bool wants = (uint)w >> 24 > 128;
                if (wants) { ink++; for (int v = -r; v <= r && wants; v += 2) for (int u = -r; u <= r; u += 2) if (Frame.Far(f[x + u, y + v], (uint)w & 0xFFFFFF) < 70) { hit++; wants = false; break; } }
                else if (f.Moved(x, y, 40)) { bool near = false; for (int v = -r; v <= r && !near; v += 3) for (int u = -r; u <= r; u += 3) if ((uint)want[(y + v) * f.W + x + u] >> 24 > 128) { near = true; break; } if (!near) stray++; }
            }
        return ink == 0 ? (1, 0) : (hit / (double)ink, stray / (double)ink);
    }
    static double Bristle(double m) => m < 60 ? Math.Max(3, m / 2.8) : Math.Clamp(m / 7, 14, 42);
    static List<List<Point>> Contours(PathGeometry g)
    {
        var l = new List<List<Point>>();
        foreach (var f in g.Figures)
        {
            var p = new List<Point> { f.StartPoint }; foreach (var s in f.Segments) { if (s is PolyLineSegment ps) p.AddRange(ps.Points); else if (s is LineSegment ls) p.Add(ls.Point); }
            if (f.IsClosed && (p[^1] - p[0]).Length > .5) p.Add(p[0]); if (p.Count > 0) l.Add(p);
        }
        return l;
    }
    static IEnumerable<Stroke> Fill(PathGeometry g, uint c, double b)
    {
        // Stay half a brush inside, trace that edge once for a clean border, then sweep the middle.
        PathGeometry inner; try { inner = Geometry.Combine(g, g.GetWidenedPathGeometry(new Pen(Brushes.Black, b) { LineJoin = PenLineJoin.Round }), GeometryCombineMode.Exclude, null, .5, ToleranceType.Absolute).GetFlattenedPathGeometry(.5, ToleranceType.Absolute); } catch (InvalidOperationException) { inner = new(); }
        if (inner.Figures.Count == 0 || inner.Bounds.IsEmpty) { var r = g.Bounds; double thin = Math.Min(r.Width, r.Height), longer = Math.Max(r.Width, r.Height); if (r.IsEmpty) yield break; if (longer < thin * 1.7) { yield return new(c, Math.Max(2, thin), [new(r.X + r.Width / 2, r.Y + r.Height / 2)]); yield break; } foreach (var p in Contours(g)) yield return new(c, Math.Max(2, Math.Min(b, Math.Min(r.Width, r.Height))), p); yield break; }
        var rings = Contours(inner); foreach (var r in rings) yield return new(c, b, r);
        var box = inner.Bounds; double step = Math.Max(1.5, b * .72); var run = new List<Point>(); bool right = true;
        for (double y = box.Top + step / 2; y < box.Bottom; y += step)
        {
            var xs = new List<double>(); foreach (var r in rings) for (int i = 0; i + 1 < r.Count; i++) { var (p, q) = (r[i], r[i + 1]); if (p.Y <= y != q.Y <= y) xs.Add(p.X + (y - p.Y) / (q.Y - p.Y) * (q.X - p.X)); }
            xs.Sort(); if (xs.Count < 2) { if (run.Count > 1) yield return new(c, b, run); run = []; continue; }
            if (xs.Count == 2)
            {
                var (s, e) = right ? (xs[0], xs[1]) : (xs[1], xs[0]); var from = new Point(s, y);
                if (run.Count > 0 && Math.Abs(run[^1].X - s) > b * 1.5 + step) { yield return new(c, b, run); run = []; }
                run.Add(from); run.Add(new(e, y)); right = !right;
            }
            else { if (run.Count > 1) yield return new(c, b, run); run = []; for (int i = 0; i + 1 < xs.Count; i += 2) yield return new(c, b, [new(xs[i], y), new(xs[i + 1], y)]); }
        }
        if (run.Count > 1) yield return new(c, b, run);
    }
}
