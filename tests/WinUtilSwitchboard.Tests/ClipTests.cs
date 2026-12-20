using NAudio.MediaFoundation;
using NAudio.Wave;
using WinUtilSwitchboard;

namespace WinUtilSwitchboard.Tests;

/// <summary>
/// Adding sounds and cutting pieces out of files. The files are made here: a steady note, or silence with one short
/// beep at a known moment, so "did the cut land where it was asked" is a number. Nothing here plays through a speaker.
/// </summary>
[TestClass]
public class ClipTests
{
    const double BeepAt = 20;

    static string Wav(string dir, string name, double seconds, int rate, Func<double, double> wave)
    {
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, name);
        var mono = new float[(int)(seconds * rate)];
        for (int i = 0; i < mono.Length; i++) mono[i] = (float)wave(i / (double)rate);
        using var w = new WaveFileWriter(path, new WaveFormat(rate, 16, 1));
        w.WriteSamples(mono, 0, mono.Length);
        return path;
    }

    /// <summary>Half a minute of silence with a 50 ms beep that starts exactly at 20 seconds.</summary>
    static string BeepFile(string dir) =>
        Wav(dir, "beep.wav", 30, 44100, t => t >= BeepAt && t < BeepAt + 0.05 ? 0.8 * Math.Sin(2 * Math.PI * 1000 * (t - BeepAt)) : 0);

    /// <summary>Seconds into the piece at which the beep starts (left channel).</summary>
    static double Onset(float[] stereo)
    {
        for (int i = 0; i < stereo.Length; i += 2) if (Math.Abs(stereo[i]) > 0.1f) return i / 2.0 / Engine.Rate;
        return -1;
    }

    [TestMethod]
    public void Mo_adds_a_piece_of_a_long_file_as_a_new_pad_and_her_friends_hear_it()
    {
        using var pc = new Sim();
        string note = Wav(Path.Combine(pc.Dir, "elsewhere"), "long note.wav", 8, 44100, t => 0.9 * Math.Sin(2 * Math.PI * 880 * t));
        var before = pc.Board.Sounds.ToArray();

        string made = pc.Board.AddSound(note, 2, 3.5);
        CollectionAssert.AreEqual(before, pc.Board.Sounds.Take(3).ToArray(), "the three pads she had keep their numbers");
        Assert.AreEqual(made, pc.Board.Sounds[3], "the new one is pad 4");
        Assert.AreEqual(pc.Board.SoundsDir, Path.GetDirectoryName(made));
        var data = Soundboard.Load(made);
        Assert.AreEqual(1.5, data.Length / 2.0 / Engine.Rate, 0.001, "a second and a half was asked for");
        Assert.AreEqual(0.5, data.Max(Math.Abs), 0.01, "evened out to the loudness of the built-in pads");
        // The 880 Hz note at half scale moves at most 0.058 between two samples. A cut with no fade would open with a jump of up to 0.5.
        Assert.IsTrue(Math.Abs(data[0]) < 0.001 && Math.Abs(data[2]) < 0.005 && Math.Abs(data[^2]) < 0.001, "it fades in and out, so no click");
        Assert.IsTrue(Math.Abs(data[120]) <= 0.5 * 61 / 240, "the fade is a ramp over 5 ms (a quarter of the way up after 60 samples), not one silent sample");

        pc.Plug("Soundboard", "CABLE Input");
        pc.Board.Play(3);
        pc.Listen();
        Assert.IsTrue(pc.Cable.Level(880) > 0.3, $"friends hear the new pad ({pc.Cable.Level(880):0.000})");

        string again = pc.Board.AddSound(note, 0, 1);
        Assert.AreEqual("long note 2.wav", Path.GetFileName(again), "a second cut of the same file gets its own name");
        pc.Board.MoveSound(4, -1);
        pc.Board.RenameSound(0, "..\\..\\boing: the first");
        string[] order = pc.Board.Sounds.Select(f => Path.GetFileName(f)).ToArray();
        CollectionAssert.AreEqual(new[] { "....boing the first.wav", "2 air horn.wav", "3 sad trombone.wav", "long note 2.wav", "long note.wav" }, order);
        Assert.IsTrue(pc.Board.Sounds.All(f => Path.GetDirectoryName(f) == pc.Board.SoundsDir), "whatever a name says, the file stays in the sounds folder");

        pc.Restart();
        CollectionAssert.AreEqual(order, pc.Board.Sounds.Select(f => Path.GetFileName(f)).ToArray(), "the order is still there after a restart");
    }

    [TestMethod]
    public void A_long_song_put_in_the_folder_by_hand_still_plays_and_moving_pads_does_not_forget_what_was_read()
    {
        using var pc = new Sim();
        Wav(pc.Board.SoundsDir, "9 a long song.wav", Clips.MaxSeconds + 30, 8000, t => 0.4 * Math.Sin(2 * Math.PI * 500 * t));
        pc.Board.ReloadSounds();
        pc.Plug("Soundboard", "CABLE Input");
        pc.Board.Play(3);
        Assert.IsNull(pc.Board.Soundboard.Error, "longer than a new pad may be, but it is her own file");
        pc.Listen();
        Assert.IsTrue(pc.Cable.Level(500) > 0.3, $"and it plays ({pc.Cable.Level(500):0.000})");

        pc.Board.MoveSound(3, -1);   // now pad 3
        File.Delete(pc.Board.Sounds[2]);
        pc.Board.Soundboard.StopAll();
        pc.Board.Play(2);            // the file is gone: only what was read before can play
        pc.Listen();
        Assert.IsNull(pc.Board.Soundboard.Error);
        Assert.IsTrue(pc.Cable.Level(500) > 0.3, "a moved pad is not read from the disk again");
    }

    [TestMethod]
    public void Renaming_a_pad_to_its_own_name_changes_nothing_and_to_other_capitals_only_the_capitals()
    {
        using var pc = new Sim();
        pc.Board.RenameSound(1, "2 air horn");
        Assert.AreEqual("2 air horn.wav", Path.GetFileName(pc.Board.Sounds[1]));
        pc.Board.RenameSound(0, "1 BOING");
        Assert.AreEqual("1 BOING.wav", Path.GetFileName(pc.Board.Sounds[0]));
        CollectionAssert.AreEqual(new[] { "1 BOING.wav", "2 air horn.wav", "3 sad trombone.wav" }, Directory.GetFiles(pc.Board.SoundsDir).Select(f => Path.GetFileName(f)).Order().ToArray());
        pc.Board.RenameSound(2, "womp.WAV");
        Assert.AreEqual("womp.wav", Path.GetFileName(pc.Board.Sounds[2]), "typing the ending does not double it");
        pc.Board.RenameSound(2, "2 AIR horn");
        Assert.AreEqual("2 AIR horn 2.wav", Path.GetFileName(pc.Board.Sounds[2]), "another pad's name, whatever its capitals, is taken");
    }

    [TestMethod]
    public void A_piece_louder_than_full_scale_is_saved_at_full_scale_not_turned_upside_down()
    {
        using var pc = new Sim();
        string made = pc.Board.AddSound([1.2f, 1.2f, -2.5f, -2.5f, 0.25f, 0.25f], "too loud");
        using var reader = new WaveFileReader(made);
        var back = new float[6];
        reader.ToSampleProvider().Read(back, 0, 6);
        Assert.AreEqual(1f, back[0], 0.001f); Assert.AreEqual(-1f, back[2], 0.001f); Assert.AreEqual(0.25f, back[4], 0.001f);
    }

    [TestMethod]
    public void A_hand_edited_pad_list_cannot_point_outside_the_sounds_folder_and_a_new_file_comes_last()
    {
        using var pc = new Sim();
        File.WriteAllText(Path.Combine(pc.Dir, "outside.wav"), "not a sound");
        File.Copy(pc.Board.Sounds[0], Path.Combine(pc.Board.SoundsDir, "0 dropped in by hand.wav"));
        File.WriteAllText(pc.Board.FilePath, """{ "Pads": ["3 sad trombone.wav", null, "..\\outside.wav", "nothing.wav", "3 SAD TROMBONE.wav", "1 boing.wav"] }""");
        pc.Restart();
        CollectionAssert.AreEqual(new[] { "3 sad trombone.wav", "1 boing.wav", "0 dropped in by hand.wav", "2 air horn.wav" },
            pc.Board.Sounds.Select(f => Path.GetFileName(f)).ToArray());
    }

    [TestMethod]
    public void A_cut_lands_where_it_was_asked_in_a_wav_and_in_a_compressed_file()
    {
        string dir = Path.Combine(Path.GetTempPath(), "switchboard-sim-" + Guid.NewGuid().ToString("N"));
        try
        {
            string wav = BeepFile(dir);
            Assert.AreEqual(30, Clips.Seconds(wav), 0.01);
            Assert.AreEqual(0.1, Onset(Clips.Cut(wav, BeepAt - 0.1, BeepAt + 0.1)), 0.002, "wav: the beep is a tenth of a second into the piece");

            // The same sound as Windows' own encoders write it: what a downloaded song or a video's sound track is.
            MediaFoundationApi.Startup();
            foreach (string kind in new[] { "m4a", "mp3" })
            {
                string packed = Path.Combine(dir, "beep." + kind);
                using (var reader = new WaveFileReader(wav))
                    if (kind == "m4a") MediaFoundationEncoder.EncodeToAac(reader, packed, 128000); else MediaFoundationEncoder.EncodeToMp3(reader, packed, 128000);
                // "whole" is where the cutter's picture shows the beep. A piece must match the picture, not the stopwatch.
                double whole = Onset(Clips.Cut(packed)), piece = Onset(Clips.Cut(packed, BeepAt - 0.1, BeepAt + 0.1)), jumped = Onset(Clips.Cut(packed, BeepAt - 0.1, BeepAt + 0.1, quick: true));
                Console.WriteLine($"{kind}: the picture has the beep at {whole:0.0000} s; cut from 19.9 s it is {piece:0.0000} s into the piece; with a jump {jumped:0.0000} s");
                Assert.AreEqual(BeepAt, whole, 0.03, kind + ": what the encoder and decoder add");
                Assert.AreEqual(whole - (BeepAt - 0.1), piece, 0.0005, kind + ": a piece from the first minute and a half starts exactly where the picture says");
                Assert.AreEqual(whole - (BeepAt - 0.1), jumped, 0.04, kind + ": a jump may be a block of sound off, either way");
            }
            Assert.ThrowsExactly<InvalidOperationException>(() => Clips.Cut(Wav(dir, "long.wav", Clips.MaxSeconds + 5, 8000, _ => 0.1), 0, Clips.MaxSeconds + 5), "longer than a pad may be");
        }
        finally { Directory.Delete(dir, true); }
    }

    [TestMethod]
    public void Turning_the_volume_knob_does_not_click()
    {
        var pedal = new VolumePedal { Value = 0.1f };
        float[] steady = new float[Engine.BlockSamples], heard = new float[Engine.BlockSamples];
        Array.Fill(steady, 0.5f);
        pedal.Process(steady, heard);
        float last = heard[^1], jump = 0;
        pedal.Value = 1;   // the knob thrown from nearly off to full
        pedal.Process(steady, heard);
        foreach (float v in heard) { jump = Math.Max(jump, Math.Abs(v - last)); last = v; }
        Assert.IsTrue(jump < 0.005f, $"the biggest step between two samples is {jump:0.0000}");
        Assert.AreEqual(1f, heard[^1], 1e-5f, "and by the end of the block it is at the new loudness");
    }

    static void Pump(Func<bool> until)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!until() && watch.ElapsedMilliseconds < 10000) { Application.DoEvents(); Thread.Sleep(5); }
        Assert.IsTrue(until(), "the window did not finish within ten seconds");
    }

    [STATestMethod]
    public void Sam_opens_a_file_in_the_cutter_drags_across_the_beep_and_adds_it()
    {
        using var pc = new Sim();
        string wav = BeepFile(Path.Combine(pc.Dir, "elsewhere"));
        (float[] Data, string Name)? added = null;
        int calls = 0;
        using var form = new ClipForm((data, name) => { calls++; added = (data, name); return "Added."; });
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-30000, -30000);   // real, so it lays out and paints, but off every screen
        form.Show();
        SimTests.Shoot(form, "cutter 1 empty");

        form.Open(wav);
        Pump(() => !form.Reading);
        Assert.AreEqual(0, form.SelStart); Assert.AreEqual(5, form.SelEnd, 1e-9, "it starts with the first five seconds chosen");

        int from = (int)form.XOf(BeepAt - 0.5), to = (int)form.XOf(BeepAt + 0.5);
        var at = (int x) => new MouseEventArgs(MouseButtons.Left, 1, x, 50, 0);
        form.OnDown(at(from)); form.OnMove(at(from + 10)); form.OnMove(at(to)); form.OnUp(at(to));
        Assert.AreEqual(BeepAt - 0.5, form.SelStart, 0.05); Assert.AreEqual(BeepAt + 0.5, form.SelEnd, 0.05);
        form.OnDown(at(to)); form.OnMove(at(to + 30)); form.OnUp(at(to + 30));   // take the right edge and pull it out
        Assert.AreEqual(BeepAt - 0.5, form.SelStart, 0.05, "the other edge stayed");
        Assert.IsTrue(form.SelEnd > BeepAt + 1, "the edge that was dragged moved");
        Application.DoEvents();
        SimTests.Shoot(form, "cutter 2 a piece chosen around the beep");

        var adding = form.AddPad();
        var twice = form.AddPad();          // an impatient second press while the piece is still being read
        string other = Wav(Path.Combine(pc.Dir, "elsewhere"), "other.wav", 0.03, 44100, _ => 0.2);
        Pump(() => adding.IsCompleted && twice.IsCompleted);
        Assert.IsNotNull(added, "the first press adds the pad");
        Assert.AreEqual("beep", added!.Value.Name);
        Assert.AreEqual(form.SelEnd - form.SelStart, added.Value.Data.Length / 2.0 / Engine.Rate, 0.001);
        Assert.AreEqual(BeepAt - form.SelStart, Onset(added.Value.Data), 0.002, "the beep is where the picture showed it");
        Pump(() => form.Says == "Added.");   // the words follow on the window's next tick
        Assert.AreEqual(1, calls, "two quick presses make one pad, not two");

        // Add is pressed, and before the piece is read another file is opened: the pad keeps the name it had when pressed, or is dropped. Never the old sound under the new name.
        form.Select(1, 3);
        added = null;
        var late = form.AddPad();
        form.Open(other);
        Pump(() => late.IsCompleted && !form.Reading);
        Assert.IsTrue(added == null || added.Value.Name == "beep", "the old file's sound never gets the new file's name");
        Assert.AreEqual(0, form.SelStart); Assert.AreEqual(0.03, form.SelEnd, 0.001, "a file shorter than the shortest piece is chosen whole, not past its end");

        string text = Path.Combine(pc.Dir, "elsewhere", "notes.txt");
        File.WriteAllText(text, "not a sound at all");
        form.Open(text);
        StringAssert.StartsWith(form.Says, "Windows cannot read sound from notes.txt: Windows cannot play that kind of file");
        SimTests.Shoot(form, "cutter 3 a file that is not a sound");
    }
}
