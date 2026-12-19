using WinUtilSwitchboard;

namespace WinUtilSwitchboard.Tests;

[TestClass]
public class EngineTests
{
    sealed class Constant(float v) : Node
    {
        public override bool HasIn => false;
        public override void Process(float[] input, float[] output) => Array.Fill(output, v);
    }

    sealed class Catcher : Node
    {
        public float Heard;
        public override bool HasOut => false;
        public override void Process(float[] input, float[] output) => Heard = input[0];
    }

    static Engine With(params Node[] nodes)
    {
        var e = new Engine();
        foreach (var n in nodes) e.Add(n);
        return e;
    }

    [TestMethod]
    public void A_cable_through_a_pedal_carries_the_changed_sound()
    {
        var src = new Constant(0.4f); var vol = new VolumePedal { Value = 0.25f }; var sink = new Catcher();
        var e = With(src, vol, sink);
        Assert.IsTrue(e.Connect(src, vol));
        Assert.IsTrue(e.Connect(vol, sink));
        e.Tick();
        Assert.AreEqual(0.2f, sink.Heard, 1e-6f);   // knob at a quarter = half volume
        Assert.AreEqual(0.2f, sink.MaxPeak, 1e-6f);
    }

    [TestMethod]
    public void Two_plugs_in_one_jack_mix_and_one_jack_feeds_two_outputs()
    {
        var a = new Constant(0.1f); var b = new Constant(0.2f); var s1 = new Catcher(); var s2 = new Catcher();
        var e = With(a, b, s1, s2);
        e.Connect(a, s1); e.Connect(b, s1); e.Connect(a, s2);
        e.Tick();
        Assert.AreEqual(0.3f, s1.Heard, 1e-6f);
        Assert.AreEqual(0.1f, s2.Heard, 1e-6f);
    }

    [TestMethod]
    public void Pulling_the_plug_stops_the_sound_and_bad_cables_are_refused()
    {
        var a = new Constant(0.1f); var s = new Catcher();
        var e = With(a, s);
        Assert.IsFalse(e.Connect(s, a), "an output device has no output jack");
        Assert.IsFalse(e.Connect(a, a));
        e.Connect(a, s);
        Assert.IsFalse(e.Connect(a, s), "the same cable twice");
        e.Disconnect(e.Cables[0]);
        e.Tick();
        Assert.AreEqual(0f, s.Heard);
    }

    [TestMethod]
    public void A_loop_of_cables_does_not_hang()
    {
        var a = new Constant(0.1f); var v1 = new VolumePedal { Value = 0.25f }; var v2 = new EchoPedal(); var s = new Catcher();
        var e = With(a, v1, v2, s);
        e.Connect(a, v1); e.Connect(v1, v2); e.Connect(v2, v1); e.Connect(v2, s);
        for (int i = 0; i < 50; i++) e.Tick();
        Assert.IsTrue(float.IsFinite(s.Heard) && s.Heard > 0);
    }

    [TestMethod]
    public void Echo_repeats_a_click_after_its_delay()
    {
        var echo = new EchoPedal { Value = 0 };   // 50 ms = 5 blocks
        var input = new float[Engine.BlockSamples]; var output = new float[Engine.BlockSamples];
        input[0] = 1;
        echo.Process(input, output);
        Assert.AreEqual(1f, output[0]);
        input[0] = 0;
        for (int i = 0; i < 4; i++) { echo.Process(input, output); Assert.AreEqual(0f, output.Max()); }
        echo.Process(input, output);
        Assert.AreEqual(1f, output[0]);
    }

    [TestMethod]
    public void Voice_changer_and_robot_change_the_sound_and_stay_in_range()
    {
        var tone = new Tone(); var block = new float[Engine.BlockSamples];
        foreach (Node pedal in new Node[] { new PitchPedal(), new RobotPedal() })
        {
            var output = new float[Engine.BlockSamples]; float peak = 0; bool differs = false;
            for (int i = 0; i < 40; i++)
            {
                tone.Process(block, block);
                var dry = (float[])block.Clone();
                pedal.Process(dry, output);
                peak = Math.Max(peak, output.Max(Math.Abs));
                differs |= !output.SequenceEqual(block);
            }
            Assert.IsTrue(differs, pedal.Title);
            Assert.IsTrue(peak is > 0.02f and < 0.5f, $"{pedal.Title} peak {peak}");
        }
    }

    [TestMethod]
    public void Voice_changer_at_plus_seven_semitones_turns_440_Hz_into_about_659_Hz()
    {
        var tone = new Tone(); var pedal = new PitchPedal { Value = 0.5f + 7 / 24f };
        var block = new float[Engine.BlockSamples]; var output = new float[Engine.BlockSamples];
        int crossings = 0, frames = 0; float last = 0;
        for (int i = 0; i < 150; i++)
        {
            tone.Process(block, block);
            pedal.Process((float[])block.Clone(), output);
            if (i < 50) continue;   // let the shifter fill up first
            for (int k = 0; k < output.Length; k += 2, frames++)
            {
                if (last <= 0 && output[k] > 0) crossings++;
                last = output[k];
            }
        }
        double hz = crossings * (double)Engine.Rate / frames;
        Assert.AreEqual(659.3, hz, 15, $"measured {hz:0.0} Hz");
    }

    [TestMethod]
    public void A_device_name_from_Windows_splits_into_a_title_and_a_small_line()
    {
        Assert.AreEqual(("Headphones", "2- Some Headset"), Audio.Split("Headphones (2- Some Headset)"));
        Assert.AreEqual(("Realtek Digital Output", "Realtek(R) Audio"), Audio.Split("Realtek Digital Output (Realtek(R) Audio)"));
        Assert.AreEqual(("Line In", ""), Audio.Split("Line In"));
    }

    [TestMethod]
    public void A_hand_damaged_board_file_still_opens_and_odd_names_are_refused()
    {
        string dir = Path.Combine(Path.GetTempPath(), "switchboard-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "board.json"), """{"Apps":null,"Pedals":[null,"pedal:wah","pedal:echo"],"Cables":[null,["tone"]],"Knobs":null,"Muted":null}""");
            using (var b = new Board(dir, live: false, []))
            {
                Assert.IsNotNull(b.Find("Echo"));
                Assert.IsNull(b.Find("Volume"), "only the pedals the file names");
                Assert.IsNull(b.AddPedal("volume:2:3"));
                Assert.IsNull(b.AddPedal("kazoo"));
                Assert.IsNotNull(b.AddApp("Game.exe"));
                Assert.IsNull(b.AddApp("game"), "the same app in other letters");
                Assert.IsNull(b.AddApp(""));
                Assert.IsNotNull(b.Find("app:Game"));
                Assert.IsFalse(b.MicsMuted, "no microphones is not 'muted'");
            }
            File.WriteAllText(Path.Combine(dir, "board.json"), "{ this is not a board");
            using (var b = new Board(dir, live: false, [])) Assert.IsNotNull(b.Find("Volume"));
            Assert.AreEqual("{ this is not a board", File.ReadAllText(Path.Combine(dir, "board.json.unreadable")));
        }
        finally { Directory.Delete(dir, true); }
    }

    [TestMethod]
    public void Soundboard_plays_a_sound_once_and_two_presses_overlap()
    {
        var sb = new Soundboard(); var output = new float[Engine.BlockSamples];
        var sound = Enumerable.Repeat(0.25f, Engine.BlockSamples + 10).ToArray();
        sb.Play(sound); sb.Play(sound);
        sb.Process(output, output);
        Assert.AreEqual(0.5f, output[0]);
        sb.Process(output, output);
        Assert.AreEqual(0.5f, output[9]);
        Assert.AreEqual(0f, output[10]);
        sb.Process(output, output);
        Assert.AreEqual(0f, output[0]);
    }

    [TestMethod]
    public void The_board_remembers_cables_knobs_apps_and_makes_the_starter_sounds()
    {
        string dir = Path.Combine(Path.GetTempPath(), "switchboard-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var b = new Board(dir, live: false))
            {
                Assert.AreEqual(3, b.Sounds.Length);
                Assert.IsTrue(Soundboard.Load(b.Sounds[0]).Max() > 0.1f);
                Assert.IsNotNull(b.AddApp("some-game"));
                Assert.IsTrue(b.Connect(b.Find("app:some-game")!, b.Find("Voice changer")!));
                Assert.IsTrue(b.Connect(b.Find("tone")!, b.Find("Echo")!));
                b.Find("Echo")!.Value = 0.9f;
                b.SaveKnobs();
            }
            using (var b = new Board(dir, live: false))
            {
                Assert.AreEqual(2, b.Engine.Cables.Length);
                Assert.AreEqual(0.9f, b.Find("Echo")!.Value);
                b.Remove(b.Find("app:some-game")!);
                Assert.AreEqual(1, b.Engine.Cables.Length);
            }
            using (var b = new Board(dir, live: false))
            {
                Assert.IsNull(b.Find("app:some-game"));
                Assert.AreEqual(1, b.Engine.Cables.Length);
            }
        }
        finally { Directory.Delete(dir, true); }
    }
}
