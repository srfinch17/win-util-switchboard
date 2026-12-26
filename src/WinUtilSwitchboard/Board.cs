using System.Text.Json;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace WinUtilSwitchboard;

/// <summary>What is saved between runs. Cables are kept by id, so one to an unplugged device comes back when the device does.</summary>
sealed class BoardFile
{
    public List<string> Apps { get; set; } = [];
    public List<string>? Pedals { get; set; }   // null in a board saved before pedals could be added: the four originals
    public List<string[]> Cables { get; set; } = [];
    public Dictionary<string, float> Knobs { get; set; } = [];
    public List<string> Muted { get; set; } = [];
    public Dictionary<string, CableNote>? Notes { get; set; }   // keyed "from id>to id"
    public List<string>? Pads { get; set; }   // the sound files in pad order; null = by name. A file not listed comes after these.
    public Dictionary<string, PadNote>? PadNotes { get; set; }   // keyed by the sound's file name
    public int? PadsHeight { get; set; }   // how tall the person made the soundboard half, in pixels at 100% scaling
    public float? PadsVolume { get; set; }  // the slider above the pads, 0 to 1; null = full
}

/// <summary>What a person chose for one pad. Null means "as it comes": the picture guessed from the name, the key from its place.</summary>
sealed class PadNote
{
    public string? Icon { get; set; }   // one emoji
    public string? Key { get; set; }    // "Ctrl+Alt+F5"
}

/// <summary>What a person added to one cable: a name on its tag, its own look, and the pins it is routed through.</summary>
sealed class CableNote
{
    public string? Tag { get; set; }
    public string? Look { get; set; }          // Rubber, Cloth, Neon or Wire; null = the theme's own
    public List<float[]>? Pins { get; set; }   // each [x as a share of the board's width, y in pixels at 100% scaling]
    public bool Empty => string.IsNullOrWhiteSpace(Tag) && Look == null && Pins is not { Count: > 0 };
}

/// <summary>
/// The engine plus this PC's devices plus the saved cables. "live" false builds the board without opening any device.
/// "devices" replaces this PC's real microphones and outputs with the given boxes (the tests' simulated PC).
/// </summary>
sealed class Board : IDisposable
{
    // SWITCHBOARD_DIR lets a test run use its own board and leave the real one alone.
    public static readonly string DefaultDir = Environment.GetEnvironmentVariable("SWITCHBOARD_DIR") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "win-util-switchboard");

    public static readonly (string Kind, string Name)[] PedalKinds =
        [("volume", "Volume"), ("pitch", "Voice changer"), ("robot", "Robot"), ("echo", "Echo"),
         ("fuzz", "Fuzz"), ("wobble", "Wobble"), ("phone", "Telephone")];

    public readonly Engine Engine = new();
    public readonly Soundboard Soundboard = new();
    public readonly Recorder Recorder;
    public readonly string Dir;
    public string[] Sounds { get; private set; } = [];
    public string SoundsDir => Path.Combine(Dir, "sounds");
    public string FilePath => Path.Combine(Dir, "board.json");
    /// <summary>The file as this board last read or wrote it. A window compares it with the disk to notice an outside change.</summary>
    public string SavedText { get; private set; } = "";

    readonly BoardFile file;
    readonly List<string> pedals;
    readonly bool live;
    readonly Dictionary<string, float[]> loaded = [];

    public Board(string dir, bool live, IEnumerable<Node>? devices = null)
    {
        Dir = dir; this.live = live;
        Directory.CreateDirectory(dir);
        bool fresh = !File.Exists(FilePath);
        try { SavedText = Patiently(() => File.ReadAllText(FilePath)); file = JsonSerializer.Deserialize<BoardFile>(SavedText) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException)
        {
            file = new();
            // An unreadable board is kept beside the new one, not silently overwritten by the next save.
            if (e is JsonException) try { File.Copy(FilePath, FilePath + ".unreadable", true); } catch (IOException) { }
        }
        // A hand-edited file can hold nulls where lists belong.
        file.Apps ??= []; file.Cables ??= []; file.Knobs ??= []; file.Muted ??= [];
        file.Apps.RemoveAll(string.IsNullOrEmpty);
        file.Cables.RemoveAll(p => p == null);
        pedals = file.Pedals ??= PedalKinds.Take(4).Select(k => "pedal:" + k.Kind).ToList();   // a new board starts with the four originals
        pedals.RemoveAll(string.IsNullOrEmpty);
        // Notes too: a pin far off the board or not a number would hang or break the drawing.
        if (file.Notes != null)
        {
            // A note with no saved cable (a recorder cable is never saved) must not land on the next cable between those two boxes.
            var saved = file.Cables.Where(p => p.Length == 2).Select(p => p[0] + ">" + p[1]).ToHashSet();
            foreach (var (key, note) in file.Notes.ToArray())
            {
                if (note == null || !saved.Contains(key)) { file.Notes.Remove(key); continue; }
                if (note.Tag is { Length: > 40 }) note.Tag = note.Tag[..40];
                note.Pins = note.Pins?.Where(p => p is { Length: 2 } && float.IsFinite(p[0]) && float.IsFinite(p[1]))
                    .Take(40).Select(p => new[] { Math.Clamp(p[0], 0, 1), Math.Clamp(p[1], 0, 4000) }).ToList();
            }
        }

        DefaultSounds.Write(SoundsDir);
        ReloadSounds();

        var found = devices?.ToList();
        if (found == null)
        {
            using var e = new MMDeviceEnumerator();
            found = [.. e.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active).Select(d => new MicSource(d)),
                     .. e.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).Select(d => new DeviceSink(d))];
        }
        foreach (var d in found.Where(d => !d.HasIn)) Engine.Add(d);
        Engine.Add(new AppSource(null));
        foreach (var a in file.Apps) Engine.Add(new AppSource(a));
        Engine.Add(Soundboard);
        Engine.Add(new Tone());
        foreach (var id in pedals) if (MakePedal(id) is { } p) Engine.Add(p);
        foreach (var d in found.Where(d => !d.HasOut)) Engine.Add(d);
        Engine.Add(Recorder = new Recorder(Path.Combine(dir, "recordings")));

        Soundboard.Volume = PadsVolume;
        foreach (var n in Engine.Nodes)
        {
            if (file.Knobs.TryGetValue(n.Id, out float v)) n.Value = Math.Clamp(v, 0, 1);
            n.Muted = file.Muted.Contains(n.Id);
        }
        foreach (var pair in file.Cables)
            if (pair.Length == 2 && ById(pair[0]) is { } from && ById(pair[1]) is { } to) Engine.Connect(from, to);
        // A brand new board on a real PC: the pads are plugged into the speakers, so the first click makes a sound.
        if (fresh && live && devices == null) HearPads();
        Refresh();
        if (live) Engine.Start();
    }

    /// <summary>The speakers or headset this PC plays on (never a virtual cable), or null.</summary>
    public Node? Speakers()
    {
        string? id = null;
        if (live || Engine.Nodes.Any(n => n is DeviceSink))
            try { using var e = new MMDeviceEnumerator(); using var d = e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); id = "out:" + d.ID; }
            catch (Exception) { }   // no speakers at all
        bool Real(Node n) => n.Id.StartsWith("out:") && !n.Title.Contains("cable", StringComparison.OrdinalIgnoreCase);
        return Engine.Nodes.FirstOrDefault(n => n.Id == id && Real(n)) ?? Engine.Nodes.FirstOrDefault(Real);
    }

    /// <summary>Plugs the soundboard into the speakers (and switches both on). False when there are no speakers.</summary>
    public bool HearPads()
    {
        if (Speakers() is not { } to) return false;
        SetMuted(Soundboard, false); SetMuted(to, false);
        if (!Engine.Cables.Any(c => c.From == Soundboard && c.To == to)) Connect(Soundboard, to);
        return true;
    }

    /// <summary>The box games and voice chat hear as a microphone (VB-CABLE's "CABLE Input"), or null when no virtual cable is installed.</summary>
    public Node? VirtualCable => Engine.Nodes.FirstOrDefault(n => n.Id.StartsWith("out:") && n.Title.Contains("cable", StringComparison.OrdinalIgnoreCase) && !n.Title.Contains("16"))
        ?? Engine.Nodes.FirstOrDefault(n => n.Id.StartsWith("out:") && n.Title.Contains("cable", StringComparison.OrdinalIgnoreCase));

    /// <summary>The microphone Windows itself uses for calls (never the virtual cable's own end), or null when the PC has none.</summary>
    public Node? Microphone()
    {
        string? id = null;
        if (live || Engine.Nodes.Any(n => n is MicSource))
            try { using var e = new MMDeviceEnumerator(); using var d = e.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications); id = "mic:" + d.ID; }
            catch (Exception) { }   // no microphone at all
        bool Real(Node n) => n.Id.StartsWith("mic:") && !n.Title.Contains("cable", StringComparison.OrdinalIgnoreCase);
        // Not "the first in the list": that can be Stereo Mix, which would send every sound on the PC to her friends.
        return Engine.Nodes.FirstOrDefault(n => n.Id == id && Real(n))
            ?? Engine.Nodes.FirstOrDefault(n => Real(n) && !n.Title.Contains("mix", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The usual voice-chat patch: the pads and the microphone into the virtual cable, the pads into the speakers too.
    /// False when there is no virtual cable. "mic" is the microphone that now reaches the cable, or null when none was found.
    /// </summary>
    public bool PlugVoiceChat(out Node? mic)
    {
        mic = null;
        if (VirtualCable is not { } cable) return false;
        SetMuted(cable, false);
        mic = PluggedMics.FirstOrDefault(m => Ends(m).Contains(cable)) ?? Microphone();
        if (mic != null) SetMuted(mic, false);
        foreach (var from in new Node?[] { Soundboard, mic })
            if (from != null && !Ends(from).Contains(cable)) Connect(from, cable);
        HearPads();
        return true;
    }

    /// <summary>
    /// The speaker the pads play on although Windows now plays on another (a headset was plugged in since), or null.
    /// Null too when the pads reach the current speakers, or reach no speaker at all.
    /// </summary>
    public Node? PadsOnOldSpeaker()
    {
        if (Speakers() is not { } now || Ends(Soundboard).Contains(now)) return null;
        return Engine.Cables.Where(c => c.From == Soundboard && c.To.Id.StartsWith("out:") && !c.To.Title.Contains("cable", StringComparison.OrdinalIgnoreCase)).Select(c => c.To).FirstOrDefault();
    }

    /// <summary>Takes the pads' cable out of the speaker Windows no longer plays on and plugs it into the one it does.</summary>
    public void MovePadsToSpeakers()
    {
        if (PadsOnOldSpeaker() is not { } old) return;
        foreach (var c in Engine.Cables.Where(c => c.From == Soundboard && c.To == old)) Disconnect(c);
        HearPads();
    }

    /// <summary>Nothing but the pads is plugged in and no pad is playing: reading the devices again would interrupt nobody.</summary>
    public bool Quiet => !Recording && Soundboard.Peak < 0.001f && Engine.Cables.All(c => c.From == Soundboard);

    public float PadsVolume { get => Math.Clamp(file.PadsVolume ?? 1, 0, 1); set { file.PadsVolume = Math.Clamp(value, 0, 1); Soundboard.Volume = PadsVolume; } }
    public void SavePadsVolume() => Save();

    /// <summary>Every output a box's sound reaches, through any pedals on the way.</summary>
    List<Node> Ends(Node n)
    {
        var seen = new HashSet<Node> { n }; var todo = new Queue<Node>([n]);
        while (todo.TryDequeue(out var at))
            foreach (var c in Engine.Cables) if (c.From == at && seen.Add(c.To)) todo.Enqueue(c.To);
        return [.. seen.Where(x => !x.HasOut)];
    }

    /// <summary>A recording is running: nothing should restart the board under it.</summary>
    public bool Recording => Engine.Cables.Any(c => c.To == Recorder);

    /// <summary>Windows now has other microphones or outputs than the boxes on this board.</summary>
    public bool DevicesChanged()
    {
        try
        {
            using var e = new MMDeviceEnumerator();
            var now = e.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active).Select(d => "mic:" + d.ID)
                .Concat(e.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).Select(d => "out:" + d.ID)).ToHashSet();
            return !now.SetEquals(Engine.Nodes.Where(n => n.Id.StartsWith("mic:") || n.Id.StartsWith("out:")).Select(n => n.Id));
        }
        catch (Exception) { return false; }   // the audio service is not answering: leave the board as it is
    }

    public int? PadsHeight { get => file.PadsHeight; set { if (file.PadsHeight != value) { file.PadsHeight = value; Save(); } } }

    Node? ById(string id) => Engine.Nodes.FirstOrDefault(n => n.Id == id);

    /// <summary>"pedal:echo" is the first echo, "pedal:echo:2" the second ("Echo 2"), and so on.</summary>
    static Node? MakePedal(string id)
    {
        var parts = id.Split(':');
        Node? n = parts.Length < 2 ? null : parts[1] switch
        {
            "volume" => new VolumePedal(), "pitch" => new PitchPedal(), "robot" => new RobotPedal(), "echo" => new EchoPedal(),
            "fuzz" => new FuzzPedal(), "wobble" => new WobblePedal(), "phone" => new PhonePedal(), _ => null,
        };
        if (n != null && parts.Length == 3) { n.Id = id; n.Title += " " + parts[2]; }
        return n;
    }

    /// <summary>A device's whole name as Windows gives it, "Headphones (Some Headset)"; any other box's title.</summary>
    public static string Name(Node n) => n.Id.StartsWith("mic:") || n.Id.StartsWith("out:") ? $"{n.Title} ({n.Sub})" : n.Title;

    /// <summary>Finds a box by exact id, by its exact title, or by a piece of its name. Null when nothing or more than one box matches.</summary>
    public Node? Find(string text)
    {
        var hits = Engine.Nodes.Where(n => n.Id.Equals(text, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (hits.Length == 0) hits = Engine.Nodes.Where(n => n.Title.Equals(text, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (hits.Length == 0) hits = Engine.Nodes.Where(n => Name(n).Contains(text, StringComparison.OrdinalIgnoreCase)).ToArray();
        return hits.Length == 1 ? hits[0] : null;
    }

    public bool Connect(Node from, Node to)
    {
        if (!Engine.Connect(from, to)) return false;
        // A cable into the recorder is not saved: a recording must never start by itself the next time the app opens.
        if (to != Recorder) { file.Cables.Add([from.Id, to.Id]); Save(); }
        Refresh();
        return true;
    }

    public void Disconnect(Cable c)
    {
        Engine.Disconnect(c);
        file.Cables.RemoveAll(p => p.Length == 2 && p[0] == c.From.Id && p[1] == c.To.Id);
        file.Notes?.Remove(Key(c));
        Save(); Refresh();
    }

    static string Key(Cable c) => c.From.Id + ">" + c.To.Id;
    public CableNote? Note(Cable c) => file.Notes?.GetValueOrDefault(Key(c));
    /// <summary>The note to write on. Call SaveNotes after changing it.</summary>
    public CableNote EditNote(Cable c)
    {
        file.Notes ??= [];
        return file.Notes.TryGetValue(Key(c), out var n) ? n : file.Notes[Key(c)] = new CableNote();
    }
    public void SaveNotes()
    {
        // A cable to a device that is unplugged today is in the file but not in the engine: its note must stay.
        var live = Engine.Cables.Select(Key).Concat(file.Cables.Where(p => p.Length == 2).Select(p => p[0] + ">" + p[1])).ToHashSet();
        if (file.Notes != null) foreach (var k in file.Notes.Where(p => p.Value == null || p.Value.Empty || !live.Contains(p.Key)).Select(p => p.Key).ToArray()) file.Notes.Remove(k);
        Save();
    }

    public Node? AddApp(string processName)
    {
        if (processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) processName = processName[..^4];
        if (processName.Length == 0 || Engine.Nodes.Any(x => x.Id.Equals("app:" + processName, StringComparison.OrdinalIgnoreCase))) return null;
        var n = new AppSource(processName);
        Engine.Insert(n, Soundboard);   // keeps the apps together, above the soundboard
        file.Apps.Add(processName);
        Save(); Refresh();
        return n;
    }

    /// <summary>Adds one more pedal of a kind (one of PedalKinds). Null when the kind is unknown.</summary>
    public Node? AddPedal(string kind)
    {
        if (!PedalKinds.Any(k => k.Kind == kind)) return null;
        string id = "pedal:" + kind;
        for (int i = 2; ById(id) != null; i++) id = $"pedal:{kind}:{i}";
        if (MakePedal(id) is not { } n) return null;
        Engine.Insert(n, Engine.Nodes.First(x => !x.HasOut));   // below the other pedals; the recorder means there is always an output
        pedals.Add(id);
        Save(); Refresh();
        return n;
    }

    public static bool CanRemove(Node n) => n is AppSource { ProcessName: not null } || n.Id.StartsWith("pedal:");

    /// <summary>Takes an added app or a pedal off the board, with its cables.</summary>
    public void Remove(Node n)
    {
        if (!CanRemove(n)) return;
        if (n is AppSource { ProcessName: { } name }) file.Apps.Remove(name); else pedals.Remove(n.Id);
        Engine.Remove(n);
        n.SetActive(false);
        file.Cables.RemoveAll(p => p.Contains(n.Id));
        if (file.Notes != null) foreach (var k in file.Notes.Keys.Where(k => k.Split('>').Contains(n.Id)).ToArray()) file.Notes.Remove(k);
        file.Knobs.Remove(n.Id);
        file.Muted.Remove(n.Id);
        Save(); Refresh();
    }

    public void SetMuted(Node n, bool muted)
    {
        n.Muted = muted;
        file.Muted.Remove(n.Id);
        if (muted) file.Muted.Add(n.Id);
        Save();
    }

    /// <summary>The microphones in use: the input devices that have a cable.</summary>
    public Node[] PluggedMics => Engine.Nodes.Where(n => n.Id.StartsWith("mic:") && Engine.Cables.Any(c => c.From == n)).ToArray();

    /// <summary>The panic key: if any plugged-in microphone is on, all go off; if all are off, all come back on. Null: none is plugged in.</summary>
    public bool? ToggleMics()
    {
        var mics = PluggedMics;
        if (mics.Length == 0) return null;
        bool mute = mics.Any(m => !m.Muted);
        foreach (var m in mics) SetMuted(m, mute);
        return mute;
    }

    public bool MicsMuted => PluggedMics is { Length: > 0 } mics && mics.All(m => m.Muted);

    public void SaveKnobs()
    {
        foreach (var n in Engine.Nodes) if (n.KnobText != null) file.Knobs[n.Id] = n.Value;
        Save();
    }

    // ---- the sound pads: the files in the sounds folder, in the saved order ----

    /// <summary>Reads the sounds folder again. The pads keep their saved order; a file nobody has placed comes after them, by name.</summary>
    public void ReloadSounds()
    {
        var files = Directory.GetFiles(SoundsDir).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".wav" or ".mp3").Order().ToList();
        // Only names of files that are really in the folder count, so a hand-edited list cannot point anywhere else.
        var placed = (file.Pads ?? []).Where(n => n != null).Select(n => files.FirstOrDefault(f => Path.GetFileName(f).Equals(n, StringComparison.OrdinalIgnoreCase)))
            .OfType<string>().Distinct().ToList();
        Sounds = [.. placed, .. files.Except(placed)];
        // What was chosen for a sound that is gone goes with it.
        if (file.PadNotes != null) foreach (string k in file.PadNotes.Keys.Where(k => file.PadNotes[k] == null || !Sounds.Any(f => Path.GetFileName(f) == k)).ToArray()) file.PadNotes.Remove(k);
        foreach (string gone in loaded.Keys.Except(Sounds).ToArray()) loaded.Remove(gone);   // the rest stay read: moving a pad must not make the next press slow
    }

    void SetPads(IEnumerable<string> paths)
    {
        file.Pads = [.. paths.Select(p => Path.GetFileName(p))];
        Save(); ReloadSounds();
    }

    /// <summary>
    /// Cuts a stretch (in seconds; with no end, all of it) out of any sound or video file Windows can play and makes it
    /// the last pad. Returns the new file. The pads already there keep their numbers.
    /// </summary>
    public string AddSound(string source, double start = 0, double end = double.PositiveInfinity, string? name = null, bool level = true) =>
        AddSound(Clips.Finish(Clips.Cut(source, start, end), level), name ?? Path.GetFileNameWithoutExtension(source));

    public string AddSound(float[] data, string name)
    {
        string path = Clips.FreeName(SoundsDir, name);
        Clips.SaveWav(path, data);
        SetPads([.. Sounds, path]);
        return path;
    }

    /// <summary>Takes a pad out of its place and puts it where another one is; the pads between shuffle along.</summary>
    public void MoveSound(int from, int to)
    {
        if (from < 0 || from >= Sounds.Length || to < 0 || to >= Sounds.Length || from == to) return;
        var order = Sounds.ToList();
        string moved = order[from];
        order.RemoveAt(from); order.Insert(to, moved);
        SetPads(order);
    }

    public PadNote? PadNoteOf(int index) => index >= 0 && index < Sounds.Length ? file.PadNotes?.GetValueOrDefault(Path.GetFileName(Sounds[index])) : null;

    /// <summary>The picture and the key a person chose for a pad. Null for either means "as it comes".</summary>
    public void SetPadNote(int index, string? icon, string? key)
    {
        if (index < 0 || index >= Sounds.Length) return;
        string name = Path.GetFileName(Sounds[index]);
        file.PadNotes ??= [];
        if (string.IsNullOrWhiteSpace(icon)) icon = null;
        if (string.IsNullOrWhiteSpace(key)) key = null;
        if (icon == null && key == null) file.PadNotes.Remove(name);
        else file.PadNotes[name] = new PadNote { Icon = icon is { Length: > 8 } ? icon[..8] : icon, Key = key is { Length: > 40 } ? key[..40] : key };
        Save();
    }

    public void RenameSound(int index, string name)
    {
        if (index < 0 || index >= Sounds.Length) return;
        var order = Sounds.ToArray();
        // The same name again (or only its capitals changed) is this very file: it must not become "name 2".
        string ext = Path.GetExtension(order[index]), same = Path.Combine(SoundsDir, name.Trim() + ext);
        string to = same.Equals(order[index], StringComparison.OrdinalIgnoreCase) ? same : Clips.FreeName(SoundsDir, name, ext);
        if (to == order[index]) return;
        File.Move(order[index], to);
        // its picture and its key follow the file to its new name
        if (file.PadNotes != null && file.PadNotes.Remove(Path.GetFileName(order[index]), out var note)) file.PadNotes[Path.GetFileName(to)] = note;
        order[index] = to;
        SetPads(order);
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

    /// <summary>Why the last save failed, or null. The board keeps working unsaved; the window and the command line show this.</summary>
    public static volatile string? SaveError;

    void Save()
    {
        SavedText = JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true });
        try
        {
            // Written beside the file and then swapped in, so a window reading at that instant never sees half a board.
            Patiently(() => { File.WriteAllText(FilePath + ".new", SavedText); File.Move(FilePath + ".new", FilePath, true); return 0; });
            SaveError = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SaveError = "The board could not be saved: " + e.Message;
            try { File.Delete(FilePath + ".new"); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Another program (a scanner, a sync tool, our own command line) can hold the file for an instant: try for a quarter second.</summary>
    static T Patiently<T>(Func<T> act)
    {
        for (int i = 0; ; i++)
        {
            try { return act(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && e is not FileNotFoundException && i < 5) { Thread.Sleep(50); }
        }
    }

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
