using System.Runtime.InteropServices;

namespace Glide;

/// <summary>Splits microphone audio into utterances on this PC. Silence is never uploaded. Pause fires a quarter of a second into every silence, before it is sure that the sentence is over.</summary>
sealed class Vad(Action begin, Action<byte[]> frame, Action end, Action? pause = null)
{
    const int Bytes = 640; // 20 ms of 16 kHz mono
    double floor = 120; int loud, quiet, spoken; bool open; readonly Queue<byte[]> pre = new(); readonly List<byte> part = []; readonly double[] last = new double[60]; int at, known;
    public double Level { get; private set; }
    public bool Open => open;
    public void Feed(ReadOnlySpan<byte> pcm) { foreach (var b in pcm) { part.Add(b); if (part.Count == Bytes) { One([.. part]); part.Clear(); } } }
    void One(byte[] f)
    {
        double sum = 0; var s = MemoryMarshal.Cast<byte, short>(f); foreach (var v in s) sum += (double)v * v; var rms = Math.Sqrt(sum / s.Length);
        // Speech dips between syllables, a fan does not. So the quietest moment of the last second or so is the room itself, even while something is heard.
        last[at++ % last.Length] = rms; known = Math.Min(known + 1, last.Length); if (known == last.Length) floor = Math.Max(floor, floor * .9 + last.Min() * .1);
        Level = Level * .6 + Math.Min(1, rms / 5000) * .4; bool voice = rms > Math.Max(260, floor * (open ? 2.0 : 3.2));
        if (!open)
        {
            if (!voice) floor = floor * .97 + rms * .03;
            pre.Enqueue(f); if (pre.Count > 16) pre.Dequeue(); loud = voice ? loud + 1 : Math.Max(0, loud - 1);
            if (loud >= 5) { open = true; quiet = spoken = 0; begin(); while (pre.TryDequeue(out var p)) frame(p); }
            return;
        }
        frame(f); spoken++; quiet = voice ? 0 : quiet + 1; if (quiet == 12) pause?.Invoke();
        // Half a second of silence ends the utterance. Capped so background noise cannot hold it open.
        if (quiet >= 26 || spoken > 1500) { open = false; loud = 0; end(); }
    }
}

sealed unsafe class Mic : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Fmt { public ushort tag, ch; public uint rate, bps; public ushort align, bits, cb; }
    [StructLayout(LayoutKind.Sequential)] struct Hdr { public IntPtr data; public uint len, rec; public IntPtr user; public uint flags, loops; public IntPtr next, res; }
    [DllImport("winmm")] static extern int waveInOpen(out IntPtr h, uint dev, ref Fmt f, IntPtr cb, IntPtr inst, uint flags);
    [DllImport("winmm")] static extern int waveInPrepareHeader(IntPtr h, Hdr* w, int s);
    [DllImport("winmm")] static extern int waveInUnprepareHeader(IntPtr h, Hdr* w, int s);
    [DllImport("winmm")] static extern int waveInAddBuffer(IntPtr h, Hdr* w, int s);
    [DllImport("winmm")] static extern int waveInStart(IntPtr h);
    [DllImport("winmm")] static extern int waveInReset(IntPtr h);
    [DllImport("winmm")] static extern int waveInClose(IntPtr h);
    readonly AutoResetEvent ready = new(false); volatile bool stop; readonly Thread thread;
    public Mic(Vad vad, Action lost)
    {
        var f = new Fmt { tag = 1, ch = 1, rate = 16000, bps = 32000, align = 2, bits = 16 };
        if (waveInOpen(out var h, uint.MaxValue, ref f, ready.SafeWaitHandle.DangerousGetHandle(), 0, 0x50000) != 0) throw new InvalidOperationException("No microphone is available, or Windows is blocking access to it.");
        thread = new(() =>
        {
            const int N = 6, Len = 1280; int size = sizeof(Hdr); var hdr = (Hdr*)NativeMemory.AllocZeroed((nuint)(N * size)); var mem = (byte*)NativeMemory.Alloc(N * Len);
            for (int i = 0; i < N; i++) { hdr[i].data = (IntPtr)(mem + i * Len); hdr[i].len = Len; waveInPrepareHeader(h, hdr + i, size); waveInAddBuffer(h, hdr + i, size); }
            waveInStart(h); int at = 0; long last = Environment.TickCount64;
            while (!stop)
            {
                ready.WaitOne(200); if (Environment.TickCount64 - last > 4000) { lost(); break; } // unplugged, or taken away by Windows
                while (!stop && (hdr[at].flags & 1) != 0) { last = Environment.TickCount64; vad.Feed(new ReadOnlySpan<byte>((void*)hdr[at].data, (int)hdr[at].rec)); hdr[at].flags &= ~1u; waveInAddBuffer(h, hdr + at, size); at = (at + 1) % N; }
            }
            waveInReset(h); for (int i = 0; i < N; i++) waveInUnprepareHeader(h, hdr + i, size); waveInClose(h); NativeMemory.Free(hdr); NativeMemory.Free(mem);
        }) { IsBackground = true, Name = "microphone" };
        thread.Start();
    }
    public void Dispose() { stop = true; ready.Set(); thread.Join(500); }
}

/// <summary>
/// Listens without getting in the way. A running task goes on while someone speaks. Only when the words are known, and were meant for Glide, does anything happen:
/// a lone "stop" stops at once, a request changes the running task or starts a new one, and everything else is forgotten.
/// </summary>
sealed class VoiceSession : IDisposable
{
    enum Part { Begin, Sound, Pause, End }
    readonly Agent agent; readonly Ears ears; readonly Func<string, string, Task<double?>> meant; readonly System.Threading.Channels.Channel<(Part Kind, byte[]? Pcm)> q = System.Threading.Channels.Channel.CreateUnbounded<(Part, byte[]?)>(); Mic? mic; readonly CancellationTokenSource life = new(); readonly object gate = new(); string held = ""; int turn;
    public readonly Vad Vad; public Action<string>? Trace;
    /// <summary>Words while they are spoken. Only when Glide is idle: during a task other people may be talking, and that is not put on the screen.</summary>
    public event Action<string>? Hearing;
    public event Action<string>? Begun; public event Action<Outcome>? Finished; /// <summary>It was not for Glide, or there was nothing to stop. Unclear: nobody could tell, and nothing was running.</summary>
    public event Action? Ignored; /// <summary>Someone said yes to a card. Voice cannot allow a step.</summary>
    public event Action? Unclear, NeedsClick; public event Action<string>? Trouble; public Task Last = Task.CompletedTask;
    public VoiceSession(Core core, Agent agent)
    {
        this.agent = agent; ears = core.Ears; ears.UseGroq = core.Brain.UseGroq; ears.Partly += OnPartly; meant = core.ForGlide;
        Vad = new(() => q.Writer.TryWrite((Part.Begin, null)), p => q.Writer.TryWrite((Part.Sound, p)), () => q.Writer.TryWrite((Part.End, null)), () => q.Writer.TryWrite((Part.Pause, null)));
        _ = Task.Run(ears.Warm); _ = Task.Run(Pump); _ = Task.Run(Keep);
    }
    public void Listen() => mic = new Mic(Vad, () => Lost?.Invoke());
    public event Action? Lost;
    /// <summary>Keeps the speech line ready between sentences, so the first words after a long silence are not the slow ones.</summary>
    async Task Keep() { try { while (true) { await Task.Delay(5000, life.Token); if (!Vad.Open && q.Reader.Count == 0) await ears.Warm(); } } catch (OperationCanceledException) { } }
    void OnPartly(string t) { if (!agent.Busy) Hearing?.Invoke(Whole(t)); }
    string Whole(string t) { lock (gate) return held == "" ? t : held + " " + t; }

    async Task Pump()
    {
        try
        {
            await foreach (var (kind, pcm) in q.Reader.ReadAllAsync(life.Token))
                try
                {
                    switch (kind)
                    {
                        case Part.Begin: lock (gate) turn++; await ears.Begin(life.Token); break;
                        case Part.Sound: await ears.Hear(pcm!, life.Token); break;
                        // Already understood as a lone "stop", and then silence: no need to wait for the end of the sentence.
                        case Part.Pause: if (ears.Sofar != "" && Meant.Judge(ears.Sofar, agent.Now) == Ear.Stop) { Trace?.Invoke("(voice: stop)"); agent.Stop(); } break;
                        case Part.End:
                            if (await ears.End(life.Token) is { } said) { Said(said); break; }
                            var sound = ears.Sound(); if (sound.Length < 9600) break;
                            // The live line failed. Asking again takes seconds, so listening goes on meanwhile.
                            _ = Task.Run(async () => { try { Said(await ears.Again(sound, life.Token)); } catch (BrainException e) { Trouble?.Invoke(e.Message); } catch (OperationCanceledException) { } }); break;
                    }
                }
                catch (System.Net.WebSockets.WebSocketException) { }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>A sentence is complete. If it stopped where people pause to think, the next words are waited for and joined to it.</summary>
    void Said(string text)
    {
        if (!text.Any(char.IsLetterOrDigit)) { Ignored?.Invoke(); return; }
        // A stop is a stop, whatever half sentence came before it.
        if (Meant.Judge(text, agent.Now) == Ear.Stop) { lock (gate) held = ""; _ = Task.Run(() => Decide(text)); return; }
        // A name such as "From" can sound like half a sentence. A correction that follows replaces it.
        if (Meant.Corrects(text)) lock (gate) held = "";
        text = Whole(text); int mine; lock (gate) { held = ""; mine = turn; }
        // Talk between people is dropped here and now, so that it cannot be joined to a request that follows.
        if (Meant.Unfinished(text) && Meant.Judge(text, agent.Now) != Ear.Aside)
        {
            lock (gate) held = text;
            _ = Task.Run(async () => { for (int calm = 0; ;) { await Task.Delay(100); lock (gate) { if (held != text) return; calm = Vad.Open ? 0 : calm + 1; if (calm < (turn == mine ? 15 : 50)) continue; held = ""; } await Decide(text); return; } });
            return;
        }
        _ = Task.Run(() => Decide(text));
    }
    async Task Decide(string text)
    {
        var now = agent.Now; var ear = Meant.Judge(text, now); bool doubtful = false;
        if (ear == Ear.Unsure && Private.Holds(text)) ear = Ear.Aside; // a password or card number said in the room is nobody's business
        if (ear == Ear.Unsure)
        {
            // Asked once, whatever comes back. If the task it may have been about is over by then, it is dropped. While a task runs, no clear answer means: not meant for Glide.
            var p = await meant(text, now.Busy ? now.Goal : ""); if (now.Busy && !agent.Busy) { Ignored?.Invoke(); return; }
            ear = p >= (now.Busy ? .7 : .5) ? Ear.Act : Ear.Aside; doubtful = ear == Ear.Act && p < .8; if (ear == Ear.Aside && !now.Busy) { Trace?.Invoke($"(voice: asked, {p:0.00}, not for Glide, forgotten)"); Unclear?.Invoke(); return; }
            Trace?.Invoke($"(voice: asked, {p:0.00})");
        }
        Trace?.Invoke($"(voice: {(ear is Ear.Act or Ear.Stop ? ear.ToString().ToLowerInvariant() + ": " + text : "not for Glide, forgotten")})");
        switch (ear)
        {
            case Ear.Stop: agent.Stop(); if (!now.Busy) Ignored?.Invoke(); return;
            case Ear.Act: if (!agent.Steer(text, doubtful)) { if (!now.Asked && !now.Halted) text = Meant.Bare(text); Begun?.Invoke(text); Last = Run(text, doubtful); } return;
            default: if (now.Card && Meant.Agrees(text)) NeedsClick?.Invoke(); else Ignored?.Invoke(); return;
        }
    }
    async Task Run(string text, bool doubtful) { var o = await agent.Do(text, true, doubtful); Finished?.Invoke(o); }
    public void Dispose() { ears.Partly -= OnPartly; mic?.Dispose(); life.Cancel(); lock (gate) held = ""; ears.Dispose(); }
}
