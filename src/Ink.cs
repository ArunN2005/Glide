using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Glide;

/// <summary>What Glide shows on top of the screen: arrows that point, boxes, numbered steps and written replies. Clicks pass straight through, and it never appears in the pictures Glide takes.</summary>
sealed class Ink : Window
{
    readonly Canvas sheet = new(); IntPtr h; double k = 1; Native.RECT screen; readonly DispatcherTimer fade = new(); Border? card; bool loose; // loose: a reply that belongs to no place on the page
    public Brush Back = new SolidColorBrush(Color.FromArgb(242, 11, 12, 14)), Fore = Theme.Text;
    public Ink()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; Topmost = true; ShowInTaskbar = false; ShowActivated = false; IsHitTestVisible = false; Left = -9000; Top = 0; Width = Height = 10; FontFamily = Theme.Font; Content = sheet; UseLayoutRounding = true;
        SourceInitialized += (_, _) => { h = new WindowInteropHelper(this).Handle; Native.Ghost(h, true); Native.HideFromCapture(h); }; fade.Tick += (_, _) => { fade.Stop(); if (!loose || card == null) return; if (sheet.Children.Count == 1) Wipe(); else { sheet.Children.Remove(card); card = null; } };
    }
    void Cover(int x, int y)
    {
        var s = System.Windows.Forms.Screen.FromPoint(new(x, y)).Bounds; var r = new Native.RECT { L = s.Left, T = s.Top, R = s.Right, B = s.Bottom }; k = Native.Scale(x, y);
        if (!IsVisible) Show(); if (r.L != screen.L || r.T != screen.T || r.R != screen.R || r.B != screen.B || Width < 20) { if (sheet.Children.Count > 0 && Width > 20) { sheet.Children.Clear(); card = null; } screen = r; Native.SetWindowPos(h, -1, r.L, r.T, r.W, r.H, 0x0010); Width = r.W / k; Height = r.H / k; } else Native.SetWindowPos(h, -1, 0, 0, 0, 0, 0x0013);
        BeginAnimation(OpacityProperty, null); Opacity = 1;
    }
    double X(double px) => (px - screen.L) / k; double Y(double py) => (py - screen.T) / k;
    void Stay(double seconds) { fade.Stop(); fade.Interval = TimeSpan.FromSeconds(seconds); fade.Start(); }
    static void Pop(UIElement e, double delay = 0) { e.Opacity = 0; e.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)) { BeginTime = TimeSpan.FromMilliseconds(delay) }); }
    void Put(FrameworkElement e, double x, double y) { e.Measure(new(460, 600)); Canvas.SetLeft(e, Math.Clamp(x, 10, Math.Max(10, Width - e.DesiredSize.Width - 10))); Canvas.SetTop(e, Math.Clamp(y, 10, Math.Max(10, Height - e.DesiredSize.Height - 10))); sheet.Children.Add(e); }
    Border Tag(string text, double size, double max) => new() { Background = Back, CornerRadius = new(10), Padding = new(13, 8, 13, 9), MaxWidth = max, BorderBrush = Theme.Line, BorderThickness = new(1), Child = new TextBlock { Text = text, Foreground = Fore, FontSize = size, TextWrapping = TextWrapping.Wrap, LineHeight = size * 1.4 } };

    /// <summary>Points at one place: a frame around it, an arrow that nudges towards it, and a label.</summary>
    public void Point(Native.RECT r, string text, int number, bool frame = true, bool calm = false)
    {
        Cover(r.Center.X, r.Center.Y); const double pad = 6; double x = X(r.L) - pad, y = Y(r.T) - pad, w = r.W / k + pad * 2, t = r.H / k + pad * 2;
        if (frame) { var b = new Border { Width = w, Height = t, BorderBrush = Theme.Accent, BorderThickness = new(3), CornerRadius = new(Math.Min(10, Math.Min(w, t) / 2)) }; Canvas.SetLeft(b, x); Canvas.SetTop(b, y); sheet.Children.Add(b); if (!calm) Pop(b); }
        // The arrow comes from whichever side has the most room.
        const double len = 74; double left = x, right = Width - x - w, up = y, down = Height - y - t; double angle; Point tip;
        if (down >= 150 && down >= up * .5) { angle = -90; tip = new(x + w / 2, y + t + 5); } else if (up >= 150) { angle = 90; tip = new(x + w / 2, y - 5); } else if (left >= right) { angle = 0; tip = new(x - 5, y + t / 2); } else { angle = 180; tip = new(x + w + 5, y + t / 2); }
        var push = new TranslateTransform(); var arrow = new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0 L-24,-17 L-20,-6.5 Q-46,-9 -74,-1.5 L-74,1.5 Q-46,9 -20,6.5 L-24,17 Z"), Fill = Theme.Accent, Stroke = Brushes.White, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, RenderTransform = new TransformGroup { Children = { push, new RotateTransform(angle) } } };
        Canvas.SetLeft(arrow, tip.X); Canvas.SetTop(arrow, tip.Y); sheet.Children.Add(arrow); if (!calm) Pop(arrow, 60);
        if (!calm) push.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-14, 0, TimeSpan.FromMilliseconds(420)) { AutoReverse = true, RepeatBehavior = new(7), EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        var label = (number > 0 ? number + (text != "" ? "   " : "") : "") + text; if (label != "")
        {
            var g = Tag(label, 15, 330); g.Measure(new(330, 400)); var d = g.DesiredSize; const double gap = 8;
            var (lx, ly) = angle switch { -90 => (tip.X - d.Width / 2, tip.Y + len + gap), 90 => (tip.X - d.Width / 2, tip.Y - len - gap - d.Height), 0 => (tip.X - len - gap - d.Width, tip.Y - d.Height / 2), _ => (tip.X + len + gap, tip.Y - d.Height / 2) }; Put(g, lx, ly); if (!calm) Pop(g, 90);
        }
    }

    /// <summary>A written reply in a dark box, typed out quickly. Sits beside what it talks about, or just above Glide's bar.</summary>
    public void Card(string text, Native.RECT? near, Native.RECT bar, bool calm = false)
    {
        var at = near ?? bar; Cover(at.Center.X, at.Center.Y); if (card != null) sheet.Children.Remove(card); loose = near == null; fade.Stop();
        var t = new TextBlock { Foreground = Fore, FontSize = 17, LineHeight = 25, TextWrapping = TextWrapping.Wrap, Text = text }; var c = card = new Border { Background = Back, CornerRadius = new(16), Padding = new(20, 14, 20, 16), MaxWidth = near == null ? 580 : 420, BorderBrush = Theme.Line, BorderThickness = new(1), Child = t };
        c.Measure(new(near == null ? 580 : 420, Height * .7)); var d = c.DesiredSize; double x, y; c.Width = d.Width;
        if (near is { } n) { double r = X(n.R) + 16, l = X(n.L) - 16 - d.Width; x = r + d.Width < Width - 10 ? r : l > 10 ? l : X(n.Center.X) - d.Width / 2; y = r + d.Width < Width - 10 || l > 10 ? Y(n.Center.Y) - d.Height / 2 : Y(n.B) + 16 + d.Height < Height ? Y(n.B) + 16 : Y(n.T) - 16 - d.Height; }
        else { x = X(bar.Center.X) - d.Width / 2; y = Y(bar.T) - d.Height - 2; if (y < 10) y = Y(bar.B) + 6; }
        Put(c, x, y); if (calm) return; Pop(c);
        // About 400 characters a second: quick to read along with, never something to wait for. The box is sized for the full text first, so nothing jumps.
        c.Height = d.Height; t.Text = ""; var watch = System.Diagnostics.Stopwatch.StartNew(); var type = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
        type.Tick += (_, _) => { int now = Math.Min(text.Length, (int)(watch.Elapsed.TotalMilliseconds * .4) + 4); t.Text = text[..now]; if (now == text.Length || card != c) type.Stop(); }; type.Start();
        if (loose) Stay(Math.Clamp(6 + text.Length / 14.0, 8, 60));
    }
    public void Wipe()
    {
        fade.Stop(); if (!IsVisible || sheet.Children.Count == 0) return; var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)); a.Completed += (_, _) => { if (Opacity > .05) return; sheet.Children.Clear(); card = null; Hide(); }; BeginAnimation(OpacityProperty, a);
    }
    /// <summary>Takes away everything tied to the page. A reply above the bar stays its own time.</summary>
    public void Unmark() { for (int i = sheet.Children.Count - 1; i >= 0; i--) if (!(loose && sheet.Children[i] == card)) sheet.Children.RemoveAt(i); if (!loose) card = null; }
    public void Clear() { fade.Stop(); sheet.Children.Clear(); card = null; }
    public bool Speaking => IsVisible && card != null;
    public static Brush? Colour(string s) { if (s == "") return null; try { var c = (Color)ColorConverter.ConvertFromString(s); var b = new SolidColorBrush(c); b.Freeze(); return b; } catch (Exception e) when (e is FormatException or NotSupportedException or NullReferenceException) { return null; } }
}
