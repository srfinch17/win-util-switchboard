using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WinUtilSwitchboard;

/// <summary>One box on the board. A source has no input jack, an output device has no output jack, a pedal has both.</summary>
abstract class Node
{
    public string Id = "";          // stable key, used in the saved board
    public string Title = "";
    public volatile string Sub = "";   // small grey line under the title
    public virtual bool HasIn => true;
    public virtual bool HasOut => true;
    public float Value = 0.5f;      // the knob, 0..1 (pedals only)
    public virtual string? KnobText => null;   // non-null means "draw a knob"
    public volatile string? Error;
    public volatile bool Muted;     // the switch on the box: a source or output goes silent, a pedal passes sound through unchanged
    public volatile float Peak, MaxPeak;
    public double SumSquares; public long Samples;   // for the average level that --run prints

    internal readonly float[] In = new float[Engine.BlockSamples];
    internal readonly float[] Out = new float[Engine.BlockSamples];
    internal int Stamp;

    /// <summary>Fill <paramref name="output"/> with one block. <paramref name="input"/> is the sum of every cable plugged in.</summary>
    public abstract void Process(float[] input, float[] output);

    /// <summary>Called when the first cable is plugged in (true) or the last one pulled (false). Devices open and close here.</summary>
    public virtual void SetActive(bool on) { }
}

sealed record Cable(Node From, Node To);

/// <summary>Moves sound along the cables, one 10 ms block at a time, all in 48 kHz stereo float.</summary>
sealed class Engine
{
    public const int Rate = 48000, BlockFrames = 480, BlockSamples = BlockFrames * 2;

    // Replaced whole on every edit, so the audio thread never sees a half-changed list and needs no lock.
    volatile Node[] nodes = [];
    volatile Cable[] cables = [];
    public Node[] Nodes => nodes;
    public Cable[] Cables => cables;

    int tick;
    Thread? thread;
    volatile bool running;

    public void Add(Node n) => nodes = [.. nodes, n];

    public void Insert(Node n, Node before)
    {
        var list = nodes.ToList();
        list.Insert(list.IndexOf(before), n);
        nodes = [.. list];
    }

    public void Remove(Node n)
    {
        cables = cables.Where(c => c.From != n && c.To != n).ToArray();
        nodes = nodes.Where(x => x != n).ToArray();
    }

    public bool Connect(Node from, Node to)
    {
        if (!CanConnect(from, to)) return false;
        cables = [.. cables, new Cable(from, to)];
        return true;
    }

    /// <summary>
    /// False for a cable that would close a ring (the sound of "to" already reaches "from"). A ring feeds a sound back
    /// into itself: with an echo in it the level doubles every pass and every output is pinned at full volume.
    /// </summary>
    public bool CanConnect(Node from, Node to) =>
        from.HasOut && to.HasIn && from != to && !cables.Any(c => c.From == from && c.To == to) && !Reaches(to, from, 0);

    bool Reaches(Node a, Node b, int depth) =>
        a == b || (depth < 64 && cables.Any(c => c.From == a && Reaches(c.To, b, depth + 1)));

    public void Disconnect(Cable c) => cables = cables.Where(x => x != c).ToArray();

    public void Tick()
    {
        tick++;
        var cs = cables;
        foreach (var n in nodes) Compute(n, cs);
    }

    float[] Compute(Node n, Cable[] cs)
    {
        // Stamped before its inputs are read. Connect refuses rings, so this only guards against one arriving some other way.
        if (n.Stamp == tick) return n.Out;
        n.Stamp = tick;
        Array.Clear(n.In);
        foreach (var c in cs)
        {
            if (c.To != n) continue;
            var src = Compute(c.From, cs);
            for (int i = 0; i < BlockSamples; i++) n.In[i] += src[i];
        }
        bool muted = n.Muted;
        if (!n.HasOut)
        {
            // An output: measured before the clamp, so a mix that is too loud shows on the meter as over 1.
            if (muted) Array.Clear(n.In);
            Measure(n, n.In);
            for (int i = 0; i < BlockSamples; i++) n.In[i] = Math.Clamp(n.In[i], -1f, 1f);
            n.Process(n.In, n.Out);
        }
        else
        {
            // A pedal that is off still listens, so its memory is fresh when it is switched on (no blip of old sound).
            if (muted && n.HasIn) { n.Process(n.In, n.Out); Array.Copy(n.In, n.Out, BlockSamples); }
            else
            {
                n.Process(n.In, n.Out);   // a muted source still runs, so its device buffer keeps draining
                if (muted) Array.Clear(n.Out);
            }
            Measure(n, n.Out);
        }
        return n.Out;
    }

    static void Measure(Node n, float[] block)
    {
        float peak = 0;
        foreach (var v in block) { peak = Math.Max(peak, Math.Abs(v)); n.SumSquares += v * v; }
        n.Samples += BlockSamples;
        n.Peak = Math.Max(peak, n.Peak * 0.85f);
        n.MaxPeak = Math.Max(peak, n.MaxPeak);
    }

    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

    public void Start()
    {
        if (running) return;
        running = true;
        thread = new Thread(() =>
        {
            timeBeginPeriod(1);   // without this Sleep(1) lasts about 15 ms and the sound stutters
            var sw = Stopwatch.StartNew();
            long done = 0;
            while (running)
            {
                long due = sw.ElapsedMilliseconds / 10;
                if (due - done > 10) done = due - 1;   // the PC stalled: skip ahead instead of bursting
                for (; done < due; done++) Tick();
                Thread.Sleep(1);
            }
            timeEndPeriod(1);
        })
        { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "switchboard engine" };
        thread.Start();
    }

    public void Stop()
    {
        running = false;
        thread?.Join(500);
        thread = null;
    }
}
