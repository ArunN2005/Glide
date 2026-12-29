using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using UIAutomationClient;

namespace Glide;

/// <summary>One control on screen. Holds the live accessibility element, so acting on it never depends on guessed pixels.</summary>
sealed class Node
{
    public int Id; public string Role = "", Name = "", AutoId = "", Value = "", Key = "";
    public Native.RECT R; public bool Focused, Password, Editable, ReadOnly, Enabled = true, Interactive, Off;
    public string State = ""; public IUIAutomationElement El = null!; public IntPtr Hwnd;
    public (int X, int Y) Center => (R.L + R.W / 2, R.T + R.H / 2);
    string? line;
    public string Line => line ??= Render();
    string Render()
    {
        var b = new StringBuilder().Append(Id).Append(' ').Append(Role);
        if (Name != "") b.Append(" \"").Append(Name).Append('"'); else if (AutoId != "") b.Append(" #").Append(AutoId);
        if (Password) b.Append(" (password)"); else if (Value != "" && Value != Name) b.Append(" =\"").Append(Value).Append('"');
        if (State != "") b.Append(' ').Append(State);
        if (Focused) b.Append(" *focus"); if (!Enabled) b.Append(" (disabled)"); if (Off) b.Append(" ~");
        return b.ToString();
    }
}

sealed class Snap
{
    public IntPtr Hwnd; public string App = "", Title = ""; public List<Node> Nodes = []; public int Hidden, Folded; public double Ms; public bool Outside;
    /// <summary>Banking, government or password window. Its contents are never kept.</summary>
    public bool Secret;
    public string Header => Outside ? "window (outside the allowed test scope)" : Secret ? "window (private: a banking, government or password page. Glide cannot see or touch it. If the task needs it, ask the user to do that part. Otherwise use open, go, back or switch to leave it)" : $"window {App} \"{Eyes.Clip(Title, 90)}\"";
    /// <summary>Which controls exist, ignoring numbers, so a ticking clock or a progress bar does not look like a page that is still loading.</summary>
    public int Shape { get { var h = new HashCode(); foreach (var n in Nodes) if (n.Interactive) { h.Add(n.Role); foreach (var c in n.Name) if (!char.IsDigit(c)) h.Add(c); } return h.ToHashCode(); } }
    int hash; public int Hash { get { if (hash == 0) { var h = new HashCode(); h.Add(Title); foreach (var n in Nodes) h.Add(n.Line); hash = h.ToHashCode() | 1; } return hash; } }
    int gist; /// <summary>Everything the screen says apart from figures. A clock, a counter or a progress bar leaves it alone; a ticked box or a new line does not.</summary>
    public int Gist { get { if (gist == 0) { var h = new HashCode(); foreach (var c in Title) if (!char.IsDigit(c)) h.Add(c); foreach (var n in Nodes) foreach (var c in n.Line.Replace(" *focus", "")) if (!char.IsDigit(c)) h.Add(c); gist = h.ToHashCode() | 1; } return gist; } }
    int sight; /// <summary>What a person would see: everything but which control has the keyboard.</summary>
    public int Sight { get { if (sight == 0) { var h = new HashCode(); h.Add(Title); foreach (var n in Nodes) h.Add(n.Line.Replace(" *focus", "")); sight = h.ToHashCode() | 1; } return sight; } }
    public bool IsBlank => !Outside && !Secret && Eyes.IsBrowser(App) && !Nodes.Any(n => n.Role == "document");
    int layout; /// <summary>Where things are, as opposed to what they say.</summary>
    public int Layout { get { if (layout == 0) { var h = new HashCode(); foreach (var n in Nodes) if (!n.Off) { h.Add(n.R.L); h.Add(n.R.T); } layout = h.ToHashCode() | 1; } return layout; } }
    public bool Thin => !Outside && !Secret && Nodes.Count(n => n.Interactive && !n.Off) < 7;
    public Node? Focus => Nodes.LastOrDefault(n => n.Focused);
    public string Full() => Header + (IsBlank ? "\n(the page area is still blank: wait, or key f5 to reload)" : "") + "\n" + string.Join('\n', Nodes.Select(n => n.Line)) + (Folded > 0 ? $"\n({Folded} more tabs are open, use tab \"NAME\")" : "") + (Hidden > 0 ? $"\n({Hidden} more not listed, use find)" : "");
    /// <summary>Only what changed. Keeps every model turn small, which is what keeps it fast.</summary>
    public string Since(Snap? old)
    {
        if (old == null || old.Hwnd != Hwnd || old.Nodes.Count == 0) return Full();
        var before = new Dictionary<int, string>(); foreach (var n in old.Nodes) before[n.Id] = n.Line; var add = new List<string>();
        foreach (var n in Nodes) { if (!before.Remove(n.Id, out var l) || l != n.Line) add.Add(n.Line); }
        if (add.Count == 0 && before.Count == 0) return Header + "\n(no change)";
        if (add.Count > Nodes.Count * .7 || IsBlank) return Full();
        return Header + "\nchanged or new, everything else is as before:\n" + string.Join('\n', add) + (before.Count > 0 ? "\ngone: " + Ranges(before.Keys) : "");
    }
    static string Ranges(IEnumerable<int> ids)
    {
        var s = ids.Order().ToList(); var parts = new List<string>();
        for (int i = 0; i < s.Count;) { int j = i; while (j + 1 < s.Count && s[j + 1] == s[j] + 1) j++; parts.Add(i == j ? $"{s[i]}" : $"{s[i]}-{s[j]}"); i = j + 1; }
        return string.Join(' ', parts);
    }
}

sealed partial class Eyes
{
    readonly IUIAutomation uia = (IUIAutomation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("e22ad333-b25f-460c-83d0-0581107395c9"))!)!;
    readonly IUIAutomationCacheRequest cache, one; readonly IUIAutomationCondition visible, all; readonly HashSet<IntPtr> heavy = []; readonly Dictionary<IntPtr, int> slow = [];
    readonly Dictionary<string, int> ids = []; int nextId;
    /// <summary>When set, only windows whose title matches are ever read or captured. Used by the live tests.</summary>
    public Regex? Scope;
    const int MaxNodes = 240;

    static readonly int[] Props = [30000, 30003, 30005, 30008, 30009, 30010, 30011, 30013, 30019, 30022, 30001, 30045, 30046, 30086, 30070, 30079, 30043, 30031, 30028, 30101];
    static readonly Dictionary<int, string> Roles = new()
    {
        [50000] = "button", [50002] = "checkbox", [50003] = "combobox", [50004] = "edit", [50005] = "link", [50006] = "image", [50007] = "item", [50011] = "menuitem", [50013] = "radio",
        [50015] = "slider", [50016] = "spinner", [50018] = "tabs", [50019] = "tab", [50020] = "text", [50024] = "treeitem", [50025] = "custom", [50026] = "group", [50029] = "row", [50030] = "document", [50031] = "splitbutton", [50035] = "header",
    };
    static readonly HashSet<int> Always = [50000, 50002, 50003, 50004, 50005, 50007, 50011, 50013, 50015, 50016, 50019, 50024, 50029, 50031, 50035];

    public Eyes()
    {
        cache = uia.CreateCacheRequest(); one = uia.CreateCacheRequest();
        foreach (var p in Props) { cache.AddProperty(p); one.AddProperty(p); }
        all = uia.CreatePropertyCondition(30016, true);
        visible = uia.CreateAndCondition(uia.CreatePropertyCondition(30022, false), uia.CreatePropertyCondition(30016, true));
        if (uia is IUIAutomation2 u2) { u2.ConnectionTimeout = 1500; u2.TransactionTimeout = 2500; }
    }

    public static string Clip(string s, int n) { s = Spaces().Replace(s, " ").Trim(); return s.Length <= n ? s : s[..(n - 1)] + "…"; }
    [GeneratedRegex(@"[\s\u200b-\u200f\u202a-\u202e\u2066-\u2069\ufeff\ue000-\uf8ff]+")] private static partial Regex Spaces();
    [GeneratedRegex(@" - (Memory usage|Inactive tab|Audio playing|Part of group).*$")] private static partial Regex MemoryNote();
    public static bool IsBrowser(string app) => app is "msedge" or "chrome" or "firefox" or "brave" or "opera" or "vivaldi" or "arc";

    public bool Allowed(IntPtr h) => Scope == null || Scope.IsMatch(Native.Title(h)) || Scope.IsMatch(Native.App(h));

    /// <summary>The window the person is working in, never Glide's own bar.</summary>
    public static IntPtr Front()
    {
        var h = Native.GetForegroundWindow(); if (h != IntPtr.Zero && Native.Pid(h) != Native.Me) return h;
        return Native.TopWindows().FirstOrDefault(Native.IsWork);
    }

    /// <summary>Only which window is in front, without reading it.</summary>
    public Snap Sketch() { var h = Front(); var s = new Snap { Hwnd = h }; if (h == IntPtr.Zero) return s; if (!Allowed(h)) { s.Outside = true; return s; } s.App = Native.App(h); s.Title = Native.Title(h); return s; }

    public Snap Look(IntPtr h = default)
    {
        var sw = Stopwatch.StartNew();
        if (h == default) h = Front();
        var s = new Snap { Hwnd = h };
        if (h == IntPtr.Zero) return s;
        if (!Allowed(h)) { s.Outside = true; return s; }
        s.App = Native.App(h); s.Title = Native.Title(h);
        Read(s, h);
        // Menus, dropdowns and dialogs often live in sibling top-level windows of the same process.
        uint pid = Native.Pid(h);
        foreach (var w in Native.TopWindows())
        {
            if (w == h) break; // everything after this is behind the active window
            if (Native.Pid(w) == pid && Native.GetAncestor(w, 3) == Native.GetAncestor(h, 3) || Native.Class(w) == "#32768") { if (Allowed(h)) Read(s, w); }
        }
        // Chromium builds its page tree only after a screen-reader style request. Ask once per window, then wait for it.
        // A freshly opened page can ignore the first request, so keep asking until the page shows up.
        if (!s.Nodes.Any(n => n.Role == "document") && wakes.GetValueOrDefault(h) < 5 && Native.WakeChromium(h))
        {
            wakes[h] = wakes.GetValueOrDefault(h) + 1;
            for (int i = 0; i < 16; i++) { Thread.Sleep(70); if (i % 5 == 4) Native.WakeChromium(h); s.Nodes.Clear(); s.Hidden = 0; Read(s, h); if (s.Nodes.Any(n => n.Role == "document")) { wakes[h] = 0; WakeMs = (i + 1) * 70; break; } }
        }
        // Judged before anything is used: the address for web pages, the title for everything else.
        if (Sensitive.Window(s.App, s.Title, Address(s))) { s.Secret = true; s.Nodes.Clear(); s.Hidden = 0; s.Title = ""; return s; }
        Trim(s);
        s.Ms = sw.Elapsed.TotalMilliseconds;
        return s;
    }
    /// <summary>The page address, from the browser's own address bar.</summary>
    public string Address(Snap s) => AddressBar(s) is not { } n || n.Focused && !n.Value.Contains('.') ? "" : n.Value.EndsWith('…') ? Value(n) ?? n.Value : n.Value;
    public Node? AddressBar(Snap s)
    {
        if (!IsBrowser(s.App) || s.Secret) return null; var win = Native.Bounds(s.Hwnd); int top = win.T, bar = (int)(170 * Math.Max(1, Native.Scale(win.Center.X, win.Center.Y)));
        return s.Nodes.FirstOrDefault(n => n.Role == "edit" && n.R.T - top < bar && n.Value.Length > 3 && (AddressName().IsMatch(n.Name) || n.AutoId is "urlbar-input" or "view_1012" or "view_1022"));
    }
    [GeneratedRegex(@"address|search bar|\burl\b|adress|dirección|indirizzo|endereço|адрес|पता|地址|アドレス", RegexOptions.IgnoreCase)] private static partial Regex AddressName();
    /// <summary>Every visible piece of text and control, untrimmed. For games and for finding a tab.</summary>
    public List<Node> Labels(IntPtr h) { var s = new Snap { Hwnd = h, App = Native.App(h) }; longest = 4000; try { if (Allowed(h)) Read(s, h); } finally { longest = 110; } return s.Nodes.Where(n => !n.Off && n.Name != "" && n.Role != "document").ToList(); }
    /// <summary>Where on screen something looks like a password or card number.</summary>
    public List<Native.RECT> Private(IntPtr h) => Labels(h).Where(n => n.Password && n.R.W > 0 || Glide.Private.Holds(n.Name) || n.Value != "" && Glide.Private.Holds(n.Name + ": " + n.Value)).Select(n => n.R).ToList();
    [ThreadStatic] static int longestSet; int longest { get => longestSet == 0 ? 110 : longestSet; set => longestSet = value; }
    public static int WakeMs;
    readonly Dictionary<IntPtr, int> wakes = [];

    void Read(Snap s, IntPtr h)
    {
        IUIAutomationElementArray? found;
        try
        {
            // Off-screen controls are worth knowing about, unless the page is so large that listing them would cost speed.
            var sw = Stopwatch.StartNew(); bool lean = heavy.Contains(h);
            found = uia.ElementFromHandle(h).FindAllBuildCache(TreeScope.TreeScope_Descendants, lean ? visible : all, cache);
            // One slow moment, such as a page still loading, says nothing about the page. Three in a row do.
            if (!lean && found != null) { if (sw.ElapsedMilliseconds <= 130) slow.Remove(h); else slow[h] = slow.GetValueOrDefault(h) + 1; if (found.Length > 1400 || slow.GetValueOrDefault(h) >= 3) heavy.Add(h); }
        }
        catch (COMException) { return; }
        if (found == null) return;
        var win = Native.Bounds(h); int n = found.Length, off = 0;
        for (int i = 0; i < n; i++)
        {
            var e = found.GetElement(i);
            bool hidden = B(e, 30022);
            if (hidden && off >= 70) { s.Hidden++; continue; }
            var node = Make(e, h);
            if (node == null) continue;
            if (hidden) { if (!node.Interactive || node.Name == "" || node.Role == "document") continue; node.Off = true; off++; }
            else
            {
                // Clipped to the window: a control the user could not see is not a control we can click.
                var (x, y) = node.Center;
                if (x < win.L || x > win.R || y < win.T || y > win.B) { if (!node.Interactive || node.Name == "") continue; node.Off = true; }
                else if (!node.Interactive && Echo(s, node)) continue;
            }
            s.Nodes.Add(node);
        }
    }

    /// <summary>Static text that merely repeats the label of the control around it.</summary>
    static bool Echo(Snap s, Node t)
    {
        for (int i = s.Nodes.Count - 1, k = 0; i >= 0 && k < 8; i--, k++)
        {
            var n = s.Nodes[i];
            if (n.Name.Contains(t.Name, StringComparison.OrdinalIgnoreCase) && n.R.L - 2 <= t.R.L && n.R.T - 2 <= t.R.T && n.R.R + 2 >= t.R.R && n.R.B + 2 >= t.R.B) return true;
        }
        return false;
    }

    static object? P(IUIAutomationElement e, int id) { try { return e.GetCachedPropertyValue(id); } catch (COMException) { return null; } }
    static bool B(IUIAutomationElement e, int id) => P(e, id) is true;
    static string S(IUIAutomationElement e, int id) => P(e, id) as string ?? "";

    Node? Make(IUIAutomationElement e, IntPtr h, bool force = false)
    {
        int type = P(e, 30003) is int t ? t : 0;
        bool invoke = B(e, 30031), expand = B(e, 30028), focusable = B(e, 30009), value = B(e, 30043);
        var name = Clip(S(e, 30005), longest); if (type == 50019) name = MemoryNote().Replace(name, "");
        bool ro = !value || B(e, 30046);
        bool edit = type == 50004 && !(value && ro) || value && !ro && type is 50003 or 50030 or 50016 && value && !ro || S(e, 30101) is "textbox" or "searchbox" or "combobox" && value && !ro;
        // Rich editors (contenteditable, Notepad) are focusable documents or groups that accept text.
        if (!edit && type == 50030 && focusable && !IsBrowser(Native.App(h))) edit = true;
        bool inter = Always.Contains(type) || invoke || edit || expand || focusable && type is 50025 or 50026 or 50006 && focusable;
        if (!force)
        {
            if (type == 50000 && name is "Minimize" or "Maximize" or "Restore") return null;
            if (!inter && type is not (50020 or 50030)) return null;
            if (!inter && name.Length < 2 && type != 50030) return null;
            if (type is 50026 or 50025 && name == "" && !edit && !invoke) return null;
        }
        Native.RECT r = default;
        if (P(e, 30001) is double[] d && d.Length == 4 && !double.IsInfinity(d[0])) r = new() { L = (int)d[0], T = (int)d[1], R = (int)(d[0] + d[2]), B = (int)(d[1] + d[3]) };
        if (!force && (r.W < 3 || r.H < 3)) return null;
        var key = h + ":" + (P(e, 30000) is int[] rid ? string.Join('.', rid) : Guid.NewGuid().ToString());
        if (!ids.TryGetValue(key, out int id)) ids[key] = id = ++nextId;
        var node = new Node
        {
            Id = id, Key = key, El = e, Hwnd = h, R = r, Name = name, Role = Roles.GetValueOrDefault(type, "control"), AutoId = Clip(S(e, 30011), 40), Password = B(e, 30019),
            Focused = B(e, 30008), Enabled = P(e, 30010) is not false, Editable = edit, ReadOnly = ro, Interactive = inter,
        };
        if (node.Name == "") node.Name = Clip(S(e, 30013), 60);
        if (value && !node.Password && !Guard.SecretField(node) && type is not (50030 or 50005)) node.Value = Clip(S(e, 30045), 80);
        var st = new List<string>();
        if (P(e, 30086) is int tg && type is 50000 or 50002 or 50011 && P(e, 30086) is int g && g != 2) st.Add(g == 1 ? "[on]" : type == 50000 ? "" : "[off]");
        if (expand && P(e, 30070) is int ex && ex != 3) st.Add(ex == 0 ? "[closed]" : "[open]");
        if (type is 50019 or 50007 or 50013 or 50024 && B(e, 30079)) st.Add("[selected]");
        if (edit && node.Role is not ("edit" or "combobox")) st.Add("[editable]");
        node.State = string.Join(' ', st.Where(x => x != ""));
        return node;
    }

    /// <summary>With many tabs open the strip alone would fill the list, and the page itself would be cut off. A few tabs around the one in front are enough; the others are reached by name.</summary>
    static void Fold(Snap s)
    {
        int end = s.Nodes.FindIndex(n => n.Role == "document"); if (end < 0) end = s.Nodes.Count; var strip = s.Nodes.Take(end).Where(n => n.Role == "tab").ToList(); if (strip.Count <= 14) return;
        int at = Math.Max(0, strip.FindIndex(t => t.State.Contains("[selected]"))); var keep = strip.Skip(Math.Clamp(at - 5, 0, strip.Count - 12)).Take(12).ToHashSet(); var drop = strip.Where(t => !keep.Contains(t)).ToHashSet();
        // Each tab brings its own close button.
        s.Nodes = s.Nodes.Where((n, i) => i >= end || !(drop.Contains(n) || n.Role == "button" && drop.Any(t => n.Center.X >= t.R.L && n.Center.X <= t.R.R && n.Center.Y >= t.R.T && n.Center.Y <= t.R.B))).ToList(); s.Folded = drop.Count;
    }
    public static void SelfTest()
    {
        int id = 0, bad = 0; void Is(bool ok, string what) { if (!ok) { bad++; Console.WriteLine("FAIL screen: " + what); } } Node B(string role, string name, int l, int t, bool on = true) => new() { Id = ++id, Role = role, Name = name, Interactive = on, R = new() { L = l, T = t, R = l + 40, B = t + 20 } };
        Snap Many(int tabs, int links) { var s = new Snap { App = "chrome", Title = "Shop", Nodes = [.. Enumerable.Range(0, tabs).SelectMany(i => new[] { B("tab", "Tab " + (char)('A' + i % 26) + i, i * 50, 0), B("button", "Close", i * 50 + 5, 2) }), B("edit", "Address", 0, 40), B("document", "Shop", 0, 80), .. Enumerable.Range(0, links).Select(i => B("link", "Product " + i, 10, 100 + i * 20))] }; if (tabs > 0) s.Nodes[Math.Min(tabs - 1, 60) * 2].State = "[selected]"; Trim(s); return s; }
        var m = Many(120, 150); Is(m.Nodes.Count(n => n.Role == "link") == 150, $"the page stays whole with 120 tabs, {m.Nodes.Count(n => n.Role == "link")} of 150 links left"); Is(m.Nodes.Count(n => n.Role == "tab") == 12 && m.Nodes.Any(n => n.State == "[selected]"), "the tab in front is kept"); Is(m.Full().Contains("108 more tabs"), "says that there are more"); Is(Many(9, 5).Nodes.Count(n => n.Role == "tab") == 9, "few tabs stay"); Is(Many(0, 900).Nodes.Count <= MaxNodes && Many(0, 900).Hidden > 600, "a very long page is cut"); Is(new Snap().Full() != "" && new Snap().Since(new Snap()) != "", "an empty screen");
        Snap T(string text) => new() { App = "chrome", Title = "x", Nodes = [new() { Id = 1, Role = "text", Name = text }] }; Is(T("0:07").Gist == T("0:08").Gist, "a clock ticks"); Is(T("7 items").Gist != T("7 things").Gist, "words change"); Console.WriteLine($"reading the screen {8 - bad}/8");
    }

    static void Trim(Snap s)
    {
        Fold(s);
        if (s.Nodes.Count <= MaxNodes) return;
        // Keep every control first; plain text gives way.
        int controls = s.Nodes.Count(n => n.Interactive), budget = Math.Max(MaxNodes / 5, MaxNodes - controls), all = s.Nodes.Count; int kept = 0, texts = 0;
        s.Nodes = s.Nodes.Where(n => n.Focused || n.Editable || !n.Off && (n.Interactive ? ++kept <= MaxNodes - MaxNodes / 5 : ++texts <= budget)).ToList();
        s.Hidden += all - s.Nodes.Count;
    }

    // ---- single elements -----------------------------------------------------------------------------

    public Node? Focused()
    {
        try { var e = uia.GetFocusedElementBuildCache(one); return e == null ? null : Make(e, Native.GetForegroundWindow(), true); } catch (COMException) { return null; }
    }
    public Node? Refresh(Node n)
    {
        try { var e = n.El.BuildUpdatedCache(one); var f = Make(e, n.Hwnd, true); if (f != null) f.Id = n.Id; return f; } catch (COMException) { return null; }
    }
    public bool Offscreen(Node n) { try { return n.El.CurrentIsOffscreen != 0; } catch (COMException) { return true; } }

    /// <summary>True when the topmost thing at the point is this control, something inside it, or its label wrapper.</summary>
    public bool Hits(Node n, int x, int y)
    {
        if (!Native.Clickable(x, y)) return false;
        var root = Native.GetAncestor(Native.WindowFromPoint(new() { X = x, Y = y }), 2);
        if (root != n.Hwnd && root != Native.GetAncestor(n.Hwnd, 2)) return false;
        try
        {
            var e = uia.ElementFromPoint(new tagPOINT { x = x, y = y });
            if (e == null || uia.CompareElements(e, n.El) != 0) return true;
            var walk = uia.RawViewWalker;
            var up = e; for (int i = 0; i < 10 && up != null; i++) { up = walk.GetParentElement(up); if (up != null && uia.CompareElements(up, n.El) != 0) return true; }
            up = n.El; for (int i = 0; i < 5 && up != null; i++) { up = walk.GetParentElement(up); if (up != null && uia.CompareElements(up, e) != 0) return true; }
            return false;
        }
        catch (COMException) { return true; } // provider cannot answer; the window check above already passed
    }

    public bool Pattern(Node n, string what, string arg = "")
    {
        try
        {
            object? Get(int id) => n.El.GetCurrentPattern(id);
            switch (what)
            {
                case "scroll": if (Get(10017) is IUIAutomationScrollItemPattern s) { s.ScrollIntoView(); return true; } return false;
                case "invoke":
                    if (Get(10000) is IUIAutomationInvokePattern i) { i.Invoke(); return true; }
                    if (Get(10010) is IUIAutomationSelectionItemPattern si) { si.Select(); return true; }
                    if (Get(10015) is IUIAutomationTogglePattern t) { t.Toggle(); return true; }
                    if (Get(10005) is IUIAutomationExpandCollapsePattern e) { if (e.CurrentExpandCollapseState == 0) e.Expand(); else e.Collapse(); return true; }
                    return false;
                case "focus": n.El.SetFocus(); return true;
                case "range": if (Get(10003) is IUIAutomationRangeValuePattern r && double.TryParse(arg, System.Globalization.CultureInfo.InvariantCulture, out var v)) { r.SetValue(Math.Clamp(v, r.CurrentMinimum, r.CurrentMaximum)); return true; } return false;
            }
        }
        catch (COMException) { }
        catch (InvalidOperationException) { }
        return false;
    }
    public string? Value(Node n)
    {
        try
        {
            if (n.El.GetCurrentPattern(10002) is IUIAutomationValuePattern v) return v.CurrentValue;
            if (n.El.GetCurrentPattern(10014) is IUIAutomationTextPattern t) return t.DocumentRange.GetText(20000);
        }
        catch (COMException) { }
        return null;
    }

    /// <summary>True when text is selected, so typing would replace it. Unknown counts as selected.</summary>
    public bool Selection(Node n)
    {
        try { return n.El.GetCurrentPattern(10014) is not IUIAutomationTextPattern t || t.GetSelection() is { Length: > 0 } s && s.GetElement(0).GetText(4) != ""; }
        catch (COMException) { return true; }
    }

    /// <summary>The longest passage of running text on the page, whole, however many lines it is laid out in.</summary>
    public string Passage(IntPtr h)
    {
        var lines = Labels(h).Where(n => n.Role == "text" || n.Name.Length > 30).Where(n => n.R.H is > 4 and < 400).OrderBy(n => n.R.T).ThenBy(n => n.R.L).ToList(); string best = "";
        // Pieces belong together when they sit on the same line, or on the next one with a similar line height.
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Name.Length < 8 && i > 0) continue; var sb = new StringBuilder(lines[i].Name); var p = lines[i].R; double unit = Math.Max(10, Math.Min(p.H, 40)); int right = p.R, left = p.L;
            for (int j = i + 1; j < lines.Count; j++) { var q = lines[j].R; if (q.T - p.B > unit * .9 || Math.Min(q.H, 60) > Math.Min(p.H, 60) * 1.7 || q.R < left - 260 || q.L > right + 260) break; if (lines[j].Name == lines[i].Name) continue; sb.Append(sb[^1] == ' ' ? "" : " ").Append(lines[j].Name); if (q.B > p.B) p = q; }
            if (sb.Length > best.Length) best = sb.ToString();
        }
        // The document's own text has paragraphs whole, even where single controls are cut short.
        try { var docs = uia.ElementFromHandle(h).FindAll(TreeScope.TreeScope_Descendants, uia.CreateAndCondition(uia.CreatePropertyCondition(30040, true), uia.CreatePropertyCondition(30003, 50030))); for (int i = 0; i < Math.Min(docs.Length, 4); i++) if (docs.GetElement(i).GetCurrentPattern(10014) is IUIAutomationTextPattern t) foreach (var l in t.DocumentRange.GetText(30000).Split('\n', '\r')) if (l.Trim().Length > best.Length) best = l; } catch (COMException) { }
        return Regex.Replace(best, @"\s+", " ").Trim();
    }

    /// <summary>Page or document text, for questions about content.</summary>
    public string Text(IntPtr h, int max)
    {
        try
        {
            var root = uia.ElementFromHandle(h);
            var docs = root.FindAll(TreeScope.TreeScope_Descendants, uia.CreateAndCondition(uia.CreatePropertyCondition(30040, true), uia.CreateOrCondition(uia.CreatePropertyCondition(30003, 50030), uia.CreatePropertyCondition(30003, 50004))));
            string best = "";
            for (int i = 0; i < Math.Min(docs.Length, 6); i++)
                if (docs.GetElement(i).GetCurrentPattern(10014) is IUIAutomationTextPattern t) { var x = t.DocumentRange.GetText(max * 2); if (x.Length > best.Length) best = x; }
            if (best.Length > 40) return Clip(best, max);
        }
        catch (COMException) { }
        return Clip(string.Join(" · ", Look(h).Nodes.Where(n => n.Name != "").Select(n => n.Name)), max);
    }

    /// <summary>Searches the whole window, including what is scrolled out of view.</summary>
    public List<Node> Find(IntPtr h, string text)
    {
        var res = new List<Node>();
        if (!Allowed(h)) return res;
        try
        {
            var c = uia.CreatePropertyConditionEx(30005, text, PropertyConditionFlags.PropertyConditionFlags_IgnoreCase | PropertyConditionFlags.PropertyConditionFlags_MatchSubstring);
            var all = uia.ElementFromHandle(h).FindAllBuildCache(TreeScope.TreeScope_Descendants, c, cache);
            for (int i = 0; i < all.Length && res.Count < 14; i++) if (Make(all.GetElement(i), h, true) is { } n && !res.Any(r => r.Name == n.Name && !n.Interactive)) res.Add(n);
        }
        catch (COMException) { }
        return res;
    }

    readonly Dictionary<IntPtr, IUIAutomationElement> strips = [];
    /// <summary>The browser's own tabs, left to right. Pages have things called tabs too, but those sit inside the page. The strip is remembered, so asking again does not read the page.</summary>
    public List<Node> Tabs(IntPtr h)
    {
        if (!Allowed(h)) return []; var item = uia.CreatePropertyCondition(30003, 50019);
        List<Node> Of(IUIAutomationElement root, int line)
        {
            var l = new List<Node>(); var all = root.FindAllBuildCache(TreeScope.TreeScope_Descendants, item, cache); for (int i = 0; i < (all?.Length ?? 0); i++) if (Make(all!.GetElement(i), h, true) is { } n && n.Center.Y < line) l.Add(n);
            return l.OrderBy(n => n.R.L).ToList();
        }
        try { if (strips.TryGetValue(h, out var s) && Of(s, int.MaxValue) is { Count: > 0 } known) return known; } catch (COMException) { }
        try
        {
            var root = uia.ElementFromHandle(h); var page = root.FindFirst(TreeScope.TreeScope_Descendants, uia.CreatePropertyCondition(30003, 50030)); var top = Native.Bounds(h).T; int line = top + (int)(90 * Native.Scale(Native.Bounds(h).L, top));
            if (page != null && page.CurrentBoundingRectangle is var r && r.bottom - r.top > 80) line = r.top; var l = Of(root, line); if (l.Count > 0 && uia.ControlViewWalker.GetParentElement(l[0].El) is { } up && Of(up, line).Count == l.Count) strips[h] = up; return l;
        }
        catch (COMException) { return []; }
    }
    /// <summary>Pictures the window itself announces: photos on a page, the photo in a viewer.</summary>
    public List<Node> Pictures(IntPtr h)
    {
        var l = new List<Node>(); if (!Allowed(h)) return l; Look(h);
        try { var all = uia.ElementFromHandle(h).FindAllBuildCache(TreeScope.TreeScope_Descendants, uia.CreateAndCondition(visible, uia.CreatePropertyCondition(30003, 50006)), cache); for (int i = 0; i < all.Length; i++) if (Make(all.GetElement(i), h, true) is { } n) l.Add(n); } catch (COMException) { }
        return l;
    }

    // ---- pixels, only when the accessibility tree is not enough -------------------------------------------

    public (byte[] Jpeg, Native.RECT Area) Shot(IntPtr h, int maxSide = 1280)
    {
        var r = Native.Bounds(h);
        int vx = Native.GetSystemMetrics(76), vy = Native.GetSystemMetrics(77), vw = Native.GetSystemMetrics(78), vh = Native.GetSystemMetrics(79);
        r.L = Math.Max(r.L, vx); r.T = Math.Max(r.T, vy); r.R = Math.Min(r.R, vx + vw); r.B = Math.Min(r.B, vy + vh);
        using var bmp = new Bitmap(Math.Max(1, r.W), Math.Max(1, r.H), PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.L, r.T, 0, 0, bmp.Size);
        double k = Math.Min(1, (double)maxSide / Math.Max(r.W, r.H));
        using var small = new Bitmap(bmp, Math.Max(1, (int)(r.W * k)), Math.Max(1, (int)(r.H * k)));
        using var ms = new MemoryStream();
        var enc = ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg");
        using var ep = new EncoderParameters(1) { Param = { [0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 72L) } };
        small.Save(ms, enc, ep);
        return (ms.ToArray(), r);
    }
}
