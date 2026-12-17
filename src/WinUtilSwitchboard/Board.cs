using System.Text.Json;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace WinUtilSwitchboard;

/// <summary>What is saved between runs. Cables are kept by id, so one to an unplugged device comes back when the device does.</summary>
sealed class BoardFile
{
    public List<string> Apps { get; set; } = [];
    public List<string[]> Cables { get; set; } = [];
    public Dictionary<string, float> Knobs { get; set; } = [];
}

/// <summary>The engine plus this PC's devices plus the saved cables. "live" false builds the board without opening any device.</summary>
sealed class Board : IDisposable
{
    // SWITCHBOARD_DIR lets a test run use its own board and leave the real one alone.
    public static readonly string DefaultDir = Environment.GetEnvironmentVariable("SWITCHBOARD_DIR") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "win-util-switchboard");

    public readonly Engine Engine = new();
    public readonly Soundboard Soundboard = new();
    public readonly string Dir;
    public readonly string[] Sounds;
    public string SoundsDir => Path.Combine(Dir, "sounds");

    readonly BoardFile file;
    readonly bool live;
    readonly Dictionary<string, float[]> loaded = [];
    string FilePath => Path.Combine(Dir, "board.json");

    public Board(string dir, bool live)
    {
        Dir = dir; this.live = live;
        Directory.CreateDirectory(dir);
        try { file = JsonSerializer.Deserialize<BoardFile>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException) { file = new(); }

        DefaultSounds.Write(SoundsDir);
        Sounds = Directory.GetFiles(SoundsDir)
            .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".wav" or ".mp3").Order().ToArray();

        using var devices = new MMDeviceEnumerator();
        foreach (var d in devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)) Engine.Add(new MicSource(d));
        Engine.Add(new AppSource(null));
        foreach (var a in file.Apps) Engine.Add(new AppSource(a));
        Engine.Add(Soundboard);
        Engine.Add(new Tone());
        Engine.Add(new VolumePedal());
        Engine.Add(new PitchPedal());
        Engine.Add(new RobotPedal());
        Engine.Add(new EchoPedal());
        foreach (var d in devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)) Engine.Add(new DeviceSink(d));

        foreach (var n in Engine.Nodes) if (file.Knobs.TryGetValue(n.Id, out float v)) n.Value = Math.Clamp(v, 0, 1);
        foreach (var pair in file.Cables)
            if (pair.Length == 2 && ById(pair[0]) is { } from && ById(pair[1]) is { } to) Engine.Connect(from, to);
        Refresh();
        if (live) Engine.Start();
    }

    Node? ById(string id) => Engine.Nodes.FirstOrDefault(n => n.Id == id);

    /// <summary>Finds a box by exact id, or by a piece of its title. Null when nothing or more than one box matches.</summary>
    public Node? Find(string text)
    {
        var hits = Engine.Nodes.Where(n => n.Id.Equals(text, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (hits.Length == 0) hits = Engine.Nodes.Where(n => n.Title.Contains(text, StringComparison.OrdinalIgnoreCase)).ToArray();
        return hits.Length == 1 ? hits[0] : null;
    }

    public bool Connect(Node from, Node to)
    {
        if (!Engine.Connect(from, to)) return false;
        file.Cables.Add([from.Id, to.Id]);
        Save(); Refresh();
        return true;
    }

    public void Disconnect(Cable c)
    {
        Engine.Disconnect(c);
        file.Cables.RemoveAll(p => p.Length == 2 && p[0] == c.From.Id && p[1] == c.To.Id);
        Save(); Refresh();
    }

    public Node? AddApp(string processName)
    {
        if (ById("app:" + processName) != null) return null;
        var n = new AppSource(processName);
        Engine.Insert(n, Soundboard);   // keeps the apps together, above the soundboard
        file.Apps.Add(processName);
        Save(); Refresh();
        return n;
    }

    public void RemoveApp(Node n)
    {
        if (n is not AppSource { ProcessName: { } name }) return;
        Engine.Remove(n);
        n.SetActive(false);
        file.Apps.Remove(name);
        file.Cables.RemoveAll(p => p.Contains(n.Id));
        Save(); Refresh();
    }

    public void SaveKnobs()
    {
        foreach (var n in Engine.Nodes) if (n.KnobText != null) file.Knobs[n.Id] = n.Value;
        Save();
    }

    public void Play(int index)
    {
        if (index < 0 || index >= Sounds.Length) return;
        try
        {
            if (!loaded.TryGetValue(Sounds[index], out var data)) loaded[Sounds[index]] = data = Soundboard.Load(Sounds[index]);
            Soundboard.Play(data);
            Soundboard.Error = null;
        }
        catch (Exception e) { Soundboard.Error = e.Message; }
    }

    void Save() => File.WriteAllText(FilePath, JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true }));

    /// <summary>Opens the devices that have a cable and closes the ones that do not, so an unused mic is never listening.</summary>
    void Refresh()
    {
        if (!live) return;
        var cables = Engine.Cables;
        foreach (var n in Engine.Nodes) n.SetActive(cables.Any(c => c.From == n || c.To == n));
    }

    public void Dispose()
    {
        Engine.Stop();
        foreach (var n in Engine.Nodes) n.SetActive(false);
    }
}

/// <summary>Three made-up noises, written once so the soundboard works before any file is added.</summary>
static class DefaultSounds
{
    public static void Write(string dir)
    {
        if (Directory.Exists(dir)) return;
        Directory.CreateDirectory(dir);
        Save(dir, "1 boing", Make(0.7, (t, _) => Math.Sin(2 * Math.PI * (150 * t + 40 * (1 - Math.Exp(-7 * t)) + 0.8 * Math.Sin(2 * Math.PI * 22 * t))) * Math.Exp(-4 * t)));
        Save(dir, "2 air horn", Make(1.1, (t, d) => (Saw(392 * t) + Saw(494 * t) + Saw(587 * t)) / 3 * Math.Min(1, Math.Min(t * 60, (d - t) * 12))));
        double[] notes = [233, 220, 208, 196];
        double cycles = 0;   // added up sample by sample, so a pitch that bends stays one smooth note
        Save(dir, "3 sad trombone", Make(2.0, (t, d) =>
        {
            int i = Math.Min(3, (int)(t / 0.38));
            double into = t - i * 0.38, f = notes[i] * (i == 3 ? 1 - 0.04 * into + 0.012 * Math.Sin(2 * Math.PI * 6 * into) : 1);
            double env = Math.Min(1, into * 40) * (i == 3 ? Math.Min(1, (d - t) * 3) : Math.Min(1, (0.38 - into) * 25));
            cycles += f / Engine.Rate;
            return Saw(cycles) * 0.6 * env;
        }));
    }

    static double Saw(double cycles)   // a buzzy brass-like wave built from its first six harmonics
    {
        double v = 0;
        for (int k = 1; k <= 6; k++) v += Math.Sin(2 * Math.PI * k * cycles) / k;
        return v * 0.55;
    }

    static float[] Make(double seconds, Func<double, double, double> f)
    {
        var a = new float[(int)(seconds * Engine.Rate)];
        for (int i = 0; i < a.Length; i++) a[i] = (float)(0.5 * f(i / (double)Engine.Rate, seconds));
        return a;
    }

    static void Save(string dir, string name, float[] mono)
    {
        using var w = new WaveFileWriter(Path.Combine(dir, name + ".wav"), new WaveFormat(Engine.Rate, 16, 1));
        w.WriteSamples(mono, 0, mono.Length);
    }
}
