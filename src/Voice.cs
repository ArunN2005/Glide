using System.Runtime.InteropServices;

namespace Glide;

/// <summary>Splits microphone audio into utterances on this PC. Silence is never uploaded.</summary>
sealed class Vad(Action begin, Action<byte[]> frame, Action end)
{
    const int Bytes = 640; // 20 ms of 16 kHz mono
    double floor = 120; int loud, quiet, spoken; bool open; readonly Queue<byte[]> pre = new(); readonly List<byte> part = [];
    public double Level { get; private set; }
    public void Feed(ReadOnlySpan<byte> pcm) { foreach (var b in pcm) { part.Add(b); if (part.Count == Bytes) { One([.. part]); part.Clear(); } } }
    void One(byte[] f)
    {
        double sum = 0; var s = MemoryMarshal.Cast<byte, short>(f); foreach (var v in s) sum += (double)v * v; var rms = Math.Sqrt(sum / s.Length);
        Level = Level * .6 + Math.Min(1, rms / 5000) * .4; bool voice = rms > Math.Max(260, floor * (open ? 2.0 : 3.2));
        if (!open)
        {
            if (!voice) floor = floor * .97 + rms * .03;
            pre.Enqueue(f); if (pre.Count > 16) pre.Dequeue(); loud = voice ? loud + 1 : Math.Max(0, loud - 1);
            if (loud >= 5) { open = true; quiet = spoken = 0; begin(); while (pre.TryDequeue(out var p)) frame(p); }
            return;
        }
        frame(f); spoken++; quiet = voice ? 0 : quiet + 1;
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
    public Mic(Vad vad)
    {
        var f = new Fmt { tag = 1, ch = 1, rate = 16000, bps = 32000, align = 2, bits = 16 };
        if (waveInOpen(out var h, uint.MaxValue, ref f, ready.SafeWaitHandle.DangerousGetHandle(), 0, 0x50000) != 0) throw new InvalidOperationException("No microphone is available, or Windows is blocking access to it.");
        thread = new(() =>
        {
            const int N = 6, Len = 1280; int size = sizeof(Hdr); var hdr = (Hdr*)NativeMemory.AllocZeroed((nuint)(N * size)); var mem = (byte*)NativeMemory.Alloc(N * Len);
            for (int i = 0; i < N; i++) { hdr[i].data = (IntPtr)(mem + i * Len); hdr[i].len = Len; waveInPrepareHeader(h, hdr + i, size); waveInAddBuffer(h, hdr + i, size); }
            waveInStart(h); int at = 0;
            while (!stop)
            {
                ready.WaitOne(200);
                while (!stop && (hdr[at].flags & 1) != 0) { vad.Feed(new ReadOnlySpan<byte>((void*)hdr[at].data, (int)hdr[at].rec)); hdr[at].flags &= ~1u; waveInAddBuffer(h, hdr + at, size); at = (at + 1) % N; }
            }
            waveInReset(h); for (int i = 0; i < N; i++) waveInUnprepareHeader(h, hdr + i, size); waveInClose(h); NativeMemory.Free(hdr); NativeMemory.Free(mem);
        }) { IsBackground = true, Name = "microphone" };
        thread.Start();
    }
    public void Dispose() { stop = true; ready.Set(); thread.Join(500); }
}

/// <summary>Streams each utterance straight into the model and starts acting at every natural pause, so work begins before a long request is finished.</summary>
sealed class VoiceSession : IDisposable
{
    readonly Core core; readonly Agent agent; readonly System.Threading.Channels.Channel<(int Kind, byte[]? Pcm)> q = System.Threading.Channels.Channel.CreateUnbounded<(int, byte[]?)>(); Mic? mic; string heard = "", goal = ""; readonly CancellationTokenSource life = new();
    public readonly Vad Vad; public event Action<string>? Hearing; public event Action<string>? Begun; public event Action<Outcome>? Finished; public Task Last = Task.CompletedTask;
    public VoiceSession(Core core, Agent agent)
    {
        this.core = core; this.agent = agent; core.Brain.Heard += OnHeard;
        Vad = new(() => q.Writer.TryWrite((0, null)), p => q.Writer.TryWrite((1, p)), () => q.Writer.TryWrite((2, null)));
        _ = Task.Run(Pump);
    }
    public void Listen() => mic = new Mic(Vad);
    void OnHeard(string t) { heard += t; Hearing?.Invoke(heard.Trim()); }
    async Task Pump()
    {
        bool open = false;
        try
        {
            await foreach (var (kind, pcm) in q.Reader.ReadAllAsync(life.Token))
                try
                {
                    if (kind == 0)
                    {
                        bool mid = agent.Busy; if (mid) { agent.Stop(); while (agent.Busy) await Task.Delay(10); }
                        heard = ""; await core.Brain.SpeechStart((mid ? $"(You were in the middle of: {goal}. The user is speaking now. Continue that task with what they say, unless they replace or cancel it.)\n" : "The user is speaking to you now.\n") + agent.Opening(null), life.Token); if (!mid) goal = ""; open = true;
                    }
                    else if (kind == 1 && open) await core.Brain.Audio(pcm!, life.Token);
                    else if (kind == 2 && open)
                    {
                        open = false; Begun?.Invoke(heard); string before = goal;
                        Last = Run(before);
                    }
                }
                catch (BrainException e) { open = false; Finished?.Invoke(new(e.Message, false, false, 0, 0, 0)); }
                catch (System.Net.WebSockets.WebSocketException) { open = false; Finished?.Invoke(new("The voice connection dropped. Please say that again.", false, false, 0, 0, 0)); _ = core.Brain.Warm(); }
        }
        catch (OperationCanceledException) { }
    }
    async Task Run(string before)
    {
        string Goal() { goal = (before == "" ? "" : before + ". Then: ") + heard.Trim(); return goal; }
        var o = await agent.Continue(Goal, core.Brain.SpeechEnd); if (o.Ok) goal = ""; Finished?.Invoke(o);
    }
    public void Dispose() { core.Brain.Heard -= OnHeard; mic?.Dispose(); life.Cancel(); }
}
