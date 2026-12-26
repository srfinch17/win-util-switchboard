using System.Collections.Concurrent;
using System.Diagnostics;

namespace WinUtilSwitchboard;

/// <summary>
/// The soundboard half: a pad for every sound, each with a picture guessed from its name. Adding, cutting, renaming,
/// moving and removing pads, and the key a person can give one.
/// </summary>
sealed partial class MainForm
{
    internal void PlayPad(int index) { board.Play(index); litPads.Add(index); lastHit = Environment.TickCount64; }
    void StopSounds() { board.Soundboard.StopAll(); litPads.Clear(); }

    void HearPads()
    {
        if (padsOn != null) board.MovePadsToSpeakers();
        soundNote = board.HearPads() ? "" : "No speakers or headset found: plug one in, then press Rescan.  ";
        BuildPads(); canvas.Invalidate();
    }

    Node? padsOn;   // the speaker the pads still play on although Windows has moved to another; found when the pads are built

    /// <summary>A pad that was hit stays lit, and swells with the sound, until the soundboard has gone quiet.</summary>
    internal void ShowPads()
    {
        float level = MathF.Sqrt(Math.Min(1, board.Soundboard.Peak));
        if (level < 0.02f && Environment.TickCount64 - lastHit > 400) litPads.Clear();
        for (int i = 0; i < padButtons.Count; i++)
        {
            var b = padButtons[i];
            bool lit = litPads.Contains(i);
            if (lit && Math.Abs(b.Level - level) > 0.02f) { b.Level = level; b.Invalidate(); }
            b.SetLit(lit);
            if (b.Icon == null && b.Wave == null && i < board.Sounds.Length && WaveOf(board.Sounds[i], wait: headless) is { } wave) { b.Wave = wave; b.Invalidate(); }
        }
        // The one thing that makes a soundboard look broken: pads that play into nothing. Said in words, with the fix on the same key.
        var sb = board.Soundboard;
        bool heard = demo || !sb.Muted && Ends(sb, true).Any(x => !Blocked(x));
        string says = !heard ? "Nobody hears the pads: click to fix" : padsOn != null ? $"Pads play on {padsOn.Title}, not your speakers now: click to move" : "";
        if (fixButton.Text != says || fixButton.Visible != (says.Length > 0))
        {
            fixButton.Lamp = heard ? theme.Warn : theme.Bad;
            if (says.Length > 0) fixButton.Text = says;
            fixButton.Visible = says.Length > 0;
            deckHead.PerformLayout(); deckHead.Invalidate();
        }
    }

    // ---- the picture of a sound with no picture: its wave, read once on another thread ----

    static readonly ConcurrentDictionary<string, float[]?> waves = new(StringComparer.OrdinalIgnoreCase);

    static float[]? WaveOf(string path, bool wait)
    {
        if (waves.TryGetValue(path, out var had)) return had;
        waves[path] = null;   // asked
        void Read()
        {
            try
            {
                var all = new List<float>();
                Clips.Peaks(path, all, () => false);
                if (all.Count == 0) return;
                var bars = new float[Math.Min(18, all.Count)];
                for (int i = 0; i < bars.Length; i++) bars[i] = all.Skip(i * all.Count / bars.Length).Take(Math.Max(1, all.Count / bars.Length)).Max();
                float top = Math.Max(0.01f, bars.Max());
                waves[path] = [.. bars.Select(v => MathF.Sqrt(v / top))];
            }
            catch (Exception) { }   // a file that cannot be read keeps the plain picture
        }
        if (wait) Read(); else Task.Run(Read);
        return waves[path];
    }

    // ---- the pads ----

    /// <summary>The name on a pad: its file's name, without the number an old starter sound carries in front.</summary>
    string PadName(int i)
    {
        string name = Path.GetFileNameWithoutExtension(board.Sounds[i]);
        // The three starter files are "1 boing", "2 air horn", "3 sad trombone": the number would contradict the key once a pad moves.
        return name is "1 boing" or "2 air horn" or "3 sad trombone" ? name[2..] : name;
    }

    void BuildPads()
    {
        // The keys people chose for their pads are asked for again from nothing: the pads may have moved or gone.
        if (!headless && IsHandleCreated)
        {
            foreach (int id in ownKeys) { UnregisterHotKey(Handle, id); deadKeys.Remove(id); }
            ownKeys.Clear();
            for (int i = 0; i < board.Sounds.Length; i++)
                if (ParseKey(board.PadNoteOf(i)?.Key, out uint mods, out uint key))
                {
                    ownKeys.Add(OwnKeys + i);
                    if (!RegisterHotKey(Handle, OwnKeys + i, mods | NoRepeat, key)) deadKeys.Add(OwnKeys + i);
                }
        }

        padsOn = headless ? null : board.PadsOnOldSpeaker();
        var old = pads.Controls.Cast<Control>().ToArray();
        pads.SuspendLayout();
        pads.Controls.Clear();
        padButtons.Clear(); litPads.Clear();
        for (int i = 0; i < board.Sounds.Length; i++)
        {
            int index = i;
            string name = PadName(i);
            var note = board.PadNoteOf(i);
            bool own = ParseKey(note?.Key, out _, out _), taken = deadKeys.Contains(own ? OwnKeys + i : i < 9 ? i : -1);
            string key = own ? note!.Key! : i < 9 ? $"Ctrl+Alt+{i + 1}" : "";
            var b = new SkinButton
            {
                Kind = Kind.Pad, Text = name, Icon = note?.Icon ?? PadIcons.For(name), AutoSize = true, Margin = new Padding(0, 0, Px(6), Px(2)),
                Keys = taken ? key + " is taken" : key, KeyTaken = taken,
            };
            b.Click += (_, _) =>
            {
                // A drag that ended on the pad it started from is not a press. A click on the three dots opens the menu.
                if (padDragging) return;
                bool corner = b.MenuCorner.Contains(pressAt);
                pressAt = new Point(-1, -1);
                if (corner) ShowPadMenu(b, index); else PlayPad(index);
            };
            b.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) pressAt = e.Location; };
            b.MouseMove += (_, e) => DragPad(b, e);
            b.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) ShowPadMenu(b, index); else DropPad(b, index); };
            tips.SetToolTip(b, name + "\nClick to play. Drag it onto another pad to move it.\nThe three dots (or a right-click): name, picture, key, remove.");
            pads.Controls.Add(b);
            padButtons.Add(b);
        }
        var more = new SkinButton { Kind = Kind.AddPad, Text = board.Sounds.Length == 0 ? "Add your first sound" : "Add sound", AutoSize = true };
        more.Click += (_, _) => ShowSoundMenu(more);
        tips.SetToolTip(more, "A new pad from a sound or video file. Files can also be dropped on this window.");
        pads.Controls.Add(more);
        pads.ResumeLayout();
        // Thrown away a moment later, not now: this can be running inside one of those pads' own clicks.
        if (IsHandleCreated) BeginInvoke(() => { foreach (var c in old) c.Dispose(); }); else foreach (var c in old) c.Dispose();

        // The keys themselves are written on the pads. Words appear on the line under the board only when something is wrong.
        hint.Text = soundNote + devicesNote
            + (!headless && CableSetup.CableIsTheSpeaker() ? "  Windows is playing all its sound into the virtual cable, so you hear nothing: press Voice chat." : "")
            + (deadKeys.Contains(10) ? "  Another program has Ctrl+Alt+M: use the Mics key here." : "")
            + (deadKeys.Any(k => k != 10) ? "  Some pad keys are used by another program: click those pads instead." : "");
        StyleButtons();
        ShowMicState();
    }

    // ---- moving a pad: drag it onto another ----

    Point pressAt = new(-1, -1);
    bool padDragging;

    SkinButton? PadUnderMouse() => pads.GetChildAtPoint(pads.PointToClient(Cursor.Position)) as SkinButton is { Kind: Kind.Pad } b ? b : null;

    void DragPad(SkinButton b, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || pressAt.X < 0) return;
        var slack = SystemInformation.DragSize;
        if (!padDragging && (Math.Abs(e.X - pressAt.X) > slack.Width || Math.Abs(e.Y - pressAt.Y) > slack.Height)) { padDragging = true; b.Cursor = Cursors.SizeAll; }
        if (!padDragging) return;
        var over = PadUnderMouse();
        foreach (var p in padButtons) if (p.DropHere != (p == over && p != b)) { p.DropHere = !p.DropHere; p.Invalidate(); }
    }

    void DropPad(SkinButton b, int index)
    {
        if (!padDragging) return;
        padDragging = false; pressAt = new Point(-1, -1);
        b.Cursor = Cursors.Default;
        int to = PadUnderMouse() is { } over ? padButtons.IndexOf(over) : -1;
        foreach (var p in padButtons) p.DropHere = false;
        if (to >= 0 && to != index) { board.MoveSound(index, to); BuildPads(); } else pads.Invalidate(true);
    }

    // ---- adding, cutting and changing the sounds ----

    string soundNote = "";   // why the last sound was not added, shown on the line under the board

    void ShowSoundMenu(Button anchor)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Choose sound or video files...", null, (_, _) =>
        {
            using var pick = new OpenFileDialog { Filter = Clips.Pick, Multiselect = true, Title = "Add sounds" };
            if (pick.ShowDialog(this) == DialogResult.OK) AddFiles(pick.FileNames);
        });
        menu.Items.Add("Cut a piece out of a long sound or a video...", null, (_, _) => OpenCutter(null));
        menu.Items.Add("Open the sounds folder", null, (_, _) => Process.Start("explorer.exe", board.SoundsDir));
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(anchor, new Point(0, anchor.Height));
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
            catch (Exception e) { soundNote += $"Could not add {Path.GetFileName(f)}: {e.Message}  "; }   // whatever Windows' decoder says about a file it cannot read
        BuildPads();
        ShowNewest();
    }

    /// <summary>A new pad goes last, which with many pads is out of sight: the pads scroll to it.</summary>
    void ShowNewest() { if (pads.Controls.Count > 0) pads.ScrollControlIntoView(pads.Controls[^1]); }

    void OpenCutter(string? file) =>
        new ClipForm((data, name) =>
        {
            string made = Path.GetFileNameWithoutExtension(board.AddSound(data, name));
            int n = board.Sounds.Length;
            BuildPads();
            ShowNewest();
            return $"Added \"{made}\" as pad {n}" + (n <= 9 ? $": Ctrl+Alt+{n} plays it." : ".");
        }, file) { Font = face }.Show(this);

    /// <summary>Does something to a pad, found again by its file: the pads may have changed while a menu or a box was open.</summary>
    void WithPad(string file, Action<int> act)
    {
        int now = Array.IndexOf(board.Sounds, file);
        soundNote = "";
        try { if (now >= 0) act(now); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { soundNote = e.Message + "  "; }
        BuildPads();
    }

    void RemovePad(string file) => WithPad(file, _ =>
    {
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        board.ReloadSounds();
    });

    void ShowPadMenu(Control pad, int index)
    {
        if (index >= board.Sounds.Length) return;
        string file = board.Sounds[index];
        var menu = new ContextMenuStrip();
        menu.Items.Add("Change its name, picture or key...", null, (_, _) => EditPad(file));
        menu.Items.Add("Cut a piece out of it...", null, (_, _) => OpenCutter(file));
        menu.Items.Add("Remove (to the Recycle Bin)", null, (_, _) => RemovePad(file));
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(pad, new Point(0, pad.Height));
    }

    /// <summary>One box for everything about a pad: its name, its picture (a grid to choose from, or left to the app) and its key.</summary>
    void EditPad(string file)
    {
        int index = Array.IndexOf(board.Sounds, file);
        if (index < 0) return;
        var note = board.PadNoteOf(index);
        string was = PadName(index);
        string? icon = note?.Icon, key = ParseKey(note?.Key, out _, out _) ? note!.Key : null;
        string byPlace = index < 9 ? $"Ctrl+Alt+{index + 1}  (from its place: pad {index + 1})" : "none: click here, then press the keys";

        using var ask = new Form { Text = "Change this pad", Icon = Skin.AppIcon, Font = face, ClientSize = new Size(Px(470), Px(456)), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false };
        int m = Px(14), w = ask.ClientSize.Width - m * 2;
        Label Words(string text, int y, bool small = false) { var l = new Label { Text = text, Left = m, Top = y, Width = w, Height = Px(small ? 34 : 18), ForeColor = small ? SystemColors.GrayText : SystemColors.ControlText }; ask.Controls.Add(l); return l; }

        Words("Name", Px(12));
        var nameBox = new TextBox { Text = was, Left = m, Top = Px(32), Width = w, MaxLength = 40 };
        ask.Controls.Add(nameBox);

        Words("Picture", Px(68));
        var grid = new FlowLayoutPanel { Left = m, Top = Px(88), Width = w, Height = Px(202), AutoScroll = true, BorderStyle = BorderStyle.FixedSingle, BackColor = SystemColors.Window };
        var emoji = new Font("Segoe UI Emoji", 13f);
        ask.Disposed += (_, _) => emoji.Dispose();
        var choices = new List<(Button Key, string? Icon)>();
        void Mark() { foreach (var (b, i) in choices) b.BackColor = i == icon ? SystemColors.Highlight : SystemColors.Window; }
        void Choice(string? value, string text, int width)
        {
            var b = new Button { Text = text, Width = width, Height = Px(36), FlatStyle = FlatStyle.Flat, Margin = new Padding(1), Font = value == null ? face : emoji, TabStop = false };
            b.FlatAppearance.BorderSize = 0;
            b.Click += (_, _) => { icon = value; Mark(); };
            choices.Add((b, value));
            grid.Controls.Add(b);
        }
        Choice(null, "Pick for me", Px(110));
        foreach (string e in PadIcons.All) Choice(e, e, Px(40));
        if (icon != null && !PadIcons.All.Contains(icon)) Choice(icon, icon, Px(40));   // one typed into the file by hand
        Mark();
        ask.Controls.Add(grid);

        Words("Its key (plays it even while a game is on screen)", Px(302));
        var keyBox = new TextBox { Left = m, Top = Px(322), Width = w - Px(96), ReadOnly = true, BackColor = SystemColors.Window, Text = key ?? "", PlaceholderText = byPlace };
        var clear = new Button { Text = "No own key", Left = m + w - Px(90), Top = Px(321), Width = Px(90), Height = Px(26) };
        var keyHelp = Words("Click the box, then press the keys you want: two of Ctrl, Alt and Shift with a key (Ctrl+Shift+D), or an F key by itself.", Px(352), small: true);
        string[] others = [.. Enumerable.Range(0, board.Sounds.Length).Where(i => i != index).Select(i => board.PadNoteOf(i)?.Key ?? "")];
        keyBox.KeyDown += (sender, e) =>
        {
            e.SuppressKeyPress = true;
            if (e.KeyCode is Keys.ControlKey or Keys.Menu or Keys.ShiftKey or Keys.LWin or Keys.RWin or Keys.Tab or Keys.Escape or Keys.Enter) { e.SuppressKeyPress = e.KeyCode is not (Keys.Tab or Keys.Escape or Keys.Enter); return; }
            string said = (e.Control ? "Ctrl+" : "") + (e.Alt ? "Alt+" : "") + (e.Shift ? "Shift+" : "") + (e.KeyCode is >= Keys.D0 and <= Keys.D9 ? ((int)e.KeyCode - (int)Keys.D0).ToString() : e.KeyCode.ToString());
            bool place = e.Control && e.Alt && !e.Shift && e.KeyCode is >= Keys.D0 and <= Keys.D9 or Keys.M;
            if (place) keyHelp.Text = $"{said} is one of Switchboard's own keys (pads by their place, Stop, Mics). Choose another.";
            else if (others.Contains(said, StringComparer.OrdinalIgnoreCase)) keyHelp.Text = $"Another pad already has {said}. Choose another.";
            else if (ParseKey(said, out _, out _)) { key = said; keyBox.Text = said; keyHelp.Text = "Kept when you press Save. If another program already uses it, the pad will say \"is taken\"."; }
            else keyHelp.Text = $"{said} is a key other programs need (copy, paste, typing). Hold two of Ctrl, Alt and Shift with a key, or use an F key by itself.";
        };
        clear.Click += (_, _) => { key = null; keyBox.Text = ""; };
        ask.Controls.Add(keyBox); ask.Controls.Add(clear);

        var ok = new Button { Text = "Save", Left = m + w - Px(196), Top = Px(410), Width = Px(94), Height = Px(32), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", Left = m + w - Px(94), Top = Px(410), Width = Px(94), Height = Px(32), DialogResult = DialogResult.Cancel };
        var remove = new Button { Text = "Remove (to the Recycle Bin)", Left = m, Top = Px(410), Width = Px(190), Height = Px(32), DialogResult = DialogResult.Abort };
        ask.Controls.Add(ok); ask.Controls.Add(cancel); ask.Controls.Add(remove);
        ask.AcceptButton = ok; ask.CancelButton = cancel;

        // While the box is open no key is held as a hotkey, or a key already in use could never be typed into it.
        if (!headless && IsHandleCreated) for (int id = 0; id <= 10; id++) UnregisterHotKey(Handle, id);
        if (!headless && IsHandleCreated) foreach (int id in ownKeys) UnregisterHotKey(Handle, id);
        var answer = ask.ShowDialog(this);
        if (!headless && IsHandleCreated) { keysAsked = false; deadKeys.Clear(); ownKeys.Clear(); GrabKeys(); BuildPads(); }
        if (answer == DialogResult.Abort) RemovePad(file);
        if (answer != DialogResult.OK) return;
        WithPad(file, n =>
        {
            board.SetPadNote(n, icon, key);
            if (nameBox.Text.Trim() is { Length: > 0 } name && name != was) board.RenameSound(n, name);
        });
    }

    /// <summary>"Ctrl+Alt+F5" as Windows wants it. False for no key, a key it does not know, or one that would take a typing key away.</summary>
    internal static bool ParseKey(string? said, out uint mods, out uint key)
    {
        mods = key = 0;
        if (string.IsNullOrWhiteSpace(said)) return false;
        string[] parts = said.Split('+', StringSplitOptions.TrimEntries);
        foreach (string p in parts[..^1])
            mods |= p.ToLowerInvariant() switch { "alt" => 1u, "ctrl" => 2u, "shift" => 4u, _ => 0x8000u };
        string last = parts[^1];
        if ((mods & 0x8000) != 0 || !Enum.TryParse(last.Length == 1 && char.IsDigit(last[0]) ? "D" + last : last, true, out Keys code) || !Enum.IsDefined(code) || (int)code is < 8 or > 254) return false;
        key = (uint)code;
        // One of Ctrl, Alt or Shift with a letter is somebody's copy, paste or capital: a pad's key would take it from every program.
        bool two = System.Numerics.BitOperations.PopCount(mods) >= 2;
        return code is >= Keys.F1 and <= Keys.F24 ? !(mods == 1 && code == Keys.F4) : two;
    }
}
