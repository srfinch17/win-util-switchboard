using NAudio.Wave;

namespace WinUtilSwitchboard;

/// <summary>
/// Pulls sound out of any file Windows itself can play (a song, a recording, a video) and makes a soundboard pad of it.
/// The decoding is Windows' own (Media Foundation), so what can be opened is what this PC's Media Player can open.
/// </summary>
static class Clips
{
    // shortcut: a pad is held whole in memory when pressed (115 MB at 5 minutes); play it from disk if longer pads are wanted
    public const double MaxSeconds = 300;
    public const int PeaksPerSecond = 100;
    public const string Pick = "Sound and video|*.wav;*.mp3;*.m4a;*.aac;*.wma;*.flac;*.ogg;*.opus;*.mp4;*.m4v;*.mov;*.mkv;*.webm;*.avi;*.wmv|All files|*.*";

    public static double Seconds(string path)
    {
        using var reader = Open(path);
        return reader.TotalTime.TotalSeconds;
    }

    static MediaFoundationReader Open(string path)
    {
        try { return new MediaFoundationReader(path, new MediaFoundationReader.MediaFoundationReaderSettings { RequestFloatOutput = true }); }
        // Windows' words for a video with no sound track are "The stream number provided was invalid".
        catch (System.Runtime.InteropServices.COMException e)
        {
            throw new InvalidOperationException(e.HResult == unchecked((int)0xC00D36B3) ? "There is no sound in that file."
                : $"Windows cannot play that kind of file (its code for why: 0x{e.HResult:X8}).", e);
        }
    }

    public const double ExactUpTo = 90;   // a piece that starts within this many seconds is found by reading from the file's start

    /// <summary>
    /// The file's sound from <paramref name="from"/> seconds on, as 48 kHz stereo, about a second at a time. The block is
    /// reused: copy what is kept. With <paramref name="jump"/> the file is asked to skip ahead; without, everything
    /// before is read and thrown away, which is exact but slow deep into a video.
    /// </summary>
    // shortcut: in a compressed file a jump lands on a block of sound, not on the moment asked: measured 7 to 31 ms early
    // in four game recordings and 31 ms late in an mp3. Exact needs the block's timestamp: our own Media Foundation reader.
    public static IEnumerable<ArraySegment<float>> Read(string path, double from = 0, bool jump = false)
    {
        using var reader = Open(path);
        long skip = 0;
        if (jump) reader.Position = (long)(from * reader.WaveFormat.SampleRate) * reader.WaveFormat.BlockAlign;
        else skip = (long)(from * Engine.Rate) * 2;
        var p = Audio.To48kStereo(reader.ToSampleProvider());
        var buf = new float[Engine.Rate];
        for (int n; (n = p.Read(buf, 0, buf.Length)) > 0;)
        {
            if (skip >= n) { skip -= n; continue; }
            yield return new(buf, (int)skip, n - (int)skip);
            skip = 0;
        }
    }

    /// <summary>
    /// The stretch from <paramref name="start"/> to <paramref name="end"/> seconds. With no end: the whole file from start.
    /// <paramref name="quick"/> always jumps (for a listen while hunting for the place); otherwise a start in the first
    /// minute and a half is exact, and only a later one jumps.
    /// </summary>
    public static float[] Cut(string path, double start = 0, double end = double.PositiveInfinity, bool quick = false)
    {
        start = Math.Max(0, start);
        if (!(end > start)) throw new ArgumentException("The end must be after the start.");
        int limit = (int)(MaxSeconds * Engine.Rate) * 2;
        int want = end - start > MaxSeconds + 1 ? limit + 2 : (int)((end - start) * Engine.Rate) * 2;
        var all = new List<float>();
        foreach (var block in Read(path, start, jump: start > 0 && (quick || start > ExactUpTo)))
        {
            all.AddRange(block.AsSpan(0, Math.Min(block.Count, want - all.Count)));
            if (all.Count >= want) break;
        }
        if (all.Count > limit) throw new InvalidOperationException($"That is longer than {MaxSeconds / 60:0} minutes, the most one pad can hold. Choose a shorter piece.");
        if (all.Count == 0) throw new InvalidOperationException("There is no sound in that stretch of the file.");
        return [.. all];
    }

    /// <summary>
    /// Makes a cut ready to be a pad: a 5 ms fade at each end, so a cut through the middle of a wave does not click, and
    /// (with <paramref name="level"/>) its loudest moment set to half scale, which is how loud the three built-in pads are.
    /// </summary>
    public static float[] Finish(float[] data, bool level)
    {
        float peak = 0;
        foreach (float v in data) peak = Math.Max(peak, Math.Abs(v));
        float gain = level && peak > 0.001f ? 0.5f / peak : 1;
        int fade = Math.Min(Engine.Rate / 200, data.Length / 4) * 2;
        for (int i = 0; i < data.Length; i++)
        {
            int edge = Math.Min(i, data.Length - 1 - i) / 2 * 2;   // both channels of a frame fade together
            data[i] *= gain * (edge < fade ? edge / (float)fade : 1);
        }
        return data;
    }

    public static void SaveWav(string path, float[] data)
    {
        using var w = new WaveFileWriter(path, new WaveFormat(Engine.Rate, 16, 2));
        // The writer does not clamp: a sample over full scale (a loud mp3 decodes to those) would wrap round to the opposite sign, a loud pop.
        for (int i = 0; i < data.Length; i++) data[i] = Math.Clamp(data[i], -1f, 1f);
        w.WriteSamples(data, 0, data.Length);
    }

    /// <summary>The loudest moment of every hundredth of a second, added to <paramref name="into"/> as the file is read: the picture of the wave.</summary>
    public static void Peaks(string path, List<float> into, Func<bool> stop)
    {
        float peak = 0;
        int n = 0, per = Engine.Rate * 2 / PeaksPerSecond;
        foreach (var block in Read(path))
        {
            if (stop()) return;
            lock (into)
                foreach (float v in block.AsSpan())
                {
                    peak = Math.Max(peak, Math.Abs(v));
                    if (++n == per) { into.Add(peak); peak = 0; n = 0; }
                }
        }
    }

    /// <summary>A file name in <paramref name="dir"/> that is not taken: "laugh.wav", then "laugh 2.wav". Whatever the name says, it stays in that folder.</summary>
    public static string FreeName(string dir, string name, string ext = ".wav")
    {
        name = string.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim();
        if (name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) name = name[..^ext.Length];   // "laugh.wav" typed as the name
        name = name.Trim().TrimEnd('.');
        if (name.Length == 0) name = "sound";
        if (name.Length > 40) name = name[..40].Trim();
        string path = Path.Combine(dir, name + ext);
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(dir, $"{name} {i}{ext}");
        return path;
    }
}
