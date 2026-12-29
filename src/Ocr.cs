using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Glide;

/// <summary>Reads text from pixels with the recogniser built into Windows. Runs on this PC, for games, canvases and anything that hides its text.</summary>
static class Ocr
{
    static readonly Lazy<OcrEngine?> engine = new(() => { try { return OcrEngine.TryCreateFromUserProfileLanguages() ?? OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en")); } catch (Exception e) when (e is System.Runtime.InteropServices.COMException or ArgumentException or TypeInitializationException) { return null; } });
    public readonly record struct Line(string Text, double X, double Y, double W, double H);
    /// <summary>The recogniser cannot read one letter or digit on its own. Shown four times in a row, it can.</summary>
    public static string Short(Frame f, int l, int t, int r, int b)
    {
        if (engine.Value is not { } o) return ""; l = Math.Clamp(l, 0, f.W); r = Math.Clamp(r, 0, f.W); t = Math.Clamp(t, 0, f.H); b = Math.Clamp(b, 0, f.H); if (r - l < 10 || b - t < 10) return ""; var bg = f.Ground(l, t, r, b);
        int x0 = r, x1 = l, y0 = b, y1 = t; for (int y = t; y < b; y++) for (int x = l; x < r; x++) if (Frame.Far(f[x, y], bg) > 70) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
        int w = x1 - x0 + 1, h = y1 - y0 + 1; if (w < 3 || h < 8 || w > h * 2.6 || h > 400) return ""; double k = 48.0 / h; int gap = 9, gw = Math.Max(4, (int)(w * k)), W = (gw + gap) * 4 + 60, H = 108; var px = new byte[W * H * 4]; Array.Fill(px, (byte)255);
        for (int n = 0; n < 4; n++) for (int y = 0; y < 48; y++) for (int x = 0; x < gw; x++) { byte v = (byte)(255 - Math.Min(255, Frame.Far(f[x0 + (int)(x / k), y0 + (int)(y / k)], bg) * 2)); int at = ((y + 30) * W + 30 + n * (gw + gap) + x) * 4; px[at] = px[at + 1] = px[at + 2] = v; }
        using var bmp = SoftwareBitmap.CreateCopyFromBuffer(px.AsBuffer(), BitmapPixelFormat.Bgra8, W, H, BitmapAlphaMode.Ignore); var s = o.RecognizeAsync(bmp).AsTask().GetAwaiter().GetResult().Text.Replace(" ", "");
        if (s.Length == 0 || s.Length % 4 != 0) return s.Length is 3 or 5 && s.Distinct().Count() == 1 ? s[..1] : ""; int q = s.Length / 4; return Enumerable.Range(1, 3).All(i => s.Substring(i * q, q) == s[..q]) ? s[..q] : "";
    }
    public static List<Line> Read(Frame f, int l, int t, int r, int b)
    {
        if (engine.Value is not { } o) return []; l = Math.Clamp(l, 0, f.W); r = Math.Clamp(r, 0, f.W); t = Math.Clamp(t, 0, f.H); b = Math.Clamp(b, 0, f.H); int w = r - l, h = b - t; if (w < 8 || h < 8) return [];
        // Small areas are doubled: the recogniser does best with letters of 20 pixels or more, and needs at least 40 pixels of picture.
        int k = Math.Max(w, h) < 1100 ? 2 : 1; int pad = 16, W = w * k + pad * 2, H = h * k + pad * 2; if (W > OcrEngine.MaxImageDimension || H > OcrEngine.MaxImageDimension) return [];
        var bytes = new byte[W * H * 4]; var bg = f[l, t]; for (int i = 0; i < W * H; i++) { bytes[i * 4] = (byte)bg; bytes[i * 4 + 1] = (byte)(bg >> 8); bytes[i * 4 + 2] = (byte)(bg >> 16); bytes[i * 4 + 3] = 255; }
        for (int y = 0; y < h * k; y++) for (int x = 0; x < w * k; x++) { var c = f[l + x / k, t + y / k]; int at = ((y + pad) * W + x + pad) * 4; bytes[at] = (byte)c; bytes[at + 1] = (byte)(c >> 8); bytes[at + 2] = (byte)(c >> 16); }
        using var bmp = SoftwareBitmap.CreateCopyFromBuffer(bytes.AsBuffer(), BitmapPixelFormat.Bgra8, W, H, BitmapAlphaMode.Ignore); var res = o.RecognizeAsync(bmp).AsTask().GetAwaiter().GetResult(); var lines = new List<Line>();
        foreach (var n in res.Lines) { double x0 = n.Words.Min(q => q.BoundingRect.Left), y0 = n.Words.Min(q => q.BoundingRect.Top), x1 = n.Words.Max(q => q.BoundingRect.Right), y1 = n.Words.Max(q => q.BoundingRect.Bottom); lines.Add(new(n.Text, l + ((x0 + x1) / 2 - pad) / k, t + ((y0 + y1) / 2 - pad) / k, (x1 - x0) / k, (y1 - y0) / k)); }
        return lines.OrderBy(q => q.Y).ToList();
    }
}
