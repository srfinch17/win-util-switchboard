using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace WinUtilSwitchboard;

sealed class Canvas : Panel
{
    public Canvas() { DoubleBuffered = true; ResizeRedraw = true; }
}

/// <summary>
/// The window. Top half, the board: sources on the left, pedals in the middle, outputs on the right, cables dragged
/// between jacks. Bottom half, the soundboard: a pad for every sound.
/// </summary>
sealed partial class MainForm : Form
{
    Board board;
    readonly bool headless;   // a test or the demo is driving it with its own board: no tray icon, no hotkeys, no reloading
    readonly bool demo;       // made-up devices that move by themselves, to look at the themes without any real sound
    readonly SkinButton themeButton, micButton, fixButton;
    readonly Fader padsVolume = new();
    readonly List<SkinButton> padButtons = [];
    readonly HashSet<int> litPads = [];
    long lastHit;
    readonly NotifyIcon? tray;
    readonly Canvas canvas = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(24, 26, 31) };
    readonly Panel deck = new() { Dock = DockStyle.Bottom };   // the soundboard half: its strip, then the pads
    readonly Strip deckHead = new() { Dock = DockStyle.Top, Nameplate = "Soundboard", Keys = [("Ctrl+Alt+0", "stops the sounds")] };
    readonly Strip pads = new() { Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true, Plain = true };
    readonly Divider divider = new() { Dock = DockStyle.Bottom };
    readonly Strip bar = new() { Dock = DockStyle.Top, Nameplate = "Switchboard", Keys = [("Ctrl+Alt+M", "mutes mics on the board")] };   // the sound keys are written on the pads
    readonly Label hint = new();   // holds the warning of the moment; drawn on the line under the board, not on the strip

    internal const string HelpText = """
        THE SOUNDBOARD (bottom half)
        Click a pad to play its sound. Click Add sound to make a new pad from any sound or video file.
        - The three dots on a pad (or a right-click) change its name, its picture or its key, or remove it.
        - Drag a pad onto another to move it.
        - The key written on a pad plays it even while a game is on screen.
        If nobody hears the pads, a red key appears above them: click it.

        STREAMING (OBS, Streamlabs)
        Usually nothing to set up. They record what your speakers or headset play ("Desktop Audio"), and that
        includes the pads. Play a pad and watch the Desktop Audio meter move.

        THE BOARD (top half)
        Left: where sound comes from.  Middle: pedals that change it.  Right: where it goes.
        - Add a cable: drag from the round jack on the right edge of a box and drop it on another box.
        - Remove a cable: drag its plug off the box and let go over nothing.
        - Click the lamp on a box to switch it off or on. Drag a pedal's knob to turn it.
        - Right-click a box or a cable for more. The mouse wheel scrolls the board.

        SOUNDS OR MUSIC IN VOICE CHAT (Discord, or the voice chat inside a game)
        Press Voice chat on the top strip: it walks you through it. In short:
        1. The pads and your microphone are plugged into the box called CABLE Input.
        2. In Discord or the game, choose CABLE Output as the microphone.
        Switchboard has to be running for your friends to hear anything, your voice too.
        For music, press Add app sound, pick the music app, and drag a cable from its box to CABLE Input.
        Do not plug All PC sound into CABLE Input: your friends would hear the game and their own voices.

        KEYS THAT WORK INSIDE A GAME
        Ctrl+Alt+1 to 9 play the first nine pads.  Ctrl+Alt+0 stops them.
        Ctrl+Alt+M mutes or unmutes the microphones that have a cable on the board. It does not mute OBS or a
        program that listens to your microphone directly.

        CLOSING THE WINDOW
        The X hides the window and everything keeps working. To get it back, open Switchboard from the Start Menu.
        To stop, right-click its icon by the clock (it may be under the ^ arrow) and choose Exit.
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
        ClientSize = new Size(Px(1190), Px(840));   // wide enough for every key on the top strip
        MinimumSize = new Size(Px(1000), Px(600));   // narrower, and there is no room for a cable to pass beside the pedals
        StartPosition = FormStartPosition.CenterScreen;
        // A laptop at 150% has less room than the window asks for: it must never open with its pads under the taskbar.
        var room = System.Windows.Forms.Screen.FromPoint(Cursor.Position).WorkingArea.Size;
        Size = new Size(Math.Min(Width, room.Width), Math.Min(Height, room.Height));
        deck.Height = Px(Math.Clamp(board.PadsHeight ?? 286, 150, 2000));
        deckHead.Height = Px(52);
        divider.Height = Px(9);
        divider.MinSize = Px(150); divider.MinExtra = Px(200);
        pads.Padding = new Padding(Px(18), Px(8), Px(8), Px(4));
        bar.Height = Px(56);

        bar.Controls.Add(micButton = BarButton("Mics", "\uE720", _ => ToggleMics(), "Mute or unmute every microphone that has a cable on this board. Ctrl+Alt+M does the same from inside a game. It does not mute OBS, or a program that listens to your microphone directly."));   // first: the one key that must never be pushed off the strip
        bar.Controls.Add(BarButton("Help", "\uE897", _ => ShowHelp(), "How the pads and the board work (F1)."));   // second, so a narrow window never hides it
        bar.Controls.Add(BarButton("Voice chat", "\uE8BD", _ => new VoiceChatForm(() => board, Rebuild) { Font = face }.ShowDialog(this), "Make Discord or a game hear your pads as if they came from your microphone. Not needed for streaming."));
        bar.Controls.Add(BarButton("Add app sound", "\uECAA", ShowAppMenu, "Put one program's sound on the board as its own box: a music player, a game, a browser."));
        bar.Controls.Add(BarButton("Add pedal", "\uEC4F", ShowPedalMenu, "Another effect box: volume, voice changer, robot, echo, fuzz, wobble or telephone."));
        bar.Controls.Add(BarButton("Rescan", "\uE72C", _ => Rebuild(), "Look again for headsets, speakers and sound files. Restarts the board: a short gap in the sound."));
        bar.Controls.Add(themeButton = BarButton("Theme", "\uE790", ShowThemeMenu, "Choose the look. F6 steps to the next one."));

        deckHead.Controls.Add(BarButton("Stop", "\uE71A", _ => StopSounds(), "Stop every sound that is playing. Ctrl+Alt+0 does the same from inside a game."));
        deckHead.Controls.Add(BarButton("Add sound", "\uE710", ShowSoundMenu, "A new pad from a sound or video file: all of a short one, or a piece you cut out. Files can also be dropped on this window."));
        padsVolume.Size = new Size(Px(150), Px(38));
        padsVolume.Value = board.PadsVolume;
        padsVolume.Moved += () => board.PadsVolume = padsVolume.Value;
        padsVolume.Released += () => board.SavePadsVolume();
        tips.SetToolTip(padsVolume, "How loud the pads are. Drag left for quieter.");
        deckHead.Controls.Add(padsVolume);
        deckHead.Controls.Add(fixButton = BarButton("Nobody hears the pads: click to fix", "", _ => HearPads(), "The pads are not plugged into the speakers or headset this PC plays on. Click, and they are."));
        fixButton.Visible = false;
        foreach (Control c in deckHead.Controls) c.Margin = new Padding(3, 6, 3, 0);
        deck.Controls.Add(pads);       // added first so it takes the space its strip leaves
        deck.Controls.Add(deckHead);
        Controls.Add(canvas);   // added first so it takes the space the docked parts leave
        Controls.Add(divider);
        Controls.Add(deck);
        Controls.Add(bar);

        canvas.Paint += (_, e) => { long t0 = Stopwatch.GetTimestamp(); Draw(e.Graphics); drawTicks += Stopwatch.GetTimestamp() - t0; draws++; };
        canvas.MouseDown += (_, e) => OnDown(e);
        canvas.MouseMove += (_, e) => OnMove(e);
        canvas.MouseUp += (_, e) => OnUp(e);
        // The wheel goes to whatever is under the mouse on most PCs and to the control with the keyboard on some: both end up here.
        MouseEventHandler wheel = (_, e) =>
        {
            if (e is HandledMouseEventArgs { Handled: true } || !canvas.ClientRectangle.Contains(canvas.PointToClient(Cursor.Position))) return;
            ScrollBoard(-e.Delta * Px(70) / 120);
            if (e is HandledMouseEventArgs h) h.Handled = true;
        };
        canvas.MouseWheel += wheel; MouseWheel += wheel;
        divider.SplitterMoved += (_, _) => { if (!headless) board.PadsHeight = (int)(deck.Height / S); };
        WireBoardTips();
        meters.Tick += (_, _) =>
        {
            // A cable held near the top or bottom edge pulls the board along, to reach a box that is out of sight.
            if (dragFrom != null || pinCable != null) ScrollBoard(mouse.Y < Px(40) ? -Px(14) : mouse.Y > canvas.Height - Px(46) ? Px(14) : 0);
            // Behind another window (a game) it draws 10 pictures a second, not 30: the motion keeps its speed, the cost drops.
            if (Visible && WindowState != FormWindowState.Minimized && (ActiveForm == this || ++idle % 3 == 0)) { AnimateByClock(); canvas.Invalidate(); }
            ReloadIfChangedOutside(); ShowMicState(); ShowPads();
        };
        meters.Start();
        AllowDrop = true;
        DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) AddFiles(files); };
        FormClosed += (_, _) => { board.Dispose(); tray?.Dispose(); watch?.Dispose(); };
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
        // A headset plugged in or pulled out: Windows says so, and a moment later the board is read again by itself.
        var settle = new System.Windows.Forms.Timer { Interval = 1500 };
        settle.Tick += (_, _) =>
        {
            if (IsDisposed) { settle.Stop(); return; }
            if (dragFrom != null || knobNode != null || litPads.Count > 0) return;   // busy this second: the timer asks again
            settle.Stop();
            if (!board.DevicesChanged()) { BuildPads(); canvas.Invalidate(); }   // only which speaker Windows plays on changed: the warnings are read again
            // Reading the devices again cuts every sound for a moment. With a voice or an app on the board that is hers to choose.
            else if (board.Quiet) Rebuild();
            else { devicesNote = "A sound device was plugged in or pulled out: press Rescan to see it (a short gap in the sound).  "; BuildPads(); }
        };
        try { watch = new DeviceWatch(() => { try { BeginInvoke(() => { settle.Stop(); settle.Start(); }); } catch (InvalidOperationException) { } }); }
        catch (Exception) { }   // no audio service: the Rescan key is still there
        // A second start of the app sets "wake": bring this window back instead of running twice. --quit sets "quit".
        On(wake, ShowWindow);
        On(quit, Exit);
        void On(EventWaitHandle? signal, Action act)
        {
            if (signal != null)
                ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => { try { BeginInvoke(act); } catch (InvalidOperationException) { } }, null, -1, false);
        }
    }

    readonly DeviceWatch? watch;
    string devicesNote = "";   // a device came or went while the board was in use: said on the line under the board until Rescan

    /// <summary>A short window gives the board what it needs first: the soundboard shrinks before the board becomes a slit.</summary>
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState == FormWindowState.Minimized || deck == null) return;
        int room = ClientSize.Height - bar.Height - divider.Height - Px(230);
        if (deck.Height > room) deck.Height = Math.Max(Px(150), room);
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
                tray.ShowBalloonTip(4000, "Switchboard is still running", "Your pads and cables keep working. Open it again from the Start Menu. To stop it, right-click this icon and choose Exit.", ToolTipIcon.Info);
            toldAboutTray = true;
        }
        base.OnFormClosing(e);
    }

    /// <summary>Reads the devices and the sounds folder again (after plugging in a headset, or adding a sound file).</summary>
    void Rebuild()
    {
        if (headless) return;
        dragFrom = knobNode = null;
        devicesNote = "";
        board.Dispose();
        board = new Board(Board.DefaultDir, live: true);
        padsVolume.Value = board.PadsVolume; padsVolume.Invalidate();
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

    // ---- hotkeys that work from inside a game: Ctrl+Alt+1..9 sounds, Ctrl+Alt+0 stop, Ctrl+Alt+M microphones, and a pad's own key ----

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    const uint NoRepeat = 0x4000;   // a key held down plays its sound once, not thirty times a second
    const int OwnKeys = 100;        // hotkey id of the key a person chose for pad 0; pad 1 is 101, and so on

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (headless) return;
        keysAsked = false; deadKeys.Clear(); ownKeys.Clear();   // a new window handle holds no keys
        GrabKeys();
        BuildPads();   // the pads' own keys can only be asked for once there is a window
        if (deadKeys.Count == 0) return;
        // Straight after an install the copy being replaced can still hold the keys for a moment: ask once more.
        var again = new System.Windows.Forms.Timer { Interval = 2000 };
        again.Tick += (_, _) => { again.Dispose(); if (!IsDisposed) { GrabKeys(); BuildPads(); } };
        again.Start();
    }

    readonly HashSet<int> deadKeys = [];   // hotkey ids another program holds: 0..8 the pads, 9 stop, 10 the microphones, 100 and up a pad's own key
    readonly List<int> ownKeys = [];       // the ids of pads' own keys that were asked for

    void GrabKeys()
    {
        var before = deadKeys.ToArray();
        bool first = !keysAsked; keysAsked = true;
        for (int id = 0; id <= 10; id++)
        {
            if (!first && !deadKeys.Contains(id)) continue;   // already ours
            uint key = id < 9 ? (uint)Keys.D1 + (uint)id : id == 9 ? (uint)Keys.D0 : (uint)Keys.M;
            if (RegisterHotKey(Handle, id, 0x1 | 0x2 | NoRepeat, key)) deadKeys.Remove(id); else deadKeys.Add(id);   // Alt | Ctrl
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
            if (id >= OwnKeys) PlayPad(id - OwnKeys); else if (id < 9) PlayPad(id); else if (id == 9) StopSounds(); else ToggleMics();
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

/// <summary>Tells the window when Windows gains or loses a sound device. The call comes on a thread of Windows' own.</summary>
sealed class DeviceWatch : NAudio.CoreAudioApi.Interfaces.IMMNotificationClient, IDisposable
{
    readonly NAudio.CoreAudioApi.MMDeviceEnumerator devices = new();
    readonly Action changed;
    public DeviceWatch(Action changed) { this.changed = changed; devices.RegisterEndpointNotificationCallback(this); }
    public void OnDeviceStateChanged(string deviceId, NAudio.CoreAudioApi.DeviceState newState) => changed();
    public void OnDeviceAdded(string pwstrDeviceId) => changed();
    public void OnDeviceRemoved(string deviceId) => changed();
    public void OnDefaultDeviceChanged(NAudio.CoreAudioApi.DataFlow flow, NAudio.CoreAudioApi.Role role, string defaultDeviceId) => changed();
    public void OnPropertyValueChanged(string pwstrDeviceId, NAudio.CoreAudioApi.PropertyKey key) { }
    public void Dispose() { try { devices.UnregisterEndpointNotificationCallback(this); } catch (Exception) { } devices.Dispose(); }
}
