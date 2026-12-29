using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Glide;

static class Ui
{
    public static int Start(string[] args)
    {
        using var single = new Mutex(true, "Glide.Bar", out var first);
        if (!first) { try { EventWaitHandle.OpenExisting("Glide.Show").Set(); } catch (WaitHandleCannotBeOpenedException) { } return 0; }
        Native.TakeKeys(System.IO.Path.Combine(AppContext.BaseDirectory, "keys.txt"));
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; var bar = new Bar();
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, "Glide.Show"); ThreadPool.RegisterWaitForSingleObject(show, (_, _) => bar.Dispatcher.InvokeAsync(bar.Summon), null, -1, false);
        if (args is ["--demo", var scope, ..]) bar.Core.Eyes.Scope = new System.Text.RegularExpressions.Regex(scope);
        bar.Prepare(); if (args is not ["--hidden", ..]) bar.Summon(); if (args is ["--demo", _, "settings"]) bar.ShowSetup(true);
        return app.Run();
    }
}

sealed partial class Bar : Window, IStage
{
    public readonly Core Core; readonly Agent agent; readonly Pointer pointer = new(); readonly Marker marker = new(); readonly Ink ink = new(); readonly Tether ring, marks; string circled = ""; readonly List<Action<Native.RECT>> drawn = []; string back = "", fore = ""; VoiceSession? voice; IntPtr h; IntPtr worked; readonly List<string> past = []; int step; bool moved, writing; TaskCompletionSource<bool>? review;
    static readonly string File1 = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Glide", "settings.json");
    readonly System.Windows.Forms.NotifyIcon tray; string Who => Core.Brain.UseGroq ? "Groq" : "Gemini";

    public Bar()
    {
        InitializeComponent(); (Core, var watcher) = Task.Run(() => (new Core(this), new Eyes())).Result; // accessibility objects must be born off the UI thread
        void Post(Action a) => Dispatcher.InvokeAsync(a);
        ring = new(watcher, Post, (r, _) => { if (r[0] is { } at) marker.Mark(at, circled, true); }, marker.Hide, marker.Hide);
        marks = new(watcher, Post, (r, _) => { ink.Unmark(); for (int i = 0; i < r.Length && i < drawn.Count; i++) if (r[i] is { } at) drawn[i](at); }, ink.Unmark, () => { drawn.Clear(); ink.Wipe(); });
         agent = new Agent(Core, this) { Record = true };
        if (Environment.GetEnvironmentVariable("GLIDE_TRACE") is { Length: > 0 } log) { void Put(string t) { lock (tray0) File.AppendAllText(log, t + "\n"); } agent.Trace = Core.Hands.Trace = Core.Brain.Trace = Put; } // tests only
        try { var s = JsonDocument.Parse(File.ReadAllText(File1)).RootElement; pointer.Speed = s.GetProperty("speed").GetDouble(); Core.Brain.UseGroq = s.TryGetProperty("engine", out var en) && en.GetString() == "Groq"; if (s.TryGetProperty("back", out var bk)) Style(bk.GetString() ?? "", s.TryGetProperty("fore", out var fr) ? fr.GetString() ?? "" : ""); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException) { }
        SourceInitialized += (_, _) =>
        {
            h = new WindowInteropHelper(this).Handle; Native.HideFromCapture(h);
            HwndSource.FromHwnd(h).AddHook((IntPtr _, int m, IntPtr _, IntPtr _, ref bool done) => { if (m == 0x312) { done = true; Toggle(); } return 0; });
            if (!Native.RegisterHotKey(h, 1, 0x4006, 0x20)) Say("Ctrl+Shift+Space is taken by another app. Use the tray icon to open Glide.");
        };
        SizeChanged += (_, _) => Settle(); Grip.MouseLeftButtonDown += (_, _) => { DragMove(); moved = true; bottom = Top + ActualHeight; };
        Input.TextChanged += (_, _) => { Hint.Visibility = Input.Text == "" ? Visibility.Visible : Visibility.Collapsed; writing = Input.Text != "" && Input.IsKeyboardFocused; };
        Input.IsKeyboardFocusedChanged += (_, _) => writing = Input.Text != "" && Input.IsKeyboardFocused;
        Input.PreviewKeyDown += Keyed; PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; if (review != null) review.TrySetResult(false); else if (Setup.IsVisible) Setup.Visibility = Visibility.Collapsed; else if (!agent.Busy && voice == null) Dismiss(); } };
        StopBtn.Click += (_, _) => Halt(); MicBtn.Click += (_, _) => Listen(voice == null); Gear.Click += (_, _) => ShowSetup(!Setup.IsVisible);
        Allow.Click += (_, _) => review?.TrySetResult(true); Deny.Click += (_, _) => review?.TrySetResult(false);
        SaveKey.Click += async (_, _) => await StoreKey(); KeyBox.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await StoreKey(); };
        Engine.Click += (_, _) => Choose(!Core.Brain.UseGroq); Label();
        S1.Click += (_, _) => Pace(.45); S2.Click += (_, _) => Pace(1); S3.Click += (_, _) => Pace(9); Fresh.Click += (_, _) => { Core.Brain.Forget(); Core.Hands.Past.Forget(); Setup.Visibility = Visibility.Collapsed; Say("Starting fresh."); }; Quit.Click += (_, _) => Exit();
        Keys.Text = "Ctrl+Shift+Space opens Glide, or stops it while it works.\nEsc twice stops it from anywhere. Moving your mouse pauses it until you let go.";
        Native.DoubleEsc += () => Dispatcher.InvokeAsync(() => { if (agent.Busy || review != null) Halt(); });
        tray = new() { Icon = TrayIcon(), Text = "Glide", Visible = true, ContextMenuStrip = new() }; tray.MouseClick += (_, e) => { if (e.Button == System.Windows.Forms.MouseButtons.Left) Summon(); };
        tray.ContextMenuStrip.Items.Add("Open Glide", null, (_, _) => Summon()); tray.ContextMenuStrip.Items.Add("Settings", null, (_, _) => { Summon(); ShowSetup(true); }); tray.ContextMenuStrip.Items.Add("Quit", null, (_, _) => Exit());
    }
    static System.Drawing.Icon TrayIcon() => System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)!;
    /// <summary>Everything that would otherwise make the first command slow happens now.</summary>
    public void Prepare()
    {
        new WindowInteropHelper(this).EnsureHandle(); pointer.Show(); new WindowInteropHelper(marker).EnsureHandle(); new WindowInteropHelper(ink).EnsureHandle(); Native.WatchUser();
        Task.Run(Core.Brain.Warm);
    }
    void Exit() { Core.Hands.Out.Stop(); Halt(); voice?.Dispose(); tray.Visible = false; tray.Dispose(); Core.Brain.Dispose(); Application.Current.Shutdown(); }

    // ---- showing up -----------------------------------------------------------------------------------------

    static readonly object tray0 = new();
    double bottom;
    void Settle()
    {
        if (!moved) { var a = SystemParameters.WorkArea; Left = a.Left + (a.Width - ActualWidth) / 2; bottom = a.Bottom - 6; }
        Top = Math.Max(SystemParameters.WorkArea.Top, bottom - ActualHeight);
    }
    public void Summon()
    {
        worked = Eyes.Front(); Native.NoActivate(h, false); ShowActivated = true; Show(); Settle(); Native.Activate(h); Activate(); Input.Focus(); Input.SelectAll(); Task.Run(Core.Brain.Warm);
        if (Native.LoadKey(Who) == null) ShowSetup(true);
    }
    void Toggle() { if (agent.Busy || review != null) Halt(); else if (IsVisible && IsActive) Dismiss(); else Summon(); }
    void Dismiss() { Unpoint(); Listen(false); Hide(); if (worked != IntPtr.Zero) Native.Activate(worked); Talk.Visibility = Setup.Visibility = Visibility.Collapsed; }
    void Unpoint() { ring.Stop(); marks.Stop(); drawn.Clear(); marker.Hide(); ink.Wipe(); }
    void Halt() { review?.TrySetResult(false); agent.Stop(); }

    // ---- commands --------------------------------------------------------------------------------------------

    void Keyed(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == 0) { e.Handled = true; if (Input.Text.Trim() == "" && review != null) review.TrySetResult(true); else Submit(Input.Text.Trim()); }
        else if (e.Key == Key.Up && past.Count > 0 && (Input.Text == "" || step > 0)) { e.Handled = true; step = Math.Min(step + 1, past.Count); Input.Text = past[^step]; Input.CaretIndex = Input.Text.Length; }
        else if (e.Key == Key.Down && step > 0) { e.Handled = true; step--; Input.Text = step == 0 ? "" : past[^step]; Input.CaretIndex = Input.Text.Length; }
    }
    async void Submit(string text)
    {
        if (text == "") return; Input.Clear(); writing = false; step = 0; past.Add(text); Setup.Visibility = Visibility.Collapsed;
        if (Native.LoadKey(Who) == null) { ShowSetup(true); return; }
        if (agent.Busy)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(text, @"^(stop|cancel|abort)[.!]?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) { Halt(); return; }
            if (agent.Steer(text)) { if (Core.Hands.Now.Hwnd != IntPtr.Zero) Native.Activate(Core.Hands.Now.Hwnd); return; }
        }
        Working(true); Status("Looking"); Unpoint(); var front = Eyes.Front(); if (front != IntPtr.Zero) Native.Activate(front);
        Finish(await Task.Run(() => agent.Do(text)));
    }
    void Working(bool on)
    {
        Engine.IsEnabled = !on; Engine.Opacity = on ? .45 : 1; StopBtn.Visibility = on ? Visibility.Visible : Visibility.Collapsed; Gear.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        if (on) { Choice.Visibility = Visibility.Collapsed; Talk.Visibility = Visibility.Collapsed; Hint.Text = "Add or change something"; }
        else { Hint.Text = voice != null ? "Listening" : "Tell Glide what to do"; pointer.Leave(); }
    }
    void Finish(Outcome o)
    {
        if (agent.Busy) return; Working(false); if (o.Ok && !o.Asking && o.Text.Length > 12) { Talk.Visibility = Visibility.Collapsed; Reply(o.Text); } else if (o.Text != "Stopped." || voice == null) Say(o.Text);
        if (o.Asking && voice == null) { Native.NoActivate(h, false); Native.Activate(h); Input.Focus(); }
    }
    /// <summary>Answers appear on the screen itself, just above the bar, unless one is already standing next to what it explains.</summary>
    void Reply(string t) { if (ink.Speaking) return; Settle(); UpdateLayout(); Native.GetWindowRect(h, out var r); ink.Card(t, null, r); }
    void Say(string t) { Message.Text = t; Message.Foreground = Theme.Text; Choice.Visibility = Visibility.Collapsed; Talk.Visibility = Visibility.Visible; if (!IsVisible) Show(); }

    // ---- voice ------------------------------------------------------------------------------------------------

    void Listen(bool on)
    {
        if (!on) { if (voice == null) return; voice.Dispose(); voice = null; MicBtn.Foreground = Theme.Muted; MicBtn.ClearValue(ForegroundProperty); MicBtn.ToolTip = "Talk to Glide"; Mark.BeginAnimation(OpacityProperty, null); if (!agent.Busy) Hint.Text = "Tell Glide what to do"; return; }
        if (Native.LoadKey(Who) == null) { ShowSetup(true); return; }
        try
        {
            var v = new VoiceSession(Core, agent); void On(Action a) => Dispatcher.InvokeAsync(() => { if (voice == v) a(); });
            v.Hearing += t => On(() => Hint.Text = t); v.Begun += t => On(() => { Working(true); Unpoint(); Hint.Text = t; }); v.Finished += o => Dispatcher.InvokeAsync(() => Finish(o)); v.Ignored += () => On(() => { if (!agent.Busy) Hint.Text = "Listening"; });
            v.Unclear += () => On(() => { if (!agent.Busy) Hint.Text = "Was that for me? Say \"Glide\" first"; });
            v.Lost += () => On(() => { Listen(false); Say("The microphone stopped. Check that it is plugged in, then click the microphone again."); });
            v.NeedsClick += () => On(() => { if (review != null && !Message.Text.EndsWith(ByHand)) Message.Text += ByHand; }); v.Trouble += t => On(() => { if (agent.Busy) Status(t); else { Hint.Text = "Listening"; Say(t); } });
            v.Listen(); voice = v; MicBtn.Foreground = Theme.Accent; MicBtn.ToolTip = "Stop listening"; Hint.Text = "Listening"; Native.NoActivate(h, true);
            if (worked != IntPtr.Zero) Native.Activate(worked);
            var clock = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) }; clock.Tick += (_, _) => { if (voice != v) { clock.Stop(); Mark.Opacity = 1; } else Mark.Opacity = .45 + .55 * Math.Min(1, v.Vad.Level * 2.5); }; clock.Start();
        }
        catch (InvalidOperationException e) { Say(e.Message); }
    }

    const string ByHand = " Only a click on Allow can do that, not a voice.";

    // ---- settings ---------------------------------------------------------------------------------------------

    public void ShowSetup(bool on)
    {
        Setup.Visibility = on ? Visibility.Visible : Visibility.Collapsed; if (!on) return; Talk.Visibility = Visibility.Collapsed;
        Keys.Text = "Ctrl+Shift+Space opens Glide, or stops it while it works.\nEsc twice stops it from anywhere. Moving your mouse pauses it until you let go." + (Meter.Brief() is { Length: > 0 } t ? "\n" + t : "");
        KeyTitle.Text = Who + " key"; System.Windows.Automation.AutomationProperties.SetName(KeyBox, KeyTitle.Text);
        KeyNote.Text = Native.LoadKey(Who) == null ? $"Glide needs a key from {(Who == "Groq" ? "console.groq.com" : "Google AI Studio")}. The free tier works. It is stored in Windows Credential Manager, not in a file." : "A key is set. Paste a new one to replace it."; Pace(pointer.Speed); if (Native.LoadKey(Who) == null) KeyBox.Focus();
    }
    async Task StoreKey()
    {
        var k = KeyBox.Password.Trim(); if (k == "") return; SaveKey.IsEnabled = false; KeyNote.Text = "Checking the key";
        try
        {
            bool groq = Who == "Groq"; using var r = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, groq ? "https://api.groq.com/openai/v1/models" : "https://generativelanguage.googleapis.com/v1beta/models?pageSize=1");
            if (groq) r.Headers.Authorization = new("Bearer", k); else r.Headers.Add("x-goog-api-key", k);
            using var a = await Core.Http.SendAsync(r);
            if (!a.IsSuccessStatusCode) { KeyNote.Text = $"{Who} did not accept that key. Check that you copied all of it."; return; }
            if (!Native.SaveKey(k, Who)) { KeyNote.Text = "Windows could not store the key."; return; }
            KeyBox.Clear(); KeyNote.Text = "Key saved."; Core.Brain.Forget();
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException or FormatException) { KeyNote.Text = $"Could not reach {Who} to check the key. Check your internet and try again."; }
        finally { SaveKey.IsEnabled = true; }
    }
    /// <summary>Switches between Gemini and Groq. Locked while a task runs, so one conversation never mixes the two.</summary>
    void Choose(bool groq)
    {
        if (agent.Busy) return; bool talking = voice != null; Listen(false); Core.Brain.UseGroq = groq; Label(); Pace(pointer.Speed);
        if (Native.LoadKey(Who) == null) { ShowSetup(true); return; }
        if (Setup.IsVisible) ShowSetup(true); else Say($"Using {Who}. This starts a new conversation."); if (talking) Listen(true); else Input.Focus();
    }
    void Label() { Engine.Content = Who; Engine.ToolTip = $"Using {Who}. Click to switch to {(Core.Brain.UseGroq ? "Gemini" : "Groq")}"; System.Windows.Automation.AutomationProperties.SetName(Engine, $"AI engine: {Who}"); }
    void Pace(double v)
    {
        pointer.Speed = v; foreach (var (b, p) in new[] { (S1, .45), (S2, 1.0), (S3, 9.0) }) { b.Background = p == v ? Theme.Text : Theme.Hover; b.Foreground = p == v ? Theme.Ink : Theme.Text; }
        try { Directory.CreateDirectory(System.IO.Path.GetDirectoryName(File1)!); File.WriteAllText(File1, JsonSerializer.Serialize(new { speed = v, engine = Who, back, fore })); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // ---- what the agent shows ------------------------------------------------------------------------------------

    public bool Writing => writing; public bool Reviewing => review != null; public void Withdraw() => review?.TrySetResult(false);
    public Task Travel(int x, int y, string label) => pointer.Travel(x, y);
    public void Press(int x, int y) => pointer.Press();
    // Without words it marks the step awaiting approval, which stays until answered; it only hides while the person looks elsewhere.
    public void Ring(Native.RECT r, string text, Spot at) => Dispatcher.InvokeAsync(() => { circled = text; ring.Add(at, r, true, 30, text == ""); marker.Mark(r, text); });
    public void Point(Native.RECT r, string text, int number, bool frame, Spot at) => Dispatcher.InvokeAsync(() => { if (number == 1) ink.Clear(); if (marks.Add(at, r, number == 1, 30)) { drawn.Clear(); ink.Unmark(); } int n = number > 1 ? number : 0; drawn.Add(to => ink.Point(to, text, n, frame, true)); ink.Point(r, text, n, frame); });
    public void Card(string text, Native.RECT? near, Spot? at) => Dispatcher.InvokeAsync(() =>
    {
        Native.GetWindowRect(h, out var r); if (near is not { } n || at == null) { ink.Card(text, null, r); return; }
        if (marks.Add(at, n, false, Math.Clamp(10 + text.Length / 14.0, 30, 60))) { drawn.Clear(); ink.Unmark(); } drawn.Add(to => ink.Card(text, to, r, true)); ink.Card(text, n, r);
    });
    public void Wipe() => Dispatcher.InvokeAsync(() => { marks.Stop(); drawn.Clear(); ink.Wipe(); });
    public void Linger(double seconds) { marks.Linger(seconds); ring.Linger(seconds); }
    public void Style(string bg, string fg) => Dispatcher.InvokeAsync(() => { if (Ink.Colour(bg) is { } b) { ink.Back = b; back = bg; } if (Ink.Colour(fg) is { } f) { ink.Fore = f; fore = fg; } Pace(pointer.Speed); });
    public void Through(bool on) => Dispatcher.InvokeAsync(() => { Native.PassThrough(h, on); if (on) pointer.Leave(); });
    public void Clear() => Dispatcher.InvokeAsync(() => { if (review != null) { ring.Stop(); marker.Hide(); } });
    public void Status(string t) => Dispatcher.InvokeAsync(() => { if (agent.Busy || StopBtn.IsVisible) Hint.Text = t; });
    /// <summary>A sound, a box on screen and a Windows notification, without taking the keyboard from whatever the user is doing.</summary>
    public void Alert(string t) => Dispatcher.InvokeAsync(() =>
    {
        System.Media.SystemSounds.Asterisk.Play(); tray.ShowBalloonTip(8000, "Glide", t, System.Windows.Forms.ToolTipIcon.None); if (!IsVisible) { Native.NoActivate(h, true); ShowActivated = false; Show(); }
        Settle(); UpdateLayout(); Native.GetWindowRect(h, out var r); ink.Card(t, null, r);
    });
    public void Note(string t) => Dispatcher.InvokeAsync(() => Say(t));
    static void Later(double s, Action a) { var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(s) }; t.Tick += (_, _) => { t.Stop(); a(); }; t.Start(); }
    /// <summary>Steps aside when the bar itself covers what Glide is about to click.</summary>
    public void MakeRoom(Native.RECT r)
    {
        if (!IsVisibleNow || !Native.GetWindowRect(h, out var b) || r.L > b.R || r.R < b.L || r.T > b.B || r.B < b.T) return;
        Dispatcher.Invoke(() => { var a = SystemParameters.WorkArea; moved = true; bottom = Top > a.Top + a.Height / 2 ? a.Top + ActualHeight + 6 : a.Bottom - 6; Settle(); });
    }
    bool IsVisibleNow => Native.IsWindowVisible(h);
    public async Task<bool> Review(string what, CancellationToken ct)
    {
        var t = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously); var target = Core.Hands.Now.Hwnd;
        await Dispatcher.InvokeAsync(() => { review = t; Message.Text = $"Glide is about to {what}. Go ahead?"; Talk.Visibility = Choice.Visibility = Visibility.Visible; Native.NoActivate(h, false); Native.Activate(h); Activate(); Deny.Focus(); });
        using var reg = ct.Register(() => t.TrySetResult(false));
        // Unanswered means no. An approval covers this one step only.
        var ok = await Task.WhenAny(t.Task, Task.Delay(60000, CancellationToken.None)) == t.Task && t.Task.Result;
        await Dispatcher.InvokeAsync(() => { review = null; Choice.Visibility = Talk.Visibility = Visibility.Collapsed; ring.Stop(); marker.Hide(); }); ct.ThrowIfCancellationRequested();
        Native.Activate(target); await Task.Delay(60, CancellationToken.None); return ok;
    }
}
