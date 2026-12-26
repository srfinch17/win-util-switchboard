using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace WinUtilSwitchboard;

/// <summary>
/// The clip cutter: shows the wave of a sound or video file, lets a person drag across the piece they want, hear it,
/// and add it as a pad. Listening here plays on Windows' default speakers only, never down the board's cables, so
/// nobody on a call hears the hunt for the right two seconds.
/// </summary>
sealed class ClipForm : Form
{
    readonly Func<float[], string, string> add;   // the piece and its name go in, the words to show the person come back
    internal readonly Canvas Wave = new() { Dock = DockStyle.Fill, AllowDrop = true };
    readonly HScrollBar scroll = new() { Dock = DockStyle.Bottom, Visible = false };
    readonly Label status = new() { AutoSize = true, Margin = new Padding(8, 14, 0, 0), BackColor = Color.Transparent };
    readonly TextBox nameBox = new() { Width = 190, MaxLength = 40, Margin = new Padding(3, 11, 12, 0) };
    readonly NumericUpDown startBox = Seconds(), endBox = Seconds();
    readonly CheckBox levelBox = new() { Text = "Even out the loudness", Checked = true, AutoSize = true, Margin = new Padding(12, 12, 8, 0), BackColor = Color.Transparent };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 50 };
    readonly List<float> peaks = [];
    readonly Stopwatch playClock = new();
    string? path;
    string note = "";
    double duration, viewStart, viewLen, anchor = -1, playFrom, playLen;
    int downX;
    bool edge, dragged, setting, wasBusy;
    volatile int job;         // counts up with every file opened: a reader still on the old file sees it and stops
    volatile bool reading, closed;
    WasapiOut? player;
    (string Path, double Start, double End, bool Level, bool Quick, float[] Data)? cut;   // the last piece read, so Listen and then Add read it once

    internal double SelStart { get; private set; }
    internal double SelEnd { get; private set; }
    internal bool Reading => reading;
    internal string Says => status.Text;

    float S => DeviceDpi / 96f;
    int Px(float v) => (int)(v * S);

    static NumericUpDown Seconds() => new() { DecimalPlaces = 2, Increment = 0.05m, Width = 84, Margin = new Padding(3, 11, 3, 0) };

    public ClipForm(Func<float[], string, string> add, string? file = null)
    {
        this.add = add;
        var t = Skin.Theme;
        Text = "Cut a sound";
        ClientSize = new Size(Px(1000), Px(420));
        Icon = Skin.AppIcon;
        MinimumSize = new Size(Px(860), Px(320));
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        BackColor = t.Bar; ForeColor = t.BarText;

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Px(52), WrapContents = false, Padding = new Padding(Px(8), 0, 0, 0) };
        top.Controls.Add(Key("Open a file", "\uE8E5", () => { using var pick = new OpenFileDialog { Filter = Clips.Pick, Title = "A sound or video file" }; if (pick.ShowDialog(this) == DialogResult.OK) Open(pick.FileName); }));
        top.Controls.Add(Key("Zoom to the piece", "\uE8A3", () => SetView(SelStart - (SelEnd - SelStart) * 0.5, (SelEnd - SelStart) * 2)));
        top.Controls.Add(Key("Show it all", "\uE71F", () => SetView(0, duration)));
        top.Controls.Add(Key("Listen", "\uE768", () => _ = Listen(SelStart, SelEnd)));
        top.Controls.Add(Key("Stop", "\uE71A", StopPlaying));
        var words = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Px(30), WrapContents = false, Padding = new Padding(Px(8), 0, 0, 0) };
        status.Margin = new Padding(3, 4, 0, 0);
        words.Controls.Add(status);

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Px(56), WrapContents = false, Padding = new Padding(Px(8), 0, 0, 0) };
        bottom.Controls.Add(Word("Name"));
        bottom.Controls.Add(nameBox);
        bottom.Controls.Add(Word("From"));
        bottom.Controls.Add(startBox);
        bottom.Controls.Add(Word("to"));
        bottom.Controls.Add(endBox);
        bottom.Controls.Add(Word("seconds"));
        bottom.Controls.Add(levelBox);
        bottom.Controls.Add(Key("Add as a pad", "\uE710", () => _ = AddPad()));

        Controls.Add(Wave);   // added first so it takes the space the docked strips leave
        Controls.Add(scroll);
        Controls.Add(bottom);
        Controls.Add(words);
        Controls.Add(top);

        Wave.Paint += (_, e) => Draw(e.Graphics);
        Wave.MouseDown += (_, e) => OnDown(e);
        Wave.MouseMove += (_, e) => OnMove(e);
        Wave.MouseUp += (_, e) => OnUp(e);
        Wave.MouseWheel += (_, e) => Zoom(e.X, e.Delta > 0 ? 0.6 : 1 / 0.6);
        Wave.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        Wave.DragDrop += (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) Open(files[0]); };
        scroll.ValueChanged += (_, _) => { if (!setting) { viewStart = Math.Clamp(scroll.Value / 10.0, 0, Math.Max(0, duration - viewLen)); Wave.Invalidate(); } };
        startBox.ValueChanged += (_, _) => { if (!setting) Select((double)startBox.Value, Math.Max(SelEnd, (double)startBox.Value + 0.05)); };
        endBox.ValueChanged += (_, _) => { if (!setting) Select(Math.Min(SelStart, (double)endBox.Value - 0.05), (double)endBox.Value); };
        levelBox.CheckedChanged += (_, _) => StopPlaying();
        timer.Tick += (_, _) => Tick();
        timer.Start();
        FormClosed += (_, _) => { closed = true; timer.Stop(); StopPlaying(); };
        Tick();
        if (file != null) Open(file);
    }

    SkinButton Key(string text, string glyph, Action click)
    {
        var b = new SkinButton { Text = text, Glyph = glyph, AutoSize = true, Margin = new Padding(3, 8, 3, 0) };
        b.Click += (_, _) => click();
        return b;
    }

    static Label Word(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(6, 14, 0, 0), BackColor = Color.Transparent };

    // ---- the file ----

    internal void Open(string file)
    {
        StopPlaying();
        int mine = ++job;
        cut = null; note = "";
        lock (peaks) peaks.Clear();
        try
        {
            duration = Clips.Seconds(file);
            if (!(duration > 0)) throw new InvalidOperationException("it holds no sound");
        }
        catch (Exception e)   // whatever Windows' decoder says about a file it cannot open
        {
            path = null; duration = 0; reading = false;
            Text = "Cut a sound";
            note = $"Windows cannot read sound from {Path.GetFileName(file)}: {e.Message}";
            Tick(); Wave.Invalidate();
            return;
        }
        path = file;
        Text = "Cut a sound: " + Path.GetFileName(file);
        string name = Path.GetFileNameWithoutExtension(file);
        nameBox.Text = name.Length > 40 ? name[..40] : name;
        setting = true;
        startBox.Maximum = endBox.Maximum = (decimal)Math.Ceiling(duration * 100) / 100;
        setting = false;
        SetView(0, duration);
        Select(0, Math.Min(5, duration));
        reading = true;
        Task.Run(() =>
        {
            string? error = null;
            try { Clips.Peaks(file, peaks, () => closed || job != mine); }
            catch (Exception e) { error = "The wave could not be drawn to the end: " + e.Message; }
            if (job != mine) return;
            if (error != null) note = error;
            reading = false;
        });
    }

    void Tick()
    {
        string says = note.Length > 0 ? note
            : path == null ? "Open a sound or video file, or drop one on this window."
            : reading ? $"Drawing the wave: {Clock(Drawn)} of {Clock(duration)}. You can choose a piece already."
            : "Drag across the wave to choose a piece. A click plays four seconds from that spot. The wheel zooms. This plays on your speakers only: if you are live, your stream hears it.";
        if (status.Text != says) status.Text = says;
        if (playClock.IsRunning && playClock.Elapsed.TotalSeconds > playLen + 0.3) StopPlaying();
        bool busy = reading || playClock.IsRunning;
        if (busy || wasBusy) Wave.Invalidate();
        wasBusy = busy;
    }

    double Drawn { get { lock (peaks) return peaks.Count / (double)Clips.PeaksPerSecond; } }

    static string Clock(double seconds) => TimeSpan.FromSeconds(seconds).ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss\.ff");

    // ---- the piece and the view ----

    internal void Select(double from, double to)
    {
        if (path == null) return;
        if (double.IsNaN(from) || double.IsNaN(to)) return;
        double least = Math.Min(0.05, duration);   // the shortest piece; a file shorter than that is taken whole
        from = Math.Clamp(from, 0, duration - least);
        to = Math.Clamp(to, from + least, duration);
        SelStart = from; SelEnd = to; note = "";
        setting = true;
        startBox.Value = Math.Clamp((decimal)from, 0, startBox.Maximum);
        endBox.Value = Math.Clamp((decimal)to, 0, endBox.Maximum);
        setting = false;
        Wave.Invalidate();
    }

    void SetView(double from, double length)
    {
        if (duration <= 0) return;
        viewLen = Math.Clamp(length, Math.Min(duration, 1), duration);
        viewStart = Math.Clamp(from, 0, duration - viewLen);
        setting = true;
        scroll.Visible = viewLen < duration - 0.001;
        scroll.Maximum = (int)(duration * 10);
        scroll.LargeChange = Math.Max(1, (int)(viewLen * 10));
        scroll.Value = Math.Clamp((int)(viewStart * 10), 0, scroll.Maximum);
        setting = false;
        Wave.Invalidate();
    }

    /// <summary>Zooms in or out, keeping the moment under the mouse where it is.</summary>
    void Zoom(int x, double by)
    {
        if (path == null) return;
        double at = TimeAt(x), length = Math.Clamp(viewLen * by, Math.Min(duration, 1), duration);
        SetView(at - (at - viewStart) * length / viewLen, length);
    }

    double TimeAt(int x) => viewStart + viewLen * x / Math.Max(1, Wave.Width);
    internal float XOf(double seconds) => (float)((seconds - viewStart) / viewLen * Wave.Width);

    internal void OnDown(MouseEventArgs e)
    {
        if (path == null || e.Button != MouseButtons.Left) return;
        downX = e.X; dragged = false;
        // near an edge of the piece: that edge is what moves, the other stays
        edge = NearEdge(e.X) != 0;
        anchor = NearEdge(e.X) switch { -1 => SelEnd, 1 => SelStart, _ => TimeAt(e.X) };
    }

    int NearEdge(int x) => path == null ? 0 : Math.Abs(x - XOf(SelStart)) <= 6 * S ? -1 : Math.Abs(x - XOf(SelEnd)) <= 6 * S ? 1 : 0;

    internal void OnMove(MouseEventArgs e)
    {
        Wave.Cursor = NearEdge(e.X) != 0 || (anchor >= 0 && edge) ? Cursors.SizeWE : Cursors.IBeam;
        if (anchor < 0 || (!edge && !dragged && Math.Abs(e.X - downX) < 3)) return;
        dragged = true;
        double t = TimeAt(e.X);
        Select(Math.Min(anchor, t), Math.Max(anchor, t));
    }

    internal void OnUp(MouseEventArgs e)
    {
        if (anchor >= 0 && !dragged && !edge) _ = Listen(TimeAt(e.X), TimeAt(e.X) + 4, quick: true);   // a click: hear four seconds from there
        anchor = -1;
    }

    // ---- hearing it and keeping it ----

    bool busy;   // one read at a time: a second press during "Reading that piece..." would add the pad twice

    /// <summary>Null when there is nothing to give: no file, a read already running, an error (shown), or another file was opened meanwhile.</summary>
    async Task<float[]?> Piece(double from, double to, bool level, bool quick)
    {
        if (path is not { } file || busy) return null;
        if (cut is { } c && c.Path == file && c.Start == from && c.End == to && c.Level == level && c.Quick == quick) return c.Data;
        int mine = job;
        busy = true;
        note = "Reading that piece...";
        try
        {
            var data = await Task.Run(() => Clips.Finish(Clips.Cut(file, from, to, quick), level));
            if (job != mine) return null;   // this piece belongs to the file that was open before
            cut = (file, from, to, level, quick, data);
            note = "";
            return data;
        }
        catch (Exception e) { if (job == mine) note = e.Message; return null; }   // the decoder's own words, or "longer than 5 minutes"
        finally { busy = false; }
    }

    /// <summary><paramref name="quick"/>: a listen to find the place, which may start a few hundredths of a second off.</summary>
    internal async Task Listen(double from, double to, bool quick = false)
    {
        if (await Piece(from, Math.Min(to, duration), levelBox.Checked, quick) is not { } data || closed) return;
        StopPlaying();
        try
        {
            using var devices = new MMDeviceEnumerator();
            var speakers = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            // Installing a virtual cable can make it Windows' default speaker. Played there, this would go out as the microphone.
            if (speakers.FriendlyName.Contains("cable", StringComparison.OrdinalIgnoreCase))
            {
                note = $"Not played: Windows' default speaker is \"{speakers.FriendlyName}\", so a call would hear it. Make your headphones the default in Windows' sound settings.";
                return;
            }
            player = new WasapiOut(speakers, AudioClientShareMode.Shared, true, 100);
            player.Init(new SampleToWaveProvider(new Samples(data)));
            player.Play();
        }
        catch (Exception e) { note = "Windows could not play it: " + e.Message; StopPlaying(); return; }
        playFrom = from; playLen = data.Length / 2.0 / Engine.Rate;
        playClock.Restart();
    }

    void StopPlaying()
    {
        player?.Dispose();
        player = null;
        playClock.Reset();
    }

    internal async Task AddPad()
    {
        string name = nameBox.Text;   // as it is now: the box shows another file's name if one is opened while this is read
        if (await Piece(SelStart, SelEnd, levelBox.Checked, quick: false) is not { } data || closed) return;
        try { note = add(data, name); }
        catch (Exception e) { note = "Not added: " + e.Message; }   // nobody waits on this task, so anything not shown here is never seen
    }

    // ---- the picture ----

    void Draw(Graphics g)
    {
        var t = Skin.Theme; float s = S; int w = Wave.Width, h = Wave.Height;
        g.Clear(t.Well);
        Color ink = Skin.OnWell(t.Sounds), mark = Skin.OnWell(t.Accent);
        using var words = new SolidBrush(Themes.Blend(ink, Color.White, 0.5f));
        if (path == null || viewLen <= 0)
        {
            using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("Drop a sound or video file here", Font, words, new RectangleF(0, 0, w, h), mid);
            return;
        }
        float x1 = XOf(SelStart), x2 = XOf(SelEnd), middle = h / 2f, tall = h / 2f - 18 * s;
        using (var chosen = new SolidBrush(Themes.Alpha(mark, 0.22f))) g.FillRectangle(chosen, x1, 0, x2 - x1, h);
        using (Pen inside = new(ink), outside = new(Themes.Blend(ink, t.Well, 0.55f)))
            lock (peaks)
                for (int x = 0; x < w; x++)
                {
                    int a = (int)(TimeAt(x) * Clips.PeaksPerSecond), z = Math.Max(a + 1, (int)(TimeAt(x + 1) * Clips.PeaksPerSecond));
                    if (a >= peaks.Count) break;
                    float peak = 0;
                    for (int i = a; i < z && i < peaks.Count; i++) peak = Math.Max(peak, peaks[i]);
                    float y = Math.Max(0.5f, Math.Min(1, peak) * tall);
                    g.DrawLine(x >= x1 && x < x2 ? inside : outside, x, middle - y, x, middle + y);
                }
        using (var line = new Pen(mark, 2 * s)) { g.DrawLine(line, x1, 0, x1, h); g.DrawLine(line, x2, 0, x2, h); }
        double playing = playFrom + playClock.Elapsed.TotalSeconds;
        if (playClock.IsRunning && playing < playFrom + playLen)
            using (var head = new Pen(Color.White, 1.5f * s)) g.DrawLine(head, XOf(playing), 0, XOf(playing), h);

        g.DrawString(Clock(viewStart), Font, words, 4 * s, h - Font.Height - 2 * s);
        string right = Clock(viewStart + viewLen);
        g.DrawString(right, Font, words, w - g.MeasureString(right, Font).Width - 4 * s, h - Font.Height - 2 * s);
        g.DrawString($"{Clock(SelStart)} to {Clock(SelEnd)}   ({SelEnd - SelStart:0.00} s)", Font, words, Math.Clamp(x1 + 4 * s, 4 * s, Math.Max(4 * s, w - 220 * s)), 2 * s);
    }
}
