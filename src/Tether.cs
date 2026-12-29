using System.Text.RegularExpressions;

namespace Glide;

/// <summary>The page or window something was pointed at in, and the control itself when there is one.</summary>
sealed record Spot(IntPtr Hwnd, string Title, Node? Bar, string Url, Node? El);

/// <summary>
/// Keeps a frame or arrow tied to what it points at. It goes away when the person leaves that page or window, clicks the thing, or enough time has passed,
/// and it moves along when the page scrolls or the window moves.
/// </summary>
sealed class Tether(Eyes eyes, Action<Action> post, Action<Native.RECT?[], bool> draw, Action hide, Action drop)
{
    sealed class Item { public Node? El; public Native.RECT First, R; public bool Seen = true; public long LostAt, Sought; }
    readonly object gate = new(); List<Item> items = []; Spot? spot; Native.RECT window; int version, clicks, scrolls; long until; bool keep;

    /// <summary>Starts a new set of marks, or adds to the one on screen. Returns true when it started a new one.</summary>
    public bool Add(Spot s, Native.RECT r, bool fresh, double seconds, bool stay = false)
    {
        lock (gate)
        {
            bool start = fresh || spot == null || spot.Hwnd != s.Hwnd || spot.Url != s.Url;
            if (start) { items = []; spot = s with { Title = Native.Title(s.Hwnd) }; window = Native.Bounds(s.Hwnd); version++; keep = stay; clicks = Native.UserClicks; scrolls = Native.UserScrolls; }
            items = [.. items, new Item { El = s.El, First = r, R = r }]; until = Environment.TickCount64 + (long)(seconds * 1000);
            if (start) { int v = version; Task.Run(() => Follow(v)); }
            return start;
        }
    }
    /// <summary>While Glide waits for the person to do a step, its arrow waits too.</summary>
    public void Linger(double seconds) { lock (gate) until = Math.Max(until, Environment.TickCount64 + (long)(seconds * 1000)); }
    public void Stop() { lock (gate) { version++; spot = null; items = []; } }

    /// <summary>Screen changes only happen while these marks are still the current ones.</summary>
    void Show(int v, Action a) => post(() => { if (v == Volatile.Read(ref version)) a(); });
    void End(int v) => post(() => { lock (gate) { if (v != version) return; version++; spot = null; items = []; } drop(); });

    async Task Follow(int v)
    {
        int away = 0; bool shown = true; Native.RECT?[] last = [], drawn = [];
        while (true)
        {
            await Task.Delay(80); Spot s; List<Item> l; long end; lock (gate) { if (v != version || spot == null) return; s = spot; l = items; end = until; }
            if (!Native.IsWindow(s.Hwnd) || !keep && Environment.TickCount64 > end) { End(v); return; }
            if (!Here(s)) { if (++away < 2) continue; if (!keep) { End(v); return; } if (shown) { shown = false; Show(v, hide); } continue; }
            away = 0; var win = Native.Bounds(s.Hwnd); int cl = Native.UserClicks;
            if (!keep && cl != clicks) { clicks = cl; var c = Native.LastClick; if (l.Any(i => i.Seen && c.X >= i.R.L - 4 && c.X <= i.R.R + 4 && c.Y >= i.R.T - 4 && c.Y <= i.R.B + 4)) { End(v); return; } }
            // A spot in a picture has no control to follow, so once the page scrolls nobody knows where it went.
            if (!keep && l.Any(i => i.El == null) && (Native.UserScrolls != scrolls || win.W != window.W || win.H != window.H)) { End(v); return; }
            foreach (var i in l) Find(i, s, win);
            if (!keep && l.All(i => i.LostAt != 0 && Environment.TickCount64 - i.LostAt > 900)) { End(v); return; }
            var now = l.Select(i => i.Seen ? i.R : (Native.RECT?)null).ToArray(); if (drawn.Length != now.Length) { drawn = l.Select((i, n) => n < drawn.Length ? drawn[n] : (Native.RECT?)i.First).ToArray(); last = drawn; }
            if (!Same(now, drawn)) { if (shown) { shown = false; Show(v, hide); } if (Same(now, last) && now.Any(r => r != null)) { drawn = now; shown = true; Show(v, () => draw(now, true)); } }
            else if (!shown) { shown = true; Show(v, () => draw(now, true)); }
            last = now;
        }
    }
    static bool Same(Native.RECT?[] a, Native.RECT?[] b) => a.Length == b.Length && a.Zip(b).All(p => p.First is { } x ? p.Second is { } y && Math.Abs(x.L - y.L) < 3 && Math.Abs(x.T - y.T) < 3 && Math.Abs(x.R - y.R) < 3 && Math.Abs(x.B - y.B) < 3 : p.Second == null);

    void Find(Item i, Spot s, Native.RECT win)
    {
        if (i.El == null) { i.R = new() { L = i.First.L + win.L - window.L, T = i.First.T + win.T - window.T, R = i.First.R + win.L - window.L, B = i.First.B + win.T - window.T }; return; }
        var f = eyes.Refresh(i.El); long now = Environment.TickCount64;
        if (f == null || f.R.W < 1 || f.R.H < 1)
        {
            // Pages often rebuild a control in place. Look for the same one before giving up on it.
            if (i.LostAt == 0) i.LostAt = now; f = null;
            if (now - i.Sought > 300) { i.Sought = now; f = eyes.Look(s.Hwnd).Nodes.Where(n => n.Role == i.El.Role && n.Name == i.El.Name && !n.Off).MinBy(n => Math.Abs(n.R.L - i.R.L) + Math.Abs(n.R.T - i.R.T)); if (f != null) i.El = f; }
            if (f == null) { i.Seen = false; return; }
        }
        i.LostAt = 0; i.R = f.R; var (x, y) = f.Center; i.Seen = x > win.L && x < win.R && y > win.T && y < win.B && !eyes.Offscreen(f);
    }

    /// <summary>Is the person still on the page or window this belongs to?</summary>
    bool Here(Spot s)
    {
        if (!Native.IsWindowVisible(s.Hwnd) || Native.Cloaked(s.Hwnd) || Native.Small(s.Hwnd)) return false;
        var front = Native.GetForegroundWindow();
        if (front != 0 && front != s.Hwnd && Native.Pid(front) != Native.Me && Native.GetAncestor(front, 3) != Native.GetAncestor(s.Hwnd, 3) && Native.Class(front) is not ("Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "#32768")) return false;
        // The address decides for web pages, because titles there blink and count. Everything else goes by its title.
        if (s.Url != "" && s.Bar != null && eyes.Refresh(s.Bar) is { } bar) return bar.Focused || bar.Value == "" || Page(bar.Value) == Page(s.Url);
        return Name(Native.Title(s.Hwnd)) == Name(s.Title);
    }
    static string Page(string url) { url = Regex.Replace(url, @"^https?://(www\.)?|^www\.", ""); int h = url.IndexOf('#'); return (h >= 0 && !url[h..].StartsWith("#/") ? url[..h] : url).TrimEnd('/'); }
    static string Name(string title) => Regex.Replace(title, @"[\W\d_]+", "");
}

/// <summary>Tests only: says when a mark would be drawn, hidden or removed.</summary>
sealed class Tells : IStage
{
    readonly Tether tether; readonly System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew(); public bool Gone; public (int X, int Y) At;
    public Tells(Eyes e) => tether = new(e, a => a(), (r, _) => Say("moved " + string.Join(' ', r.Select(x => x is { } q ? $"{q.L},{q.T}" : "-"))), () => Say("hidden"), () => { Say("removed"); Gone = true; });
    void Say(string s) => Console.WriteLine($"[mark {sw.ElapsedMilliseconds}] {s}");
    public void Point(Native.RECT r, string text, int number, bool frame, Spot at) { At = r.Center; tether.Add(at, r, number == 1, 30); Say($"shown {r.L},{r.T}"); }
}
