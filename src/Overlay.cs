using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Glide;

/// <summary>Glide's own pointer. A small window that is moved, not a full-screen layer, so it costs next to nothing even at 4K.</summary>
sealed class Pointer : Window
{
    const double Box = 72; readonly ScaleTransform tap = new(1, 1); readonly Ellipse ripple; IntPtr h; double x, y; bool shown;
    public double Speed = 1;
    public Pointer()
    {
        Width = Height = Box; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; Topmost = true; ShowInTaskbar = false; ShowActivated = false; IsHitTestVisible = false; Left = -500; Top = -500;
        ripple = new Ellipse { Width = 34, Height = 34, Stroke = Theme.Accent, StrokeThickness = 2.5, Opacity = 0, RenderTransformOrigin = new(.5, .5), RenderTransform = new ScaleTransform(.2, .2) };
        Canvas.SetLeft(ripple, Box / 2 - 17); Canvas.SetTop(ripple, Box / 2 - 17);
        // The tip sits exactly in the middle of the window, which is the point being clicked.
        var arrow = new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0 L21.5,8.6 Q23.2,9.4 21.4,10.3 L12.6,13.6 Q11.8,13.9 11.5,14.7 L8.2,23.4 Q7.4,25.2 6.5,23.4 L-0.9,1.2 Q-1.2,-0.4 0,0 Z"), Fill = Theme.Accent, Stroke = Brushes.White, StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round, RenderTransform = tap, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 9, ShadowDepth = 2, Opacity = .38, Direction = 270 } };
        Canvas.SetLeft(arrow, Box / 2); Canvas.SetTop(arrow, Box / 2);
        Content = new Canvas { Children = { ripple, arrow } };
        SourceInitialized += (_, _) => { h = new WindowInteropHelper(this).Handle; Native.Ghost(h, true); Native.HideFromCapture(h); };
        Opacity = 0;
    }
    void Place() { double k = Native.Scale((int)x, (int)y); int s = (int)(Box * k); Native.SetWindowPos(h, -1, (int)Math.Round(x - s / 2.0), (int)Math.Round(y - s / 2.0), 0, 0, 0x0001 | 0x0010 | 0x4000); }
    public async Task Travel(int tx, int ty)
    {
        if (!shown) { Native.GetCursorPos(out var p); x = p.X; y = p.Y; shown = true; Place(); await Dispatcher.InvokeAsync(() => BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(90)))); }
        double sx = x, sy = y, dist = Math.Sqrt((tx - sx) * (tx - sx) + (ty - sy) * (ty - sy));
        if (dist > 2 && Speed < 5)
            await Task.Run(() =>
            {
                // Minimum-jerk motion with a slight arc, the way a hand moves. One position per screen refresh.
                double ms = Math.Clamp(70 + dist * .085, 80, 210) / Speed, bow = Math.Min(26, dist * .045), nx = -(ty - sy) / dist, ny = (tx - sx) / dist; if (ny > 0) { nx = -nx; ny = -ny; }
                var sw = Stopwatch.StartNew();
                while (sw.Elapsed.TotalMilliseconds < ms) { double t = sw.Elapsed.TotalMilliseconds / ms, e = t * t * t * (10 - 15 * t + 6 * t * t), b = Math.Sin(e * Math.PI) * bow; x = sx + (tx - sx) * e + nx * b; y = sy + (ty - sy) * e + ny * b; Place(); if (Native.DwmFlush() != 0) Thread.Sleep(6); }
            });
        x = tx; y = ty; Place();
    }
    public void Press() => Dispatcher.InvokeAsync(() =>
    {
        var d = new DoubleAnimation(.8, 1, TimeSpan.FromMilliseconds(190)) { EasingFunction = new CubicEase() }; tap.BeginAnimation(ScaleTransform.ScaleXProperty, d); tap.BeginAnimation(ScaleTransform.ScaleYProperty, d);
        var g = new DoubleAnimation(.25, 1.5, TimeSpan.FromMilliseconds(300)) { EasingFunction = new CubicEase() }; ripple.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, g); ripple.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, g);
        ripple.BeginAnimation(OpacityProperty, new DoubleAnimation(.9, 0, TimeSpan.FromMilliseconds(300)));
    });
    public void Leave() { shown = false; Dispatcher.InvokeAsync(() => BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)))); }
}

/// <summary>Circles a control and labels it, for teaching and for approvals.</summary>
sealed class Marker : Window
{
    readonly Border ring = new() { BorderBrush = Theme.Accent, BorderThickness = new(3), CornerRadius = new(10) }; readonly TextBlock text = new() { Foreground = Theme.Text, FontSize = 14, TextWrapping = TextWrapping.Wrap, MaxWidth = 300 }; readonly Border tag; IntPtr h;
    public Marker()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; Topmost = true; ShowInTaskbar = false; ShowActivated = false; IsHitTestVisible = false; Left = -4000; FontFamily = Theme.Font;
        tag = new Border { Background = Theme.Ink, CornerRadius = new(8), Padding = new(12, 8, 12, 9), Child = text, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 8, 0, 0) };
        var p = new StackPanel { Children = { ring, tag } }; Content = p;
        SourceInitialized += (_, _) => { h = new WindowInteropHelper(this).Handle; Native.Ghost(h, true); Native.HideFromCapture(h); };
    }
    public void Mark(Native.RECT r, string label, bool calm = false)
    {
        double k = Native.Scale(r.L, r.T); const int pad = 7; ring.Width = r.W / k + pad * 2; ring.Height = r.H / k + pad * 2;
        text.Text = label; tag.Visibility = label == "" ? Visibility.Collapsed : Visibility.Visible; SizeToContent = SizeToContent.WidthAndHeight; Show();
        // Near the right or bottom edge the label hangs the other way, so it is never cut off.
        var area = System.Windows.Forms.Screen.FromRectangle(new(r.L, r.T, Math.Max(1, r.W), Math.Max(1, r.H))).WorkingArea; tag.Measure(new(320, 400)); double wide = tag.DesiredSize.Width, tall = tag.DesiredSize.Height;
        bool left = label != "" && r.L + wide * k > area.Right, above = label != "" && r.B + (tall + pad * 2) * k > area.Bottom; double spill = left ? Math.Max(0, wide - ring.Width) : 0;
        ring.HorizontalAlignment = tag.HorizontalAlignment = left ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        var p = (StackPanel)Content; p.Children.Clear(); tag.Margin = above ? new(0, 0, 0, 8) : new(0, 8, 0, 0); p.Children.Add(above ? tag : ring); p.Children.Add(above ? ring : tag);
        Native.SetWindowPos(h, -1, r.L - (int)((pad + spill) * k), r.T - (above ? (int)(tall * k) : 0) - (int)(pad * k), 0, 0, 0x0001 | 0x0010); BeginAnimation(OpacityProperty, new DoubleAnimation(calm ? 1 : 0, 1, TimeSpan.FromMilliseconds(140)));
    }
}

static class Theme
{
    static SolidColorBrush B(string c) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }
    public static readonly SolidColorBrush Ink = B("#1B1D20"), Raised = B("#2A2D31"), Hover = B("#373B40"), Line = B("#3A3E43"), Text = B("#F4F2ED"), Muted = B("#A9ACB0"), Accent = B("#F2692B"), OnAccent = B("#1B0D05");
    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI"), Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");
}
