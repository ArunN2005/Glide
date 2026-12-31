using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Glide;

/// <summary>Browser tabs and window layout: several tabs at once, side by side, switching and closing.</summary>
sealed partial class Hands
{
    const int Most = 20; bool light;
    /// <summary>Instant commands need no look at the page afterwards; the model always does.</summary>
    Snap Seen(IntPtr h) => light ? eyes.Sketch() : eyes.Look(h);
    static bool IsAddress(string s) => Regex.IsMatch(s, @"^(https?://\S+|localhost(:\d+)?(/\S*)?|[\w-]+(\.[\w-]+)+(:\d+)?([/?#]\S*)?)$", RegexOptions.IgnoreCase);
    static string Full(string s) => Regex.IsMatch(s, @"^https?://", RegexOptions.IgnoreCase) ? s : (Regex.IsMatch(s, @"^(localhost|127\.)") ? "http://" : "https://") + s;

    List<Node> Strip(IntPtr h) => eyes.Tabs(h);
    static Node? Shown(List<Node> tabs) => tabs.FirstOrDefault(t => t.State.Contains("[selected]"));
    bool IsWeb(IntPtr h) => Eyes.IsBrowser(Native.App(h)) && eyes.Allowed(h);

    /// <summary>A browser in front: the one in use, else one already open, else a fresh one. Fresh means it starts with one empty tab.</summary>
    async Task<(IntPtr H, bool Fresh)> Browser(CancellationToken ct, HashSet<IntPtr>? except = null)
    {
        var h = Native.GetForegroundWindow(); if (Native.Pid(h) == Native.Me) h = Now.Hwnd; bool Fits(IntPtr w) => IsWeb(w) && except?.Contains(w) != true;
        if (!Fits(h)) h = Windows().FirstOrDefault(Fits);
        if (h != default) { if (!Native.Activate(h)) throw No("Windows refused to bring the browser forward"); await Task.Delay(60, ct); return (h, false); }
        if (eyes.Scope != null && !Windows().Any(IsWeb)) throw No("no browser inside the test scope");
        return (await NewWindow(Windows().FirstOrDefault(IsWeb), ct), true);
    }
    async Task<IntPtr> NewWindow(IntPtr from, CancellationToken ct)
    {
        var had = Windows().ToHashSet(); if (from != default && Native.Activate(from)) { await Task.Delay(50, ct); Native.Combo(0x11, 0x4E); } else apps.Browse("", Apps.Usual());
        var sw = Stopwatch.StartNew(); IntPtr w = default; while (sw.ElapsedMilliseconds < 9000 && w == default) { await Task.Delay(50, ct); w = Windows().FirstOrDefault(x => !had.Contains(x) && Eyes.IsBrowser(Native.App(x))); }
        if (w == default) throw No("the browser did not open a new window"); Native.Activate(w); await Task.Delay(120, ct); return w;
    }
    /// <summary>Types an address into the tab in front and goes there, without waiting for the page.</summary>
    async Task Visit(IntPtr h, string url, CancellationToken ct)
    {
        if (!Uri.TryCreate(Full(url), UriKind.Absolute, out var u) || u.UserInfo != "" || u.Scheme is not ("http" or "https")) throw No($"\"{url}\" is not a web address");
        Native.Combo(0x11, 0x4C); Node? f = null; for (int i = 0; i < 60; i++) { f = eyes.Focused(); if (f is { Editable: true } && f.R.T - Native.Bounds(h).T < 170 * Math.Max(1, Native.Scale(f.R.L, f.R.T))) break; f = null; await Task.Delay(20, ct); }
        if (f == null || Native.GetForegroundWindow() != h) throw No("the address bar did not take focus");
        Native.Combo(0x11, 0x41); if (!await Native.Text(u.AbsoluteUri, false, false, ct)) throw No("another window came in front"); Native.Combo(0x2E); await Task.Delay(25, ct); Native.Combo(0x0D); await Task.Delay(120, ct);
    }
    async Task Extra(IntPtr h, CancellationToken ct)
    {
        int n = Strip(h).Count; if (Native.GetForegroundWindow() != h) throw No("another window came in front"); Native.Combo(0x11, 0x54);
        var sw = Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < 1500 && Strip(h).Count <= n) await Task.Delay(15, ct);
    }
    static bool Empty(IntPtr h) => Regex.IsMatch(Native.Title(h), @"^(new tab|untitled|about:blank|start page|speed dial|neuer tab|nueva pestaña|nouvel onglet|nuova scheda|nova guia|novo separador|नया टैब|新しいタブ|新标签页|新分頁|새 탭)(?!\p{L})", RegexOptions.IgnoreCase);

    /// <summary>"tabs 4", "tabs a.com b.com" or "tabs 3 a.com".</summary>
    async Task<string> OpenTabs(string arg, CancellationToken ct)
    {
        var words = arg.Split([' ', ',', '|'], StringSplitOptions.RemoveEmptyEntries).ToList(); int count = 0; if (words.Count > 0 && int.TryParse(words[0], out count)) words.RemoveAt(0);
        if (words.FirstOrDefault(w => !IsAddress(w)) is { } odd) throw No($"\"{odd}\" is not a web address. Give a number, addresses such as youtube.com, or both");
        var pages = words.Count == 0 ? Enumerable.Repeat("", count).ToList() : count > 1 ? Enumerable.Range(0, Math.Max(count, words.Count)).Select(i => words.Count == 1 ? words[0] : i < words.Count ? words[i] : "").ToList() : words;
        if (pages.Count < 1) throw No("say how many tabs"); if (pages.Count > Most) throw No($"that is {pages.Count} tabs. Glide opens at most {Most} at once; tell the user");
        stage.Status($"Opening {pages.Count} tab{(pages.Count > 1 ? "s" : "")}"); var (h, fresh) = await Browser(ct); int before = Strip(h).Count, wanted = 0;
        for (int i = 0; i < pages.Count; i++)
        {
            ct.ThrowIfCancellationRequested(); if (Interrupt() != null) return "stopped part way: the user has a new instruction";
            // A brand new window already has its first empty tab, and an empty tab in front is the place for a page.
            if (!(i == 0 && (fresh || pages[0] != "" && Empty(h)))) { await Extra(h, ct); wanted++; } if (pages[i] != "") await Visit(h, pages[i], ct);
        }
        int now = Strip(h).Count; Now = Seen(h); work = h;
        if (now < before + wanted && now < 30) throw No($"only {now - before} of {wanted} new tabs appeared");
        if (pages[^1] != "") await Settle(Now, 1200, ct); Confirmed = true; return $"ok, opened {pages.Count}, the window now has {now} tabs";
    }

    /// <summary>Finds tabs by number, name, "this", "last", "next", "previous".</summary>
    static List<Node> Which(List<Node> tabs, string arg)
    {
        arg = arg.Trim().Trim('"', '“', '”').Trim(); if (tabs.Count == 0) return []; int at = Math.Max(0, tabs.FindIndex(t => t.State.Contains("[selected]")));
        if (int.TryParse(Regex.Match(arg, @"^(?:tab )?#?(\d+)$").Groups[1].Value, out var n)) return n >= 1 && n <= tabs.Count ? [tabs[n - 1]] : [];
        return arg.ToLowerInvariant() switch
        {
            "" or "this" or "current" => [tabs[at]], "first" => [tabs[0]], "last" => [tabs[^1]], "next" => [tabs[(at + 1) % tabs.Count]], "previous" or "prev" => [tabs[(at + tabs.Count - 1) % tabs.Count]],
            _ => tabs.Where(t => t.Name.Contains(arg, StringComparison.OrdinalIgnoreCase)).ToList(),
        };
    }
    async Task Select(IntPtr h, Node tab, CancellationToken ct)
    {
        if (!eyes.Pattern(tab, "invoke")) { var (x, y) = tab.Center; if (!eyes.Hits(tab, x, y)) throw No("that tab is covered"); Native.Mouse(x, y); }
        for (int i = 0; i < 30 && Shown(Strip(h))?.Key != tab.Key; i++) await Task.Delay(25, ct);
    }
    async Task<string> ToTab(string arg, CancellationToken ct)
    {
        var (h, _) = await Browser(ct); var tabs = Strip(h); var hit = Which(tabs, arg);
        if (hit.Count == 0 && !Regex.IsMatch(arg, @"^\d+$"))
        {
            // Perhaps in another window, for example the one next to this. "youtube.com" also finds a tab called YouTube.
            var name = Regex.Replace(arg.Trim().Trim('"', '“', '”'), @"^(https?://)?(www\.)?([\w-]+)\.(com|org|net|io|in|co|tv|ai)\b.*$", "$3", RegexOptions.IgnoreCase); hit = Which(tabs, name);
            foreach (var w in Windows().Where(w => w != h && IsWeb(w))) { if (hit.Count > 0) break; var there = Strip(w); hit = Which(there, name); if (hit.Count > 0) { if (!Native.Activate(w)) throw No("Windows refused to bring that window forward"); await Task.Delay(60, ct); h = w; tabs = there; } }
        }
        if (hit.Count == 0) throw No($"no tab matches \"{arg}\". Open tabs: " + string.Join(", ", tabs.Select((t, i) => $"{i + 1} {Eyes.Clip(t.Name, 30)}")));
        if (hit.Count > 1 && Shown(hit) == null) throw No($"{hit.Count} tabs match: " + string.Join(", ", hit.Select(t => $"{tabs.IndexOf(t) + 1} {Eyes.Clip(t.Name, 40)}")));
        var to = hit.Count == 1 ? hit[0] : Shown(hit)!; await Select(h, to, ct); Now = Seen(h); work = h; Confirmed = true; return $"ok, on tab {tabs.IndexOf(to) + 1} of {tabs.Count}: {Eyes.Clip(to.Name, 60)}";
    }
    async Task<string> CloseTabs(string arg, CancellationToken ct)
    {
        var (h, _) = await Browser(ct); var tabs = Strip(h); if (tabs.Count == 0) throw No("no tabs found in this window"); var stay = Shown(tabs); var what = arg.Trim().ToLowerInvariant(); List<Node> go;
        if (what is "others" or "other" or "all others") go = tabs.Where(t => t != stay).ToList();
        else if (Regex.IsMatch(what, @"^last \d+$")) go = tabs.TakeLast(int.Parse(what[5..])).ToList();
        else go = Regex.Split(arg, @"\s*\|\s*").SelectMany(a => Which(tabs, a)).Distinct().ToList();
        if (go.Count > 1 && what.StartsWith('"') && !what.Contains('|') && !Regex.IsMatch(Goal, @"\b(tabs|all|every|each|both)\b", RegexOptions.IgnoreCase)) throw No($"{go.Count} tabs match: " + string.Join(", ", go.Select(t => $"{tabs.IndexOf(t) + 1} {Eyes.Clip(t.Name, 40)}")));
        if (go.Count == 0) throw No($"no tab matches \"{arg}\". Open tabs: " + string.Join(", ", tabs.Select((t, i) => $"{i + 1} {Eyes.Clip(t.Name, 30)}")));
        // Closing can lose something typed on a page, so closing many, or the whole window, is shown first. A page with unsaved text also asks by itself.
        bool told = Regex.IsMatch(Goal, @"\b(close|shut|get rid|clean ?up|kill|remove)\b", RegexOptions.IgnoreCase); var names = string.Join(", ", go.Take(4).Select(t => Eyes.Clip(t.Name, 28))) + (go.Count > 4 ? $" and {go.Count - 4} more" : "");
        if (!told || go.Count > 8 || go.Count == tabs.Count && tabs.Count > 1) await Cleared(Task.FromResult((Verdict.Ask, $"close {go.Count} tab{(go.Count > 1 ? "s" : "")}: {names}")), go[0].R, ct);
        int done = 0; foreach (var t in go)
        {
            if (Shown(Strip(h))?.Key != t.Key) await Select(h, t, ct); int n = Strip(h).Count; if (Native.GetForegroundWindow() != h || Shown(Strip(h))?.Key != t.Key) throw No("could not get to that tab, so nothing more was closed"); Native.Combo(0x11, 0x57);
            for (int i = 0; i < 40 && Native.IsWindow(h) && Strip(h).Count >= n; i++) await Task.Delay(25, ct); if (Native.IsWindow(h) && Strip(h).Count >= n) throw No($"closed {done}, then a page asked whether to leave. That choice belongs to the user"); done++;
        }
        if (stay != null && !go.Contains(stay) && Native.IsWindow(h)) await Select(h, stay, ct); await Task.Delay(80, ct); Now = Seen(default); work = Now.Hwnd; Confirmed = true; return $"ok, closed {done}: {names}";
    }

    /// <summary>Two to four things next to each other. Each part is an address, an app, "this", "new", or a tab by number or name.</summary>
    async Task<string> Arrange(string arg, bool stacked, CancellationToken ct)
    {
        var parts = arg.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim('"', '“', '”')).ToList(); if (parts.Count is < 2 or > 4) throw No("needs two to four parts with | between them, for example side youtube.com | wikipedia.org");
        stage.Status("Arranging windows"); var front = Native.GetForegroundWindow(); if (Native.Pid(front) == Native.Me) front = Now.Hwnd; 
        // Opened the app first and then said "this"? Then "this" is the window the user was on before it.
        var named = parts.Where(p => !IsAddress(p) && !IsNew(p)).Select(apps.Exact).OfType<AppEntry>().ToList(); if (named.Any(a => apps.IsWindowOf(a, front))) front = Windows().FirstOrDefault(w => w != front && Native.IsWork(w) && eyes.Allowed(w) && !named.Any(a => apps.IsWindowOf(a, w)), front);
        var spots = new IntPtr[parts.Count]; var used = new HashSet<IntPtr>();
        void Take(int i, IntPtr w) { spots[i] = w; used.Add(w); }
        for (int i = 0; i < parts.Count; i++) if (Regex.IsMatch(parts[i], "^(this|here|current|this (page|tab|window))$", RegexOptions.IgnoreCase)) { if (front == default || !eyes.Allowed(front) || !Native.IsWork(front) || used.Contains(front)) throw No("there is no window in front to arrange"); Take(i, front); }
        // Tabs that are already open: the first may stay where it is, the others get a window of their own.
        var strip = IsWeb(front) ? Strip(front) : []; var open = new List<(int I, Node T)>();
        for (int i = 0; i < parts.Count; i++)
        {
            if (spots[i] != default || IsAddress(parts[i]) || IsNew(parts[i])) continue; bool number = Regex.IsMatch(parts[i], @"^(tab )?#?\d+$|^(first|last|next|previous)( tab)?$", RegexOptions.IgnoreCase); if (!number && apps.Exact(parts[i]) != null) continue;
            var hit = Which(strip, Regex.Replace(parts[i], @" tab$", "", RegexOptions.IgnoreCase)); if (hit.Count == 1) open.Add((i, hit[0])); else if (number || hit.Count > 1) throw No(hit.Count > 1 ? $"{hit.Count} tabs match \"{parts[i]}\", use the number" : $"there is no {parts[i]}");
        }
        if (open.Select(o => o.T.Key).Distinct().Count() < open.Count) throw No("that is the same tab twice"); bool kept = used.Contains(front); Node? home = null;
        foreach (var (i, t) in open.OrderBy(o => o.T.State.Contains("[selected]") ? 0 : 1)) { if (!kept) { kept = true; home = t; Take(i, front); } else if (used.Contains(front) && spots.Contains(front) && t.State.Contains("[selected]")) throw No("that tab is already one of the parts"); else Take(i, await Detach(front, t, ct)); }
        if (home != null) { Native.Activate(front); await Select(front, home, ct); }
        for (int i = 0; i < parts.Count; i++)
        {
            if (spots[i] != default) continue; ct.ThrowIfCancellationRequested(); var p = parts[i]; bool page = IsAddress(p);
            if (page || IsNew(p))
            {
                // A window already showing that site is what the user means, not a second copy of it.
                if (page && Uri.TryCreate(Full(p), UriKind.Absolute, out var site) && site.AbsolutePath == "/" && Windows().FirstOrDefault(w => IsWeb(w) && w != front && !used.Contains(w) && Native.IsWork(w) && Same(eyes.Address(eyes.Look(w)), site.Host)) is var there && there != default) { Take(i, there); continue; }
                // The browser already on screen takes the first page in a new tab, further pages get new windows.
                var free = IsWeb(front) && !used.Contains(front) ? front : Windows().FirstOrDefault(w => IsWeb(w) && !used.Contains(w) && Native.IsWork(w) && !used.Any(IsWeb)); bool fresh = free == default; if (fresh) free = await NewWindow(Windows().FirstOrDefault(IsWeb), ct); else { if (!Native.Activate(free)) throw No("Windows refused to bring the browser forward"); await Task.Delay(60, ct); }
                if (!fresh && !Empty(free)) await Extra(free, ct); if (page) await Visit(free, p, ct); Take(i, free);
            }
            else
            {
                var a = apps.Match(p); var w = Windows().FirstOrDefault(x => !used.Contains(x) && Native.IsWork(x) && eyes.Allowed(x) && (a != null ? apps.IsWindowOf(a, x) : Native.Title(x).Contains(p, StringComparison.OrdinalIgnoreCase)));
                if (w == default) { if (a == null) throw No($"nothing called \"{p}\" is open or installed"); await Open(p, ct); w = Native.GetForegroundWindow(); if (used.Contains(w) || Native.Pid(w) == Native.Me) throw No($"{p} did not open a window of its own"); }
                if (Guard.OffLimits(Native.App(w))) throw No("that window is off limits"); Take(i, w);
            }
        }
        var room = System.Windows.Forms.Screen.FromHandle(spots[0]).WorkingArea; int n = spots.Length; var bad = new List<string>();
        Native.RECT Place(int i) { int cols = stacked ? 1 : n == 4 ? 2 : n, rows = stacked ? n : n == 4 ? 2 : 1, c = i % cols, r = i / cols; return new() { L = room.Left + room.Width * c / cols, T = room.Top + room.Height * r / rows, R = room.Left + room.Width * (c + 1) / cols, B = room.Top + room.Height * (r + 1) / rows }; }
        for (int i = n - 1; i >= 0; i--) { Native.Activate(spots[i]); var (w, to) = (spots[i], Place(i)); await Task.Run(() => Native.Fit(w, to), ct); }
        await Task.Delay(120, ct); for (int i = 0; i < n; i++) { var b = Native.Bounds(spots[i]); var want = Place(i); if (Math.Abs(b.L - want.L) + Math.Abs(b.T - want.T) + Math.Abs(b.R - want.R) + Math.Abs(b.B - want.B) > 60) bad.Add(parts[i]); }
        Now = Seen(spots[0]); work = spots[0]; Confirmed = true; return "ok, " + (stacked ? "one above the other: " : "side by side: ") + string.Join(" | ", parts) + (bad.Count > 0 ? $". Note: {string.Join(", ", bad)} cannot get that small, so the windows overlap a little" : "") + $". The first one is in front; to work in another use tab \"NAME\" or switch";
    }
    static bool Same(string url, string host) { static string Bare(string h) => h.StartsWith("www.") ? h[4..] : h; return url != "" && Bare(Sensitive.Host(url)) == Bare(host.ToLowerInvariant()); }
    static bool IsNew(string p) => Regex.IsMatch(p, "^(new|blank|empty)( tab| window| page)?$", RegexOptions.IgnoreCase);

    /// <summary>Moves a tab into its own window through the tab's own menu, so the page keeps its place and anything typed.</summary>
    async Task<IntPtr> Detach(IntPtr h, Node tab, CancellationToken ct)
    {
        if (Strip(h).Count < 2) return h; Native.Activate(h); var had = Windows().ToHashSet(); await Select(h, tab, ct); tab = Strip(h).FirstOrDefault(t => t.Key == tab.Key) ?? throw No("that tab is gone");
        IntPtr New() => Windows().FirstOrDefault(x => !had.Contains(x) && Eyes.IsBrowser(Native.App(x)) && Native.IsWork(x) && Native.Bounds(x).W > 300); var (x, y) = tab.Center; Native.Mouse(x, y, "right"); string at = "";
        for (int i = 0; i < 60; i++)
        {
            await Task.Delay(40, ct); if (New() is var w && w != default) { await Task.Delay(200, ct); return w; }
            var item = eyes.Look(h).Nodes.Where(n => n.Role == "menuitem" && n.Enabled && !n.Off).FirstOrDefault(n => Regex.IsMatch(n.Name, at == "" ? @"(?i)^move (this )?tab to (a )?(new|another) window|(neu|nuev|nouvel|nuov|nov)\p{L}* (fenster|ventana|fenêtre|finestra|janela)|(fenster|ventana|fenêtre|finestra|janela) (neu|nuev|nouvel|nuov|nov)|नई विंडो" : @"(?i)^(new window|neues fenster|nueva ventana|ventana nueva|nouvelle fenêtre|nuova finestra|nova janela|नई विंडो)")); if (item == null) continue;
            if (at == item.Name) continue; at = item.Name; if (!eyes.Pattern(item, "invoke")) { var (a, b) = item.Center; Native.Mouse(a, b); }
        }
        Native.Combo(0x1B); throw No("this browser has no way to move a tab into its own window");
    }
}
