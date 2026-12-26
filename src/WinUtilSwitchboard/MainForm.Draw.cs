using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace WinUtilSwitchboard;

/// <summary>
/// How the board looks and moves. The rule for every moving thing here: it shows real sound. A cable's glow is the
/// loudness that left its source a moment ago, travelling to the other end; a box's little screen is the wave inside it.
/// </summary>
sealed partial class MainForm
{
    const int FlowSteps = 24;   // pieces a cable is drawn in; sound takes this many pictures (0.8 s) to cross one

    record struct Spark(PointF At, PointF Speed, float Life, Color Color);

    List<Theme> themes = [];
    Theme theme = Themes.BuiltIn[0];
    Bitmap? tileImage, backdrop;
    Theme? backdropOf;
    TextureBrush? tile;
    Font face = SystemFonts.DefaultFont, titleFace = SystemFonts.DefaultFont, headFace = SystemFonts.DefaultFont, iconFace = SystemFonts.DefaultFont;
    readonly Dictionary<Cable, float[]> flow = [];
    readonly Dictionary<Node, Sig> sigs = [];
    readonly List<Spark> sparks = [];
    readonly Random rnd = new(1);
    int frame;
    Point knobFrom;
    float knobValue;
    bool lightBoard;   // the theme's background is pale, so "lit" means saturated instead of whitened

    static string ThemeFile => Path.Combine(Board.DefaultDir, "theme.txt");
    static string NotesFile => Path.Combine(Board.DefaultDir, "ui-notes.txt");
    internal Theme Theme => theme;

    // ---- themes ----

    void LoadThemes()
    {
        bool real = !headless || demo;   // a test uses the ten built in, and leaves the saved choice alone
        themes = real ? Themes.Load(Board.DefaultDir) : [.. Themes.BuiltIn];
        string? saved = null;
        if (real) try { saved = File.ReadAllText(ThemeFile).Trim(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        SetTheme(themes.FirstOrDefault(t => t.Name.Equals(saved, StringComparison.OrdinalIgnoreCase)) ?? themes[0], save: false);
    }

    // Fonts are kept for the life of the window and never disposed: a button keeps its old font when the new one
    // is equal to it, so disposing "the old one" on a theme change breaks every button.
    readonly Dictionary<(string, float, FontStyle), Font> faces = [];
    Font Face(string name, float size, FontStyle style = FontStyle.Regular) =>
        faces.TryGetValue((name, size, style), out var f) ? f : faces[(name, size, style)] = new Font(name, size, style);

    internal void SetTheme(Theme t, bool save = true)
    {
        theme = t;
        lightBoard = Themes.Luminance(t.Back) > 0.3;
        tile?.Dispose(); tileImage?.Dispose();
        tileImage = Themes.Tile(t);
        tile = tileImage == null ? null : new TextureBrush(tileImage, WrapMode.Tile);
        face = Face(t.Font, 9f);
        titleFace = Face(t.Font, 9.5f, FontStyle.Bold);
        headFace = Face(t.HeadFont, t.HeadFont == t.Font ? 9f : 11f, FontStyle.Bold);
        iconFace = Face("Segoe MDL2 Assets", 11f);
        canvas.BackColor = t.Back;
        bar.BackColor = pads.BackColor = deckHead.BackColor = deck.BackColor = t.Bar;
        hint.ForeColor = t.BarText;
        Skin.Theme = t;
        themeButton.Text = t.Name;
        bar.HeadFont = deckHead.HeadFont = headFace;
        // room on the left of each strip for its nameplate, which is as wide as the theme's heading face makes it
        using (var big = new Font(headFace.FontFamily, headFace.Size * 1.25f, FontStyle.Bold))
            foreach (var strip in new[] { bar, deckHead })
                strip.Padding = new Padding(Px(22 + 22 + 12) + TextRenderer.MeasureText(t.Caps ? strip.Nameplate!.ToUpperInvariant() : strip.Nameplate, big).Width, 0, 0, 0);
        divider.Invalidate();
        StyleButtons();
        if (save && (!headless || demo)) try { File.WriteAllText(ThemeFile, t.Name); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        canvas.Invalidate();
    }

    void StyleButtons()
    {
        hint.Font = face;
        hint.ForeColor = Themes.Contrast(theme.Warn, theme.Bar) >= 3 ? theme.Warn : theme.BarText;
        bar.Font = pads.Font = deckHead.Font = face;
        foreach (var strip in new[] { bar, deckHead, pads })
        {
            foreach (Control b in strip.Controls) { b.Font = face; b.Invalidate(); }
            strip.PerformLayout(); strip.Invalidate();
        }
    }

    void ShowThemeMenu(Button anchor)
    {
        var menu = new ContextMenuStrip { ShowItemToolTips = true };
        foreach (var t in themes)
            menu.Items.Add(new ToolStripMenuItem(t.Name, null, (_, _) => SetTheme(t)) { Checked = t == theme, ToolTipText = t.About });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Next theme   (F6)", null, (_, _) => StepTheme(1));
        menu.Items.Add("Save a copy of this theme to edit", null, (_, _) =>
        {
            string path = Themes.SaveCopy(Board.DefaultDir, theme);
            LoadThemes();
            SetTheme(themes.FirstOrDefault(t => t.Name == Path.GetFileNameWithoutExtension(path)) ?? theme);
            Process.Start("explorer.exe", $"/select,\"{path}\"");
        });
        menu.Items.Add("Read the themes folder again", null, (_, _) => { string now = theme.Name; LoadThemes(); SetTheme(themes.FirstOrDefault(t => t.Name == now) ?? themes[0]); });
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    void StepTheme(int by) => SetTheme(themes[((themes.IndexOf(theme) + by) % themes.Count + themes.Count) % themes.Count]);

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F6) { StepTheme(1); return true; }
        if (keyData == (Keys.F6 | Keys.Shift)) { StepTheme(-1); return true; }
        if (keyData == Keys.F2) { TakeNote(); return true; }
        if (keyData == Keys.F1 && !headless) { ShowHelp(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>F2: one line about what is on screen, saved with the theme and window size it was said about.</summary>
    void TakeNote()
    {
        using var ask = new Form { Text = $"Note about \"{theme.Name}\"", Icon = Skin.AppIcon,ClientSize = new Size(Px(520), Px(120)), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false };
        var box = new TextBox { Multiline = true, Dock = DockStyle.Fill };
        var ok = new Button { Text = "Save note", Dock = DockStyle.Bottom, Height = Px(32), DialogResult = DialogResult.OK };
        ask.Controls.Add(box); ask.Controls.Add(ok);
        ask.AcceptButton = ok;
        if (ask.ShowDialog(this) != DialogResult.OK || box.Text.Trim().Length == 0) return;
        try { File.AppendAllText(NotesFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} | theme={theme.Name} | window={Width}x{Height} | {box.Text.Trim().ReplaceLineEndings(" ")}{Environment.NewLine}"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // ---- layout ----

    static int Column(Node n) => !n.HasIn ? 0 : !n.HasOut ? 2 : 1;

    void LayoutNodes()
    {
        rects.Clear();
        int w = Px(250), gap = Px(16), top = Px(40);   // the gap is wide enough for a cable to pass between two boxes
        int[] x = [Px(22), (canvas.Width - w) / 2, canvas.Width - w - Px(22)];
        int[] y = [top, top, top];
        foreach (var n in board.Engine.Nodes)
        {
            int c = Column(n), h = Px(n.KnobText != null ? 70 : 62);
            rects[n] = new Rectangle(x[c], y[c], w, h);
            y[c] += h + gap;
        }
        // The board is as tall as its longest column (or its lowest cable pin), plus room for the line along the bottom.
        float lowest = board.Engine.Cables.SelectMany(c => board.Note(c)?.Pins ?? []).Where(p => p is { Length: 2 }).Select(p => p[1] * S + Px(24)).DefaultIfEmpty(0).Max();
        boardTall = Math.Max(y.Max(), (int)lowest) + face.Height + Px(22);
        scrollY = Math.Clamp(scrollY, 0, Math.Max(0, boardTall - canvas.Height));
        if (scrollY != 0) foreach (var n in rects.Keys.ToArray()) { var r = rects[n]; r.Y -= scrollY; rects[n] = r; }
    }

    int scrollY, boardTall;   // how far the board is scrolled down, and how tall all of it is, in pixels
    int? thumbGrip;           // the scroll thumb is in the hand: where on it the mouse took hold

    internal int ScrollY => scrollY;
    internal void ScrollBoard(int by)
    {
        if (by == 0) return;
        int before = scrollY;
        scrollY += by;
        LayoutNodes();   // holds it inside the board
        if (scrollY != before) canvas.Invalidate();
    }

    /// <summary>The scroll thumb on the board's right edge, or an empty rectangle when the whole board fits.</summary>
    internal RectangleF Thumb()
    {
        if (boardTall <= canvas.Height) return RectangleF.Empty;
        float top = Px(40), track = canvas.Height - top - face.Height - Px(18), tall = Math.Max(Px(28), track * canvas.Height / boardTall);
        return new RectangleF(canvas.Width - Px(11), top + (track - tall) * scrollY / (boardTall - canvas.Height), Px(7), tall);
    }

    /// <summary>A cable pin as saved (a share of the width, pixels at 100% from the board's top) to where it is on screen now.</summary>
    PointF PinPoint(float[] p) => new(p[0] * canvas.Width, p[1] * S - scrollY);

    internal Rectangle RectOf(Node n) { LayoutNodes(); return rects[n]; }
    internal static Point OutJack(Rectangle r) => new(r.Right, r.Top + r.Height / 2);
    internal static Point InJack(Rectangle r) => new(r.Left, r.Top + r.Height / 2);
    /// <summary>A virtual cable's two ends are named from the cable's side, which reads backwards. These words go on the box instead.</summary>
    internal static string? Plain(Node n) =>
        !n.Title.Contains("cable", StringComparison.OrdinalIgnoreCase) ? null
        : n.Id.StartsWith("out:") ? "games hear this as a mic"
        : n.Id.StartsWith("mic:") ? "what went into the cable" : null;

    /// <summary>Follows the cables from a box to where they end: forward to the outputs, or back to the sources.</summary>
    internal List<Node> Ends(Node n, bool forward)
    {
        var seen = new HashSet<Node> { n }; var todo = new Queue<Node>([n]); var ends = new List<Node>();
        while (todo.TryDequeue(out var at))
            foreach (var c in board.Engine.Cables)
            {
                var (here, next) = forward ? (c.From, c.To) : (c.To, c.From);
                if (here != at || !seen.Add(next)) continue;
                if (forward ? !next.HasOut : !next.HasIn) ends.Add(next); else todo.Enqueue(next);
            }
        return ends;
    }

    /// <summary>Why a box that has a cable will still not be heard, in a few words for its small line. Null when its sound arrives somewhere.</summary>
    internal string? DeadEnd(Node n)
    {
        if (!n.HasOut) return null;   // an output is where sound arrives
        var cables = board.Engine.Cables;
        bool fed = cables.Any(c => c.To == n), sends = cables.Any(c => c.From == n);
        if (!fed && !sends) return null;   // not in use: nothing to warn about
        var to = Ends(n, true);
        if (to.Count == 0) return sends ? "stops at a dead-end pedal" : "goes nowhere yet";
        if (to.All(Blocked)) return to.Any(x => x.Error != null) ? "output is not working" : "output is muted";
        if (!n.HasIn) return null;
        var from = Ends(n, false);
        return from.Count == 0 ? "nothing plugged in" : from.All(Blocked) ? "its source is silent" : null;
    }

    /// <summary>A muted source or output passes nothing, and neither does a box whose device or app has stopped. A pedal switched off still passes sound.</summary>
    static bool Blocked(Node n) => n.Error != null || (n.Muted && !(n.HasIn && n.HasOut));

    static string Names(IEnumerable<Node> list) =>
        string.Join(", ", list.Select(x => x.Title + (x.Error != null ? " (not working)" : Blocked(x) ? " (muted)" : "")));

    /// <summary>The definite answer for the hint on a box: where its sound is heard, or what an output is getting.</summary>
    internal string Route(Node n)
    {
        if (n.Error != null) return "Not working: " + n.Error + ".";
        if (Blocked(n)) return n.HasOut ? "Muted: heard nowhere until its lamp is clicked." : "Muted: plays nothing until its lamp is clicked.";
        var from = Ends(n, false);
        string feed = from.Count == 0 ? "Nothing is plugged into it yet." : (from.All(Blocked) ? "Gets nothing: " : "Gets sound from: ") + Names(from) + ".";
        if (!n.HasOut) return feed;
        if (n.HasIn && from.All(Blocked)) return feed + " So it sends nothing on.";
        var to = Ends(n, true);
        if (to.Count == 0) return "Not heard anywhere yet: no cable leads from here to a box on the right.";
        var live = to.Where(x => !Blocked(x)).ToList(); var dead = to.Where(Blocked).ToList();
        return (live.Count > 0 ? "Heard at: " + Names(live) + "." : "Not heard anywhere.") + (dead.Count > 0 ? " Not at: " + Names(dead) + "." : "");
    }

    // shortcut: the icon is read from the running app and kept for this run only, so a closed app shows the plain picture; save it beside board.json if that bothers him.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (Bitmap? Icon, long Tried)> appIcons = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The icon of a running program if it is known yet, else null. Called while painting, so the looking is done on another thread.</summary>
    internal static Bitmap? IconOf(string process)
    {
        if (appIcons.TryGetValue(process, out var had) && (had.Icon != null || Environment.TickCount64 - had.Tried < 5000)) return had.Icon;
        appIcons[process] = (null, Environment.TickCount64);   // asked: do not ask again for five seconds
        Task.Run(() => { if (FindIcon(process) is { } found) appIcons[process] = (found, Environment.TickCount64); });
        return null;
    }

    /// <summary>Reads the icon from the program's file. Null when it is not running or Windows will not say where it lives.</summary>
    internal static Bitmap? FindIcon(string process)
    {
        Bitmap? found = null;
        foreach (var p in System.Diagnostics.Process.GetProcessesByName(process))
            using (p)
                try
                {
                    if (found == null && p.MainModule?.FileName is { } path) { using var icon = Icon.ExtractAssociatedIcon(path); found = icon?.ToBitmap(); }
                }
                catch (Exception) { }   // a protected program, one that just closed, a file that cannot be read: no icon is not worth a failure
        return found;
    }

    // "+7 semitones" and "90 Hz" say nothing to a newcomer: what each pedal does to the sound, in plain words.
    static readonly Dictionary<string, string> KindDoes = new()
    {
        ["volume"] = "Makes the sound quieter or louder.",
        ["pitch"] = "Makes a voice higher or lower. The knob picks how far.",
        ["robot"] = "Makes a voice buzz like a robot. The knob picks how deep.",
        ["echo"] = "Repeats the sound after a short wait. The knob picks how long.",
        ["fuzz"] = "Makes the sound gritty and loud.",
        ["wobble"] = "Makes the pitch waver up and down.",
        ["phone"] = "Makes the sound thin and crackly, like an old telephone.",
    };

    /// <summary>What the thing under the mouse is for, in a few words, or null over nothing.</summary>
    internal string? TipAt(Point p)
    {
        if (InBand(p)) return null;
        foreach (var (n, r) in rects)
        {
            if (n.HasOut && Near(p, OutJack(r))) return "Drag from here to another box to add a cable.";
            if (n.HasIn && Near(p, InJack(r))) return board.Engine.Cables.Any(c => c.To == n)
                ? "Cables plug in here. Drag a plug off to move it. Let go over nothing to remove the cable."
                : "Cables plug in here. Drag one over from the round jack on another box.";
            if (Rectangle.Inflate(Switch(r), Px(5), Px(5)).Contains(p))
                return n.HasIn && n.HasOut ? "Click to switch this pedal off or on. Off, the sound passes through unchanged." : "Click to mute or unmute this box.";
            if (n.KnobText != null && KnobRect(r).Contains(p)) return "Drag up or right to turn it up. Drag down or left to turn it down.";
            if (!r.Contains(p)) continue;
            string what = Plain(n) != null && n.Id.StartsWith("out:") ? "Plug your microphone and your sounds in here. Then, in the game, choose CABLE Output as the microphone."
                : n.Id == "system" ? "Every app at once. In a game that is the game's own sound and your team's voices too. For music alone, use Add app sound."
                : (PedalKind(n) is { } kind && KindDoes.TryGetValue(kind, out var does) ? does + " " : "") + "Right-click for more.";
            return what + "\n" + Route(n);
        }
        return CableAt(p) != null ? "Drag to bend this cable. Right-click to name it, change its look or unplug it." : null;
    }

    internal Rectangle Switch(Rectangle r) => new(r.Right - Px(30), r.Top + Px(9), Px(13), Px(13));
    internal Rectangle KnobRect(Rectangle r) => new(r.Left + Px(11), r.Top + Px(8), Px(38), Px(38));
    Rectangle Screen(Rectangle r) => new(r.Left + Px(56), r.Bottom - Px(19), r.Width - Px(56) - Px(38), Px(12));
    bool Near(Point a, Point b) => Math.Abs(a.X - b.X) < Px(16) && Math.Abs(a.Y - b.Y) < Px(16);
    /// <summary>Under the strip of column names (when scrolled) or the line along the bottom: what is drawn over cannot be clicked.</summary>
    internal bool InBand(Point p) => scrollY > 0 && p.Y < Px(37) || boardTall > canvas.Height && p.Y > canvas.Height - face.Height - Px(15);

    Node? DropTarget(Point p) => dragFrom == null || InBand(p) ? null
        : rects.FirstOrDefault(r => board.Engine.CanConnect(dragFrom, r.Key) && Rectangle.Inflate(r.Value, Px(16), 0).Contains(p)).Key;

    // ---- what is flowing where ----

    static Sig Origin(Node n) =>
        n.HasIn ? Sig.None
        : n.Id.StartsWith("mic:") ? Sig.Voice
        : n.Id == "soundboard" ? Sig.Sounds
        : n.Id == "tone" ? Sig.Tone
        : Sig.Apps;

    /// <summary>Each box's kinds of sound: a source is its own kind, everything else is whatever its cables bring.</summary>
    void FindSignals()
    {
        var nodes = board.Engine.Nodes; var cables = board.Engine.Cables;
        sigs.Clear();
        foreach (var n in nodes) sigs[n] = n.Muted ? Sig.None : Origin(n);   // a muted source sends nothing, so nothing after it takes its colour
        for (int pass = 0; pass < nodes.Length; pass++)   // enough passes for the longest chain
        {
            bool changed = false;
            foreach (var c in cables)
                if (sigs.TryGetValue(c.From, out var from) && sigs.TryGetValue(c.To, out var to) && (to | from) != to) { sigs[c.To] = to | from; changed = true; }
            if (!changed) break;
        }
    }

    /// <summary>A sound colour as shown on a box's dark screen: lightened when it would not stand out there.</summary>
    Color OnScreen(Color c) => Themes.Contrast(c, theme.Well) >= 3 ? c : Themes.Blend(c, Color.White, 0.55f);

    Sig SigOf(Node n) => sigs.TryGetValue(n, out var s) ? s : Sig.None;

    /// <summary>One picture forward: every cable passes its sound one step along, sparks fly and fade.</summary>
    /// <summary>
    /// Called by the timer. The sound moves along the cables by the clock, not by how many pictures got drawn, so a
    /// slow picture makes the motion coarser and never slower.
    /// </summary>
    void AnimateByClock()
    {
        long now = Environment.TickCount64, since = lastFrame == 0 ? StepMs : now - lastFrame;
        lastFrame = now;
        if (since > 500) { flow.Clear(); sparks.Clear(); owed = 0; since = StepMs; }   // back from the tray: start clean, do not replay old sound
        else worstGap = Math.Max(worstGap, since);
        owed += since;
        for (int i = 0; owed >= StepMs && i < 6; i++, owed -= StepMs) Animate();
        if (owed >= StepMs) owed = 0;
    }

    const int StepMs = 33;
    long owed;

    internal void Animate()
    {
        frame++;
        // The demo's title shows the longest wait between two pictures in the last second: over about 50 ms is a visible hitch.
        if (demo && (frame % 30 == 0 || draws >= 40)) { gapText = $"{draws} pictures a second, {drawTicks * 1000.0 / Stopwatch.Frequency / Math.Max(1, draws):0.0} ms to draw one, longest gap {worstGap} ms"; worstGap = drawTicks = draws = 0; }
        var cables = board.Engine.Cables;
        FindSignals();
        foreach (var gone in flow.Keys.Where(k => !cables.Contains(k)).ToArray()) flow.Remove(gone);
        foreach (var c in cables)
        {
            if (!flow.TryGetValue(c, out var h)) flow[c] = h = new float[FlowSteps];
            // A sudden loud moment is about to reach the far jack: a small burst there.
            if (h[^2] - h[^1] > 0.3f && rects.TryGetValue(c.To, out var r)) Burst(InJack(r), theme.Signal(SigOf(c.From)));
            Array.Copy(h, 0, h, 1, FlowSteps - 1);
            h[0] = MathF.Sqrt(Math.Min(1, c.From.Peak));   // square root: quiet sound still shows
        }
        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            var s = sparks[i];
            if (s.Life <= 0.07f) { sparks.RemoveAt(i); continue; }
            sparks[i] = s with { At = new PointF(s.At.X + s.Speed.X, s.At.Y + s.Speed.Y), Speed = new PointF(s.Speed.X * 0.94f, s.Speed.Y * 0.94f + 0.12f * S), Life = s.Life - 0.07f };
        }
    }

    void Burst(Point at, Color color)
    {
        if (sparks.Count > 200) return;
        for (int i = 0; i < 7; i++)
        {
            double a = rnd.NextDouble() * Math.PI * 2, v = (1 + rnd.NextDouble() * 2.5) * S;
            sparks.Add(new Spark(at, new PointF((float)(Math.Cos(a) * v), (float)(Math.Sin(a) * v)), 1, color));
        }
    }

    // ---- drawing ----

    string? drawError;

    /// <summary>A theme that cannot be drawn must not take the window down: the house theme comes back and the bottom line says why.</summary>
    void Draw(Graphics g)
    {
        try { DrawBoard(g); }
        catch (Exception e) when (theme != Themes.BuiltIn[0])
        {
            drawError = $"The theme \"{theme.Name}\" could not be drawn ({e.Message}). Back on {Themes.BuiltIn[0].Name}.";
            SetTheme(Themes.BuiltIn[0]);
        }
    }

    void DrawBoard(Graphics g)
    {
        if (canvas.Width < 10 || canvas.Height < 10) return;
        LayoutNodes();
        FindSignals();
        var t = theme;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;   // grid fitting squeezed the spaces out of the serif themes ("All PCsound")
        var cables = board.Engine.Cables;

        DrawBackground(g);

        var drop = DropTarget(mouse);
        foreach (var (n, r) in rects) DrawBody(g, n, r, n == drop);

        // Cables lie over the boxes but under the words, so a cable that does cross a box never hides its name or its knob.
        FindPaths(cables);
        foreach (var c in cables)
            if (paths.TryGetValue(c, out var path)) DrawCable(g, path, t.Signal(SigOf(c.From)), flow.GetValueOrDefault(c), LookOf(c));
        if (dragFrom != null && rects.TryGetValue(dragFrom, out var from))
            DrawCable(g, DragPath(from), t.Signal(SigOf(dragFrom)), null, theme.Cable);

        foreach (var (n, r) in rects) DrawFace(g, n, r);
        foreach (var (n, r) in rects)
        {
            if (n.HasIn) DrawJack(g, InJack(r), cables.Where(c => c.To == n).Select(c => (t.Signal(SigOf(c.From)), flow.GetValueOrDefault(c)?[^1] ?? 0)).ToArray());
            if (n.HasOut) DrawJack(g, OutJack(r), cables.Where(c => c.From == n).Select(c => (t.Signal(SigOf(n)), flow.GetValueOrDefault(c)?[0] ?? 0)).ToArray());
        }

        DrawCableEnds(g, cables);

        foreach (var s in sparks)
        {
            using var b = new SolidBrush(Themes.Alpha(lightBoard ? s.Color : Themes.Blend(s.Color, Color.White, 0.5f), s.Life));
            float size = (1.5f + 2 * s.Life) * S;
            g.FillEllipse(b, s.At.X - size / 2, s.At.Y - size / 2, size, size);
        }

        // The column names stay put while the boxes scroll under them.
        if (scrollY > 0) using (var band = new SolidBrush(Themes.Alpha(t.Back, 0.97f))) g.FillRectangle(band, 0, 0, canvas.Width, Px(37));
        using (var head = new SolidBrush(t.Heading))
        {
            string[] heads = ["Sources", "Pedals", "Outputs"];
            string[] means = ["where sound comes from", "change the sound", "where sound goes"];   // the column names alone are jargon
            int w = Px(250);
            int[] hx = [Px(22), (canvas.Width - w) / 2, canvas.Width - w - Px(22)];
            using var soft = new SolidBrush(Themes.Alpha(t.Heading, 0.75f));
            for (int i = 0; i < 3; i++)
            {
                string name = t.Caps ? heads[i].ToUpperInvariant() : heads[i];
                g.DrawString(name, headFace, head, hx[i], Px(34) - headFace.Height);
                g.DrawString(means[i], face, soft, hx[i] + g.MeasureString(name, headFace).Width + Px(4), Px(34) - face.Height - S);
            }
        }

        DrawLegend(g, cables.Length == 0);

        if (Thumb() is { Height: > 0 } thumb)
        {
            // more board above or below: a thumb to drag, and the wheel does the same
            using var shape = Skin.Rounded(thumb, thumb.Width / 2);
            using var paint = new SolidBrush(Themes.Alpha(t.Heading, thumbGrip != null ? 0.9f : 0.5f));
            g.FillPath(paint, shape);
        }
    }

    void DrawBackground(Graphics g)
    {
        // The still part is painted once per theme and window size, then copied: it was a third of every picture's cost.
        if (backdrop == null || backdrop.Size != canvas.Size || backdropOf != theme)
        {
            backdrop?.Dispose();
            backdrop = new Bitmap(canvas.Width, canvas.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            backdropOf = theme;
            using var b = Graphics.FromImage(backdrop);
            var all = new Rectangle(0, 0, canvas.Width, canvas.Height);
            using (var wash = new LinearGradientBrush(all, theme.Back, theme.Back2, 90f)) b.FillRectangle(wash, all);
            if (tile != null) b.FillRectangle(tile, all);
        }
        g.DrawImageUnscaled(backdrop, 0, 0);
        if (theme.Pattern != Pattern.Horizon) return;

        // A lit road running to the horizon, sliding toward you.
        float hy = canvas.Height * 0.55f, cx = canvas.Width / 2f, depth = canvas.Height - hy;
        using var line = new Pen(Themes.Alpha(theme.PatternInk, 0.35f), S);
        using var glow = new LinearGradientBrush(new RectangleF(0, hy - Px(70), canvas.Width, Px(71)), Color.Transparent, Themes.Alpha(theme.PatternInk, 0.22f), 90f);
        g.FillRectangle(glow, 0, hy - Px(69), canvas.Width, Px(69));
        for (int i = -14; i <= 14; i++) g.DrawLine(line, cx + i * Px(18), hy, cx + i * canvas.Width * 0.16f, canvas.Height);
        float slide = frame % 30 / 30f;
        for (int k = 0; k < 9; k++)
        {
            float f = (k + slide) / 9f, y = hy + depth * f * f;
            g.DrawLine(line, 0, y, canvas.Width, y);
        }
    }

    internal (Color Top, Color Bottom, Color Text, Color Dim) Coat(Node n)
    {
        var t = theme;
        Color top = t.Box, bottom = t.Box2, text = t.Text, dim = t.Dim;
        string[] id = n.Id.Split(':');
        if (id.Length > 1 && id[0] == "pedal" && t.Pedals != null && t.Pedals.TryGetValue(id[1], out var enamel))
        {
            top = enamel; bottom = Themes.Blend(enamel, Color.Black, 0.12f);
            bool pale = Themes.Contrast(Color.FromArgb(17, 17, 17), enamel) > Themes.Contrast(Color.White, enamel);
            text = pale ? Color.FromArgb(17, 17, 17) : Color.White;
            dim = pale ? Color.FromArgb(60, 60, 60) : Color.FromArgb(225, 225, 225);
        }
        if (n.Muted)   // a box that is off sinks into the board
        {
            top = Themes.Blend(top, t.Back, 0.5f); bottom = Themes.Blend(bottom, t.Back, 0.5f);
            text = Themes.Blend(text, top, 0.45f);
        }
        // Whatever the theme, the enamel or the dimming did, the words must still stand out from the box they are on.
        Color seenTop = top, seenBottom = bottom;
        if (theme.BoxLook == BoxLook.Hud) seenTop = seenBottom = Themes.Blend(theme.Back, top, n.Muted ? 0.3f : 0.6f);   // glass: judge against what shows through
        Color Readable(Color c, double least)
        {
            if (Themes.Contrast(c, seenTop) >= least && Themes.Contrast(c, seenBottom) >= least) return c;
            Color dark = Color.FromArgb(24, 24, 24), light = Color.FromArgb(240, 240, 240), mid = Themes.Blend(seenTop, seenBottom, 0.5f);
            return Themes.Contrast(dark, mid) > Themes.Contrast(light, mid) ? dark : light;
        }
        return (top, bottom, Readable(text, n.Muted ? 3 : 4.5), Readable(dim, 3));
    }

    static string? PedalKind(Node n) => n.Id.Split(':') is ["pedal", var kind, ..] ? kind : null;

    /// <summary>The paint a kind of pedal wears, when the theme does not give it one of its own.</summary>
    static readonly Dictionary<string, Color> KindPaint = new()
    {
        ["volume"] = Themes.H("#F2C230"), ["pitch"] = Themes.H("#9B5DE5"), ["robot"] = Themes.H("#3CC466"), ["echo"] = Themes.H("#2F7FE0"),
        ["fuzz"] = Themes.H("#E0482E"), ["wobble"] = Themes.H("#19B5A5"), ["phone"] = Themes.H("#9AA0AA"),
    };

    /// <summary>The colour of a pedal's cheek (the strip behind its knob), or null for a box that is not a pedal.</summary>
    internal Color? Cheek(Node n)
    {
        if (PedalKind(n) is not { } kind) return null;
        var (top, _, _, _) = Coat(n);
        Color c = theme.Pedals != null && theme.Pedals.ContainsKey(kind) ? Themes.Blend(top, Color.Black, 0.28f)   // the whole box is already this kind's enamel
            : Themes.Blend(top, KindPaint.GetValueOrDefault(kind, theme.Accent), n.Muted ? 0.22f : 0.5f);
        return c;
    }

    /// <summary>Each kind of pedal has its own faceplate behind the knob: a tint and a pattern, so two pedals are told apart without reading.</summary>
    void DrawCheek(Graphics g, Node n, Rectangle r, GraphicsPath box)
    {
        if (Cheek(n) is not { } paint) return;
        float s = S;
        var c = new Rectangle(r.Left, r.Top, Px(56), r.Height);
        bool hud = theme.BoxLook == BoxLook.Hud;
        var saved = g.Save();
        g.SetClip(c); g.SetClip(box, CombineMode.Intersect);
        using (var fill = new SolidBrush(hud ? Themes.Alpha(paint, n.Muted ? 0.25f : 0.5f) : paint)) g.FillRectangle(fill, c);
        Color mark = Themes.Alpha(Themes.Luminance(paint) > 0.3 && !hud ? Color.Black : Color.White, n.Muted ? 0.1f : 0.2f);
        using var pen = new Pen(mark, 1.5f * s);
        using var dot = new SolidBrush(mark);
        float mid = c.Top + c.Height / 2f;
        switch (PedalKind(n))
        {
            case "volume":   // the slots of a fader
                for (float y = c.Top + 4 * s; y < c.Bottom; y += 5 * s) g.DrawLine(pen, c.Left, y, c.Right, y);
                break;
            case "pitch":    // slanted stripes, climbing
                pen.Width = 2.5f * s;
                for (float x = -c.Height; x < c.Width; x += 8 * s) g.DrawLine(pen, c.Left + x, c.Bottom, c.Left + x + c.Height, c.Top);
                break;
            case "robot":    // a circuit board: a grid with a pad at every crossing
                pen.Width = s;
                for (float x = c.Left + 5 * s; x < c.Right; x += 9 * s) g.DrawLine(pen, x, c.Top, x, c.Bottom);
                for (float y = c.Top + 4 * s; y < c.Bottom; y += 9 * s)
                {
                    g.DrawLine(pen, c.Left, y, c.Right, y);
                    for (float x = c.Left + 5 * s; x < c.Right; x += 9 * s) g.FillRectangle(dot, x - 1.5f * s, y - 1.5f * s, 3 * s, 3 * s);
                }
                break;
            case "echo":     // rings spreading from the edge
                for (float rad = 9 * s; rad < c.Width + c.Height; rad += 8 * s) g.DrawEllipse(pen, c.Left - rad, mid - rad, rad * 2, rad * 2);
                break;
            case "fuzz":     // saw teeth
                for (float y = c.Top + 5 * s; y < c.Bottom + 4 * s; y += 8 * s)
                    g.DrawLines(pen, [.. Enumerable.Range(0, 16).Select(i => new PointF(c.Left + i * 4 * s, y - (i % 2) * 5 * s))]);
                break;
            case "wobble":   // slow waves
                for (float y = c.Top + 5 * s; y < c.Bottom + 4 * s; y += 9 * s)
                    g.DrawCurve(pen, [.. Enumerable.Range(0, 10).Select(i => new PointF(c.Left + i * 7 * s, y - (i % 2) * 5 * s))], 0.5f);
                break;
            case "phone":    // the holes of a mouthpiece
                for (int row = 0; c.Top + (3 + row * 6) * s < c.Bottom; row++)
                    for (float x = c.Left + (3 + row % 2 * 3) * s; x < c.Right; x += 6 * s) g.FillEllipse(dot, x - 1.4f * s, c.Top + (3 + row * 6) * s - 1.4f * s, 2.8f * s, 2.8f * s);
                break;
        }
        using var seam = new Pen(Themes.Alpha(hud ? paint : Color.Black, hud ? 0.8f : 0.35f), s);
        g.DrawLine(seam, c.Right - s / 2, c.Top, c.Right - s / 2, c.Bottom);
        g.Restore(saved);
    }

    void DrawBody(Graphics g, Node n, Rectangle r, bool dropTarget)
    {
        var t = theme; float s = S;
        var (top, bottom, _, _) = Coat(n);
        using var path = Rounded(r, Px(t.Radius));
        if (t.BoxLook == BoxLook.Hud)
        {
            using var glass = new SolidBrush(Themes.Alpha(top, n.Muted ? 0.3f : 0.6f));
            using var thin = new Pen(Themes.Alpha(t.Edge, n.Muted ? 0.3f : 0.75f), s);
            using var bracket = new Pen(n.Muted ? Themes.Alpha(t.Trim, 0.35f) : t.Trim, 2 * s);
            g.FillPath(glass, path); DrawCheek(g, n, r, path); g.DrawPath(thin, path);
            int k = Px(9);
            foreach (var (cx, cy, dx, dy) in new[] { (r.Left, r.Top, 1, 1), (r.Right, r.Top, -1, 1), (r.Left, r.Bottom, 1, -1), (r.Right, r.Bottom, -1, -1) })
            {
                g.DrawLine(bracket, cx, cy, cx + dx * k, cy);
                g.DrawLine(bracket, cx, cy, cx, cy + dy * k);
            }
        }
        else
        {
            var below = r; below.Offset(0, Px(3));
            using (var shadowPath = Rounded(below, Px(t.Radius)))
            using (var shadow = new SolidBrush(Color.FromArgb(lightBoard ? 55 : 90, 0, 0, 0))) g.FillPath(shadow, shadowPath);
            using (var fill = new LinearGradientBrush(Rectangle.Inflate(r, 1, 1), top, bottom, 90f)) g.FillPath(fill, path);
            DrawCheek(g, n, r, path);
            using (var edge = new Pen(t.Edge, (t.BoxLook == BoxLook.Amp ? 2.5f : 1f) * s)) g.DrawPath(edge, path);
            var inner = Rectangle.Inflate(r, -Px(4), -Px(4));
            if (t.BoxLook == BoxLook.Amp)
            {
                using var piping = new Pen(t.Trim, 1.5f * s);
                using var p2 = Rounded(inner, Math.Max(1, Px(t.Radius) - Px(2)));
                g.DrawPath(piping, p2);
            }
            else
            {
                // a line of light along the top edge and of shade along the bottom: the box reads as raised
                using var lightPen = new Pen(Color.FromArgb(55, 255, 255, 255), s);
                using var darkPen = new Pen(Color.FromArgb(70, 0, 0, 0), s);
                g.DrawLine(lightPen, r.Left + Px(t.Radius), r.Top + s, r.Right - Px(t.Radius), r.Top + s);
                g.DrawLine(darkPen, r.Left + Px(t.Radius), r.Bottom - s, r.Right - Px(t.Radius), r.Bottom - s);
            }
            if (t.Screws)
            {
                using var screw = new SolidBrush(Themes.Blend(t.Edge, Color.White, 0.45f));
                using var slot = new Pen(Color.FromArgb(170, 0, 0, 0), s);
                int inset = Px(t.BoxLook == BoxLook.Amp ? 10 : 7); float rad = 2.5f * s;
                foreach (var (x, y) in new[] { (r.Left + inset, r.Top + inset), (r.Right - inset, r.Bottom - inset), (r.Left + inset, r.Bottom - inset) })
                {
                    g.FillEllipse(screw, x - rad, y - rad, rad * 2, rad * 2);
                    g.DrawLine(slot, x - rad * 0.7f, y - rad * 0.7f, x + rad * 0.7f, y + rad * 0.7f);
                }
            }
        }
        if (dropTarget)
        {
            using var halo = new Pen(Themes.Alpha(t.Accent, 0.35f), 6 * s);
            using var ring = new Pen(t.Accent, 2 * s);
            g.DrawPath(halo, path); g.DrawPath(ring, path);
        }
    }

    static string Glyph(Node n) =>   // Segoe MDL2 Assets, the icon font every Windows 10 and 11 has
        n.Id.StartsWith("mic:") ? "\uE720"
        : n.Id == "system" ? "\uE7F4"
        : n.Id.StartsWith("app:") ? "\uECAA"
        : n.Id == "soundboard" ? "\uE8D6"
        : n.Id == "tone" ? "\uE9D9"
        : n.Id == "recorder" ? "\uE7C8"
        : n.Id.StartsWith("out:") ? (n.Title.Contains("phone", StringComparison.OrdinalIgnoreCase) ? "\uE7F6" : "\uE7F5")
        : "\uEC4F";

    /// <summary>The colour of a box's picture: the sound's own colour at full strength, whiter as it gets louder, grey when there is none.</summary>
    Color Ink(bool off, Sig sig, Color colour, float level) =>
        off || sig == Sig.None ? Themes.Blend(t_Well, Color.White, 0.45f) : Themes.Blend(colour, Color.White, 0.15f + 0.45f * level);
    Color t_Well => theme.Well;

    /// <summary>Each kind of pedal has a picture of what it does to the sound, drawn in lines so it stays sharp at any size.</summary>
    static void DrawPedalIcon(Graphics g, string kind, RectangleF q, Color ink)
    {
        float cx = q.X + q.Width / 2, cy = q.Y + q.Height / 2, u = q.Width / 22f;
        using var pen = new Pen(ink, 1.7f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var brush = new SolidBrush(ink);
        PointF P(float x, float y) => new(cx + x * u, cy + y * u);
        switch (kind)
        {
            case "volume":   // bars that grow
                for (int i = 0; i < 4; i++) g.FillRectangle(brush, cx + (-6 + i * 3.3f) * u, cy + (4 - i * 2.6f - 1.5f) * u, 2.2f * u, (i * 2.6f + 1.5f) * u);
                break;
            case "pitch":    // one arrow up, one down
                g.DrawLines(pen, [P(-5.5f, -1), P(-3, -4.5f), P(-0.5f, -1)]); g.DrawLine(pen, P(-3, -4.5f), P(-3, 4.5f));
                g.DrawLines(pen, [P(0.5f, 1), P(3, 4.5f), P(5.5f, 1)]); g.DrawLine(pen, P(3, 4.5f), P(3, -4.5f));
                break;
            case "robot":    // a square head with two eyes and an aerial
                g.DrawRectangle(pen, cx - 5 * u, cy - 3 * u, 10 * u, 8 * u);
                g.FillEllipse(brush, cx - 3.4f * u, cy - 0.6f * u, 2.2f * u, 2.2f * u); g.FillEllipse(brush, cx + 1.2f * u, cy - 0.6f * u, 2.2f * u, 2.2f * u);
                g.DrawLine(pen, P(0, -3), P(0, -5.5f)); g.FillEllipse(brush, cx - 1.1f * u, cy - 7 * u, 2.2f * u, 2.2f * u);
                break;
            case "echo":     // a sound and its repeats, each fainter
                for (int i = 0; i < 3; i++)
                {
                    using var fade = new Pen(Color.FromArgb(255 - i * 75, ink), 1.7f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    float rad = (3 + i * 3) * u;
                    g.DrawArc(fade, cx - 6 * u - rad, cy - rad, rad * 2, rad * 2, -50, 100);
                }
                break;
            case "fuzz":     // a wave with its tops cut flat
                g.DrawLines(pen, [P(-7, 0), P(-5.5f, -4), P(-2.5f, -4), P(-1, 0), P(1, 4), P(4, 4), P(5.5f, 0), P(7, 0)]);
                break;
            case "wobble":   // a wave
                g.DrawCurve(pen, [P(-7, 0), P(-5, -3.5f), P(-1.5f, 3.5f), P(1.5f, -3.5f), P(5, 3.5f), P(7, 0)], 0.5f);
                break;
            case "phone":    // a handset
                g.DrawArc(pen, cx - 6 * u, cy - 3 * u, 12 * u, 11 * u, 200, 140);
                g.FillEllipse(brush, cx - 7.6f * u, cy - 0.5f * u, 4.2f * u, 5 * u); g.FillEllipse(brush, cx + 3.4f * u, cy - 0.5f * u, 4.2f * u, 5 * u);
                break;
            default:
                g.DrawEllipse(pen, cx - 4 * u, cy - 4 * u, 8 * u, 8 * u);
                break;
        }
    }

    void DrawFace(Graphics g, Node n, Rectangle r)
    {
        var t = theme; float s = S;
        var (top, _, text, dim) = Coat(n);
        bool off = n.Muted;
        var sig = SigOf(n);
        Color colour = OnScreen(t.Signal(sig));
        float peak = n.Peak, level = MathF.Sqrt(Math.Min(1, peak));
        using var line = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

        // the medallion on the left: a knob on a pedal, a picture of the thing on every other box
        var k = KnobRect(r);
        PointF mid = new(k.Left + k.Width / 2f, k.Top + k.Height / 2f);
        if (n.KnobText != null)
        {
            float rad = k.Width / 2f - 2 * s;
            // The knob sits in a dark dish of its own, so its ring reads the same on every colour of cheek. (Choosing ring colours
            // against the cheek was tried first: the lit part and the track each stood out from the paint and not from each other.)
            using (var dish = new SolidBrush(Themes.Blend(t.Well, Cheek(n) ?? top, 0.12f)))
                g.FillEllipse(dish, mid.X - rad - 3.5f * s, mid.Y - rad - 3.5f * s, (rad + 3.5f * s) * 2, (rad + 3.5f * s) * 2);
            using var track = new Pen(t.Well, 3 * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var value = new Pen(off ? dim : t.Accent, 3 * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(track, mid.X - rad, mid.Y - rad, rad * 2, rad * 2, 135, 270);
            if (n.Value > 0.005f) g.DrawArc(value, mid.X - rad, mid.Y - rad, rad * 2, rad * 2, 135, 270 * n.Value);
            float cap = rad - 5 * s;
            using var body = new LinearGradientBrush(new RectangleF(mid.X - cap, mid.Y - cap, cap * 2, cap * 2 + 1), Themes.Blend(t.Knob, Color.White, 0.18f), Themes.Blend(t.Knob, Color.Black, 0.25f), 90f);
            using var rim = new Pen(Color.FromArgb(150, 0, 0, 0), s);
            g.FillEllipse(body, mid.X - cap, mid.Y - cap, cap * 2, cap * 2);
            g.DrawEllipse(rim, mid.X - cap, mid.Y - cap, cap * 2, cap * 2);
            double angle = (135 + 270 * n.Value) * Math.PI / 180;
            using var pointer = new Pen(Themes.Luminance(t.Knob) > 0.35 ? Color.FromArgb(20, 20, 20) : Color.White, 2 * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pointer, mid.X + (float)Math.Cos(angle) * cap * 0.35f, mid.Y + (float)Math.Sin(angle) * cap * 0.35f, mid.X + (float)Math.Cos(angle) * cap * 0.92f, mid.Y + (float)Math.Sin(angle) * cap * 0.92f);
        }
        else
        {
            float rad = 14 * s;
            using var well = new SolidBrush(t.Well);
            g.FillEllipse(well, mid.X - rad, mid.Y - rad, rad * 2, rad * 2);
            if (n is AppSource { ProcessName: { } app } && IconOf(app) is { } picture)
            {
                // an added app wears its own icon: he knows those at a glance. Faded when the box is muted.
                float side = 20 * s;
                using var fade = new System.Drawing.Imaging.ImageAttributes();
                fade.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = off ? 0.35f : 1f });
                var old = g.InterpolationMode; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(picture, new Rectangle((int)(mid.X - side / 2), (int)(mid.Y - side / 2), (int)side, (int)side), 0, 0, picture.Width, picture.Height, GraphicsUnit.Pixel, fade);
                g.InterpolationMode = old;
                // the ring still glows in the colour of the sound, brighter when louder, as on every other box
                using var glow = new Pen(Themes.Alpha(Ink(off, sig, colour, level), 0.55f + 0.45f * level), 1.5f * s);
                g.DrawEllipse(glow, mid.X - rad, mid.Y - rad, rad * 2, rad * 2);
            }
            else
            {
            // the picture lights up in the colour of the sound in the box, brighter when it is louder
            Color ink = Ink(off, sig, colour, level);
            using var inkBrush = new SolidBrush(ink);
            using var ring = new Pen(Themes.Alpha(ink, 0.55f + 0.45f * level), 1.5f * s);
            using var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawEllipse(ring, mid.X - rad, mid.Y - rad, rad * 2, rad * 2);
            g.DrawString(Glyph(n), iconFace, inkBrush, new RectangleF(mid.X - rad, mid.Y - rad + s, rad * 2, rad * 2), centre);
            }
        }

        using (var textBrush = new SolidBrush(text))
        using (var dimBrush = new SolidBrush(dim))
        using (var badBrush = new SolidBrush(Themes.Contrast(t.Bad, top) > 2 ? t.Bad : text))
        using (var warnBrush = new SolidBrush(Themes.Contrast(t.Warn, top) >= 3 ? t.Warn : t.Text))
        {
            bool pedal = n.KnobText != null;
            if (pedal)
            {
                // a pedal's own picture, in a small well beside its lamp
                var q = new RectangleF(r.Right - Px(62), r.Top + Px(5), Px(22), Px(22));
                Color ink = Ink(off, sig, colour, level);
                using var well = new SolidBrush(t.Well);
                using var ring = new Pen(Themes.Alpha(ink, 0.55f + 0.45f * level), 1.5f * s);
                g.FillEllipse(well, q); g.DrawEllipse(ring, q);
                DrawPedalIcon(g, n.Id.Split(':') is { Length: > 1 } id ? id[1] : "", q, ink);
            }
            var where = new RectangleF(r.Left + Px(56), r.Top + Px(7), r.Width - Px(56) - Px(pedal ? 66 : 36), titleFace.Height);
            g.DrawString(t.Caps ? n.Title.ToUpperInvariant() : n.Title, titleFace, textBrush, where, line);
            where.Y += titleFace.Height - s;
            where.Width = r.Width - Px(56) - Px(pedal ? 66 : 36);
            where.Height = face.Height;
            string? error = n.Error;
            string? offText = !off ? null : n.HasIn && n.HasOut ? "off: passes through" : "muted";
            string? stuck = n == knobNode ? null : DeadEnd(n);   // while its knob is being turned, the number matters more
            g.DrawString(error ?? offText ?? stuck ?? n.KnobText ?? Plain(n) ?? n.Sub, face, error != null ? badBrush : off || stuck != null ? warnBrush : dimBrush, where, line);
        }

        // the little screen: the wave that is inside the box right now
        var screen = Screen(r);
        using (var well = new SolidBrush(t.Well))
        using (var glass = Rounded(screen, Px(3))) g.FillPath(well, glass);
        var block = n.HasOut ? n.Out : n.In;
        var pts = new PointF[48];
        float half = screen.Height / 2f - s, gain = 3f;
        for (int i = 0; i < pts.Length; i++)
        {
            float v = off && !(n.HasIn && n.HasOut) ? 0 : Math.Clamp(block[i * (Engine.BlockFrames / pts.Length) * 2] * gain, -1, 1);
            pts[i] = new PointF(screen.Left + 3 * s + i * (screen.Width - 6 * s) / (pts.Length - 1), screen.Top + screen.Height / 2f - v * half);
        }
        Color trace = peak > 1 ? t.Bad : sig == Sig.None ? Themes.Blend(t.Well, Color.White, 0.25f) : colour;
        if (t.Glow > 0.5f && peak > 0.003f)
        {
            using var halo = new Pen(Themes.Alpha(trace, 0.25f), 3.5f * s) { LineJoin = LineJoin.Round };
            g.DrawLines(halo, pts);
        }
        using (var pen = new Pen(trace, 1.3f * s) { LineJoin = LineJoin.Round }) g.DrawLines(pen, pts);

        // the level ladder down the right side: five lights, the fourth amber, the top one red for "too loud"
        {
            float x = r.Right - Px(28), wide = Px(9), topY = r.Top + Px(28), bottomY = r.Bottom - Px(7), gapY = 1.6f * s;
            float tall = (bottomY - topY - gapY * 4) / 5;
            float shown = off && !(n.HasIn && n.HasOut) ? 0 : level;
            for (int i = 0; i < 5; i++)
            {
                bool on = peak > 1 || shown * 5 >= i + 0.5f;
                Color paint = i == 4 ? t.Bad : i == 3 ? t.Warn : sig == Sig.None ? t.Lamp : colour;
                var seg = new RectangleF(x, bottomY - (i + 1) * tall - i * gapY, wide, tall);
                if (on && t.Glow > 0.3f) using (var halo = new SolidBrush(Themes.Alpha(paint, 0.25f * t.Glow))) g.FillRectangle(halo, RectangleF.Inflate(seg, 2 * s, 1.2f * s));
                using var fill = new SolidBrush(on ? OnScreen(paint) : t.Well);
                g.FillRectangle(fill, seg);
            }
        }

        // the lamp: the on/off switch. Lit when on, and it breathes with the sound.
        var sw = Switch(r);
        if (off)
        {
            using var dark = new SolidBrush(t.Well);
            using var rim = new Pen(Themes.Alpha(t.Edge, 0.9f), s);
            g.FillEllipse(dark, sw); g.DrawEllipse(rim, sw);
        }
        else
        {
            float spread = (3 + 5 * level) * s;
            using var halo = new SolidBrush(Themes.Alpha(t.Lamp, (0.14f + 0.3f * level) * Math.Max(0.4f, t.Glow)));
            using var lamp = new SolidBrush(t.Lamp);
            using var shine = new SolidBrush(Color.FromArgb(170, 255, 255, 255));
            g.FillEllipse(halo, sw.Left - spread, sw.Top - spread, sw.Width + spread * 2, sw.Height + spread * 2);
            g.FillEllipse(lamp, sw);
            g.FillEllipse(shine, sw.Left + sw.Width * 0.22f, sw.Top + sw.Height * 0.18f, sw.Width * 0.3f, sw.Height * 0.3f);
        }
    }

    /// <summary>Along the bottom: what each colour means, then one line of how-to (or what went wrong).</summary>
    void DrawLegend(Graphics g, bool empty)
    {
        var t = theme; float s = S;
        float y = canvas.Height - face.Height - Px(9), x = Px(22);
        using (var band = new SolidBrush(Themes.Alpha(t.Back2, boardTall > canvas.Height ? 0.97f : 0.85f))) g.FillRectangle(band, 0, y - Px(6), canvas.Width, canvas.Height - y + Px(6));
        using var ink = new SolidBrush(t.Heading);
        foreach (var (name, kind) in new[] { ("voice", Sig.Voice), ("sound effects", Sig.Sounds), ("apps and PC sound", Sig.Apps), ("test tone", Sig.Tone), ("a mix", Sig.Voice | Sig.Sounds) })
        {
            using var dot = new SolidBrush(t.Signal(kind));
            using var rim = new Pen(Themes.Alpha(t.Heading, 0.5f), s);
            float d = 9 * s, top = y + (face.Height - d) / 2;
            g.FillEllipse(dot, x, top, d, d); g.DrawEllipse(rim, x, top, d, d);
            x += d + 5 * s;
            g.DrawString(name, face, ink, x, y);
            x += g.MeasureString(name, face).Width + 12 * s;
        }
        // The strip had no room for warnings: they were cut off after one letter. They go here, where a line is free.
        string? unsaved = Board.SaveError ?? drawError ?? (hint.Text.Trim() is { Length: > 0 } warning ? warning : null);
        string help = unsaved ?? (empty
            ? "No cables yet. Drag from the round jack on a box's right edge to another box.  F1: help."
            : boardTall > canvas.Height ? "More boxes above or below: turn the mouse wheel.  New cable: drag from a round jack.  F1: help."
            : "New cable: drag from a round jack to another box.  Lamp: on or off.  Right-click: more.  F1: help.");
        using var helpBrush = new SolidBrush(unsaved != null && Themes.Contrast(t.Bad, t.Back2) >= 3 ? t.Bad : t.Heading);
        using var right = new StringFormat { Alignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(help, face, helpBrush, new RectangleF(x, y, Math.Max(10, canvas.Width - x - Px(22)), face.Height), right);
    }

    static GraphicsPath Rounded(Rectangle r, int d)
    {
        var p = new GraphicsPath();
        if (d < 1) { p.AddRectangle(r); return p; }
        p.AddArc(r.Left, r.Top, d * 2, d * 2, 180, 90);
        p.AddArc(r.Right - d * 2, r.Top, d * 2, d * 2, 270, 90);
        p.AddArc(r.Right - d * 2, r.Bottom - d * 2, d * 2, d * 2, 0, 90);
        p.AddArc(r.Left, r.Bottom - d * 2, d * 2, d * 2, 90, 90);
        p.CloseFigure();
        return p;
    }
}
