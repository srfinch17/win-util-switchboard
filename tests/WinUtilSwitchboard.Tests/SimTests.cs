using System.Drawing.Imaging;
using NAudio.Wave;
using WinUtilSwitchboard;

namespace WinUtilSwitchboard.Tests;

/// <summary>A made-up source: a steady note, so a test can ask "did this note arrive, and how loud".</summary>
sealed class FakeSource : Node
{
    readonly double hz; readonly float amp; long frame;
    public FakeSource(string id, string title, double hz, float amp = 0.3f) { Id = id; Title = title; this.hz = hz; this.amp = amp; }
    public override bool HasIn => false;
    public override void Process(float[] input, float[] output)
    {
        for (int i = 0; i < output.Length; i += 2, frame++)
            output[i] = output[i + 1] = amp * (float)Math.Sin(2 * Math.PI * hz * frame / Engine.Rate);
    }
}

/// <summary>A made-up output: keeps everything it was sent (left channel).</summary>
sealed class Tape : Node
{
    public readonly List<float> Heard = [];
    public Tape(string id, string title) { Id = id; Title = title; }
    public override bool HasOut => false;
    public override void Process(float[] input, float[] output) { for (int i = 0; i < input.Length; i += 2) Heard.Add(input[i]); }

    /// <summary>How loud one note is on the tape (a sine of size 0.3 reads 0.3).</summary>
    public double Level(double hz) => Sim.Level(Heard, hz);
}

/// <summary>A source fed the way a real device feeds one: from outside, in chunks, at its own sample rate.</summary>
sealed class ChunkedMic : BufferedSource
{
    public ChunkedMic(WaveFormat f) => SetFormat(f);
    public void Arrive(byte[] chunk) => buf!.AddSamples(chunk, 0, chunk.Length);
}

/// <summary>A simulated PC: a headset mic humming 220 Hz, a music player on 1000 Hz, headphones and a virtual cable on tape.</summary>
sealed class Sim : IDisposable
{
    public const double Voice = 220, MusicNote = 1000;
    public readonly string Dir = Path.Combine(Path.GetTempPath(), "switchboard-sim-" + Guid.NewGuid().ToString("N"));
    public Tape Headphones = null!, Cable = null!;
    public Board Board = null!;

    public Sim() => Restart();

    /// <summary>Closes the app and opens it again: new boxes, same saved board.</summary>
    public void Restart()
    {
        Board?.Dispose();
        Headphones = new Tape("out:sim-headphones", "Headphones");
        Cable = new Tape("out:sim-cable", "CABLE Input");
        Board = new Board(Dir, live: false,
            [new FakeSource("mic:sim-headset", "Headset microphone", Voice), new FakeSource("sim:music", "Music player", MusicNote), Headphones, Cable]);
    }

    public Node this[string name] => Board.Find(name) ?? throw new InvalidOperationException("no single box matches " + name);
    public void Plug(string from, string to) => Assert.IsTrue(Board.Connect(this[from], this[to]), $"{from} -> {to}");

    /// <summary>Lets the board run, then starts both tapes fresh and runs the stretch that will be measured.</summary>
    public void Listen(double settleSeconds = 0.1, double seconds = 0.5)
    {
        for (int i = 0; i < settleSeconds * 100; i++) Board.Engine.Tick();
        Headphones.Heard.Clear(); Cable.Heard.Clear();
        for (int i = 0; i < seconds * 100; i++) Board.Engine.Tick();
    }

    public static double Level(IReadOnlyList<float> x, double hz)
    {
        double re = 0, im = 0;
        for (int i = 0; i < x.Count; i++)
        {
            double a = 2 * Math.PI * hz * i / Engine.Rate;
            re += x[i] * Math.Cos(a); im += x[i] * Math.Sin(a);
        }
        return 2 * Math.Sqrt(re * re + im * im) / Math.Max(1, x.Count);
    }

    public void Dispose() { Board.Dispose(); Directory.Delete(Dir, true); }
}

/// <summary>
/// Made-up people using a made-up PC. Each test is one person's evening, measured at the far end of the cable.
/// What these cannot show: how anything sounds to a person, and real devices (see --run in the README).
/// </summary>
[TestClass]
public class SimTests
{
    const double Silent = 0.002;

    [TestMethod]
    public void Dex_the_gamer_talks_fires_the_air_horn_mutes_his_mic_and_stops_the_horn()
    {
        using var pc = new Sim();
        pc.Plug("Headset microphone", "CABLE Input");
        pc.Plug("Soundboard", "CABLE Input");
        pc.Plug("Soundboard", "Headphones");

        pc.Listen();
        Assert.AreEqual(0.3, pc.Cable.Level(Sim.Voice), 0.01, "friends hear his voice");
        Assert.AreEqual(0, pc.Headphones.Heard.Max(Math.Abs), "he does not hear himself");

        pc.Board.Play(1);   // the air horn: 392, 494 and 587 Hz
        pc.Listen();
        Assert.IsTrue(pc.Cable.Level(392) > 0.03, $"friends hear the horn ({pc.Cable.Level(392):0.000})");
        Assert.AreEqual(0.3, pc.Cable.Level(Sim.Voice), 0.02, "and still his voice");
        Assert.IsTrue(pc.Headphones.Level(392) > 0.03, "he hears the horn too");
        Assert.IsTrue(pc.Headphones.Level(Sim.Voice) < Silent, "but not his own voice");

        pc.Board.ToggleMics();   // Ctrl+Alt+M
        pc.Board.Play(1);
        pc.Listen();
        Assert.IsTrue(pc.Cable.Level(Sim.Voice) < Silent, "mic muted");
        Assert.IsTrue(pc.Cable.Level(392) > 0.03, "the horn still goes out");

        pc.Board.Soundboard.StopAll();   // Ctrl+Alt+0
        pc.Listen(settleSeconds: 0.01);
        Assert.AreEqual(0, pc.Cable.Heard.Max(Math.Abs), "everything stopped");

        Assert.IsTrue(pc.Board.MicsMuted);
        var plug = pc.Board.Engine.Cables.Single(c => c.From == pc["Headset microphone"]);
        pc.Board.Disconnect(plug);
        Assert.IsFalse(pc.Board.MicsMuted, "with the mic's cable pulled, nothing claims to be muted");
        Assert.IsNull(pc.Board.ToggleMics(), "and the key has nothing to do");
        pc.Plug("Headset microphone", "CABLE Input");
        Assert.IsTrue(pc.Board.MicsMuted, "plugged back in, it is still muted and says so");

        pc.Restart();
        pc.Listen();
        Assert.IsTrue(pc.Cable.Level(Sim.Voice) < Silent, "the mic is still muted after a restart");
        pc.Board.ToggleMics();
        pc.Listen();
        Assert.AreEqual(0.3, pc.Cable.Level(Sim.Voice), 0.01, "and comes back");
    }

    [TestMethod]
    public void Mo_shares_music_quietly_under_her_voice_with_a_second_volume_pedal()
    {
        using var pc = new Sim();
        var second = pc.Board.AddPedal("volume")!;
        Assert.AreEqual("Volume 2", second.Title);
        pc["Volume"].Value = 0.125f;   // 25%
        pc.Board.SaveKnobs();
        pc.Plug("Music player", "Volume");
        pc.Plug("Volume", "CABLE Input");
        pc.Plug("Headset microphone", "Volume 2");
        pc.Plug("Volume 2", "CABLE Input");

        for (int round = 0; round < 2; round++)   // the second round is after a restart
        {
            pc.Listen();
            Assert.AreEqual(0.075, pc.Cable.Level(Sim.MusicNote), 0.005, "music at a quarter");
            Assert.AreEqual(0.3, pc.Cable.Level(Sim.Voice), 0.01, "voice untouched");
            pc.Restart();
        }

        pc.Board.Remove(pc["Volume 2"]);
        pc.Listen();
        Assert.IsTrue(pc.Cable.Level(Sim.Voice) < Silent, "removing a pedal takes its cables with it");
        Assert.AreEqual(0.075, pc.Cable.Level(Sim.MusicNote), 0.005);
        pc.Restart();
        Assert.IsNull(pc.Board.Find("Volume 2"));
    }

    [TestMethod]
    public void Sam_the_prankster_uses_the_voice_changer_then_switches_it_off_without_unplugging()
    {
        using var pc = new Sim();
        pc.Plug("Headset microphone", "Voice changer");   // +7 semitones as it comes: 220 Hz becomes about 330 Hz
        pc.Plug("Voice changer", "CABLE Input");
        double shifted = Sim.Voice * Math.Pow(2, 7 / 12.0);

        pc.Listen(settleSeconds: 1);
        Assert.IsTrue(pc.Cable.Level(shifted) > 0.15, $"chipmunk voice arrives ({pc.Cable.Level(shifted):0.000})");
        Assert.IsTrue(pc.Cable.Level(Sim.Voice) < 0.03, $"the real voice does not ({pc.Cable.Level(Sim.Voice):0.000})");

        pc.Board.SetMuted(pc["Voice changer"], true);   // clicking the lamp on a pedal
        pc.Listen();
        Assert.AreEqual(0.3, pc.Cable.Level(Sim.Voice), 0.01, "pedal off: his own voice, untouched");
        Assert.IsTrue(pc.Cable.Level(shifted) < Silent);

        pc.Restart();
        pc.Listen();
        Assert.AreEqual(0.3, pc.Cable.Level(Sim.Voice), 0.01, "still off after a restart");
    }

    [TestMethod]
    public void A_mix_that_is_too_loud_shows_over_1_on_the_output_meter_and_never_leaves_the_range()
    {
        using var pc = new Sim();
        pc.Board.AddPedal("volume");
        pc["Volume"].Value = 1; pc["Volume 2"].Value = 1;   // 0.3 x 2 x 2 = 1.2
        pc.Plug("Headset microphone", "Volume"); pc.Plug("Volume", "Volume 2"); pc.Plug("Volume 2", "CABLE Input");
        pc.Listen();
        Assert.AreEqual(1.2f, pc.Cable.MaxPeak, 0.01f);
        Assert.AreEqual(1f, pc.Cable.Heard.Max(Math.Abs));
    }

    [TestMethod]
    public void The_recorder_writes_what_it_hears_and_never_starts_by_itself()
    {
        using var pc = new Sim();
        pc.Plug("Test tone", "Recorder");
        var rec = pc.Board.Recorder;
        rec.SetActive(true);   // a live board does this when the cable goes in
        pc.Listen(settleSeconds: 0, seconds: 1);
        rec.SetActive(false);

        var wav = Directory.GetFiles(rec.Dir).Single();
        var data = Soundboard.Load(wav);
        Assert.AreEqual(Engine.Rate * 2, data.Length, "one second, stereo");
        Assert.AreEqual(0.1, Sim.Level(data.Where((_, i) => i % 2 == 0).ToArray(), 440), 0.005);

        pc.Restart();
        Assert.AreEqual(0, pc.Board.Engine.Cables.Length, "the recorder cable is not saved");
    }

    // ---- a simulated device: sound arrives from outside in chunks, late and early, at another sample rate ----

    static (int gaps, double hz, double loudness) RunChunkedMic(int deviceRate, double clockError, int seconds)
    {
        var mic = new ChunkedMic(new WaveFormat(deviceRate, 16, 1));
        var output = new float[Engine.BlockSamples]; var all = new List<float>();
        double owed = 0; long frame = 0;
        for (int tick = 0; tick < seconds * 100; tick++)
        {
            owed += deviceRate * (1 + clockError) / 100;   // frames the device has made in these 10 ms
            // Delivered about every 20 ms; every seventh delivery comes a tick late, so two arrive at once.
            if (tick % 2 == 0 && tick % 14 != 0 || tick % 14 == 1)
            {
                var chunk = new byte[(int)owed * 2];
                for (int i = 0; i < (int)owed; i++, frame++)
                    BitConverter.TryWriteBytes(chunk.AsSpan(i * 2), (short)(8000 * Math.Sin(2 * Math.PI * 440 * frame / deviceRate)));
                owed -= (int)owed;
                mic.Arrive(chunk);
            }
            mic.Process(output, output);
            if (tick >= 20) for (int i = 0; i < output.Length; i += 2) all.Add(output[i]);
        }
        // Pitch by counting upward zero crossings, loudness by average power: both still read true when the timing wanders.
        int gaps = 0, zeros = 0, crossings = 0; float last = 0;
        foreach (float v in all)
        {
            if (v == 0) { if (++zeros == 8) gaps++; } else zeros = 0;
            if (last <= 0 && v > 0) crossings++;
            last = v;
        }
        return (gaps, crossings * (double)Engine.Rate / all.Count, Math.Sqrt(2 * all.Sum(v => (double)v * v) / all.Count));
    }

    [TestMethod]
    public void A_44100_Hz_mono_mic_arriving_in_uneven_chunks_comes_out_as_an_unbroken_note()
    {
        var (gaps, hz, loudness) = RunChunkedMic(44100, clockError: 0, seconds: 20);
        Assert.AreEqual(0, gaps);
        Assert.AreEqual(440, hz, 1);
        Assert.AreEqual(8000 / 32768.0, loudness, 0.005);
    }

    [TestMethod]
    public void A_mic_whose_clock_runs_a_tenth_of_a_percent_fast_or_slow_is_followed_with_no_gap_in_three_minutes()
    {
        foreach (double error in new[] { 0.001, -0.001 })
        {
            var (gaps, hz, loudness) = RunChunkedMic(48000, error, seconds: 180);
            Console.WriteLine($"clock error {error}: {gaps} gaps, {hz:0.00} Hz, loudness {loudness:0.0000}");
            Assert.AreEqual(0, gaps, $"clock error {error}");
            Assert.AreEqual(440 * (1 + error), hz, 0.5, $"clock error {error}");
            Assert.AreEqual(8000 / 32768.0, loudness, 0.005, $"clock error {error}");
        }
    }

    // ---- a simulated output device: it takes sound at its own pace while the engine sends at the PC's pace ----

    /// <summary>Minutes of an output whose clock is off by "clockError", with the engine stalling for "stallTicks" every "stallEvery" ticks.</summary>
    static (int ranDry, double endMs, double highMs, double hz) RunOutput(double clockError, int minutes, int stallEvery = 0, int stallTicks = 0)
    {
        var cushion = new OutCushion();
        var block = new float[Engine.BlockSamples]; var taken = new byte[8 * 600]; var heard = new List<float>();
        double owed = 0; long frame = 0; int missed = 0, total = minutes * 6000;
        void Send()
        {
            for (int i = 0; i < block.Length; i += 2, frame++) block[i] = block[i + 1] = 0.25f * (float)Math.Sin(2 * Math.PI * 440 * frame / Engine.Rate);
            cushion.Write(block);
        }
        for (int tick = 0; tick < total; tick++)
        {
            // The engine: one block per tick, except during a stall, after which it sends the missed blocks at once.
            if (stallEvery > 0 && tick % stallEvery >= stallEvery - stallTicks) missed++;
            else { for (; missed > 0; missed--) Send(); Send(); }
            // The device: takes what its own clock says 10 ms is.
            owed += Engine.BlockFrames * (1 + clockError);
            int n = (int)owed; owed -= n;
            cushion.Wave.Read(taken, 0, n * 8);
            if (tick >= total - 3000) for (int i = 0; i < n; i++) heard.Add(BitConverter.ToSingle(taken, i * 8));   // the last 30 s
        }
        int crossings = 0; float last = 0;
        foreach (float v in heard) { if (last <= 0 && v > 0) crossings++; last = v; }
        return (cushion.RanDry - 1, cushion.Wave.BufferedDuration.TotalMilliseconds, cushion.HighMs, crossings * (double)Engine.Rate / heard.Count);
    }

    [TestMethod]
    public void An_output_whose_clock_is_off_is_followed_for_an_hour_with_no_dropout_and_no_growing_delay()
    {
        foreach (double error in new[] { 0.0001, -0.0001, 0.001, -0.001, 0 })
        {
            var (ranDry, endMs, highMs, hz) = RunOutput(error, minutes: 60);
            Console.WriteLine($"output clock error {error}: ran dry {ranDry}, cushion at the end {endMs:0} ms, highest {highMs:0} ms, {hz:0.00} Hz");
            Assert.AreEqual(0, ranDry, $"clock error {error}");
            Assert.IsTrue(highMs <= 95, $"clock error {error}: cushion reached {highMs:0} ms");   // the band is 40 to 80 ms, plus one block
            Assert.AreEqual(440 / (1 + error), hz, 0.5, $"clock error {error}");
        }
    }

    [TestMethod]
    public void After_the_PC_stalls_the_delay_to_an_output_comes_back_down_instead_of_staying()
    {
        // A 60 ms stall every 10 seconds for 5 minutes, then 2 quiet minutes are inside the same run (the last stall is 10 s before the end).
        var (ranDry, endMs, highMs, _) = RunOutput(0, minutes: 5, stallEvery: 1000, stallTicks: 6);
        Console.WriteLine($"stalls: ran dry {ranDry}, cushion at the end {endMs:0} ms, highest {highMs:0} ms");
        Assert.IsTrue(endMs <= 95, $"cushion still {endMs:0} ms ten seconds after the last stall");
        Assert.IsTrue(ranDry <= 30, "a 60 ms freeze is longer than the cushion, so each may cost one dropout, never more");

        // A freeze shorter than the cushion must cost nothing at all.
        var (shortDry, _, _, _) = RunOutput(0, minutes: 5, stallEvery: 1000, stallTicks: 3);
        Console.WriteLine($"30 ms stalls: ran dry {shortDry}");
        Assert.AreEqual(0, shortDry, "30 ms freezes");
    }

    [TestMethod]
    public void The_recorder_stays_stopped_at_its_limit_until_the_plug_is_pulled_and_never_overwrites_a_file()
    {
        string dir = Path.Combine(Path.GetTempPath(), "switchboard-rec-" + Guid.NewGuid().ToString("N"));
        try
        {
            var rec = new Recorder(dir) { MaxSamples = Engine.BlockSamples * 3 };
            var block = new float[Engine.BlockSamples];
            rec.SetActive(true);
            for (int i = 0; i < 5; i++) rec.Process(block, block);
            Assert.IsNotNull(rec.Error, "stopped at the limit");
            rec.SetActive(true);   // what the board does to every plugged box whenever any cable changes
            rec.Process(block, block);
            Assert.AreEqual(1, Directory.GetFiles(dir).Length, "another cable changing must not start a new recording");
            Assert.IsNotNull(rec.Error);
            rec.SetActive(false);
            rec.SetActive(true);   // pulled and plugged again, within the same second
            rec.Process(block, block);
            rec.SetActive(false);
            Assert.AreEqual(2, Directory.GetFiles(dir).Length, "the second recording got its own file");
            Assert.IsNull(rec.Error);
        }
        finally { Directory.Delete(dir, true); }
    }

    // ---- the window, driven the way a mouse drives it, photographed for a person (or Claude) to look at ----

    static readonly string Shots = Path.Combine(Path.GetTempPath(), "switchboard-shots");
    static MouseEventArgs At(Point p, MouseButtons b = MouseButtons.Left) => new(b, 1, p.X, p.Y, 0);

    internal static void Shoot(Form form, string name)
    {
        Directory.CreateDirectory(Shots);
        using var bmp = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bmp, new Rectangle(Point.Empty, form.Size));
        bmp.Save(Path.Combine(Shots, name + ".png"), ImageFormat.Png);
    }

    [STATestMethod]
    public void A_newcomer_is_told_what_each_thing_is_for()
    {
        using var pc = new Sim();
        using var form = new MainForm(pc.Board);
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-30000, -30000);
        form.ShowInTaskbar = false;
        form.Show();
        Shoot(form, "newcomer, the words on the board");

        Node mic = pc["Headset microphone"], cable = pc["CABLE Input"], volume = pc["Volume"];
        Assert.AreEqual("games hear this as a mic", MainForm.Plain(cable), "the cable's backwards name is explained on the box");
        Assert.IsNull(MainForm.Plain(mic), "a plain microphone keeps its own line");

        Point Middle(Rectangle r) => r.Location + new Size(r.Width / 2, r.Height / 2);
        StringAssert.Contains(form.TipAt(MainForm.OutJack(form.RectOf(mic)))!, "add a cable");
        StringAssert.Contains(form.TipAt(MainForm.InJack(form.RectOf(cable)))!, "plug in here");
        StringAssert.Contains(form.TipAt(Middle(form.Switch(form.RectOf(mic))))!, "mute");
        StringAssert.Contains(form.TipAt(Middle(form.Switch(form.RectOf(volume))))!, "passes through");
        StringAssert.Contains(form.TipAt(Middle(form.KnobRect(form.RectOf(volume))))!, "turn it up");
        StringAssert.Contains(form.TipAt(Middle(form.RectOf(cable)))!, "CABLE Output");
        Assert.IsNull(form.TipAt(new Point(3, 60)), "nothing to say over the bare cloth");

        // The small line on a box is cut off with dots past about 26 letters, and a cut-off explanation explains nothing.
        foreach (var n in pc.Board.Engine.Nodes.Where(n => !n.Id.StartsWith("mic:") && !n.Id.StartsWith("out:")))
            Assert.IsTrue((n.KnobText ?? n.Sub).Length <= 26, $"{n.Title}: \"{n.Sub}\" is too long to show whole");
        StringAssert.Contains(MainForm.HelpText, "choose CABLE Output as the microphone");

        // "Will this be heard?" A cable into a pedal that leads nowhere is the trap: both ends must say so.
        Node changer = pc["Voice changer"];
        Assert.IsNull(form.DeadEnd(changer), "a pedal nobody uses is not a problem");
        pc.Plug("Headset microphone", "Voice changer");
        Assert.AreEqual("goes nowhere yet", form.DeadEnd(changer));
        Assert.AreEqual("stops at a dead-end pedal", form.DeadEnd(mic));
        StringAssert.Contains(form.Route(mic), "Not heard anywhere yet");
        Shoot(form, "newcomer, a cable that goes nowhere");
        pc.Plug("Voice changer", "CABLE Input");
        Assert.IsNull(form.DeadEnd(changer)); Assert.IsNull(form.DeadEnd(mic));
        Assert.AreEqual("Heard at: CABLE Input.", form.Route(mic));
        Assert.AreEqual("Gets sound from: Headset microphone.", form.Route(cable));
        pc.Plug("Volume", "CABLE Input");
        Assert.AreEqual("nothing plugged in", form.DeadEnd(volume), "a pedal with a way out and nothing coming in");
        foreach (string words in new[] { "goes nowhere yet", "stops at a dead-end pedal", "nothing plugged in", "output is muted", "output is not working", "its source is silent" }) Assert.IsTrue(words.Length <= 26);

        StringAssert.Contains(form.Route(volume), "sends nothing on", "a cable out of a pedal with nothing coming in carries nothing");

        // A cable all the way across is not enough: a muted output, or a muted source, still means silence. The hint must not say "heard".
        pc.Board.SetMuted(cable, true);
        Assert.AreEqual("output is muted", form.DeadEnd(mic));
        Assert.AreEqual("Not heard anywhere. Not at: CABLE Input (muted).", form.Route(mic));
        StringAssert.Contains(form.Route(cable), "Muted: plays nothing");
        pc.Board.SetMuted(cable, false);
        pc.Board.SetMuted(mic, true);
        Assert.AreEqual("its source is silent", form.DeadEnd(changer));
        Assert.AreEqual("Gets nothing: Headset microphone (muted).", form.Route(cable));
        StringAssert.Contains(form.Route(mic), "Muted: heard nowhere");
        pc.Board.SetMuted(mic, false);
        mic.Error = "stopped (unplugged?): press Rescan";
        StringAssert.Contains(form.Route(cable), "Headset microphone (not working)");
        StringAssert.Contains(form.Route(mic), "Not working");
        mic.Error = null;
        Assert.AreEqual("Heard at: CABLE Input.", form.Route(mic), "and back to heard when nothing is in the way");

        Assert.IsNotNull(MainForm.FindIcon(System.Diagnostics.Process.GetCurrentProcess().ProcessName), "a running program has an icon");
        Assert.IsNull(MainForm.FindIcon("no-such-program-as-this"), "a program that is not running has none, and asking is safe");
    }

    [STATestMethod]
    public void Pat_the_newcomer_drags_a_cable_clicks_a_lamp_turns_a_knob_and_pulls_the_plug()
    {
        using var pc = new Sim();
        using var form = new MainForm(pc.Board);
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-30000, -30000);   // real, so it lays out and paints, but off every screen
        form.ShowInTaskbar = false;
        form.Show();
        Shoot(form, "1 first run");

        Node mic = pc["Headset microphone"], changer = pc["Voice changer"], cable = pc["CABLE Input"], volume = pc["Volume"];
        Point micOut = MainForm.OutJack(form.RectOf(mic)), changerIn = MainForm.InJack(form.RectOf(changer));

        form.OnDown(At(micOut));
        form.OnMove(At(new Point(changerIn.X + 40, changerIn.Y)));
        Shoot(form, "2 dragging a cable over a box");
        form.OnUp(At(new Point(changerIn.X + 40, changerIn.Y)));
        form.OnDown(At(MainForm.OutJack(form.RectOf(changer))));
        form.OnUp(At(form.RectOf(cable).Location + new Size(30, 20)));
        Assert.AreEqual(2, pc.Board.Engine.Cables.Length, "two drags, two cables");

        var lamp = form.Switch(form.RectOf(changer));
        form.OnDown(At(lamp.Location + new Size(lamp.Width / 2, lamp.Height / 2)));
        form.OnUp(At(lamp.Location));
        Assert.IsTrue(changer.Muted, "clicking the lamp switches the pedal off");
        Assert.AreEqual(2, pc.Board.Engine.Cables.Length, "and makes no cable");

        var knob = form.KnobRect(form.RectOf(volume));
        Point grip = knob.Location + new Size(knob.Width / 2, knob.Height / 2);
        float before = volume.Value;
        form.OnDown(At(grip));
        form.OnMove(At(grip + new Size(0, -knob.Width)));   // drag up: louder
        form.OnUp(At(grip + new Size(0, -knob.Width)));
        Assert.IsTrue(volume.Value > before + 0.1f, "dragging up on the knob turns it up");
        Assert.AreEqual(2, pc.Board.Engine.Cables.Length, "and makes no cable");

        pc.Board.Play(1);
        pc.Plug("Soundboard", "Headphones");
        for (int i = 0; i < 30; i++) { pc.Listen(settleSeconds: 0, seconds: 0.03); form.Animate(); }   // a second of sound moving down the cables
        Shoot(form, "3 patched, pedal off, horn playing");

        form.OnDown(At(MainForm.InJack(form.RectOf(cable))));   // grab the plug at the cable's jack...
        form.OnUp(At(new Point(form.RectOf(cable).Left - 60, form.RectOf(cable).Bottom + 200)));   // ...and drop it on nothing
        Assert.AreEqual(2, pc.Board.Engine.Cables.Length);   // 2 = mic->changer and soundboard->headphones
        Assert.IsFalse(pc.Board.Engine.Cables.Any(c => c.To == cable));

        form.OnDown(At(micOut));
        form.OnUp(At(micOut));
        Assert.AreEqual(2, pc.Board.Engine.Cables.Length, "a click on a jack with no drag does nothing");
    }

    [TestMethod]
    public void A_cable_that_would_close_a_ring_is_refused_so_nothing_can_feed_back_into_itself()
    {
        using var pc = new Sim();
        pc.Plug("Music player", "Volume"); pc.Plug("Volume", "Echo"); pc.Plug("Echo", "Headphones");
        Assert.IsFalse(pc.Board.Connect(pc["Echo"], pc["Volume"]), "Echo back into Volume is a ring of two");
        pc.Plug("Echo", "Voice changer"); pc.Plug("Voice changer", "Robot");
        Assert.IsFalse(pc.Board.Connect(pc["Robot"], pc["Volume"]), "a ring of four");
        Assert.IsTrue(pc.Board.Connect(pc["Volume"], pc["Robot"]), "two routes to the same box are not a ring");
        pc.Listen(seconds: 5);
        Assert.IsTrue(pc.Board.Engine.Nodes.All(n => float.IsFinite(n.MaxPeak) && n.MaxPeak < 4), "nothing ran away");
        pc.Restart();
        Assert.AreEqual(6, pc.Board.Engine.Cables.Length, "the refused cables were not saved");
    }
    [TestMethod]
    public void The_three_funny_pedals_change_the_sound_and_never_run_away()
    {
        foreach (string kind in new[] { "fuzz", "wobble", "phone" })
        {
            using var pc = new Sim();
            var pedal = pc.Board.AddPedal(kind)!;
            Assert.IsNotNull(pedal.KnobText, kind);
            Assert.IsTrue(pc.Board.Connect(pc["Headset microphone"], pedal) && pc.Board.Connect(pedal, pc["Headphones"]), kind);
            foreach (float knob in new[] { 0f, 0.5f, 1f })
            {
                pedal.Value = knob;
                pc.Listen(settleSeconds: 0.3, seconds: 0.5);
                var heard = pc.Headphones.Heard;
                Assert.IsTrue(heard.All(float.IsFinite) && heard.Max(Math.Abs) <= 1.0f, $"{kind} at {knob}: stays within what an output can play");
                Assert.IsTrue(heard.Max(Math.Abs) > 0.02f, $"{kind} at {knob}: something still comes through");
                // the headphones clamp what they are given, so "never runs away" is read at the pedal itself
                Assert.IsTrue(pedal.MaxPeak <= 1.0f, $"{kind} at {knob}: the pedal put out {pedal.MaxPeak}");
                if (knob == 1f) Assert.IsTrue(Enumerable.Range(0, Engine.BlockSamples).Any(i => Math.Abs(pedal.In[i] - pedal.Out[i]) > 0.01f), kind + " turned right up changes what goes through it");
            }
            pc.Restart();
            Assert.IsNotNull(pc.Board.Find("pedal:" + kind), kind + " is still on the board after a restart");
        }
    }

    [STATestMethod]
    public void Cables_go_round_the_pedals_by_themselves_and_through_a_pin_where_one_is_put()
    {
        using var pc = new Sim();
        pc.Plug("Music player", "Headphones");                       // a source straight to an output: the pedal column is in the way
        pc.Plug("Headset microphone", "Volume"); pc.Plug("Volume", "Echo");   // pedal to pedal, with two pedals between
        using var form = new MainForm(pc.Board);
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-30000, -30000);
        form.Show();
        var pedals = pc.Board.Engine.Nodes.Where(n => n.HasIn && n.HasOut).Select(n => Rectangle.Inflate(form.RectOf(n), -3, -3)).ToArray();
        Cable across = pc.Board.Engine.Cables[0], down = pc.Board.Engine.Cables[2];
        foreach (var c in new[] { across, down })
            foreach (var p in form.PathOf(c))
                Assert.IsFalse(pedals.Any(r => r.Contains(Point.Round(p))), $"{c.From.Title} to {c.To.Title} lies across a pedal at {p}");
        Shoot(form, "4 cables going round the pedals");

        // take hold of the first cable a third of the way along and pull it to an empty corner
        var path = form.PathOf(across);
        Point grab = Point.Round(path[path.Length / 8]), corner = new(grab.X + 10, form.RectOf(pc["Headphones"]).Bottom + 260);
        form.OnDown(At(grab)); form.OnMove(At(corner)); form.OnUp(At(corner));
        Assert.IsTrue(form.PathOf(across).Any(p => Math.Abs(p.X - corner.X) < 7 && Math.Abs(p.Y - corner.Y) < 7), "the cable now runs through the clip where it was pinned");
        pc.Board.EditNote(across).Tag = "music"; pc.Board.EditNote(across).Look = "Cloth"; pc.Board.SaveNotes();
        Shoot(form, "5 a pinned cable with a name tag");

        var pinned = pc.Board.Note(across)!.Pins!.Select(p => (p[0], p[1])).ToArray();
        pc.Restart();
        var again = pc.Board.Engine.Cables.First(c => c.From.Title == "Music player");
        Assert.AreEqual("music", pc.Board.Note(again)?.Tag, "the tag is saved with the board");
        Assert.AreEqual("Cloth", pc.Board.Note(again)?.Look);
        CollectionAssert.AreEqual(pinned, pc.Board.Note(again)!.Pins!.Select(p => (p[0], p[1])).ToArray(), "and so are its pins, each where it was put");
        // a removed pedal takes the notes of its cables along (a new pedal with the same id must not inherit them)
        var kept = pc.Board.Engine.Cables.First(c => c.From.Title == "Headset microphone");
        pc.Board.EditNote(kept).Tag = "voice"; pc.Board.SaveNotes();
        var text = File.ReadAllText(pc.Board.FilePath);
        StringAssert.Contains(text, "\"voice\"");
        pc.Board.Remove(pc["Volume"]);
        Assert.IsFalse(File.ReadAllText(pc.Board.FilePath).Contains("\"voice\""), "the removed pedal took the note of its cable with it");
        pc.Board.Disconnect(again);
        pc.Restart();
        pc.Plug("Music player", "Headphones");
        Assert.IsNull(pc.Board.Note(pc.Board.Engine.Cables.First(c => c.From.Title == "Music player")), "an unplugged cable takes its tag with it");
    }
    [STATestMethod]
    public void Every_kind_of_pedal_wears_its_own_faceplate_in_every_theme()
    {
        using var pc = new Sim();
        foreach (string kind in new[] { "fuzz", "wobble", "phone" }) pc.Board.AddPedal(kind);
        pc.Plug("Headset microphone", "Voice changer"); pc.Plug("Music player", "Volume");
        pc.Board.SetMuted(pc["Robot"], true);
        using var form = new MainForm(pc.Board);
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-30000, -30000);
        form.Size = new Size(1120, 900);
        form.Show();
        var pedals = pc.Board.Engine.Nodes.Where(n => n.Id.StartsWith("pedal:")).ToArray();
        Assert.AreEqual(7, pedals.Length);
        using var sheet = new Bitmap(5 * 270, 2 * 560);
        using var onSheet = Graphics.FromImage(sheet);
        int at = 0;
        foreach (var theme in Themes.BuiltIn)
        {
            form.SetTheme(theme);
            for (int i = 0; i < 5; i++) { pc.Listen(settleSeconds: 0, seconds: 0.03); form.Animate(); }
            using var bmp = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bmp, new Rectangle(Point.Empty, form.Size));
            var canvas = form.Controls.OfType<Control>().OrderByDescending(c => c.Height).First();
            Point origin = form.PointToClient(canvas.PointToScreen(Point.Empty)) + (form.Size - form.ClientSize) - new Size(8, 8);
            var column = pedals.Select(form.RectOf).Aggregate(Rectangle.Union);
            column.Inflate(8, 8); column.Offset(origin);
            onSheet.DrawImage(bmp, new Rectangle(at % 5 * 270, at / 5 * 560, 270, 560), new Rectangle(column.Left, column.Top, 270, 560), GraphicsUnit.Pixel);
            at++;

            // told apart without reading: no two kinds share a cheek colour, and each is a different pattern (so a different picture)
            var cheeks = pedals.Where(p => !p.Muted).Select(p => form.Cheek(p)!.Value.ToArgb()).ToArray();
            if (theme.Pedals == null) Assert.AreEqual(cheeks.Length, cheeks.Distinct().Count(), theme.Name + ": two kinds of pedal wear the same paint");
            var prints = pedals.Select(p =>
            {
                var r = form.RectOf(p); r.Offset(origin);
                long sum = 0;
                for (int y = 4; y < r.Height - 4; y++) for (int x = 2; x < 9; x++) sum = sum * 31 + bmp.GetPixel(r.Left + x, r.Top + y).ToArgb();
                return sum;
            }).ToArray();
            Assert.AreEqual(7, prints.Distinct().Count(), theme.Name + ": two pedals have the same picture down their left edge");
            // The paint alone would pass the line above. So the paint is taken out: what is left is where the marks are, and that differs too.
            // (Not on glass boxes: there the board's own texture shows through and would differ from pedal to pedal by itself.)
            if (theme.BoxLook != BoxLook.Hud)
            {
                var marks = pedals.Select(p =>
                {
                    var r = form.RectOf(p); r.Offset(origin);
                    var strip = (from y in Enumerable.Range(14, r.Height - 28) from x in Enumerable.Range(2, 7) select bmp.GetPixel(r.Left + x, r.Top + y).ToArgb()).ToArray();
                    int paint = strip.GroupBy(c => c).OrderByDescending(group => group.Count()).First().Key;
                    return string.Concat(strip.Select(c => c == paint ? '.' : '#'));
                }).ToArray();
                Assert.AreEqual(7, marks.Distinct().Count(), theme.Name + ": two kinds of pedal have the same pattern");
            }
            Assert.IsNull(form.Cheek(pc["Headphones"]), "only pedals have a cheek");
        }
        Directory.CreateDirectory(Shots);
        sheet.Save(Path.Combine(Shots, "pedal faceplates, ten themes.png"), ImageFormat.Png);

        // the app's own picture is on the window, and its smallest size (the tray) is a real picture, not an empty square
        Assert.AreSame(Skin.AppIcon, form.Icon);
        Assert.IsTrue(Skin.AppIcon.Width >= 32, "the picture as loaded is the large one, so the tray must ask for the small one by size");
        using var tiny = new Icon(Skin.AppIcon, 16, 16);
        using var tinyBmp = tiny.ToBitmap();
        Assert.AreEqual(16, tinyBmp.Width);
        var seen = Enumerable.Range(0, 256).Select(i => tinyBmp.GetPixel(i % 16, i / 16)).Where(c => c.A > 200).ToArray();
        Assert.IsTrue(seen.Length > 150, "most of the 16 pixel icon is painted");
        Assert.IsTrue(seen.Any(c => c.B > c.R + 60) && seen.Any(c => c.R > c.B + 60), "and both the blue and the orange end of the cable are in it");
    }

    [STATestMethod]
    public void Every_theme_draws_the_patched_board_and_is_photographed()
    {
        using var pc = new Sim();
        pc.Plug("Headset microphone", "Voice changer"); pc.Plug("Voice changer", "Echo"); pc.Plug("Echo", "CABLE Input");
        pc.Plug("Music player", "Volume"); pc.Plug("Volume", "Headphones");
        pc.Plug("Soundboard", "Headphones"); pc.Plug("Soundboard", "CABLE Input");
        pc.Board.SetMuted(pc["Robot"], true);
        using var form = new MainForm(pc.Board);
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-30000, -30000);
        form.Show();
        int n = 0;
        foreach (var theme in Themes.BuiltIn)
        {
            form.SetTheme(theme);
            pc.Board.Play(1);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 30; i++) { pc.Listen(settleSeconds: 0, seconds: 0.03); form.Animate(); }
            Shoot(form, $"theme {++n:00} {theme.Name}");
            using var bmp = new Bitmap(form.Width, form.Height);
            watch.Restart();
            for (int i = 0; i < 10; i++) form.DrawToBitmap(bmp, new Rectangle(Point.Empty, form.Size));
            Console.WriteLine($"{theme.Name}: {watch.ElapsedMilliseconds / 10.0:0.0} ms a picture");
        }
        Assert.AreEqual(10, n);
    }

    [TestMethod]
    public void Every_theme_can_be_read_on_its_own_colours()
    {
        foreach (var t in Themes.BuiltIn)
        {
            Assert.IsTrue(Themes.Contrast(t.Text, t.Box) >= 4.5 && Themes.Contrast(t.Text, t.Box2) >= 4.5, $"{t.Name}: box title on the box");
            Assert.IsTrue(Themes.Contrast(t.Dim, t.Box2) >= 3, $"{t.Name}: small words on the box");
            Assert.IsTrue(Themes.Contrast(t.Heading, t.Back) >= 3 && Themes.Contrast(t.Heading, t.Back2) >= 3, $"{t.Name}: headings on the board");
            Assert.IsTrue(Themes.Contrast(t.BarText, t.Bar) >= 4.5, $"{t.Name}: the hint on the bar");
            Assert.IsTrue(Themes.Contrast(t.ButtonText, t.Button) >= 4.5, $"{t.Name}: button words");
            foreach (var s in new[] { Sig.Voice, Sig.Sounds, Sig.Apps, Sig.Tone })
                Assert.IsTrue(Themes.Contrast(t.Signal(s), t.Back) >= 2 && Themes.Contrast(t.Signal(s), t.Back2) >= 2, $"{t.Name}: the {s} colour on the board");
            foreach (var s in new[] { Sig.Voice, Sig.Sounds, Sig.Apps, Sig.Tone, Sig.Voice | Sig.Sounds })
                Assert.IsTrue(Themes.Contrast(t.Signal(s), t.Back2) >= 2, $"{t.Name}: the {s} dot in the key");
            var four = new[] { t.Voice, t.Sounds, t.Apps, t.Tone, t.Mixed, t.Idle };   // an empty cable must not look like any sound
            for (int a = 0; a < 6; a++) for (int b = a + 1; b < 6; b++)
                Assert.IsTrue(Math.Abs(four[a].R - four[b].R) + Math.Abs(four[a].G - four[b].G) + Math.Abs(four[a].B - four[b].B) > 90, $"{t.Name}: sound colours {a} and {b} are too alike");
        }
    }

    [STATestMethod]
    public void The_words_on_every_box_as_it_is_really_painted_can_be_read_in_every_theme()
    {
        using var pc = new Sim();
        using var form = new MainForm(pc.Board);
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-30000, -30000);
        form.Show();
        foreach (var theme in Themes.BuiltIn)
        {
            form.SetTheme(theme);
            foreach (bool off in new[] { false, true })
                foreach (var n in pc.Board.Engine.Nodes)
                {
                    n.Muted = off;
                    var (top, bottom, text, dim) = form.Coat(n);
                    string what = $"{theme.Name}, {n.Title}{(off ? " (off)" : "")}";
                    if (theme.BoxLook == BoxLook.Hud) top = bottom = Themes.Blend(theme.Back, top, off ? 0.3f : 0.6f);   // glass: the board shows through
                    Assert.IsTrue(Themes.Contrast(text, top) >= (off ? 3 : 4.5) && Themes.Contrast(text, bottom) >= (off ? 3 : 4.5), what + ": title");
                    Assert.IsTrue(Themes.Contrast(dim, top) >= 3 && Themes.Contrast(dim, bottom) >= 3, what + ": small words");
                }
            foreach (var n in pc.Board.Engine.Nodes) n.Muted = false;
        }
    }

    [STATestMethod]
    public void A_theme_file_with_wild_numbers_is_tamed_and_still_draws()
    {
        string dir = Path.Combine(Path.GetTempPath(), "switchboard-sim-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "themes"));
            File.WriteAllText(Path.Combine(dir, "themes", "wild.json"),
                "{ \"Name\": \"Wild\", \"Radius\": 2000000000, \"CableWidth\": 5000, \"Glow\": 1000, \"Font\": \"No Such Font 123\", \"HeadFont\": null, \"Pedals\": { \"echo\": \"#12\", \"banana\": \"#FFFFFF\" } }");
            File.WriteAllText(Path.Combine(dir, "themes", "null.json"), "null");
            File.WriteAllText(Path.Combine(dir, "themes", "list.json"), "[]");
            File.WriteAllText(Path.Combine(dir, "themes", "pattern.json"), "{ \"Name\": \"P\", \"Pattern\": \"Banana\" }");
            File.WriteAllText(Path.Combine(dir, "themes", "nameless.json"), "{ \"Back\": \"#FF0000\" }");
            File.WriteAllText(Path.Combine(dir, "themes", "impostor.json"), "{ \"Name\": \"neon arcade\", \"Back\": \"#FF0000\" }");
            Assert.AreEqual(Color.Magenta.ToArgb(), Themes.H("#FFF").ToArgb(), "three digits is not a colour");
            var all = Themes.Load(dir);
            Assert.AreEqual(11, all.Count, "only the wild one loads; null, a list, an unknown pattern, a file with no name and one named like a built-in are skipped");
            Assert.AreEqual(Themes.BuiltIn[0].Back, all[0].Back, "the house theme is still itself");
            var wild = all[10];
            Assert.IsTrue(wild.Radius <= 30 && wild.CableWidth <= 12 && wild.Glow <= 1);

            using var pc = new Sim();
            pc.Plug("Headset microphone", "Echo"); pc.Plug("Echo", "Headphones");
            using var form = new MainForm(pc.Board);
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-30000, -30000);
            form.Show();
            form.SetTheme(wild);
            for (int i = 0; i < 10; i++) { pc.Listen(settleSeconds: 0, seconds: 0.03); form.Animate(); }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Shoot(form, "wild theme file");
            Assert.IsTrue(watch.ElapsedMilliseconds < 1000, "a wild theme must not make one picture take seconds");
            Assert.AreSame(wild, form.Theme, "it drew without falling back");

            string first = Themes.SaveCopy(dir, new Theme { Name = "AC/DC" }), second = Themes.SaveCopy(dir, new Theme { Name = "AC/DC" });
            Assert.AreNotEqual(first, second, "a second copy never lands on the first one's file");
            Assert.AreEqual(Path.Combine(dir, "themes"), Path.GetDirectoryName(Themes.SaveCopy(dir, new Theme { Name = "..\\..\\evil" })), "a copy stays in the themes folder");
        }
        finally { Directory.Delete(dir, true); }
    }
    [TestMethod]
    public void A_theme_saved_to_a_file_comes_back_the_same_and_a_broken_file_is_skipped()
    {
        string dir = Path.Combine(Path.GetTempPath(), "switchboard-sim-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var t in Themes.BuiltIn) Assert.AreEqual(Themes.ToJson(t), Themes.ToJson(Themes.FromJson(Themes.ToJson(t))!), t.Name);
            string path = Themes.SaveCopy(dir, Themes.BuiltIn[3]);
            File.WriteAllText(Path.Combine(dir, "themes", "half typed.json"), "{ \"Name\": \"Oops\", \"Back\": ");
            File.WriteAllText(Path.Combine(dir, "themes", "odd colour.json"), "{ \"Name\": \"Odd\", \"Back\": \"not a colour\" }");
            var all = Themes.Load(dir);
            Assert.AreEqual(12, all.Count, "ten built in, the copy, and the one with an odd colour");
            Assert.AreEqual("My Stompbox Row", all[10].Name);
            Assert.AreEqual(Themes.BuiltIn[3].Pedals!["echo"], all[10].Pedals!["echo"]);
            Assert.AreEqual(Color.Magenta.ToArgb(), all[11].Back.ToArgb(), "a colour that cannot be read shows as magenta");
        }
        finally { Directory.Delete(dir, true); }
    }
}

[TestClass]
public static class NoDialogs
{
    // An error inside a window under test must fail the test, never put an error box on the screen of whoever is at the PC.
    [AssemblyInitialize]
    public static void Setup(TestContext _) => Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException, threadScope: false);   // every thread: each window test runs on its own
}