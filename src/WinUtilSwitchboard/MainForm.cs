using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace WinUtilSwitchboard;

sealed class Canvas : Panel
{
    public Canvas() { DoubleBuffered = true; ResizeRedraw = true; }
}

/// <summary>The board: sources on the left, pedals in the middle, outputs on the right, cables dragged between jacks.</summary>
sealed partial class MainForm : Form
{
    Board board;
    readonly bool headless;   // a test or the demo is driving it with its own board: no tray icon, no hotkeys, no reloading
    readonly bool demo;       // made-up devices that move by themselves, to look at the themes without any real sound
    readonly SkinButton themeButton, micButton;
    readonly List<SkinButton> padButtons = [];
    readonly HashSet<int> litPads = [];
    long lastHit;
    readonly NotifyIcon? tray;
    readonly Canvas canvas = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(24, 26, 31) };
    readonly Strip pads = new() { Dock = DockStyle.Bottom, AutoScroll = true };
    readonly Strip bar = new() { Dock = DockStyle.Top, Nameplate = "Switchboard", Keys = [("Ctrl+Alt+M", "mutes the mics")] };   // the sound keys are written on the pads
    readonly Label hint = new();   // holds the warning of the moment; drawn on the line under the board, not on the strip

    internal const string HelpText = """
        THE BOARD
        Left: where sound comes from.  Middle: pedals that change it.  Right: where it goes.
        - Add a cable: drag from the round jack on the right edge of a box and drop it on another box.
        - Remove a cable: drag its plug off the box and let go over nothing.
        - Click the lamp on a box to switch it off or on. Drag a pedal's knob to turn it.
        - Right-click a box or a cable for more.

        PLAY MUSIC OR SOUNDS OVER YOUR MIC IN A GAME
        1. Open the music app and start a song. Press Add app sound and pick the app.
        2. Drag a cable from its box to CABLE Input. Do the same from your Microphone and from the Soundboard.
        3. In the game (or Steam, or Discord) choose CABLE Output as the microphone.
        You still hear the music yourself, the same as before. The cable only carries a copy to the game.
        Do not plug All PC sound into CABLE Input: your team would hear the game and their own voices.

        NO "CABLE INPUT" BOX ON THE RIGHT?
        It comes from a free driver called VB-CABLE, from vb-audio.com/Cable. Install it, then press Rescan.
        The install can make the cable your default speaker, and then you hear nothing. If that happens, open
        Windows' sound settings and choose your own speakers or headset again.

        KEYS THAT WORK INSIDE A GAME
        Ctrl+Alt+1 to 9 play a sound.  Ctrl+Alt+0 stops them.  Ctrl+Alt+M mutes or unmutes the microphones.

        CLOSING THE WINDOW
        The X hides the window and the cables keep working. To stop, right-click the icon by the clock and choose Exit.
        """;

    void ShowHelp() => MessageBox.Show(this, HelpText, "How Switchboard works");
    readonly Dictionary<Node, Rectangle> rects = [];
    readonly System.Windows.Forms.Timer meters = new() { Interval = 30 };   // Windows rounds this to 31 ms, a steady 32 pictures a second; 33 would flip between 31 and 47
    Node? dragFrom, knobNode;
    Point mouse;
    bool exiting, toldAboutTray, keysTaken;
    DateTime fileSeen;
    int ticks, idle;
    long lastFrame, worstGap, drawTicks, draws;
    string gapText = "";

    float S => DeviceDpi / 96f;
    int Px(float v) => (int)(v * S);

    public MainForm(Board? test = null, EventWaitHandle? wake = null, EventWaitHandle? quit = null, bool demo = false)
    {
        headless = test != null;
        this.demo = demo;
        board = test ?? new Board(Board.DefaultDir, live: true);
        KeyPreview = true;
        Icon = Skin.AppIcon;
        ClientSize = new Size(Px(1190), Px(720));   // wide enough for every key on the top strip
        MinimumSize = new Size(Px(1000), Px(520));   // narrower, and there is no room for a cable to pass beside the pedals
        StartPosition = FormStartPosition.CenterScreen;
        pads.Height = Px(86);
        pads.Padding = new Padding(Px(22), Px(9), Px(22), 0);
        bar.Height = Px(56);

        bar.Controls.Add(micButton = BarButton("Mics", "\uE720", _ => ToggleMics(), "Mute or unmute every plugged-in microphone. Ctrl+Alt+M does the same from inside a game."));   // first: the one key that must never be pushed off the strip
        bar.Controls.Add(BarButton("Help", "\uE897", _ => ShowHelp(), "How the board works, and how to play music or sounds over your mic in a game (F1)."));   // second, so a narrow window never hides it
        bar.Controls.Add(BarButton("Add app sound", "\uECAA", ShowAppMenu, "Put one program's sound on the board as its own box: a music player, a game, a browser."));
        bar.Controls.Add(BarButton("Add pedal", "\uEC4F", ShowPedalMenu, "Another effect box: volume, voice changer, robot, echo, fuzz, wobble or telephone."));
        bar.Controls.Add(BarButton("Rescan", "\uE72C", _ => Rebuild(), "Look again for headsets, speakers and sound files. Restarts the board: a short gap in the sound."));
        bar.Controls.Add(BarButton("Add sound", "\uE8B7", ShowSoundMenu, "A new pad from a sound or video file: all of a short one, or a piece you cut out. Files can also be dropped on this window."));
        bar.Controls.Add(themeButton = BarButton("Theme", "\uE790", ShowThemeMenu, "Choose the look. F6 steps to the next one."));
        bar.Controls.Add(BarButton("Note", "\uE70F", _ => TakeNote(), "Save a line about what is on screen (F2)."));
        Controls.Add(canvas);   // added first so it takes the space the docked bars leave
        Controls.Add(pads);
        Controls.Add(bar);

        canvas.Paint += (_, e) => { long t0 = Stopwatch.GetTimestamp(); Draw(e.Graphics); drawTicks += Stopwatch.GetTimestamp() - t0; draws++; };
        canvas.MouseDown += (_, e) => OnDown(e);
        canvas.MouseMove += (_, e) => OnMove(e);
        canvas.MouseUp += (_, e) => OnUp(e);
        WireBoardTips();
        meters.Tick += (_, _) =>
        {
            // Behind another window (a game) it draws 10 pictures a second, not 30: the motion keeps its speed, the cost drops.
            if (Visible && WindowState != FormWindowState.Minimized && (ActiveForm == this || ++idle % 3 == 0)) { AnimateByClock(); canvas.Invalidate(); }
            ReloadIfChangedOutside(); ShowMicState(); ShowPads();
        };
        meters.Start();
        AllowDrop = true;
        DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) AddFiles(files); };
        FormClosed += (_, _) => { board.Dispose(); tray?.Dispose(); };
        LoadThemes();
        BuildPads();
        if (headless) return;

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => ShowWindow());
        menu.Items.Add("Mute or unmute the microphones   (Ctrl+Alt+M)", null, (_, _) => ToggleMics());
        menu.Items.Add("Stop the sounds   (Ctrl+Alt+0)", null, (_, _) => StopSounds());
        menu.Items.Add("Exit", null, (_, _) => Exit());
        tray = new NotifyIcon { Icon = new Icon(Skin.AppIcon, SystemInformation.SmallIconSize),Text = "Switchboard", Visible = true, ContextMenuStrip = menu };
        tray.DoubleClick += (_, _) => ShowWindow();
        ShowMicState();
        // A second start of the app sets "wake": bring this window back instead of running twice. --quit sets "quit".
        On(wake, ShowWindow);
        On(quit, Exit);
        void On(EventWaitHandle? signal, Action act)
        {
            if (signal != null)
                ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => { try { BeginInvoke(act); } catch (InvalidOperationException) { } }, null, -1, false);
        }
    }

    void Exit() { exiting = true; Close(); }

    /// <summary>Ctrl+Alt+M. In a game the window cannot be seen, so the answer is a beep: low for muted, high for back on.</summary>
    void ToggleMics()
    {
        bool? muted = board.ToggleMics();
        // A third, long, very low beep: the key was heard but no microphone has a cable, so nothing changed.
        Task.Run(() => Console.Beep(muted == null ? 200 : muted.Value ? 400 : 800, muted == null ? 350 : 120));
        ShowMicState();
    }

    void ShowMicState()
    {
        // Called on every meter tick, so no edit to the board (a pulled cable, a lamp, a reload) can leave it stale.
        string now = "Switchboard" + (demo ? "  (demo: made-up devices, no real sound;  " + gapText + ")" : "") + (board.MicsMuted ? "  (microphones muted)" : "");
        // The microphones key on the top strip: its lamp and its words are the state, the key itself flips it.
        bool any = board.PluggedMics.Any(), muted = board.MicsMuted;
        string says = !any ? "No mic in use" : muted ? "Mics muted" : "Mics live";
        // Several themes have a red lamp, which on this key would read as "muted": there, live is plain green.
        float apart = Math.Abs(theme.Lamp.GetHue() - theme.Bad.GetHue());
        Color live = Math.Min(apart, 360 - apart) < 40 ? Color.FromArgb(61, 220, 132) : theme.Lamp;
        Color lamp = !any ? theme.Idle : muted ? theme.Bad : live;
        if (micButton.Text != says || micButton.Lamp != lamp) { micButton.Text = says; micButton.Lamp = lamp; micButton.Invalidate(); }
        if (Text == now) return;
        Text = now;
        if (tray != null) tray.Text = now;
    }

    readonly ToolTip tips = new();

    SkinButton BarButton(string text, string glyph, Action<Button> click, string tip)
    {
        var b = new SkinButton { Text = text, Glyph = glyph, AutoSize = true, Margin = new Padding(3, 8, 3, 0) };
        tips.SetToolTip(b, tip);
        b.Click += (_, _) => click(b);
        return b;
    }

    void PlayPad(int index) { board.Play(index); litPads.Add(index); lastHit = Environment.TickCount64; }
    void StopSounds() { board.Soundboard.StopAll(); litPads.Clear(); }

    /// <summary>A pad that was hit stays lit, and swells with the sound, until the soundboard has gone quiet.</summary>
    void ShowPads()
    {
        float level = MathF.Sqrt(Math.Min(1, board.Soundboard.Peak));
        if (level < 0.02f && Environment.TickCount64 - lastHit > 400) litPads.Clear();
        for (int i = 0; i < padButtons.Count; i++)
        {
            var b = padButtons[i];
            bool lit = litPads.Contains(i);
            if (lit && Math.Abs(b.Level - level) > 0.02f) { b.Level = level; b.Invalidate(); }
            b.SetLit(lit);
        }
    }

    protected override bool ShowWithoutActivation => headless && !demo;   // a test's window must not take the keyboard from a game

    void ShowWindow()
    {
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    /// <summary>The close button hides the window: the cables keep carrying sound until Exit is chosen from the tray icon.</summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (tray != null && !exiting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            if (!toldAboutTray)
                tray.ShowBalloonTip(4000, "Switchboard is still running", "Your cables keep working. To stop it, right-click this icon and choose Exit.", ToolTipIcon.Info);
            toldAboutTray = true;
        }
        base.OnFormClosing(e);
    }

    /// <summary>Reads the devices and the sounds folder again (after plugging in a headset, or adding a sound file).</summary>
    void Rebuild()
    {
        if (headless) return;
        dragFrom = knobNode = null;
        board.Dispose();
        board = new Board(Board.DefaultDir, live: true);
        BuildPads();
        canvas.Invalidate();
    }

    /// <summary>Once a second: if the command line (or anything else) changed the saved board, load it.</summary>
    void ReloadIfChangedOutside()
    {
        if (headless || ++ticks % 30 != 0 || dragFrom != null || knobNode != null) return;
        try
        {
            var written = File.GetLastWriteTimeUtc(board.FilePath);
            if (written == fileSeen) return;
            if (File.ReadAllText(board.FilePath) != board.SavedText) Rebuild();
            fileSeen = written;
        }
        catch (IOException) { }   // being written this instant: look again in a second
    }

    void BuildPads()
    {
        pads.Controls.Clear();
        padButtons.Clear(); litPads.Clear();
        for (int i = 0; i < board.Sounds.Length; i++)
        {
            int index = i;
            string name = Path.GetFileNameWithoutExtension(board.Sounds[i]);
            if (name.StartsWith($"{i + 1} ")) name = name[(i + 1).ToString().Length..].Trim();   // the number is on the pad already
            var b = new SkinButton { Kind = Kind.Pad, Text = name, Glyph = (i + 1).ToString(), Keys = i >= 9 ? "click only" : deadKeys.Contains(i) ? "key taken: click" : $"Ctrl+Alt+{i + 1}", AutoSize = true, Margin = new Padding(0, 0, Px(8), 0) };
            b.Click += (_, _) => PlayPad(index);
            b.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) ShowPadMenu(b, index); };
            tips.SetToolTip(b, "Right-click to rename, move or remove this sound.");
            pads.Controls.Add(b);
            padButtons.Add(b);
        }
        var stop = new SkinButton { Kind = Kind.StopPad, Text = "Stop", Keys = deadKeys.Contains(9) ? "key taken: click" : "Ctrl+Alt+0", AutoSize = true };
        stop.Click += (_, _) => StopSounds();
        pads.Controls.Add(stop);
        var more = BarButton("Add sound", "\uE710", ShowSoundMenu, "A new pad from a sound or video file.");
        more.Margin = new Padding(Px(12), Px(12), 0, 0);
        pads.Controls.Add(more);
        bool cable = board.Engine.Nodes.Any(n => !n.HasOut && n.Title.Contains("cable", StringComparison.OrdinalIgnoreCase));
        // The keys themselves are drawn as keycaps on the strip. Words appear here only when something is wrong.
        hint.Text = soundNote + (cable || demo ? "" : "  No virtual cable found: press Help.")
            + (deadKeys.Contains(10) ? "  Another program has Ctrl+Alt+M: use the Mics key here." : "")
            + (deadKeys.Any(k => k < 10) ? "  Another program has the keys marked \"key taken\"." : "");
        StyleButtons();
        ShowMicState();
    }

    // ---- adding, cutting and arranging the sounds ----

    string soundNote = "";   // why the last sound was not added, shown on the top strip

    void ShowSoundMenu(Button anchor)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Add sound or video files...", null, (_, _) =>
        {
            using var pick = new OpenFileDialog { Filter = Clips.Pick, Multiselect = true, Title = "Add sounds" };
            if (pick.ShowDialog(this) == DialogResult.OK) AddFiles(pick.FileNames);
        });
        menu.Items.Add("Cut a piece out of a sound or video...", null, (_, _) => OpenCutter(null));
        menu.Items.Add("Open the sounds folder", null, (_, _) => Process.Start("explorer.exe", board.SoundsDir));
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        if (anchor.Parent == pads) menu.Show(anchor, Point.Empty, ToolStripDropDownDirection.AboveRight);
        else menu.Show(anchor, new Point(0, anchor.Height));
    }

    /// <summary>A sound of half a minute or less becomes a pad as it is. Anything longer opens in the cutter, to choose the piece.</summary>
    internal void AddFiles(string[] files)
    {
        soundNote = "";
        foreach (string f in files.Where(f => !string.IsNullOrEmpty(f)))
            try
            {
                if (Clips.Seconds(f) <= 30) board.AddSound(f);
                else OpenCutter(f);
            }
            catch (Exception e) { soundNote += $"Not added: {Path.GetFileName(f)} ({e.Message})  "; }   // whatever Windows' decoder says about a file it cannot read
        BuildPads();
    }

    void OpenCutter(string? file) =>
        new ClipForm((data, name) =>
        {
            string made = Path.GetFileNameWithoutExtension(board.AddSound(data, name));
            int n = board.Sounds.Length;
            BuildPads();
            return $"Added \"{made}\" as pad {n}" + (n <= 9 ? $": Ctrl+Alt+{n} plays it." : ".");
        }, file) { Font = face }.Show(this);

    void ShowPadMenu(Control pad, int index)
    {
        if (index >= board.Sounds.Length) return;
        string file = board.Sounds[index];
        // Found again by its file when the choice is made: the pads may have changed while the menu was open.
        void Do(Action<int> act)
        {
            int now = Array.IndexOf(board.Sounds, file);
            soundNote = "";
            try { if (now >= 0) act(now); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { soundNote = e.Message + "  "; }
            BuildPads();
        }
        var menu = new ContextMenuStrip();
        menu.Items.Add("Rename...", null, (_, _) => { if (Ask("The name of this sound", Path.GetFileNameWithoutExtension(file)) is { Length: > 0 } name) Do(n => board.RenameSound(n, name)); });
        menu.Items.Add("Move left", null, (_, _) => Do(n => board.MoveSound(n, -1))).Enabled = index > 0;
        menu.Items.Add("Move right", null, (_, _) => Do(n => board.MoveSound(n, 1))).Enabled = index < board.Sounds.Length - 1;
        menu.Items.Add("Cut a piece out of it...", null, (_, _) => OpenCutter(file));
        menu.Items.Add("Remove (to the Recycle Bin)", null, (_, _) => Do(_ =>
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            board.ReloadSounds();
        }));
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(pad, Point.Empty, ToolStripDropDownDirection.AboveRight);
    }

    // ---- hotkeys that work from inside a game: Ctrl+Alt+1..9 sounds, Ctrl+Alt+0 stop, Ctrl+Alt+M microphones ----

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (headless) return;
        keysAsked = false; deadKeys.Clear();   // a new window handle holds no keys
        GrabKeys();
        if (deadKeys.Count == 0) return;
        // Straight after an install the copy being replaced can still hold the keys for a moment: ask once more.
        var again = new System.Windows.Forms.Timer { Interval = 2000 };
        again.Tick += (_, _) => { again.Dispose(); if (!IsDisposed) GrabKeys(); };
        again.Start();
    }

    readonly HashSet<int> deadKeys = [];   // hotkey ids another program holds: 0..8 the pads, 9 stop, 10 the microphones

    void GrabKeys()
    {
        var before = deadKeys.ToArray();
        bool first = !keysAsked; keysAsked = true;
        for (int id = 0; id <= 10; id++)
        {
            if (!first && !deadKeys.Contains(id)) continue;   // already ours
            uint key = id < 9 ? (uint)Keys.D1 + (uint)id : id == 9 ? (uint)Keys.D0 : (uint)Keys.M;
            if (RegisterHotKey(Handle, id, 0x1 | 0x2, key)) deadKeys.Remove(id); else deadKeys.Add(id);   // Alt | Ctrl
        }
        keysTaken = deadKeys.Count > 0;
        if (first ? keysTaken : !deadKeys.SetEquals(before)) BuildPads();
    }
    bool keysAsked;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312)   // WM_HOTKEY
        {
            int id = (int)m.WParam;
            if (id < 9) PlayPad(id); else if (id == 9) StopSounds(); else ToggleMics();
        }
        base.WndProc(ref m);
    }

    // ---- "+ App": apps that are making sound right now first, then every app with a window ----

    void ShowAppMenu(Button anchor)
    {
        var menu = new ContextMenuStrip();
        bool split = false;
        foreach (var (name, hasSound) in AppSource.Choices())
        {
            if (!hasSound && !split) { split = true; if (menu.Items.Count > 0) menu.Items.Add(new ToolStripSeparator()); }
            menu.Items.Add(name + (hasSound ? "   (has sound)" : ""), null, (_, _) => { board.AddApp(name); canvas.Invalidate(); });
        }
        if (menu.Items.Count > 0) menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Not listed? Open the app first, then press this key again.").Enabled = false;
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    void ShowPedalMenu(Button anchor)
    {
        var menu = new ContextMenuStrip();
        foreach (var (kind, name) in Board.PedalKinds)
            menu.Items.Add(name, null, (_, _) => { board.AddPedal(kind); canvas.Invalidate(); });
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(anchor, new Point(0, anchor.Height));
    }
}
