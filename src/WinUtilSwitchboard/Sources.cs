using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace WinUtilSwitchboard;

/// <summary>Sound already in memory, handed to a player a piece at a time.</summary>
sealed class Samples(float[] data) : ISampleProvider
{
    int pos;
    public WaveFormat WaveFormat => Audio.Format;
    public int Read(float[] buffer, int offset, int count)
    {
        int n = Math.Min(count, data.Length - pos);
        Array.Copy(data, pos, buffer, offset, n);
        pos += n;
        return n;
    }
}

static class Audio
{
    /// <summary>Windows names a device "Headphones (Some Headset)". The first part is the box's title, the second its small line.</summary>
    public static (string Title, string Sub) Split(string friendlyName)
    {
        int at = friendlyName.IndexOf(" (");
        return at > 0 && friendlyName.EndsWith(')') ? (friendlyName[..at], friendlyName[(at + 2)..^1]) : (friendlyName, "");
    }

    public static readonly WaveFormat Format = WaveFormat.CreateIeeeFloatWaveFormat(Engine.Rate, 2);

    /// <summary>
    /// Stretches or squeezes stereo sound from one count of frames to another by straight-line blending. Used one frame
    /// per block (0.2%, not audible) so that each side of a device follows that device's clock: no two clocks agree.
    /// </summary>
    public static void Fit(float[] from, int fromFrames, float[] to, int toFrames)
    {
        if (fromFrames == toFrames) { Array.Copy(from, to, toFrames * 2); return; }
        for (int i = 0; i < toFrames; i++)
        {
            float at = i * (fromFrames - 1f) / (toFrames - 1), mix = at - (int)at;
            int a = (int)at * 2, z = Math.Min(a + 2, fromFrames * 2 - 2);
            to[i * 2] = from[a] + (from[z] - from[a]) * mix;
            to[i * 2 + 1] = from[a + 1] + (from[z + 1] - from[a + 1]) * mix;
        }
    }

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
    public Tone() { Id = "tone"; Title = "Test tone"; Sub = "a beep to test a route"; }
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
    public Soundboard() { Id = "soundboard"; Title = "Soundboard"; Sub = "the buttons below"; }
    public override bool HasIn => false;

    public void Play(float[] data) { lock (voices) voices.Add((data, 0)); }
    public void StopAll() { lock (voices) voices.Clear(); }

    /// <summary>The slider above the pads, 0 to 1. Squared on the way to the sound, so the middle of the slider sounds like half.</summary>
    public volatile float Volume = 1;
    float gain = 1;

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
        // glides to a new volume over the block: a jump would click
        float to = Volume * Volume, step = (to - gain) / output.Length;
        if (to != 1 || gain != 1)
            for (int i = 0; i < output.Length; i++) output[i] *= gain + step * (i + 1);
        gain = to;
    }

    /// <summary>Reads a whole wav or mp3 into memory as 48 kHz stereo.</summary>
    public static float[] Load(string path)
    {
        // No length limit here: a long song someone put in the sounds folder themselves must keep playing.
        var all = new List<float>();
        foreach (var block in Clips.Read(path)) all.AddRange(block);
        return [.. all];
    }
}

/// <summary>A source whose sound arrives from another thread (a mic, an app). Holds a small cushion so it does not crackle.</summary>
abstract class BufferedSource : Node
{
    protected volatile BufferedWaveProvider? buf;
    ISampleProvider? chain;
    bool primed;
    readonly float[] taken = new float[Engine.BlockSamples + 2];
    public int RanDry, Backlogs;   // times the device delivered too late, and times we fell far behind it: --run prints them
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
        if (!primed) { if (ms < 60) return; primed = true; }
        if (ms > 200) { b.ClearBuffer(); primed = false; Backlogs++; return; }   // we stalled: drop the backlog instead of playing it late
        // The cushion slowly drains or fills as the clocks drift. Follow the device: when it runs low take one frame
        // less than a block and stretch it, when it runs high take one more and squeeze it.
        int frames = Engine.BlockFrames + (ms < 40 ? -1 : ms > 90 ? 1 : 0), want = frames * 2;
        int got = c.Read(taken, 0, want);
        if (got < want) { Array.Clear(taken, got, want - got); primed = false; RanDry++; }   // ran dry: rebuild the cushion
        Audio.Fit(taken, frames, output, Engine.BlockFrames);
    }
}

sealed class MicSource : BufferedSource
{
    readonly MMDevice dev;
    WasapiCapture? cap;
    public MicSource(MMDevice d) { dev = d; Id = "mic:" + d.ID; (Title, Sub) = Audio.Split(d.FriendlyName); }

    public override void SetActive(bool on)
    {
        if (on && cap == null)
        {
            try
            {
                cap = new WasapiCapture(dev, true, 20);
                SetFormat(cap.WaveFormat);
                cap.DataAvailable += (_, e) => buf?.AddSamples(e.Buffer, 0, e.BytesRecorded);
                cap.RecordingStopped += (_, e) => { if (e.Exception != null) Error = "stopped (unplugged?): press Rescan"; };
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
        Sub = processName == null ? "every app, a game too" : "only this app's sound";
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

/// <summary>An output that writes what is plugged in to a wav file: one file per plug-in, so you can hear what your friends hear.</summary>
sealed class Recorder : Node
{
    public const int MaxMinutes = 10;   // a forgotten cable must not fill the disk
    public readonly string Dir;
    internal long MaxSamples = (long)MaxMinutes * 60 * Engine.Rate * 2;
    WaveFileWriter? writer;
    long written;
    bool full;   // stopped at the limit: stays stopped until the cable is pulled, whatever else changes on the board

    public Recorder(string dir) { Dir = dir; Id = "recorder"; Title = "Recorder"; Sub = Idle; }
    const string Idle = "plug in to record";
    public override bool HasOut => false;

    public override void SetActive(bool on)
    {
        lock (this)
        {
            if (on && writer == null && !full)
            {
                try
                {
                    Directory.CreateDirectory(Dir);
                    string name = DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss"), path = Path.Combine(Dir, name + ".wav");
                    for (int i = 2; File.Exists(path); i++) path = Path.Combine(Dir, $"{name} ({i}).wav");   // two plug-ins in one second
                    writer = new WaveFileWriter(path, new WaveFormat(Engine.Rate, 16, 2));
                    written = 0; Error = null;
                    Sub = "recording " + Path.GetFileName(path);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Error = e.Message; }
            }
            else if (!on) { Close(); full = false; Error = null; }
        }
    }

    void Close() { writer?.Dispose(); writer = null; Sub = Idle; }

    public override void Process(float[] input, float[] output)
    {
        lock (this)
        {
            if (writer == null) return;
            writer.WriteSamples(input, 0, input.Length);
            written += input.Length;
            if (written >= MaxSamples) { Close(); full = true; Error = $"stopped at {MaxMinutes} minutes: pull the plug and plug in again"; }
        }
    }
}

/// <summary>
/// The cushion of sound between the engine and one output device. The device takes sound at its own pace, so the
/// cushion is steered: one frame more per block when it runs low, one less when it runs high.
/// </summary>
sealed class OutCushion
{
    public readonly BufferedWaveProvider Wave = new(Audio.Format) { BufferDuration = TimeSpan.FromSeconds(1), DiscardOnBufferOverflow = true, ReadFully = true };
    public double LowMs = double.MaxValue, HighMs;   // the smallest and largest cushion seen, for --run
    public int RanDry;                               // times the device found nothing to play (the first fill counts as one)
    readonly float[] fitted = new float[Engine.BlockSamples + 2];
    readonly byte[] bytes = new byte[(Engine.BlockSamples + 2) * 4];
    static readonly byte[] Silence = new byte[Engine.Rate * 8 * 40 / 1000];   // 40 ms

    public void Write(float[] block)
    {
        double ms = Wave.BufferedDuration.TotalMilliseconds;
        if (Wave.BufferedBytes == 0) { Wave.AddSamples(Silence, 0, Silence.Length); RanDry++; ms = 40; }
        else { LowMs = Math.Min(LowMs, ms); HighMs = Math.Max(HighMs, ms); }
        if (ms > 250) return;   // far behind (the PC stalled badly): drop a block to catch up at once
        int frames = Engine.BlockFrames + (ms < 40 ? 1 : ms > 80 ? -1 : 0);   // 40 ms kept in hand rides out a short freeze of the PC
        Audio.Fit(block, Engine.BlockFrames, fitted, frames);
        Buffer.BlockCopy(fitted, 0, bytes, 0, frames * 8);
        Wave.AddSamples(bytes, 0, frames * 8);
    }
}

/// <summary>A speaker, headset or virtual cable. Everything plugged into it is mixed and played.</summary>
sealed class DeviceSink : Node
{
    readonly MMDevice dev;
    WasapiOut? wo;
    volatile OutCushion? cushion;
    public OutCushion? Cushion => cushion;

    public DeviceSink(MMDevice d) { dev = d; Id = "out:" + d.ID; (Title, Sub) = Audio.Split(d.FriendlyName); }
    public override bool HasOut => false;

    public override void SetActive(bool on)
    {
        if (on && wo == null)
        {
            try
            {
                var c = new OutCushion();
                wo = new WasapiOut(dev, AudioClientShareMode.Shared, true, 50);
                wo.PlaybackStopped += (_, e) => { if (e.Exception != null) Error = "stopped (unplugged?): press Rescan"; };
                wo.Init(c.Wave);
                wo.Play();
                cushion = c;
                Error = null;
            }
            catch (Exception e) { Error = e.Message; wo?.Dispose(); wo = null; }
        }
        else if (!on && wo != null)
        {
            cushion = null;
            try { wo.Dispose(); } catch { }
            wo = null;
        }
    }

    public override void Process(float[] input, float[] output) => cushion?.Write(input);
}