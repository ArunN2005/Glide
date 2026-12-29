using System.Diagnostics;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace Glide;

/// <summary>Tests only: a person who reads the card, moves the mouse and allows the step.</summary>
sealed class Hears : IStage { public void Alert(string text) => Console.WriteLine($"(alert at {DateTime.Now:HH:mm:ss.f}: {text})"); }
sealed class Approves : IStage
{
    public async Task<bool> Review(string what, CancellationToken ct) { Console.WriteLine($"(card: Glide is about to {what})"); for (int i = 0; i < 12; i++) { Native.PersonMove(i % 2 == 0 ? 12 : -12, 3); await Task.Delay(15, ct); } Console.WriteLine("(person: Allow)"); return true; }
}

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        string? Opt(string n) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        if (args.Length == 0 || args[0] is "--hidden" or "--demo") return Ui.Start(args);
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)) { AutoFlush = true });
        // COM accessibility calls belong on a multithreaded apartment, not on this STA thread.
        int code = 0; Exception? fail = null;
        var t = new Thread(() => { try { code = Cli(args, Opt).GetAwaiter().GetResult(); } catch (Exception e) { fail = e; } }); t.TrySetApartmentState(ApartmentState.MTA); t.Start(); t.Join();
        if (fail != null) { Console.WriteLine(fail); return 2; }
        return code;
    }

    static async Task<int> Cli(string[] args, Func<string, string?> opt)
    {
        if (args[0] == "--store-key") { Console.WriteLine(Native.SaveKey(Console.ReadLine()!.Trim(), args[1]) ? "saved" : "failed"); return 0; }
        if (args[0] == "--try-keys") { int n = Native.TakeKeys(args[1], "Trial"); bool ok = Native.LoadKey("GeminiTrial") != null && Native.LoadKey("GeminiTrial") == Native.LoadKey(); Native.SaveKey("", "GeminiTrial"); Native.SaveKey("", "GroqTrial"); Console.WriteLine($"{n} keys taken, match {ok}, file left {File.Exists(args[1])}"); return 0; } // tests only
        Net.Rehearse(Environment.GetEnvironmentVariable("GLIDE_TEST_SERVER")); // tests only, and only an address on this PC
        if (args[0] == "--trial") return await Trial.Run();
        if (args[0] == "--timings") { Console.WriteLine(Meter.Report()); return 0; }
        if (args[0] == "--selftest") { Sensitive.SelfTest(); Private.SelfTest(); Agent.SelfTest(); Meant.SelfTest(); Ears.SelfTest(); Proof.SelfTest(); Eyes.SelfTest(); Brain.SelfTest(); Quick.SelfTest(); return 0; }
        var tells = opt("--marks") != null ? new Tells(new Eyes()) : null; var core = new Core(opt("--person") == "approve" ? new Approves() : tells ?? (IStage)new Hears()); core.Hands.Out.Trace = Console.WriteLine; if (opt("--scope") is { } sc) core.Eyes.Scope = new Regex(sc); if (opt("--engine") == "groq") core.Brain.UseGroq = true;
        if (opt("--prove") is { } cases)
        {
            // Scores made-up endings with the real checker, using the same words the app uses when finishing early.
            var list = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(cases))!.AsArray();
            foreach (var group in list.Chunk(4)) await Task.WhenAll(group.Select(async c => { var p = await core.Guard.Proven((string)c!["goal"]!, (string?)c["claim"] ?? "Everything requested is done.", (string)c["did"]!, (string)c["screen"]!); lock (list) Console.WriteLine($"{p:0.000}\t{c["finished"]}\t{c["name"]}"); }));
            return 0;
        }
        if (opt("--peek") is { } name)
        {
            // Reads a window in the background, without touching focus, mouse or keyboard.
            var t0 = Stopwatch.StartNew(); IntPtr ph = default; while (ph == default && t0.ElapsedMilliseconds < 9000) { ph = Native.TopWindows().FirstOrDefault(x => Native.Title(x).Contains(name)); if (ph == default) await Task.Delay(30); }
            if (args.Contains("--activate")) { Native.Activate(ph); await Task.Delay(150); }
            t0.Restart(); var o = "";
            for (int i = 0; i < 8; i++) { var s = core.Eyes.Look(ph); o += $" {t0.ElapsedMilliseconds}:{s.Nodes.Count}{(s.Nodes.Any(n => n.Role == "document") ? "D" : "")}({s.Ms:0}ms)"; await Task.Delay(120); }
            Console.WriteLine(name + o); if (!o.Contains('D')) { Console.WriteLine(Native.Diag(ph)); Console.WriteLine(core.Eyes.Look(ph).Full()); } return 0;
        }
        Native.WatchUser();
        if (opt("--window") is { } w)
        {
            var h = Native.TopWindows().FirstOrDefault(x => Regex.IsMatch(Native.Title(x), w) && core.Eyes.Allowed(x));
            if (h == default) { Console.WriteLine("window not found"); return 3; }
            Native.Activate(h); await Task.Delay(150);
        }
        if (args.Contains("--snap"))
        {
            for (int i = 0; i < 4; i++) { var s = core.Eyes.Look(); Console.WriteLine($"# {s.Nodes.Count} controls, {s.Ms:0} ms, {s.Full().Length} chars"); if (i == 3) Console.WriteLine(s.Full()); }
            return 0;
        }
        if (opt("--do") is { } lines)
        {
            core.Hands.Trace = Console.WriteLine; core.Hands.Goal = opt("--goal") ?? "test"; core.Hands.Fresh();
            // {name} stands for the id of the control whose line contains that text, so tests need no fixed ids.
            foreach (var raw in lines.Split(";;"))
            {
                bool bad = false;
                var line = Regex.Replace(raw, @"\{([^}]*)\}", m => { var n = core.Hands.Now.Nodes.FirstOrDefault(x => x.Line.Contains(m.Groups[1].Value)); if (n == null) bad = true; return n?.Id.ToString() ?? "?"; });
                if (bad) { Console.WriteLine("missing " + raw); Console.WriteLine(core.Hands.Now.Full()); return 4; }
                var sw = Stopwatch.StartNew(); Console.WriteLine($"{await core.Hands.Run(line, default)}  [{sw.ElapsedMilliseconds} ms]");
            }
            if (tells != null && opt("--person") is { } does) { Native.Rehearsal = true; await Task.Delay(700); var c = tells.At; if (does == "wheel") { Native.SetCursorPos(c.X, c.Y); Native.PersonWheel(); } else Native.PersonClick(c.X, c.Y); }
            if (opt("--marks") is { } wait) for (int i = 0; i < int.Parse(wait) * 20 && !tells!.Gone; i++) await Task.Delay(50);
            if (args.Contains("--show")) Console.WriteLine(core.Hands.Now.Full());
            return 0;
        }
        if (opt("--voice") is { } wav)
        {
            // Plays a recording into the same path the microphone uses, at real speed.
            var agent = new Agent(core, new Quiet()) { Trace = Console.WriteLine }; core.Hands.Trace = Console.WriteLine; core.Brain.Trace = Console.WriteLine; await core.Brain.Warm();
            using var v = new VoiceSession(core, agent); var end = new TaskCompletionSource<Outcome>(); var clock = new Stopwatch(); bool playing = true; Outcome? latest = null; string words = "";
            v.Trace = Console.WriteLine; core.Ears.Trace = Console.WriteLine; v.Hearing += t => words = t; v.Begun += _ => { clock.Restart(); Console.WriteLine("(request understood)"); }; v.Ignored += () => Console.WriteLine("(ignored)"); v.Trouble += t => Console.WriteLine("(trouble: " + t + ")");
            v.Finished += o => { latest = o; if (!playing) end.TrySetResult(o); };
            var pcm = File.ReadAllBytes(wav)[44..]; var t0 = Stopwatch.StartNew(); int sent = 0;
            void Push(byte[] d) { for (int i = 0; i < d.Length; i += 1280) { v.Vad.Feed(d.AsSpan(i, Math.Min(1280, d.Length - i))); sent += 40; while (t0.ElapsedMilliseconds < sent) Thread.Sleep(2); } }
            await Task.Run(() => { Push(new byte[6400]); Push(pcm); Push(new byte[32000]); }); playing = false; for (int i = 0; i < 40 && !agent.Busy && latest == null; i++) await Task.Delay(100); if (!agent.Busy) end.TrySetResult(latest ?? new("(nothing was asked)", false, false, 0, 0, 0));
            var r = await end.Task.WaitAsync(TimeSpan.FromSeconds(35)); Console.WriteLine($"heard: {words}\n= {(r.Ok ? "DONE" : r.Asking ? "ASKS" : "STOPPED")} {r.Text}\n  {clock.ElapsedMilliseconds / 1000.0:0.0} s, {r.Steps + 1} model turns, {r.ThinkMs / 1000:0.0} s thinking, {core.Brain.Fallbacks} fallbacks"); return 0;
        }
        if (opt("--run") is { } goal)
        {
            var agent = new Agent(core, new Quiet()) { Trace = Console.WriteLine }; core.Hands.Trace = Console.WriteLine; core.Brain.Trace = Console.WriteLine;
            await core.Brain.Warm();
            if (opt("--person") == "approve") Native.Rehearsal = true; else
            if (opt("--person") is { } act)
            {
                // Rehearses the person interrupting: "esc 1500", "nudge 1500", "say 1500 do something else".
                Native.Rehearsal = true; var a = act.Split(' ', 3); var since = new Stopwatch(); Native.DoubleEsc += () => { Console.WriteLine($"(esc esc reached Glide after {since.ElapsedMilliseconds} ms)"); agent.Stop(); };
                _ = Task.Run(async () =>
                {
                    while (!agent.Busy) await Task.Delay(5); await Task.Delay(int.Parse(a[1])); Console.WriteLine("(person: " + act + ")"); since.Start();
                    if (a[0] == "esc") { Native.PersonEsc(); await Task.Delay(120); Native.PersonEsc(); while (agent.Busy) await Task.Delay(2); Console.WriteLine($"(stopped {since.ElapsedMilliseconds} ms after the first Esc)"); }
                    else if (a[0] == "say") { foreach (var line in a[2].Split(";;")) Console.WriteLine($"(steered: {agent.Steer(line)})"); }
                    else for (int i = 0; i < 60; i++) { Native.PersonMove(i % 20 < 10 ? 9 : -9, 2); await Task.Delay(16); }
                });
            }
            foreach (var g in goal.Split(";;"))
            {
                Console.WriteLine("> " + g); var o = await agent.Do(g.Trim());
                Console.WriteLine($"= {(o.Ok ? "DONE" : o.Asking ? "ASKS" : "STOPPED")} {o.Text}\n  {o.Seconds:0.0} s, {o.Steps + 1} model turns, {o.ThinkMs / 1000:0.0} s thinking, {core.Brain.Fallbacks} fallbacks");
            }
            for (int i = 0; i < 400 && core.Hands.Out.Count > 0; i++) await Task.Delay(100); // whatever it promised to watch for
            return 0;
        }
        // One process, many commands on stdin: lets the test suite run without paying start-up each time.
        if (args.Contains("--serve"))
        {
            core.Hands.Trace = Console.WriteLine; Console.WriteLine("ready"); int shot = 0;
            while (Console.ReadLine() is { } l)
            {
                var j = System.Text.Json.JsonDocument.Parse(l).RootElement; core.Hands.Goal = j.GetProperty("goal").GetString()!;
                if (opt("--window") is { } again && Native.TopWindows().FirstOrDefault(x => Regex.IsMatch(Native.Title(x), again)) is var th && th != default && !Native.Activate(th)) Console.WriteLine("could not activate; front app is " + Native.App(Native.GetForegroundWindow()));
                core.Hands.Fresh();
                if (opt("--shots") is { } dir) File.WriteAllBytes(Path.Combine(dir, $"{++shot}.jpg"), core.Eyes.Shot(core.Hands.Now.Hwnd).Jpeg);
                foreach (var raw in j.GetProperty("steps").EnumerateArray())
                {
                    string miss = "";
                    var line = Regex.Replace(raw.GetString()!, @"\{([^}]*)\}", m => { var n = core.Hands.Now.Nodes.FirstOrDefault(x => x.Line.Contains(m.Groups[1].Value)) ?? core.Hands.Found(m.Groups[1].Value); if (n == null) miss = m.Value; return n?.Id.ToString() ?? "?"; });
                    if (miss != "") { Console.WriteLine($"missing {miss}\n{core.Hands.Now.Full()}"); break; }
                    var sw = Stopwatch.StartNew(); Console.WriteLine($"{await core.Hands.Run(line, default)}  [{sw.ElapsedMilliseconds} ms]");
                }
                Console.WriteLine("<<end>>");
            }
            return 0;
        }
        return 1;
    }
}

/// <summary>Wires the pieces together once for both the app and the test runner.</summary>
sealed class Core
{
    public readonly HttpClient Http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(10), ConnectTimeout = TimeSpan.FromSeconds(6) }) { Timeout = TimeSpan.FromSeconds(25) };
    public readonly Eyes Eyes = new(); public readonly Hands Hands; public readonly Guard Guard; public readonly Brain Brain; public readonly Apps Apps = new(); public readonly Ears Ears;
    /// <summary>Asked at most once about a sentence whose words alone do not tell whether it was meant for Glide. Null when nobody answers in time.</summary>
    public async Task<double?> ForGlide(string said, string task) => await Guard.ForGlide(said, task) ?? (Brain.UseGroq && Net.Key("Gemini") == null ? await groq.Quick("A computer assistant called Glide works the user's PC by voice. Other people may be in the room. Decide whether a sentence was said to the assistant as something it should do or answer now, not to a person, on a phone or by a video.", $"{(task == "" ? "The assistant is idle and listening." : "The assistant is busy with: " + Eyes.Clip(task, 200))}\nThe microphone heard: {Eyes.Clip(said, 300)}", default) is { } y ? y ? .85 : .1 : null : null);
    readonly Groq groq;
    public Core(IStage stage) { Guard = new(Http, () => Net.Key("Gemini")); Ears = new(Http, Net.Key); Hands = new(Eyes, Guard, stage, Apps); groq = new Groq(Http, () => Net.Key("Groq")); Brain = new(Http, () => Net.Key("Gemini"), groq); Hands.Craft = Brain.Craft; Hands.Sketch = Brain.Sketch; Hands.Judge = (w, s, _) => Guard.Happened(w, s); Hands.Out = new(() => new Eyes { Scope = Eyes.Scope }, Guard.Happened, stage.Alert); Guard.Warm(); }
}
