using WinUtilSwitchboard;

namespace WinUtilSwitchboard.Tests;

/// <summary>The soundboard half of the window, the scrolling board above it, and the checks the cable setup leans on.</summary>
[TestClass]
public class PadTests
{
    [TestMethod]
    public void A_pad_gets_a_picture_from_the_words_of_its_name()
    {
        Assert.AreEqual("🚪", PadIcons.For("door knock"));
        Assert.AreEqual("🚪", PadIcons.For("Doorbell (loud)"));
        Assert.AreEqual("📯", PadIcons.For("2 Air Horn"), "two words that belong together win over either alone");
        Assert.AreEqual("🎺", PadIcons.For("sad trombone"));
        Assert.AreEqual("🔫", PadIcons.For("gunshots_final"), "a known word inside a longer one");
        Assert.AreEqual("😂", PadIcons.For("laughing"));
        Assert.AreEqual("🐶", PadIcons.For("dogs"));
        Assert.IsNull(PadIcons.For("1 boing"), "no known word: the pad shows the sound's wave instead");
        Assert.IsNull(PadIcons.For("xq7"));
        Assert.AreEqual(PadIcons.All.Length, PadIcons.All.Distinct().Count(), "no picture is in the grid twice");
        // one code point each: a picture built from several would draw as several
        foreach (string e in PadIcons.All) Assert.AreEqual(1, e.EnumerateRunes().Count(), e);
    }

    [TestMethod]
    public void What_she_chose_for_a_pad_follows_it_through_a_rename_and_a_move_and_goes_when_it_goes()
    {
        using var pc = new Sim();
        pc.Board.SetPadNote(1, "🦆", "Ctrl+Alt+F5");
        pc.Board.RenameSound(1, "quack");
        Assert.AreEqual("quack.wav", Path.GetFileName(pc.Board.Sounds[1]));
        Assert.AreEqual("🦆", pc.Board.PadNoteOf(1)!.Icon, "the picture went with the file to its new name");
        pc.Board.MoveSound(1, 0);
        CollectionAssert.AreEqual(new[] { "quack.wav", "1 boing.wav", "3 sad trombone.wav" }, pc.Board.Sounds.Select(f => Path.GetFileName(f)).ToArray());
        pc.Board.MoveSound(0, 2);
        CollectionAssert.AreEqual(new[] { "1 boing.wav", "3 sad trombone.wav", "quack.wav" }, pc.Board.Sounds.Select(f => Path.GetFileName(f)).ToArray(), "dropped on the last pad, it lands there and the others shuffle up");
        pc.Restart();
        Assert.AreEqual("Ctrl+Alt+F5", pc.Board.PadNoteOf(2)!.Key, "and it is all still there after a restart");
        Assert.IsNull(pc.Board.PadNoteOf(0));

        pc.Board.SetPadNote(2, null, null);
        Assert.IsFalse(File.ReadAllText(pc.Board.FilePath).Contains("quack.wav\": {"), "nothing chosen, nothing kept");
        pc.Board.SetPadNote(2, "🦆", null);
        File.Delete(pc.Board.Sounds[2]);
        pc.Board.ReloadSounds();
        pc.Board.SetPadNote(0, "🔔", null);   // any save
        Assert.IsFalse(File.ReadAllText(pc.Board.FilePath).Contains("quack.wav\": {"), "a removed sound leaves nothing behind in the board file");
    }

    [TestMethod]
    public void A_key_for_a_pad_must_not_take_a_typing_key_away()
    {
        Assert.IsTrue(MainForm.ParseKey("Ctrl+Alt+F5", out uint mods, out uint key));
        Assert.AreEqual(3u, mods); Assert.AreEqual((uint)Keys.F5, key);
        Assert.IsTrue(MainForm.ParseKey("F13", out mods, out key), "an F key by itself is what a stream deck sends");
        Assert.AreEqual(0u, mods); Assert.AreEqual((uint)Keys.F13, key);
        Assert.IsTrue(MainForm.ParseKey("Ctrl+Shift+7", out _, out key));
        Assert.AreEqual((uint)Keys.D7, key);
        Assert.IsTrue(MainForm.ParseKey("ctrl+alt+NumPad3", out _, out _));
        Assert.IsTrue(MainForm.ParseKey("Alt+F9", out _, out _));
        // one of Ctrl, Alt or Shift with a key is copy, paste, save, close: a pad would take it from every program
        foreach (string bad in new[] { "", "A", "Shift+A", "7", "Ctrl+", "Ctrl+Nothing", "Hyper+A", "Ctrl+Alt+999", "Space", "Ctrl+C", "Ctrl+V", "Ctrl+Z", "Ctrl+S", "Alt+F4", "Alt+NumPad3", "Ctrl+W" })
            Assert.IsFalse(MainForm.ParseKey(bad, out _, out _), $"\"{bad}\" is no key for a pad");
        Assert.IsFalse(MainForm.ParseKey(null, out _, out _));
    }

    [TestMethod]
    public void One_click_plugs_the_pads_into_the_speakers_and_one_more_into_voice_chat()
    {
        using var pc = new Sim();
        pc.Board.SetMuted(pc["Soundboard"], true);
        Assert.IsTrue(pc.Board.HearPads());
        Assert.IsFalse(pc["Soundboard"].Muted, "a muted soundboard would still be silent: it is switched on too");
        pc.Board.Play(1);
        pc.Listen();
        Assert.IsTrue(pc.Headphones.Level(392) > 0.02, "the air horn comes out of the headphones");
        Assert.AreEqual(0, pc.Cable.Heard.Count(v => v != 0), "and not out of the virtual cable: that is never taken for a speaker");
        Assert.IsTrue(pc.Board.HearPads());
        Assert.AreEqual(1, pc.Board.Engine.Cables.Length, "asked twice, still one cable");

        Assert.AreSame(pc.Cable, pc.Board.VirtualCable);
        Assert.IsTrue(pc.Board.PlugVoiceChat(out var mic));
        Assert.AreEqual("Headset microphone", mic?.Title);
        pc.Board.Soundboard.StopAll(); pc.Headphones.Heard.Clear(); pc.Cable.Heard.Clear();
        pc.Board.Play(1);
        pc.Listen();
        Assert.IsTrue(pc.Cable.Level(392) > 0.02, "friends hear the pad");
        Assert.IsTrue(pc.Cable.Level(Sim.Voice) > 0.1, "and her voice");
        Assert.IsTrue(pc.Headphones.Level(392) > 0.02, "and she still hears the pad herself");
        Assert.IsTrue(pc.Headphones.Level(Sim.Voice) < 0.01, "but not her own voice");
        int cables = pc.Board.Engine.Cables.Length;
        Assert.IsTrue(pc.Board.PlugVoiceChat(out _));
        Assert.AreEqual(cables, pc.Board.Engine.Cables.Length, "asked twice, nothing doubles");
    }

    [TestMethod]
    public void Voice_chat_never_takes_Stereo_Mix_for_her_microphone_and_says_so_when_there_is_none()
    {
        string dir = Path.Combine(Path.GetTempPath(), "switchboard-sim-" + Guid.NewGuid().ToString("N"));
        try
        {
            var cable = new Tape("out:c", "CABLE Input");
            using (var b = new Board(dir, live: false, [new FakeSource("mic:mix", "Stereo Mix (Realtek)", 300), new FakeSource("mic:cam", "Webcam microphone", 220), new Tape("out:h", "Headphones"), cable]))
            {
                b.SetMuted(b.Find("Webcam")!, true);
                Assert.IsTrue(b.PlugVoiceChat(out var mic));
                Assert.AreEqual("Webcam microphone", mic?.Title, "Stereo Mix would send every sound on the PC to her friends");
                Assert.IsFalse(mic!.Muted, "a muted microphone would be a silent cable");
            }
            Directory.Delete(dir, true);
            using (var b = new Board(dir, live: false, [new Tape("out:h", "Headphones"), new Tape("out:c", "CABLE Input")]))
            {
                Assert.IsTrue(b.PlugVoiceChat(out var mic), "the pads are still plugged in");
                Assert.IsNull(mic, "and the window can say that no microphone was found");
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    [TestMethod]
    public void The_pads_have_a_volume_of_their_own_and_it_is_remembered()
    {
        using var pc = new Sim();
        pc.Plug("Soundboard", "Headphones");
        pc.Board.Play(1); pc.Listen();
        double full = pc.Headphones.Level(392);
        pc.Board.PadsVolume = 0.5f; pc.Board.SavePadsVolume();
        pc.Board.Soundboard.StopAll(); pc.Listen(); pc.Headphones.Heard.Clear();
        pc.Board.Play(1); pc.Listen();
        double half = pc.Headphones.Level(392);
        Assert.IsTrue(half > full * 0.2 && half < full * 0.3, $"half way down the slider is a quarter of the size: {half / full:0.00}");
        pc.Restart();
        Assert.AreEqual(0.5f, pc.Board.PadsVolume);
        pc.Board.PadsVolume = 0;
        pc.Listen(); pc.Headphones.Heard.Clear();
        pc.Board.Play(1); pc.Listen();
        Assert.IsTrue(pc.Headphones.Level(392) < 0.001, "all the way down is silence");
    }

    [STATestMethod]
    public void The_window_is_two_halves_and_the_board_scrolls_when_it_does_not_fit()
    {
        using var pc = new Sim();
        foreach (string kind in new[] { "fuzz", "wobble", "phone", "echo", "robot" }) pc.Board.AddPedal(kind);
        string src = pc.Board.Sounds[0];
        foreach (string name in new[] { "door knock", "applause", "dog bark", "sad violin", "level up", "mystery 7", "rimshot", "evil laugh", "airhorn remix long name here", "cash register", "zap" })
            pc.Board.AddSound(src, name: name);
        pc.Board.SetPadNote(3, "👑", "Ctrl+Alt+F9");
        pc.Plug("Headset microphone", "Volume"); pc.Plug("Volume", "CABLE Input");
        var pinned = pc.Board.Engine.Cables[0];
        using var form = new MainForm(pc.Board);
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-30000, -30000);
        form.ShowInTaskbar = false;
        form.Size = new Size(1200, 760);
        form.Show();
        form.ShowPads();
        SimTests.Shoot(form, "two halves 1 top of the board");

        var canvas = form.Controls.OfType<Canvas>().Single();
        var deck = form.Controls.OfType<Panel>().Single(p => p is not Canvas and not Strip);
        Assert.IsTrue(canvas.Bottom <= deck.Top && deck.Height >= 150 && canvas.Height >= 200, $"board {canvas.Bounds} above soundboard {deck.Bounds}");
        var last = pc.Board.Engine.Nodes.Last(n => n.Id.StartsWith("pedal:"));
        Assert.IsTrue(form.RectOf(last).Bottom > canvas.Height, "nine pedals do not fit in the top half");
        Assert.IsTrue(form.Thumb().Height > 0, "so there is a scroll thumb");

        Rectangle before = form.RectOf(pc["Volume"]);
        var path = form.PathOf(pinned);
        form.ScrollBoard(100);
        Assert.AreEqual(100, form.ScrollY);
        Assert.AreEqual(before.Top - 100, form.RectOf(pc["Volume"]).Top, "the boxes move up");
        Assert.AreEqual(path[0].Y - 100, form.PathOf(pinned)[0].Y, 0.01, "and the cables with them");
        form.ScrollBoard(100000);
        Assert.IsTrue(form.RectOf(last).Bottom < canvas.Height, "scrolled to the end, the last pedal is in sight");
        int end = form.ScrollY;
        form.ScrollBoard(50);
        Assert.AreEqual(end, form.ScrollY, "and it stops there");

        // a pin put on a cable while scrolled stays on the cable when the board scrolls back
        SimTests.Shoot(form, "two halves 2 scrolled to the end");
        form.ScrollBoard(-100000); form.ScrollBoard(60); end = form.ScrollY;   // part of the way: the cable from the top box is still in sight
        var mid = form.PathOf(pinned)[form.PathOf(pinned).Length / 2];
        var at = Point.Round(mid);
        form.OnDown(new MouseEventArgs(MouseButtons.Left, 1, at.X, at.Y, 0));
        form.OnMove(new MouseEventArgs(MouseButtons.Left, 1, at.X + 30, at.Y + 20, 0));
        form.OnUp(new MouseEventArgs(MouseButtons.Left, 1, at.X + 30, at.Y + 20, 0));
        var pin = pc.Board.Note(pinned)!.Pins!.Single();
        Assert.AreEqual(at.Y + 20 + end, pin[1], 1.5, "saved from the top of the whole board, not of what is in sight");
        SimTests.Shoot(form, "two halves 3 a pin while scrolled");
        form.ScrollBoard(-100000);
        Assert.AreEqual(0, form.ScrollY);
        Assert.IsTrue(form.PathOf(pinned).Any(p => Math.Abs(p.X - (at.X + 30)) < 3 && Math.Abs(p.Y - (at.Y + 20 + end)) < 3), "the cable still runs through its pin");

        // every theme, once, for the eye
        foreach (var theme in Themes.BuiltIn) { form.SetTheme(theme); form.ShowPads(); SimTests.Shoot(form, "two halves theme " + theme.Name); }
    }

    /// <summary>The picture at the top of the README: a streamer's evening, pads firing, voice going to her friends.</summary>
    [STATestMethod]
    public void The_photo_for_the_front_page()
    {
        using var pc = new Sim();
        string src = pc.Board.Sounds[1];
        foreach (string name in new[] { "door knock", "applause", "dog bark", "rimshot", "evil laugh", "level up", "cash register", "crickets", "scream", "magic sparkle" })
            pc.Board.AddSound(src, name: name);
        pc.Plug("Headset microphone", "Voice changer"); pc.Plug("Voice changer", "CABLE Input");
        pc.Plug("Soundboard", "CABLE Input"); pc.Plug("Soundboard", "Headphones");
        using var form = new MainForm(pc.Board);
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-30000, -30000);
        form.ShowInTaskbar = false;
        form.Show();
        form.PlayPad(4);
        for (int i = 0; i < 30; i++) { pc.Listen(settleSeconds: 0, seconds: 0.03); form.Animate(); }
        form.ShowPads();
        SimTests.Shoot(form, "front page");
        Assert.IsTrue(pc.Headphones.Level(392) > 0.02, "the pad in the photo is really playing");
    }

    [TestMethod]
    public void Uninstall_keeps_trying_until_the_program_has_let_go_of_its_file()
    {
        string dir = Path.Combine(Path.GetTempPath(), "switchboard-sweep-" + Guid.NewGuid().ToString("N"), "Programs with a space");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "still running.exe");
        using (var held = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            Install.Sweep(dir);
            Thread.Sleep(3500);   // the person reads the last message box for a while
            Assert.IsTrue(File.Exists(file), "a file in use cannot be deleted: the first tries fail");
        }
        for (int i = 0; i < 100 && Directory.Exists(dir); i++) Thread.Sleep(100);
        Assert.IsFalse(Directory.Exists(dir), "once it is let go, the folder goes");
        Directory.Delete(Path.GetDirectoryName(dir)!);
    }

    [TestMethod]
    public void The_Start_Menu_shortcut_can_be_written_for_a_user_name_in_any_alphabet()
    {
        string dir = Path.Combine(Path.GetTempPath(), "switchboard-link-" + Guid.NewGuid().ToString("N"), "Дарья 美咲");
        Directory.CreateDirectory(dir);
        try
        {
            string target = Path.Combine(dir, "win-util-switchboard.exe");
            File.WriteAllText(target, "");
            Install.WriteShortcut(Path.Combine(dir, "Switchboard.lnk"), target, "Soundboard and audio patch board");
            Assert.IsTrue(new FileInfo(Path.Combine(dir, "Switchboard.lnk")).Length > 100);
        }
        finally { Directory.Delete(Path.GetDirectoryName(dir)!, true); }
    }

    [TestMethod]
    public void Only_a_file_whose_signature_is_whole_is_named_as_signed()
    {
        string dotnet = Environment.ProcessPath!;   // the test host: signed by Microsoft
        if (Trust.Signer(dotnet) is not { } who) { Assert.Inconclusive("the test host is not a signed program on this PC"); return; }
        StringAssert.Contains(who, "Microsoft");
        string copy = Path.Combine(Path.GetTempPath(), "switchboard-trust-" + Guid.NewGuid().ToString("N") + ".exe");
        try
        {
            byte[] bytes = File.ReadAllBytes(dotnet);
            bytes[bytes.Length / 3] ^= 0x55;   // one byte changed after signing
            File.WriteAllBytes(copy, bytes);
            Assert.IsNull(Trust.Signer(copy), "a changed file is not signed by anyone");
            Assert.ThrowsExactly<InvalidOperationException>(() => CableSetup.Check(copy));
            Assert.ThrowsExactly<InvalidOperationException>(() => CableSetup.Check(dotnet), "signed, but not by VB-Audio: not opened either");
            Assert.IsNull(Trust.Signer(Path.Combine(Path.GetTempPath(), "no such file.exe")));
        }
        finally { File.Delete(copy); }
    }
}
