using Point = System.Windows.Point;

namespace Glide;

/// <summary>
/// Turns the pixels of a picture into brush strokes that copy it. Everything happens on this PC, without a model.
/// Big areas go first with a wide brush and may run underneath whatever is painted later; details go on top with ever finer brushes.
/// </summary>
sealed class Tracer
{
    public sealed record Dab(int Label, double Width, List<Point> Points, double Gain, double Ms);
    public readonly int W, H; readonly uint[] px; readonly int[] want; public readonly List<uint> Colors = []; readonly List<(double L, double A, double B)> lab = [];
    readonly uint ground;

    /// <param name="given">The only colours available, or null to mix the picture's own.</param>
    public Tracer(uint[] pixels, int w, int h, uint canvas, List<uint>? given, int most, bool simple = false)
    {
        px = pixels; W = w; H = h; ground = canvas; var all = new (double L, double A, double B)[px.Length]; Parallel.For(0, H, y => { for (int x = 0; x < W; x++) all[y * W + x] = Lab(px[y * W + x]); });
        if (given != null) Colors.AddRange(given.Contains(canvas) ? given : [canvas, .. given]); else { Colors.Add(canvas); Colors.AddRange(Choose(all, most)); }
        lab.AddRange(Colors.Select(Lab)); want = new int[px.Length];
        Parallel.For(0, px.Length, i => { int best = 0; double d = double.MaxValue; for (int c = 0; c < lab.Count; c++) { double e = Far(all[i], lab[c]); if (e < d) { d = e; best = c; } } want[i] = best; });
        if (simple) Calm(); Tidy();
    }

    // ---- colours -----------------------------------------------------------------------------------------------

    static readonly double[] line = Enumerable.Range(0, 256).Select(i => i / 255.0 is var v && v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4)).ToArray();
    public static (double L, double A, double B) Lab(uint c)
    {
        double r = line[c >> 16 & 255], g = line[c >> 8 & 255], b = line[c & 255]; static double F(double t) => t > .008856 ? Math.Cbrt(t) : 7.787 * t + 16 / 116.0;
        double x = F((.4124 * r + .3576 * g + .1805 * b) / .9505), y = F(.2126 * r + .7152 * g + .0722 * b), z = F((.0193 * r + .1192 * g + .9505 * b) / 1.089); return (116 * y - 16, 500 * (x - y), 200 * (y - z));
    }
    public static double Far((double L, double A, double B) p, (double L, double A, double B) q) { double l = p.L - q.L, a = p.A - q.A, b = p.B - q.B; return Math.Sqrt(l * l + a * a + b * b); }

    /// <summary>The colours that describe the picture best. Blurry edge pixels have no say, or every outline would get its own grey.</summary>
    List<uint> Choose((double L, double A, double B)[] all, int most)
    {
        var s = new List<int>(); int step = Math.Max(1, (int)Math.Sqrt(px.Length / 24000.0)); var loose = new List<int>();
        for (int y = 1; y < H - 1; y += step) for (int x = 1; x < W - 1; x += step) { int i = y * W + x; loose.Add(i); if (Far(all[i - 1], all[i + 1]) < 7 && Far(all[i - W], all[i + W]) < 7) s.Add(i); }
        if (s.Count < loose.Count / 12) s = loose; if (s.Count == 0) return [];
        // Thin lines and small letters have no calm middle at all, so the middle of a ridge counts too: darker or lighter than both sides.
        bool Ridge(int i, int o) { double a = all[i].L - all[i - o].L, b = all[i].L - all[i + o].L; return a * b > 0 && Math.Min(Math.Abs(a), Math.Abs(b)) > 14; }
        for (int y = 2; y < H - 2; y += Math.Max(1, step / 2)) for (int x = 2; x < W - 2; x += Math.Max(1, step / 2)) { int i = y * W + x; if (Ridge(i, 2) && Far(all[i - 1], all[i + 1]) < 12 || Ridge(i, 2 * W) && Far(all[i - W], all[i + W]) < 12) s.Add(i); } var seeds = new List<(double L, double A, double B)> { Lab(ground) }; var near = s.Select(i => Far(all[i], seeds[0])).ToArray();
        while (seeds.Count <= most)
        {
            // The next colour is the one that would fix the most: far from what is there, and common.
            var g = new Dictionary<(int, int, int), (double W, int N, double L, double A, double B)>();
            for (int k = 0; k < s.Count; k++) { if (near[k] < 5) continue; var p = all[s[k]]; var key = ((int)(p.L / 7), (int)Math.Floor(p.A / 9), (int)Math.Floor(p.B / 9)); var v = g.GetValueOrDefault(key); g[key] = (v.W + near[k] * near[k], v.N + 1, v.L + p.L, v.A + p.A, v.B + p.B); }
            if (g.Count == 0) break; var top = g.Values.MaxBy(v => v.W); if (top.N < Math.Max(3, s.Count / 1500)) break; var add = (top.L / top.N, top.A / top.N, top.B / top.N); seeds.Add(add); for (int k = 0; k < s.Count; k++) near[k] = Math.Min(near[k], Far(all[s[k]], add));
        }
        var sum = new double[seeds.Count, 3]; var n = new int[seeds.Count];
        for (int round = 0; round < 9; round++)
        {
            Array.Clear(sum); Array.Clear(n); foreach (var i in s) { int b = 0; double d = double.MaxValue; for (int c = 0; c < seeds.Count; c++) { double e = Far(all[i], seeds[c]); if (e < d) { d = e; b = c; } } n[b]++; sum[b, 0] += all[i].L; sum[b, 1] += all[i].A; sum[b, 2] += all[i].B; }
            for (int c = 1; c < seeds.Count; c++) if (n[c] > 0) seeds[c] = (sum[c, 0] / n[c], sum[c, 1] / n[c], sum[c, 2] / n[c]);
        }
        var keep = new List<(double L, double A, double B)> { seeds[0] }; foreach (var c in Enumerable.Range(1, seeds.Count - 1).Where(c => n[c] > 0).OrderByDescending(c => n[c])) if (keep.All(k => Far(k, seeds[c]) > 4.5)) keep.Add(seeds[c]);
        // Mix with a real pixel's colour, the one closest to the middle of its group.
        return keep.Skip(1).Select(c => px[s.MinBy(i => Far(all[i], c))] & 0xFFFFFF).Distinct().ToList();
    }

    /// <summary>For the simple version: every cell takes the commonest colour around it, which rounds off small detail.</summary>
    void Calm()
    {
        const int r = 4; for (int round = 0; round < 2; round++)
        {
            var was = (int[])want.Clone(); Parallel.For(0, H, y => { Span<int> n = stackalloc int[lab.Count]; for (int x = 0; x < W; x++) { n.Clear(); for (int v = Math.Max(0, y - r); v <= Math.Min(H - 1, y + r); v += 2) for (int u = Math.Max(0, x - r); u <= Math.Min(W - 1, x + r); u += 2) n[was[v * W + u]]++; int me = was[y * W + x], best = me; for (int c = 0; c < n.Length; c++) if (n[c] > n[best]) best = c; if (n[best] > n[me] * 3) want[y * W + x] = best; } });
        }
    }

    /// <summary>Removes the slivers between two areas that are only a blur of both, and specks too small for any brush.</summary>
    void Tidy()
    {
        for (int round = 0; round < 2; round++)
        {
            var was = (int[])want.Clone();
            Parallel.For(0, H, y =>
            {
                Span<int> n = stackalloc int[lab.Count];
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x, me = was[i]; n.Clear(); int all = 0; for (int v = Math.Max(0, y - 2); v <= Math.Min(H - 1, y + 2); v++) for (int u = Math.Max(0, x - 2); u <= Math.Min(W - 1, x + 2); u++) { n[was[v * W + u]]++; all++; }
                    if (n[me] > all * .55) continue; int a = -1, b = -1; for (int c = 0; c < n.Length; c++) { if (c == me || n[c] == 0) continue; if (a < 0 || n[c] > n[a]) { b = a; a = c; } else if (b < 0 || n[c] > n[b]) b = c; }
                    if (a < 0) continue; if (n[me] <= 3) { want[i] = a; continue; }
                    if (b < 0 || n[b] < 3) continue; double ab = Far(lab[a], lab[b]), am = Far(lab[a], lab[me]), bm = Far(lab[b], lab[me]); if (ab > am && ab > bm && am + bm < ab * 1.22) { var p = Lab(px[i]); want[i] = Far(p, lab[a]) < Far(p, lab[b]) ? a : b; }
                }
            });
        }
        // Specks take the colour of whatever surrounds them most.
        var seen = new bool[want.Length]; var q = new List<int>(); int tiny = 9;
        for (int i = 0; i < want.Length; i++)
        {
            if (seen[i]) continue; q.Clear(); q.Add(i); seen[i] = true; int me = want[i]; var round = new Dictionary<int, int>();
            for (int k = 0; k < q.Count; k++) { int p = q[k], x = p % W; void Next(int o, bool ok) { if (!ok) return; if (want[o] != me) round[want[o]] = round.GetValueOrDefault(want[o]) + 1; else if (!seen[o]) { seen[o] = true; q.Add(o); } } Next(p - 1, x > 0); Next(p + 1, x < W - 1); Next(p - W, p >= W); Next(p + W, p < want.Length - W); }
            if (q.Count < tiny && round.Count > 0) { int to = round.MaxBy(r => r.Value).Key; foreach (var p in q) want[p] = to; }
        }
    }

    // ---- strokes -----------------------------------------------------------------------------------------------

    /// <summary>Distance from every cell to the nearest cell outside the set. Beyond the picture counts as outside.</summary>
    float[] Depth(Func<int, bool> inside)
    {
        var d = new float[W * H]; const float s = 1.4142f;
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { int i = y * W + x; if (!inside(i)) continue; float v = x == 0 || y == 0 || x == W - 1 || y == H - 1 ? 1 : 1 + Math.Min(d[i - 1], d[i - W]); if (x > 0 && y > 0 && x < W - 1) v = Math.Min(v, s + Math.Min(d[i - W - 1], d[i - W + 1])); d[i] = v; }
        for (int y = H - 2; y >= 0; y--) for (int x = W - 2; x > 0; x--) { int i = y * W + x; if (d[i] == 0) continue; d[i] = Math.Min(d[i], Math.Min(1 + Math.Min(d[i + 1], d[i + W]), s + Math.Min(d[i + W + 1], d[i + W - 1]))); }
        return d;
    }
    /// <summary>Distance from every cell to the nearest cell in the set.</summary>
    float[] Reach(Func<int, bool> inside)
    {
        var d = new float[W * H]; const float s = 1.4142f; for (int i = 0; i < d.Length; i++) d[i] = inside(i) ? 0 : 1e6f;
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { int i = y * W + x; float v = d[i]; if (v == 0) continue; if (x > 0) v = Math.Min(v, d[i - 1] + 1); if (y > 0) { v = Math.Min(v, d[i - W] + 1); if (x > 0) v = Math.Min(v, d[i - W - 1] + s); if (x < W - 1) v = Math.Min(v, d[i - W + 1] + s); } d[i] = v; }
        for (int y = H - 1; y >= 0; y--) for (int x = W - 1; x >= 0; x--) { int i = y * W + x; float v = d[i]; if (v == 0) continue; if (x < W - 1) v = Math.Min(v, d[i + 1] + 1); if (y < H - 1) { v = Math.Min(v, d[i + W] + 1); if (x < W - 1) v = Math.Min(v, d[i + W + 1] + s); if (x > 0) v = Math.Min(v, d[i + W - 1] + s); } d[i] = v; }
        return d;
    }

    /// <summary>
    /// Plans the strokes. Without a canvas it starts from blank paper; with one it only repairs what is still wrong there.
    /// </summary>
    /// <param name="scale">Screen pixels per cell.</param>
    public List<Dab> Plan(double[] brushes, double scale, double budgetMs, double colorMs, uint[]? canvas = null)
    {
        var now = new int[W * H]; var left = new bool[W * H]; bool repair = canvas != null;
        if (repair) Parallel.For(0, now.Length, i => { var c = Lab(canvas![i]); bool ok = Far(c, lab[want[i]]) < 13; now[i] = ok ? want[i] : -1; left[i] = !ok; }); else for (int i = 0; i < left.Length; i++) left[i] = want[i] != 0;
        var sizes = new int[lab.Count]; for (int i = 0; i < want.Length; i++) if (left[i]) sizes[want[i]]++;
        var order = Enumerable.Range(0, lab.Count).Where(c => sizes[c] > (repair ? want.Length / 700 : 12)).OrderByDescending(c => sizes[c]).ToList(); var turn = Enumerable.Repeat(-1, lab.Count).ToArray(); for (int k = 0; k < order.Count; k++) turn[order[k]] = k;
        var res = new List<Dab>();
        for (int k = 0; k < order.Count; k++)
        {
            int c = order[k]; var deep = Depth(i => want[i] == c || (repair ? left[i] : true) && turn[want[i]] > k);
            foreach (var wide in brushes)
            {
                double d = wide / scale, r = d / 2; bool last = wide == brushes[^1]; float edge = (float)Math.Max(1, r - .1); bool Ok(int x, int y) => x >= 0 && y >= 0 && x < W && y < H && deep[y * W + x] >= edge;
                int todo = 0; for (int i = 0; i < left.Length; i++) if (left[i] && want[i] == c) todo++; if (todo < (last ? 4 : d * d)) continue;
                var reach = Reach(i => left[i] && want[i] == c); double close = Math.Max(1, r * .75);
                foreach (var ring in Rings(Ok)) { foreach (var part in Useful(ring, reach, close)) Add(part, c, wide, d, last); }
                reach = Reach(i => left[i] && want[i] == c); double step = Math.Max(1, d * (d > 6 ? .82 : .7)); var rows = new List<List<(int L, int R)>>(); var ys = new List<int>();
                for (double yy = step / 2; yy < H; yy += step)
                {
                    int y = (int)yy; var row = new List<(int, int)>(); int from = -1, a = -1, b = -1;
                    for (int x = 0; x <= W; x++) { if (Ok(x, y)) { if (from < 0) { from = x; a = b = -1; } if (reach[y * W + x] <= close) { if (a < 0) a = x; b = x; } } else if (from >= 0) { if (a >= 0) row.Add((a, b)); from = -1; } }
                    rows.Add(row); ys.Add(y);
                }
                for (int y0 = 0; y0 < rows.Count; y0++) while (rows[y0].Count > 0)
                    {
                        var (l, rr) = rows[y0][0]; rows[y0].RemoveAt(0); var path = new List<(int X, int Y)> { (l, ys[y0]) }; if (rr > l) path.Add((rr, ys[y0]));
                        for (int y = y0 + 1; y < rows.Count; y++)
                        {
                            var (ex, ey) = path[^1]; int pick = -1; (int L, int R) run = default; int enter = 0;
                            for (int j = 0; j < rows[y].Count; j++) { var t = rows[y][j]; int e = Math.Clamp(ex, t.L, t.R); if (Math.Abs(e - ex) < 60 / scale + d * 2 && Clear(ex, ey, e, ys[y], Ok)) { pick = j; run = t; enter = e; break; } }
                            if (pick < 0) break; rows[y].RemoveAt(pick); int near = Math.Abs(enter - run.L) < Math.Abs(enter - run.R) ? run.L : run.R, far = near == run.L ? run.R : run.L; path.Add((enter, ys[y])); if (near != enter) path.Add((near, ys[y])); if (far != near) path.Add((far, ys[y]));
                        }
                        Add(path, c, wide, d, last);
                    }
            }
        }
        // Too much for the time allowed: leave out the strokes that change the least for what they cost.
        double total = res.Sum(x => x.Ms) + order.Count * colorMs + res.DistinctBy(x => (x.Label, x.Width)).Count() * 75; if (total > budgetMs) { var drop = new HashSet<Dab>(ReferenceEqualityComparer.Instance); foreach (var x in res.OrderBy(x => x.Gain / x.Ms)) { if (total <= budgetMs) break; total -= x.Ms; drop.Add(x); } res.RemoveAll(drop.Contains); }
        Millis = total; return res;

        void Add(List<(int X, int Y)> path, int c, double wide, double d, bool last)
        {
            double r = Math.Max(.75, d / 2 - .2), gain = 0; int fresh = 0, ir = (int)Math.Ceiling(r);
            var marks = new List<(int I, int Was)>();
            void Stamp(double x, double y) { int cx = (int)Math.Round(x), cy = (int)Math.Round(y); for (int v = Math.Max(0, cy - ir); v <= Math.Min(H - 1, cy + ir); v++) { double hw = r * r - (v - y) * (v - y); if (hw < 0) continue; hw = Math.Sqrt(hw); for (int u = Math.Max(0, (int)Math.Ceiling(x - hw)); u <= Math.Min(W - 1, (int)(x + hw)); u++) { int i = v * W + u; if (now[i] == c && !left[i]) continue; if (left[i] && want[i] == c) { fresh++; gain += now[i] < 0 ? 30 : Far(lab[now[i]], lab[c]); marks.Add((i, now[i])); left[i] = false; now[i] = c; } else if (want[i] != c && now[i] != c) { marks.Add((i, -now[i] - 10)); now[i] = c; } } } }
            Stamp(path[0].X, path[0].Y); for (int j = 1; j < path.Count; j++) { double dx = path[j].X - path[j - 1].X, dy = path[j].Y - path[j - 1].Y, len = Math.Sqrt(dx * dx + dy * dy); int n = Math.Max(1, (int)Math.Ceiling(len / Math.Max(1, r * .5))); for (int m = 1; m <= n; m++) Stamp(path[j - 1].X + dx * m / n, path[j - 1].Y + dy * m / n); }
            // Hardly anything new: undo it here and leave the spot to a finer brush.
            if (fresh < (last ? 3 : Math.Max(4, d * d * .3))) { foreach (var (i, was) in marks) if (was <= -10) now[i] = -was - 10; else { now[i] = was; left[i] = true; } return; }
            var pts = path.Select(p => new Point(p.X, p.Y)).ToList(); double ms = 20; for (int j = 1; j < pts.Count; j++) ms += Math.Ceiling((pts[j] - pts[j - 1]).Length * scale / 90) * 2.3; res.Add(new(c, wide, pts, gain, ms));
        }
    }
    public double Millis;
    static bool Clear(int x1, int y1, int x2, int y2, Func<int, int, bool> ok) { int n = Math.Max(1, Math.Max(Math.Abs(x2 - x1), Math.Abs(y2 - y1))); for (int i = 0; i <= n; i++) if (!ok(x1 + (int)Math.Round((x2 - x1) * i / (double)n), y1 + (int)Math.Round((y2 - y1) * i / (double)n))) return false; return true; }

    /// <summary>The outlines of an area, walked once around. They give copied shapes a clean edge.</summary>
    List<List<(int X, int Y)>> Rings(Func<int, int, bool> ok)
    {
        var l = new List<List<(int, int)>>(); var seen = new bool[W * H]; ReadOnlySpan<int> dx = [1, 1, 0, -1, -1, -1, 0, 1], dy = [0, 1, 1, 1, 0, -1, -1, -1];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                // An edge begins where the left neighbour is outside; holes are met the same way on their right side.
                if (seen[y * W + x] || !ok(x, y) || ok(x - 1, y)) continue; var p = new List<(int, int)>(); int cx = x, cy = y, dir = 6, guard = 0;
                do { p.Add((cx, cy)); seen[cy * W + cx] = true; bool moved = false; for (int t = 0; t < 8; t++) { int k = (dir + 6 + t) % 8; if (ok(cx + dx[k], cy + dy[k])) { cx += dx[k]; cy += dy[k]; dir = k; moved = true; break; } } if (!moved) break; } while ((cx != x || cy != y) && ++guard < 40000);
                if (p.Count > 2) p.Add((x, y)); l.Add(p);
            }
        return l;
    }
    /// <summary>The stretches of an outline that still have something to cover, with needless points removed.</summary>
    IEnumerable<List<(int X, int Y)>> Useful(List<(int X, int Y)> ring, float[] reach, double close)
    {
        int from = -1, till = -1; const int gap = 40;
        for (int i = 0; i <= ring.Count; i++)
        {
            bool good = i < ring.Count && reach[ring[i].Y * W + ring[i].X] <= close; if (good) { if (from < 0) from = i; till = i; continue; }
            if (from >= 0 && (i == ring.Count || i - till > gap)) { yield return Thin(ring.GetRange(from, till - from + 1), .6); from = -1; }
        }
    }
    static List<(int X, int Y)> Thin(List<(int X, int Y)> p, double tol)
    {
        if (p.Count < 3) return p; var keep = new bool[p.Count]; keep[0] = keep[^1] = true; var s = new Stack<(int, int)>(); int mid = p.Count / 2; keep[mid] = true; s.Push((0, mid)); s.Push((mid, p.Count - 1));
        while (s.Count > 0) { var (a, b) = s.Pop(); double best = tol; int at = -1; double ax = p[a].X, ay = p[a].Y, dx = p[b].X - ax, dy = p[b].Y - ay, len = Math.Sqrt(dx * dx + dy * dy); for (int i = a + 1; i < b; i++) { double e = len < .5 ? Math.Sqrt((p[i].X - ax) * (p[i].X - ax) + (p[i].Y - ay) * (p[i].Y - ay)) : Math.Abs((p[i].X - ax) * dy - (p[i].Y - ay) * dx) / len; if (e > best) { best = e; at = i; } } if (at > 0) { keep[at] = true; s.Push((a, at)); s.Push((at, b)); } }
        return p.Where((_, i) => keep[i]).ToList();
    }

    /// <summary>How close the canvas came, 0 to 100, judged slightly blurred the way an eye would.</summary>
    public double Match(uint[] canvas)
    {
        double sum = 0; int n = 0; for (int y = 1; y + 1 < H; y += 3) for (int x = 1; x + 1 < W; x += 3) { sum += Math.Min(50, Far(Lab(Mean(px, x, y)), Lab(Mean(canvas, x, y)))); n++; }
        return n == 0 ? 0 : 100 - 2 * sum / n;
    }
    /// <summary>The share of the plan the canvas does not show.</summary>
    public double Wrong(uint[] canvas) { int n = 0; for (int i = 0; i < want.Length; i++) if (Far(Lab(canvas[i]), lab[want[i]]) >= 13) n++; return n / (double)want.Length; }
    uint Mean(uint[] p, int x, int y) { uint r = 0, g = 0, b = 0; for (int v = -1; v < 2; v++) for (int u = -1; u < 2; u++) { var c = p[(y + v) * W + x + u]; r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255; } return r / 9 << 16 | g / 9 << 8 | b / 9; }
}
