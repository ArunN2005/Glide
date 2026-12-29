using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Glide;

/// <summary>Win32 surface: windows, synthetic input, and hooks that tell the user's input apart from ours.</summary>
static unsafe class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; public readonly int W => R - L; public readonly int H => B - T; public readonly (int X, int Y) Center => (L + W / 2, T + H / 2); }
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    struct INPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public int dx; [FieldOffset(12)] public int dy; [FieldOffset(16)] public int data; [FieldOffset(20)] public uint mflags;
        [FieldOffset(8)] public ushort vk; [FieldOffset(10)] public ushort scan; [FieldOffset(12)] public uint kflags; [FieldOffset(24)] public IntPtr kextra; [FieldOffset(32)] public IntPtr mextra;
    }
    public delegate bool EnumProc(IntPtr h, IntPtr p);
    delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);

    [DllImport("user32")] static extern uint SendInput(uint n, INPUT[] i, int size);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")] static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] static extern bool ShowWindowAsync(IntPtr h, int n);
    [DllImport("user32")] public static extern bool EnumWindows(EnumProc f, IntPtr p);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32")] public static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32")] public static extern IntPtr GetAncestor(IntPtr h, uint f);
    [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32")] public static extern int GetSystemMetrics(int i);
    [DllImport("user32")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
    [DllImport("user32")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
    [DllImport("user32")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32")] static extern short GetAsyncKeyState(int k);
    [DllImport("user32")] static extern short GetKeyState(int k);
    [DllImport("user32")] static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
    [DllImport("user32")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string? n);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);
    [DllImport("dwmapi", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmRect(IntPtr h, int a, out RECT v, int s);
    [DllImport("dwmapi")] public static extern int DwmFlush();
    [DllImport("shcore")] static extern int GetDpiForMonitor(IntPtr m, int t, out uint x, out uint y);
    [DllImport("user32")] static extern IntPtr MonitorFromPoint(POINT p, uint f);
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public POINT p; }

    public static readonly uint Me = (uint)Environment.ProcessId;
    public static uint Pid(IntPtr h) { GetWindowThreadProcessId(h, out var p); return p; }
    public static string Title(IntPtr h) { var s = new StringBuilder(300); GetWindowText(h, s, 300); return s.ToString(); }
    public static string Class(IntPtr h) { var s = new StringBuilder(120); GetClassName(h, s, 120); return s.ToString(); }
    public static string App(IntPtr h)
    {
        // Asked many times for every look at the screen, and far cheaper than opening the process.
        uint pid = Pid(h); if (pid == 0) return ""; var ph = OpenProcess(0x1000, false, pid);
        if (ph != IntPtr.Zero) try { var s = new StringBuilder(600); int n = 600; if (QueryFullProcessImageName(ph, 0, s, ref n)) return Path.GetFileNameWithoutExtension(s.ToString()).ToLowerInvariant(); } finally { CloseHandle(ph); }
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName.ToLowerInvariant(); } catch { return ""; }
    }
    [DllImport("kernel32")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p, uint flags, StringBuilder name, ref int size);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string cls, string? t);
    /// <summary>Hit testing looks straight through the Windows 11 taskbar, but clicks do not.</summary>
    public static bool Clickable(int x, int y)
    {
        int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77);
        if (x < vx || y < vy || x >= vx + GetSystemMetrics(78) || y >= vy + GetSystemMetrics(79)) return false;
        foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            for (var h = FindWindowEx(0, 0, cls, null); h != 0; h = FindWindowEx(0, h, cls, null))
                if (IsWindowVisible(h) && GetWindowRect(h, out var r) && x >= r.L && x < r.R && y >= r.T && y < r.B && GetForegroundWindow() != h) return false;
        return true;
    }
    /// <summary>Keeps Glide's own windows out of the pictures it takes. Off only when reviewing the interface itself.</summary>
    public static void HideFromCapture(IntPtr h) { if (Environment.GetEnvironmentVariable("GLIDE_VISIBLE") == null) SetWindowDisplayAffinity(h, 0x11); }
    public static bool Cloaked(IntPtr h) => DwmGetWindowAttribute(h, 14, out var v, 4) == 0 && v != 0;
    /// <summary>Visible bounds without the invisible resize border.</summary>
    public static RECT Bounds(IntPtr h) { if (DwmRect(h, 9, out var r, 16) != 0) GetWindowRect(h, out r); return r; }
    public static double Scale(int x, int y) => GetDpiForMonitor(MonitorFromPoint(new POINT { X = x, Y = y }, 2), 0, out var d, out _) == 0 ? d / 96.0 : 1;

    public static List<IntPtr> TopWindows()
    {
        var l = new List<IntPtr>();
        EnumWindows((h, _) => { if (IsWindowVisible(h) && !Cloaked(h)) l.Add(h); return true; }, IntPtr.Zero);
        return l;
    }

    [DllImport("user32", EntryPoint = "IsIconic")] static extern bool Minimised(IntPtr h);
    /// <summary>Puts the visible part of a window exactly there. Windows adds an invisible border around it, which is measured first.</summary>
    public static void Fit(IntPtr h, RECT to)
    {
        ShowWindowAsync(h, 1); Thread.Sleep(90);
        for (int i = 0; i < 3; i++)
        {
            // 0x4000: the request is posted. Without it this call waits for the other program, for ever if that one hangs.
            GetWindowRect(h, out var o); var v = Bounds(h); int l = v.L - o.L, t = v.T - o.T, r = o.R - v.R, b = o.B - v.B; SetWindowPos(h, 0, to.L - l, to.T - t, to.W + l + r, to.H + t + b, 0x0014 | 0x0040 | 0x4000);
            for (int j = 0; j < 12; j++) { Thread.Sleep(25); v = Bounds(h); if (Math.Abs(v.L - to.L) + Math.Abs(v.R - to.R) + Math.Abs(v.T - to.T) + Math.Abs(v.B - to.B) < 8) return; }
        }
    }
    public static bool Small(IntPtr h) => Minimised(h);
    /// <summary>A window someone could be working in. Leaves out floating widgets, sensors and other always-on-top helpers, which are never the task.</summary>
    public static bool IsWork(IntPtr h)
    {
        long ex = (long)GetWindowLongPtr(h, -20); if ((ex & 0x40000) == 0 && (ex & (0x80 | 0x08000000)) != 0) return false;
        return !Minimised(h) && Pid(h) != Me && Title(h) != "" && Class(h) is not ("Shell_TrayWnd" or "WorkerW" or "Progman") && Bounds(h) is { W: > 90, H: > 60 };
    }

    /// <summary>Overlay style: never activates, never takes a click, stays off the taskbar.</summary>
    public static void Ghost(IntPtr h, bool clickThrough)
    {
        long ex = (long)GetWindowLongPtr(h, -20) | 0x08000000 | 0x80;
        if (clickThrough) ex |= 0x20 | 0x80000;
        SetWindowLongPtr(h, -20, (IntPtr)ex);
    }
    /// <summary>Clicks go through this window to whatever is behind it, for as long as it is on.</summary>
    public static void PassThrough(IntPtr h, bool on) { long ex = (long)GetWindowLongPtr(h, -20); SetWindowLongPtr(h, -20, (IntPtr)(on ? ex | 0x20 : ex & ~0x20L)); }
    public static void NoActivate(IntPtr h, bool on)
    {
        long ex = (long)GetWindowLongPtr(h, -20);
        SetWindowLongPtr(h, -20, (IntPtr)(on ? ex | 0x08000000 : ex & ~0x08000000L));
    }

    [DllImport("user32")] static extern bool EnumChildWindows(IntPtr h, EnumProc f, IntPtr p);
    [DllImport("user32")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);
    [DllImport("oleacc")] static extern int AccessibleObjectFromWindow(IntPtr h, uint id, ref Guid g, [MarshalAs(UnmanagedType.IDispatch)] out object? o);
    /// <summary>
    /// Chromium pages (browsers and Electron apps) stay invisible to accessibility until a client asks the way a screen reader does.
    /// Returns true when the window hosts such a page.
    /// </summary>
    public static bool WakeChromium(IntPtr top)
    {
        var kids = new List<IntPtr>();
        EnumChildWindows(top, (h, _) => { if (Class(h) == "Chrome_RenderWidgetHostHWND") kids.Add(h); return true; }, IntPtr.Zero);
        // The page's own window can be missing for a while after launch, so the frame window is asked as well.
        bool frame = Class(top).StartsWith("Chrome_WidgetWin"); if (frame) kids.Add(top);
        foreach (var h in kids)
        {
            SendMessageTimeout(h, 0x3D, IntPtr.Zero, 1, 2, 300, out _);
            var g = new Guid("618736e0-3c3d-11cf-810c-00aa00389b71");
            if (AccessibleObjectFromWindow(h, 0xFFFFFFFC, ref g, out var o) == 0 && o != null)
            {
                foreach (var name in new[] { "accName", "accRole", "accChildCount" })
                    try { o.GetType().InvokeMember(name, System.Reflection.BindingFlags.GetProperty, null, o, name == "accChildCount" ? null : [0]); } catch (Exception) { }
                Marshal.FinalReleaseComObject(o);
            }
        }
        return kids.Count > 0;
    }

    public static string Diag(IntPtr top)
    {
        var s = new StringBuilder($"top {top:x} fg {GetForegroundWindow():x} {Class(top)}");
        EnumChildWindows(top, (h, _) => { s.Append($" | {Class(h)} vis {IsWindowVisible(h)} {Title(h)}"); return true; }, IntPtr.Zero); return s.ToString();
    }
    public static bool Activate(IntPtr h)
    {
        if (IsIconic(h)) ShowWindowAsync(h, 9);
        for (int i = 0; i < 12; i++)
        {
            if (GetForegroundWindow() == h) return true;
            // Windows only honours a focus change from the process that owns the last input event.
            if (i % 4 == 1) { Send(Key(0xE8, false), Key(0xE8, true)); }
            SetForegroundWindow(h); BringWindowToTop(h);
            Thread.Sleep(20 + i * 8);
        }
        return GetForegroundWindow() == h;
    }

    // ---- synthetic input -------------------------------------------------------------------------

    static INPUT Key(ushort vk, bool up) => new() { type = 1, vk = vk, kflags = (up ? 2u : 0) | (vk is >= 0x21 and <= 0x2E or 0x5B ? 1u : 0) };
    static INPUT Uni(char c, bool up) => new() { type = 1, scan = c, kflags = 4u | (up ? 2u : 0) };
    /// <summary>The step on whose behalf input is sent. Once that step is cancelled or has run out of time, nothing more is pressed for it, however deep in the code it still is. Letting go of keys and buttons always works.</summary>
    public static readonly AsyncLocal<CancellationToken> Leash = new();
    static bool Send(params INPUT[] i) { if (Leash.Value.IsCancellationRequested && i.Any(x => x.type == 1 ? (x.kflags & 2) == 0 : (x.mflags & (2 | 8 | 0x800 | 0x1000)) != 0)) throw new OperationCanceledException(Leash.Value); return SendInput((uint)i.Length, i, sizeof(INPUT)) == i.Length; }

    public static bool Mouse(int x, int y, string button = "left", int times = 1)
    {
        SetCursorPos(x, y);
        GetCursorPos(out var p);
        if (Math.Abs(p.X - x) > 1 || Math.Abs(p.Y - y) > 1) return false;
        var (d, u) = button == "right" ? (8u, 16u) : (2u, 4u);
        // A zero-length move first, so hover-driven interfaces see the pointer arrive before the press.
        Send(new INPUT { mflags = 1 });
        for (int i = 0; i < times; i++) if (!Send(new INPUT { mflags = d }, new INPUT { mflags = u })) return false;
        return true;
    }
    public static bool Drag(int x1, int y1, int x2, int y2)
    {
        SetCursorPos(x1, y1); Send(new INPUT { mflags = 2 }); Thread.Sleep(40);
        for (int i = 1; i <= 12; i++) { SetCursorPos(x1 + (x2 - x1) * i / 12, y1 + (y2 - y1) * i / 12); Send(new INPUT { mflags = 1 }); Thread.Sleep(8); }
        Thread.Sleep(30); return Send(new INPUT { mflags = 4 });
    }
    [DllImport("winmm")] public static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm")] public static extern uint timeEndPeriod(uint ms);
    /// <summary>Moves the real pointer with an input event, so programs that follow the pointer see every step.</summary>
    public static void Glide(double x, double y)
    {
        int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
        Send(new INPUT { mflags = 0x1 | 0x8000 | 0x4000, dx = (int)Math.Round((x - vx) * 65535.0 / (vw - 1)), dy = (int)Math.Round((y - vy) * 65535.0 / (vh - 1)) });
    }
    public static void Button(bool down, bool right = false) => Send(new INPUT { mflags = right ? (down ? 8u : 16u) : (down ? 2u : 4u) });
    /// <summary>Move and click as one packet: nothing can come between them.</summary>
    public static void Snap(double x, double y, bool right = false)
    {
        int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
        Send(new INPUT { mflags = 0x1 | 0x8000 | 0x4000, dx = (int)Math.Round((x - vx) * 65535.0 / (vw - 1)), dy = (int)Math.Round((y - vy) * 65535.0 / (vh - 1)) }, new INPUT { mflags = right ? 8u : 2u }, new INPUT { mflags = right ? 16u : 4u });
    }
    public static void Hold(ushort vk, bool down) => Send(Key(vk, !down));
    public static bool Wheel(int x, int y, int notches, bool horizontal = false)
    { SetCursorPos(x, y); return Send(new INPUT { mflags = horizontal ? 0x1000u : 0x800u, data = notches * 120 }); }

    [DllImport("user32")] static extern short VkKeyScanExW(char c, IntPtr layout);
    [DllImport("user32")] static extern IntPtr GetKeyboardLayout(uint thread);
    /// <summary>
    /// Browsers take packed Unicode input as fast as it comes. Some native editors repeat or drop packed characters,
    /// so those get real key presses for everything the current layout can type, in small groups.
    /// </summary>
    public static Task<bool> Text(string s, bool shiftEnter, bool native, CancellationToken ct = default) => Task.Run(() =>
    {
        var fg = GetForegroundWindow(); var layout = GetKeyboardLayout(GetWindowThreadProcessId(fg, out _)); bool caps = (GetKeyState(0x14) & 1) != 0;
        var buf = new List<INPUT>(64); int size = native ? 16 : 60, wait = native ? 6 : 4;
        foreach (var c in s)
        {
            short k = native ? VkKeyScanExW(c, layout) : (short)-1; bool packed = false;
            if (c == '\n')
            {
                if (shiftEnter) buf.Add(Key(0x10, false));
                buf.Add(Key(0x0D, false)); buf.Add(Key(0x0D, true));
                if (shiftEnter) buf.Add(Key(0x10, true));
            }
            else if (k != -1 && (k >> 8 & 0xFE) == 0 && !(caps && char.IsLetter(c)) && c is not ('^' or '`' or '~' or '\'' or '"')) // dead keys on some layouts
            {
                bool shift = (k >> 8 & 1) != 0; ushort vk = (ushort)(k & 0xFF);
                if (shift) buf.Add(Key(0x10, false));
                buf.Add(Key(vk, false)); buf.Add(Key(vk, true));
                if (shift) buf.Add(Key(0x10, true));
            }
            else { packed = native; buf.Add(Uni(c, false)); buf.Add(Uni(c, true)); }
            if (buf.Count >= size || packed)
            {
                if (GetForegroundWindow() != fg || !Send([.. buf])) return false;
                buf.Clear(); ct.ThrowIfCancellationRequested(); Thread.Sleep(wait);
            }
        }
        return buf.Count == 0 || GetForegroundWindow() == fg && Send([.. buf]);
    }, ct);

    static readonly Dictionary<string, ushort> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ctrl"] = 0x11, ["control"] = 0x11, ["shift"] = 0x10, ["alt"] = 0x12, ["win"] = 0x5B, ["enter"] = 0x0D, ["return"] = 0x0D, ["esc"] = 0x1B, ["escape"] = 0x1B,
        ["tab"] = 9, ["space"] = 0x20, ["backspace"] = 8, ["delete"] = 0x2E, ["del"] = 0x2E, ["insert"] = 0x2D, ["home"] = 0x24, ["end"] = 0x23,
        ["pageup"] = 0x21, ["pagedown"] = 0x22, ["left"] = 0x25, ["up"] = 0x26, ["right"] = 0x27, ["down"] = 0x28,
        ["plus"] = 0xBB, ["="] = 0xBB, ["minus"] = 0xBD, ["-"] = 0xBD, [","] = 0xBC, ["."] = 0xBE, ["/"] = 0xBF, [";"] = 0xBA, ["["] = 0xDB, ["]"] = 0xDD, ["`"] = 0xC0,
        ["playpause"] = 0xB3, ["volumeup"] = 0xAF, ["volumedown"] = 0xAE, ["mute"] = 0xAD, ["nexttrack"] = 0xB0, ["prevtrack"] = 0xB1,
    };
    public static ushort[]? ParseCombo(string combo)
    {
        var keys = new List<ushort>();
        foreach (var part in combo.Trim().Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (Names.TryGetValue(part, out var v)) keys.Add(v);
            else if (part.Length == 1 && char.IsAsciiLetterOrDigit(part[0])) keys.Add(char.ToUpperInvariant(part[0]));
            else if (part.Length is 2 or 3 && part[0] is 'f' or 'F' && int.TryParse(part[1..], out var f) && f is >= 1 and <= 12) keys.Add((ushort)(0x6F + f));
            else return null;
        }
        return keys.Count is 0 or > 4 ? null : [.. keys];
    }
    public static bool Combo(params ushort[] keys)
    {
        var l = keys.Select(k => Key(k, false)).ToList();
        l.AddRange(keys.Reverse().Select(k => Key(k, true)));
        return Send([.. l]);
    }
    public static bool ModifierHeld() => new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(k => GetAsyncKeyState(k) < 0);

    // ---- the user's own input ----------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)] struct MouseHook { public POINT p; public uint data, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct KeyHook { public uint vk, scan, flags, time; public IntPtr extra; }
    /// <summary>Where the person last clicked, and how often they clicked or turned the wheel.</summary>
    public static POINT LastClick; public static int UserClicks, UserScrolls;
    static HookProc? mouseProc, keyProc; // kept alive for the unmanaged side
    static long lastUser; static POINT anchor; static long anchorAt, lastEsc;
    public static event Action? DoubleEsc;
    /// <summary>Milliseconds since the person last touched the mouse or keyboard. Glide's own injected input never counts.</summary>
    public static long UserIdle => Environment.TickCount64 - Interlocked.Read(ref lastUser);
    /// <summary>Increments when the person clicks or types, which may have changed what is on screen.</summary>
    public static int UserEdits;

    /// <summary>Tests only: lets marked input stand in for the person's hands. Off in the app.</summary>
    public static bool Rehearsal; const int Stand = 0x474C;
    public static void PersonEsc() { foreach (var up in new[] { false, true }) { var i = Key(0x1B, up); i.kextra = Stand; Send(i); } }
    public static void PersonMove(int dx, int dy) => Send(new INPUT { mflags = 1, dx = dx, dy = dy, mextra = Stand });

    public static void PersonClick(int x, int y) { SetCursorPos(x, y); foreach (var f in new[] { 2u, 4u }) Send(new INPUT { mflags = f, mextra = Stand }); }
    public static void PersonWheel() => Send(new INPUT { mflags = 0x800, data = -120, mextra = Stand });

    public static void WatchUser()
    {
        var t = new Thread(() =>
        {
            mouseProc = (code, w, l) =>
            {
                if (code >= 0)
                {
                    var m = (MouseHook*)l;
                    if ((m->flags & 3) == 0 || Rehearsal && m->extra == Stand)
                    {
                        long now = Environment.TickCount64;
                        if ((int)w == 0x200)
                        {
                            // Ignore sensor jitter: it takes a deliberate 14 px within a third of a second.
                            if (now - anchorAt > 330) { anchor = m->p; anchorAt = now; }
                            else if (Math.Abs(m->p.X - anchor.X) + Math.Abs(m->p.Y - anchor.Y) > 14) Interlocked.Exchange(ref lastUser, now);
                        }
                        else { if ((int)w == 0x201) { LastClick = m->p; Interlocked.Increment(ref UserClicks); } else if ((int)w is 0x20A or 0x20E) Interlocked.Increment(ref UserScrolls); Interlocked.Exchange(ref lastUser, now); if (Pid(WindowFromPoint(m->p)) != Me) Interlocked.Increment(ref UserEdits); }
                    }
                }
                return CallNextHookEx(IntPtr.Zero, code, w, l);
            };
            keyProc = (code, w, l) =>
            {
                if (code >= 0)
                {
                    var k = (KeyHook*)l;
                    if (((k->flags & 0x12) == 0 || Rehearsal && k->extra == Stand) && (int)w is 0x100 or 0x104)
                    {
                        long now = Environment.TickCount64;
                        if (k->vk == 0x1B) { if (now - lastEsc is > 40 and < 1000) { lastEsc = 0; Task.Run(() => DoubleEsc?.Invoke()); } else lastEsc = now; }
                        else if (Pid(GetForegroundWindow()) != Me) { Interlocked.Exchange(ref lastUser, now); Interlocked.Increment(ref UserEdits); }
                    }
                }
                return CallNextHookEx(IntPtr.Zero, code, w, l);
            };
            var mod = GetModuleHandle(null);
            SetWindowsHookEx(14, mouseProc, mod, 0); SetWindowsHookEx(13, keyProc, mod, 0);
            while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
        }) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "user input" };
        t.Start();
    }

    // ---- secrets -----------------------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct CRED { public uint flags, type; public string target; public string? comment; public long time; public int size; public IntPtr blob; public uint persist, count; public IntPtr attrs; public string? alias; public string user; }
    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern bool CredWrite(ref CRED c, int f);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern bool CredRead(string t, int type, int f, out IntPtr c);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern bool CredDelete(string t, int type, int f);
    [DllImport("advapi32")] static extern void CredFree(IntPtr p);
    public static bool SaveKey(string v, string who = "Gemini")
    {
        if (v == "") return CredDelete("Glide/" + who, 1, 0);
        var b = Marshal.StringToCoTaskMemUni(v);
        try { var c = new CRED { type = 1, target = "Glide/" + who, size = v.Length * 2, blob = b, persist = 2, user = "Glide" }; return CredWrite(ref c, 0); }
        finally { Marshal.ZeroFreeCoTaskMemUnicode(b); }
    }
    /// <summary>First start of a shared copy: moves keys from keys.txt beside the program into Windows Credential Manager, then deletes the file. Keys already set are kept.</summary>
    public static int TakeKeys(string file, string suffix = "")
    {
        int n = 0; try
        {
            if (!File.Exists(file)) return 0; bool all = true;
            foreach (var l in File.ReadAllLines(file)) { var p = l.Split('=', 2); if (p.Length < 2 || p[1].Trim() == "") continue; var who = p[0].Trim() switch { "GEMINI_API_KEY" => "Gemini", "GROQ_API_KEY" => "Groq", _ => "" }; if (who == "" || LoadKey(who + suffix) != null) continue; if (SaveKey(p[1].Trim(), who + suffix)) n++; else all = false; }
            if (all) File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return n;
    }
    public static string? LoadKey(string who = "Gemini")
    {
        if (CredRead("Glide/" + who, 1, 0, out var p))
            try { var c = Marshal.PtrToStructure<CRED>(p); return Marshal.PtrToStringUni(c.blob, c.size / 2); } finally { CredFree(p); }
        var e = Environment.GetEnvironmentVariable(who.ToUpperInvariant() + "_API_KEY");
        return string.IsNullOrWhiteSpace(e) ? null : e.Trim();
    }
}
