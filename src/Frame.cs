using System.Runtime.InteropServices;

namespace Glide;

/// <summary>A live view of one screen area as raw pixels, for games, canvases and drawing. Reading it takes milliseconds and nothing leaves the PC.</summary>
sealed unsafe class Frame : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct Info { public int size, w, h; public short planes, bits; public int comp, image, x, y, used, important; }
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Info i, uint use, out IntPtr bits, IntPtr sec, uint off);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint op);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr h, IntPtr dc);

    public readonly record struct Blob(double X, double Y, int W, int H, int N, uint Color, int L, int T);
    public readonly int W, H; public readonly Native.RECT Area; readonly IntPtr mem, bmp, old, screen; readonly uint* px; uint[]? last; public long At; public double GrabMs;
    public Frame(Native.RECT r)
    {
        Area = r; W = Math.Max(1, r.W); H = Math.Max(1, r.H); screen = GetDC(0); mem = CreateCompatibleDC(screen);
        var i = new Info { size = 40, w = W, h = -H, planes = 1, bits = 32 }; bmp = CreateDIBSection(mem, ref i, 0, out var p, 0, 0); if (bmp == 0) throw new InvalidOperationException("no screen buffer"); px = (uint*)p; old = SelectObject(mem, bmp);
    }
    public void Grab() { var t = System.Diagnostics.Stopwatch.GetTimestamp(); BitBlt(mem, 0, 0, W, H, screen, Area.L, Area.T, 0x00CC0020); At = Environment.TickCount64; GrabMs = System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds; }
    /// <summary>Refreshes one small patch only, which is quicker than the whole area when waiting for a colour.</summary>
    public uint Fresh(int x, int y) { x = Math.Clamp(x, 0, W - 1); y = Math.Clamp(y, 0, H - 1); BitBlt(mem, x, y, 1, 1, screen, Area.L + x, Area.T + y, 0x00CC0020); return px[y * W + x] & 0xFFFFFF; }
    public uint this[int x, int y] => x < 0 || y < 0 || x >= W || y >= H ? 0 : px[y * W + x] & 0xFFFFFF;
    public static int Far(uint a, uint b) => Math.Max(Math.Abs((int)(a >> 16 & 255) - (int)(b >> 16 & 255)), Math.Max(Math.Abs((int)(a >> 8 & 255) - (int)(b >> 8 & 255)), Math.Abs((int)(a & 255) - (int)(b & 255))));
    /// <summary>The everyday name of a colour. Programs that ask "is it green" survive any shade of green.</summary>
    public static string Name(uint c)
    {
        double r = (c >> 16 & 255) / 255.0, g = (c >> 8 & 255) / 255.0, b = (c & 255) / 255.0, hi = Math.Max(r, Math.Max(g, b)), lo = Math.Min(r, Math.Min(g, b)), d = hi - lo, l = (hi + lo) / 2, s = d == 0 ? 0 : d / (1 - Math.Abs(2 * l - 1));
        if (l > .93 || l > .85 && s < .25) return "white"; if (l < .09 || l < .16 && s < .3) return "black"; if (s < .16 || d < .07) return "gray";
        double h = 60 * (hi == r ? ((g - b) / d + 6) % 6 : hi == g ? (b - r) / d + 2 : (r - g) / d + 4);
        if (h is >= 12 and < 45 && l < .42) return "brown"; return h < 14 || h >= 345 ? (l > .75 ? "pink" : "red") : h < 42 ? "orange" : h < 68 ? "yellow" : h < 165 ? "green" : h < 196 ? "cyan" : h < 255 ? "blue" : h < 292 ? "purple" : l > .7 ? "pink" : h < 325 ? "magenta" : "pink";
    }
    public static readonly string[] AllNames = ["white", "black", "gray", "brown", "pink", "red", "orange", "yellow", "green", "cyan", "blue", "purple", "magenta"];
    public List<Blob> Called(string name, int l, int t, int r, int b, int min) { uint was = 0xFFFFFFFF; bool hit = false; return Join(l, t, r, b, min, (x, y) => { var c = px[y * W + x] & 0xFFFFFF; if (c != was) { was = c; hit = Name(c) == name; } return hit; }); }
    public static string Hex(uint c) => "#" + (c & 0xFFFFFF).ToString("x6");
    public static uint Parse(string s)
    {
        s = s.Trim().TrimStart('#'); if (s.Length == 3) s = string.Concat(s.Select(c => $"{c}{c}")); if (uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out var v) && s.Length == 6) return v;
        var m = System.Text.RegularExpressions.Regex.Match(s, @"(\d+)\D+(\d+)\D+(\d+)"); if (m.Success) return (uint)(int.Parse(m.Groups[1].Value) << 16 | int.Parse(m.Groups[2].Value) << 8 | int.Parse(m.Groups[3].Value));
        var k = System.Drawing.Color.FromName(s); return (uint)(k.R << 16 | k.G << 8 | k.B);
    }
    /// <summary>The commonest colour, normally the background.</summary>
    public uint Ground(int l, int t, int r, int b)
    {
        var n = new Dictionary<uint, int>(); int step = Math.Max(1, (int)Math.Sqrt((r - l) * (double)(b - t) / 9000));
        for (int y = t; y < b; y += step) for (int x = l; x < r; x += step) { var c = this[x, y] & 0xF8F8F8; n[c] = n.GetValueOrDefault(c) + 1; }
        if (n.Count == 0) return 0; var top = n.MaxBy(k => k.Value).Key;
        for (int y = t; y < b; y += step) for (int x = l; x < r; x += step) if ((this[x, y] & 0xF8F8F8) == top) return this[x, y];
        return top;
    }
    public void Remember() { last ??= new uint[W * H]; new ReadOnlySpan<uint>(px, W * H).CopyTo(last); }
    public bool Moved(int x, int y, int tol) => last != null && Far(px[y * W + x], last[y * W + x]) > tol;
    public bool HasLast => last != null;

    public List<Blob> Like(uint c, int tol, int l, int t, int r, int b, int min) => Join(l, t, r, b, min, (x, y) => Far(px[y * W + x], c) <= tol);
    public List<Blob> Unlike(uint c, int tol, int l, int t, int r, int b, int min) => Join(l, t, r, b, min, (x, y) => Far(px[y * W + x], c) > tol);
    public List<Blob> Changed(int tol, int l, int t, int r, int b, int min) => last == null ? [] : Join(l, t, r, b, min, (x, y) => Far(px[y * W + x], last[y * W + x]) > tol);

    /// <summary>Groups touching cells into blobs, biggest first.</summary>
    List<Blob> Join(int l, int t, int r, int b, int min, Func<int, int, bool> hit)
    {
        l = Math.Clamp(l, 0, W); r = Math.Clamp(r, 0, W); t = Math.Clamp(t, 0, H); b = Math.Clamp(b, 0, H); int step = Math.Max(1, (int)Math.Sqrt((r - l) * (double)(b - t) / 260000)), cw = (r - l + step - 1) / step, ch = (b - t + step - 1) / step; if (cw < 1 || ch < 1) return [];
        var id = new int[cw * ch]; var up = new List<int> { 0 }; int Root(int i) { while (up[i] != i) i = up[i] = up[up[i]]; return i; }
        for (int y = 0; y < ch; y++) for (int x = 0; x < cw; x++)
            {
                if (!hit(l + x * step, t + y * step)) continue; int a = x > 0 ? id[y * cw + x - 1] : 0, c = y > 0 ? id[(y - 1) * cw + x] : 0;
                if (a == 0 && c == 0) { up.Add(up.Count); id[y * cw + x] = up.Count - 1; } else if (a != 0 && c != 0) { int p = Root(a), q = Root(c); if (p != q) up[Math.Max(p, q)] = Math.Min(p, q); id[y * cw + x] = Math.Min(p, q); } else id[y * cw + x] = a + c;
            }
        var g = new Dictionary<int, (long sx, long sy, int n, int l, int t, int r, int b, long cr, long cg, long cb)>();
        for (int y = 0; y < ch; y++) for (int x = 0; x < cw; x++)
            {
                int i = id[y * cw + x]; if (i == 0) continue; i = Root(i); uint c = this[l + x * step, t + y * step];
                if (!g.TryGetValue(i, out var v)) v = (0, 0, 0, x, y, x, y, 0, 0, 0);
                g[i] = (v.sx + x, v.sy + y, v.n + 1, Math.Min(v.l, x), Math.Min(v.t, y), Math.Max(v.r, x), Math.Max(v.b, y), v.cr + (c >> 16 & 255), v.cg + (c >> 8 & 255), v.cb + (c & 255));
            }
        return g.Values.Where(v => v.n * step * step >= min).OrderByDescending(v => v.n).Take(200).Select(v => new Blob(l + (v.sx / (double)v.n + .5) * step, t + (v.sy / (double)v.n + .5) * step, (v.r - v.l + 1) * step, (v.b - v.t + 1) * step, v.n * step * step, (uint)(v.cr / v.n << 16 | v.cg / v.n << 8 | v.cb / v.n), l + v.l * step, t + v.t * step)).ToList();
    }

    /// <summary>The largest blank rectangle: where there is room to draw.</summary>
    public Native.RECT Blank()
    {
        const int c = 8; int cw = W / c, ch = H / c; var cell = new uint[cw * ch]; var count = new Dictionary<uint, int>();
        for (int y = 0; y < ch; y++) for (int x = 0; x < cw; x++)
            {
                uint a = this[x * c, y * c]; bool flat = true; for (int j = 0; j < c && flat; j++) for (int i = 0; i < c; i++) if (Far(this[x * c + i, y * c + j], a) > 5) { flat = false; break; }
                cell[y * cw + x] = flat ? a | 0xFF000000 : 0; if (flat) count[a] = count.GetValueOrDefault(a) + 1;
            }
        Native.RECT best = default; double score = 0;
        foreach (var (color, _) in count.OrderByDescending(k => k.Value).Take(4))
        {
            var h = new int[cw + 1];
            for (int y = 0; y < ch; y++)
            {
                for (int x = 0; x < cw; x++) h[x] = (cell[y * cw + x] & 0xFF000000) != 0 && Far(cell[y * cw + x], color) <= 5 ? h[x] + 1 : 0;
                var s = new Stack<int>();
                for (int x = 0; x <= cw; x++) { while (s.Count > 0 && h[s.Peek()] >= h[x]) { int top = h[s.Pop()], left = s.Count > 0 ? s.Peek() + 1 : 0; double light = 1 + (color >> 8 & 255) / 255.0, sc = (double)top * (x - left) * light; if (sc > score && top > 6 && x - left > 6) { score = sc; best = new() { L = left * c, T = (y - top + 1) * c, R = x * c, B = (y + 1) * c }; } } s.Push(x); }
            }
        }
        return best;
    }
    /// <summary>Paints over places that must not appear in a picture.</summary>
    public void Hide(IEnumerable<Native.RECT> spots) { foreach (var r in spots) for (int y = Math.Max(0, r.T - Area.T - 2); y < Math.Min(H, r.B - Area.T + 2); y++) for (int x = Math.Max(0, r.L - Area.L - 2); x < Math.Min(W, r.R - Area.L + 2); x++) px[y * W + x] = 0x202020; }
    public byte[] Jpeg(int side = 1100)
    {
        using var full = new System.Drawing.Bitmap(W, H, W * 4, System.Drawing.Imaging.PixelFormat.Format32bppRgb, (IntPtr)px); double k = Math.Min(1, (double)side / Math.Max(W, H));
        using var small = new System.Drawing.Bitmap(full, Math.Max(1, (int)(W * k)), Math.Max(1, (int)(H * k))); using var ms = new System.IO.MemoryStream();
        using var ep = new System.Drawing.Imaging.EncoderParameters(1) { Param = { [0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 78L) } };
        small.Save(ms, System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg"), ep); return ms.ToArray();
    }
    public uint[] Pixels() { var a = new uint[W * H]; new ReadOnlySpan<uint>(px, W * H).CopyTo(a); return a; }
    /// <summary>The same picture at another size, averaged when smaller and smooth when larger.</summary>
    public static uint[] Scale(uint[] p, int w, int h, int tw, int th)
    {
        if (w == tw && h == th) return p; var to = new uint[tw * th];
        fixed (uint* a = p) fixed (uint* b = to)
        {
            using var s = new System.Drawing.Bitmap(w, h, w * 4, System.Drawing.Imaging.PixelFormat.Format32bppRgb, (IntPtr)a); using var d = new System.Drawing.Bitmap(tw, th, tw * 4, System.Drawing.Imaging.PixelFormat.Format32bppRgb, (IntPtr)b);
            using var g = System.Drawing.Graphics.FromImage(d); g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality; using var ia = new System.Drawing.Imaging.ImageAttributes(); ia.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
            g.DrawImage(s, new System.Drawing.Rectangle(0, 0, tw, th), 0, 0, w, h, System.Drawing.GraphicsUnit.Pixel, ia);
        }
        return to;
    }
    public void Dispose() { SelectObject(mem, old); DeleteObject(bmp); DeleteDC(mem); ReleaseDC(0, screen); }
}
