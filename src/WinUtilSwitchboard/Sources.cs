using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace WinUtilSwitchboard;

static class Audio
{
    public static readonly WaveFormat Format = WaveFormat.CreateIeeeFloatWaveFormat(Engine.Rate, 2);

    public static ISampleProvider To48kStereo(ISampleProvider s)
    {
        if (s.WaveFormat.Channels == 1) s = new MonoToStereoSampleProvider(s);
        else if (s.WaveFormat.Channels > 2) s = new MultiplexingSampleProvider([s], 2);
        if (s.WaveFormat.SampleRate != Engine.Rate) s = new WdlResamplingSampleProvider(s, Engine.Rate);
        return s;
    }
}

sealed class Tone : Node
{
    double phase;
    public Tone() { Id = "tone"; Title = "Test tone"; Sub = "a quiet beep, to check a route"; }
    public override bool HasIn => false;
    public override void Process(float[] input, float[] output)
    {
        for (int i = 0; i < output.Length; i += 2)
        {
            output[i] = output[i + 1] = 0.1f * (float)Math.Sin(phase);
            phase += 2 * Math.PI * 440 / Engine.Rate;
        }
        phase %= 2 * Math.PI;
    }
}

/// <summary>The sound effect buttons. Each press adds one "voice" that plays to its end; voices overlap.</summary>
sealed class Soundboard : Node
{
    readonly List<(float[] Data, int Pos)> voices = [];
    public Soundboard() { Id = "soundboard"; Title = "Soundboard"; Sub = "the sound effect buttons below"; }
    public override bool HasIn => false;

    public void Play(float[] data) { lock (voices) voices.Add((data, 0)); }

    public override void Process(float[] input, float[] output)
    {
        Array.Clear(output);
        lock (voices)
        {
            for (int v = voices.Count - 1; v >= 0; v--)
            {
                var (data, pos) = voices[v];
                int n = Math.Min(output.Length, data.Length - pos);
                for (int i = 0; i < n; i++) output[i] += data[pos + i];
                if (pos + n >= data.Length) voices.RemoveAt(v); else voices[v] = (data, pos + n);
            }
        }
    }

    /// <summary>Reads a whole wav or mp3 into memory as 48 kHz stereo.</summary>
    public static float[] Load(string path)
    {
        using var reader = new AudioFileReader(path);
        var p = Audio.To48kStereo(reader);
        var all = new List<float>();
        var buf = new float[Engine.Rate];
        for (int n; (n = p.Read(buf, 0, buf.Length)) > 0;) all.AddRange(buf.AsSpan(0, n));
        return [.. all];
    }
}

/// <summary>A source whose sound arrives from another thread (a mic, an app). Holds a small cushion so it does not crackle.</summary>
abstract class BufferedSource : Node
{
    protected volatile BufferedWaveProvider? buf;
    ISampleProvider? chain;
    bool primed;
    public override bool HasIn => false;

    protected void SetFormat(WaveFormat f)
    {
        if (f is WaveFormatExtensible x) f = x.ToStandardWaveFormat();
        var b = new BufferedWaveProvider(f) { BufferDuration = TimeSpan.FromMilliseconds(500), DiscardOnBufferOverflow = true, ReadFully = false };
        chain = Audio.To48kStereo(b.ToSampleProvider());
        primed = false;
        buf = b;
    }

    public override void Process(float[] input, float[] output)
    {
        Array.Clear(output);
        var b = buf; var c = chain;
        if (b == null || c == null) return;
        double ms = b.BufferedDuration.TotalMilliseconds;
        if (!primed) { if (ms < 40) return; primed = true; }
        // shortcut: clocks drift, so when the cushion grows past 200 ms it is dropped (one click, roughly every 15+ minutes); upgrade to a drift-correcting resampler if that is audible.
        if (ms > 200) { b.ClearBuffer(); primed = false; return; }
        if (c.Read(output, 0, output.Length) < output.Length) primed = false;   // ran dry: rebuild the cushion
    }
}

sealed class MicSource : BufferedSource
{
    readonly MMDevice dev;
    WasapiCapture? cap;
    public MicSource(MMDevice d) { dev = d; Id = "mic:" + d.ID; Title = d.FriendlyName; Sub = "microphone / input"; }

    public override void SetActive(bool on)
    {
        if (on && cap == null)
        {
            try
            {
                cap = new WasapiCapture(dev, true, 20);
                SetFormat(cap.WaveFormat);
                cap.DataAvailable += (_, e) => buf?.AddSamples(e.Buffer, 0, e.BytesRecorded);
                cap.StartRecording();
                Error = null;
            }
            catch (Exception e) { Error = e.Message; cap?.Dispose(); cap = null; }
        }
        else if (!on && cap != null)
        {
            try { cap.StopRecording(); cap.Dispose(); } catch { }
            cap = null; buf = null;
        }
    }
}

/// <summary>One app's sound, or (name null) everything this PC plays except the switchboard itself.</summary>
sealed class AppSource : BufferedSource
{
    public readonly string? ProcessName;
    Thread? thread;
    volatile bool stop;

    public AppSource(string? processName)
    {
        ProcessName = processName;
        Id = processName == null ? "system" : "app:" + processName;
        Title = processName ?? "All PC sound";
        Sub = processName == null ? "everything playing, except this app" : "app";
    }

    /// <summary>The apps worth offering: the ones making sound right now first, then every app with a window.</summary>
    public static List<(string Name, bool HasSound)> Choices()
    {
        var list = new List<(string, bool)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { System.Diagnostics.Process.GetCurrentProcess().ProcessName };
        try
        {
            using var devices = new MMDeviceEnumerator();
            foreach (var d in devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                var sessions = d.AudioSessionManager.Sessions;
                for (int i = 0; i < sessions.Count; i++)
                {
                    int pid = (int)sessions[i].GetProcessID;
                    if (pid == 0) continue;   // 0 is Windows' own system sounds
                    try { string name = System.Diagnostics.Process.GetProcessById(pid).ProcessName; if (seen.Add(name)) list.Add((name, true)); }
                    catch (ArgumentException) { }   // the process ended while we looked
                }
            }
        }
        catch (System.Runtime.InteropServices.COMException) { }
        foreach (var p in System.Diagnostics.Process.GetProcesses().Where(p => p.MainWindowTitle.Length > 0).OrderBy(p => p.ProcessName))
            if (seen.Add(p.ProcessName)) list.Add((p.ProcessName, false));
        return list;
    }

    public override void SetActive(bool on)
    {
        if (on && thread == null)
        {
            stop = false;
            SetFormat(Audio.Format);
            thread = new Thread(Run) { IsBackground = true, Name = "capture " + Title };
            thread.Start();
        }
        else if (!on && thread != null)
        {
            stop = true;
            thread.Join(1500);
            thread = null; buf = null;
        }
    }

    void Run()
    {
        while (!stop)
        {
            try
            {
                System.Diagnostics.Process? p = null;
                if (ProcessName != null)
                {
                    // shortcut: takes the oldest process with this name plus its children (right for browsers and games); upgrade to a per-window picker if two copies of one app must be told apart.
                    p = System.Diagnostics.Process.GetProcessesByName(ProcessName).OrderBy(StartedAt).FirstOrDefault();
                    if (p == null) { Error = "not running"; Nap(); continue; }
                }
                Error = null;
                ProcessLoopback.Capture(p?.Id ?? Environment.ProcessId, includeTree: p != null,
                    (bytes, n) => buf?.AddSamples(bytes, 0, n),
                    () => !stop && (p == null || !p.HasExited));
            }
            catch (Exception e) { Error = e.Message; Nap(); }
        }
    }

    void Nap() { for (int i = 0; i < 10 && !stop; i++) Thread.Sleep(100); }

    static DateTime StartedAt(System.Diagnostics.Process p) { try { return p.StartTime; } catch { return DateTime.MaxValue; } }
}

/// <summary>A speaker, headset or virtual cable. Everything plugged into it is mixed and played.</summary>
sealed class DeviceSink : Node
{
    readonly MMDevice dev;
    WasapiOut? wo;
    volatile BufferedWaveProvider? buf;
    readonly byte[] bytes = new byte[Engine.BlockSamples * 4];
    static readonly byte[] Cushion = new byte[Engine.Rate * 8 * 40 / 1000];   // 40 ms of silence

    public DeviceSink(MMDevice d) { dev = d; Id = "out:" + d.ID; Title = d.FriendlyName; Sub = "output"; }
    public override bool HasOut => false;

    public override void SetActive(bool on)
    {
        if (on && wo == null)
        {
            try
            {
                var b = new BufferedWaveProvider(Audio.Format) { BufferDuration = TimeSpan.FromSeconds(1), DiscardOnBufferOverflow = true, ReadFully = true };
                wo = new WasapiOut(dev, AudioClientShareMode.Shared, true, 50);
                wo.Init(b);
                wo.Play();
                buf = b;
                Error = null;
            }
            catch (Exception e) { Error = e.Message; wo?.Dispose(); wo = null; }
        }
        else if (!on && wo != null)
        {
            buf = null;
            try { wo.Dispose(); } catch { }
            wo = null;
        }
    }

    public override void Process(float[] input, float[] output)
    {
        var b = buf;
        if (b == null) return;
        for (int i = 0; i < input.Length; i++) input[i] = Math.Clamp(input[i], -1f, 1f);
        Buffer.BlockCopy(input, 0, bytes, 0, bytes.Length);
        if (b.BufferedBytes == 0) b.AddSamples(Cushion, 0, Cushion.Length);
        if (b.BufferedDuration.TotalMilliseconds > 250) return;   // device is slower than us: drop a block to stay current
        b.AddSamples(bytes, 0, bytes.Length);
    }
}
