using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace WinUtilSwitchboard;

sealed class Canvas : Panel
{
    public Canvas() { DoubleBuffered = true; ResizeRedraw = true; }
}

/// <summary>The board: sources on the left, pedals in the middle, outputs on the right, cables dragged between jacks.</summary>
sealed class MainForm : Form
{
    Board board = new(Board.DefaultDir, live: true);
    readonly Canvas canvas = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(24, 26, 31) };
    readonly FlowLayoutPanel pads = new() { Dock = DockStyle.Bottom, AutoScroll = true, Padding = new Padding(8) };
    readonly FlowLayoutPanel bar = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
    readonly Label hint = new() { AutoSize = true, Margin = new Padding(12, 8, 0, 0) };
    readonly Dictionary<Node, Rectangle> rects = [];
    readonly System.Windows.Forms.Timer meters = new() { Interval = 50 };
    Node? dragFrom, knobNode;
    Point mouse;

    static readonly Color[] CableColors =
    [
        Color.FromArgb(235, 87, 87), Color.FromArgb(242, 201, 76), Color.FromArgb(111, 207, 151),
        Color.FromArgb(86, 204, 242), Color.FromArgb(187, 134, 252), Color.FromArgb(242, 153, 74),
    ];

    float S => DeviceDpi / 96f;
    int Px(float v) => (int)(v * S);

    public MainForm()
    {
        Text = "Switchboard";
        ClientSize = new Size(Px(1100), Px(720));
        MinimumSize = new Size(Px(820), Px(520));
        StartPosition = FormStartPosition.CenterScreen;
        pads.Height = Px(64);

        bar.Controls.Add(BarButton("+ App...", ShowAppMenu));
        bar.Controls.Add(BarButton("Rescan", _ => Rebuild()));
        bar.Controls.Add(BarButton("Sounds folder", _ => Process.Start("explorer.exe", board.SoundsDir)));
        bar.Controls.Add(hint);
        Controls.Add(canvas);   // added first so it takes the space the docked bars leave
        Controls.Add(pads);
        Controls.Add(bar);

        canvas.Paint += (_, e) => Draw(e.Graphics);
        canvas.MouseDown += OnDown;
        canvas.MouseMove += OnMove;
        canvas.MouseUp += OnUp;
        meters.Tick += (_, _) => canvas.Invalidate();
        meters.Start();
        FormClosed += (_, _) => board.Dispose();
        BuildPads();
    }

    static Button BarButton(string text, Action<Button> click)
    {
        var b = new Button { Text = text, AutoSize = true };
        b.Click += (_, _) => click(b);
        return b;
    }

    /// <summary>Reads the devices and the sounds folder again (after plugging in a headset, or adding a sound file).</summary>
    void Rebuild()
    {
        board.Dispose();
        board = new Board(Board.DefaultDir, live: true);
        BuildPads();
        canvas.Invalidate();
    }

    void BuildPads()
    {
        pads.Controls.Clear();
        for (int i = 0; i < board.Sounds.Length; i++)
        {
            int index = i;
            string name = Path.GetFileNameWithoutExtension(board.Sounds[i]);
            var b = new Button { Text = name, AutoSize = true, MinimumSize = new Size(Px(110), Px(40)) };
            b.Click += (_, _) => board.Play(index);
            pads.Controls.Add(b);
        }
        bool cable = board.Engine.Nodes.Any(n => !n.HasOut && n.Title.Contains("cable", StringComparison.OrdinalIgnoreCase));
        hint.Text = "Drag from the jack on a box's right edge onto another box. Pull a plug off a left jack to move or remove it. "
            + "Ctrl+Alt+1..9 plays the first nine sounds."
            + (cable ? "" : "   No virtual cable found: see the README to send sound into a game's microphone.");
    }

    // ---- sound effect hotkeys: Ctrl+Alt+1..9, so a sound can be fired from inside a game ----

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        for (int i = 0; i < 9; i++) RegisterHotKey(Handle, i, 0x1 | 0x2, (uint)Keys.D1 + (uint)i);   // Alt | Ctrl
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312) board.Play((int)m.WParam);   // WM_HOTKEY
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
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    // ---- layout ----

    static int Column(Node n) => !n.HasIn ? 0 : !n.HasOut ? 2 : 1;

    void LayoutNodes()
    {
        rects.Clear();
        int w = Px(250), gap = Px(10), top = Px(36);
        int[] x = [Px(20), (canvas.Width - w) / 2, canvas.Width - w - Px(20)];
        int[] y = [top, top, top];
        foreach (var n in board.Engine.Nodes)
        {
            int c = Column(n), h = Px(n.KnobText != null ? 74 : 52);
            rects[n] = new Rectangle(x[c], y[c], w, h);
            y[c] += h + gap;
        }
    }

    static Point OutJack(Rectangle r) => new(r.Right, r.Top + r.Height / 2);
    static Point InJack(Rectangle r) => new(r.Left, r.Top + r.Height / 2);
    Rectangle Slider(Rectangle r) => new(r.Left + Px(16), r.Top + Px(44), r.Width - Px(32), Px(12));
    bool Near(Point a, Point b) => Math.Abs(a.X - b.X) < Px(16) && Math.Abs(a.Y - b.Y) < Px(16);

    // ---- drawing ----

    void Draw(Graphics g)
    {
        LayoutNodes();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = S;
        var cables = board.Engine.Cables;

        using var head = new SolidBrush(Color.FromArgb(120, 128, 140));
        using var box = new SolidBrush(Color.FromArgb(44, 48, 58));
        using var edge = new Pen(Color.FromArgb(80, 86, 100), s);
        using var grey = new SolidBrush(Color.FromArgb(150, 156, 168));
        using var bad = new SolidBrush(Color.FromArgb(255, 120, 110));
        using var meter = new SolidBrush(Color.FromArgb(111, 207, 151));
        using var track = new SolidBrush(Color.FromArgb(28, 30, 36));
        using var knob = new SolidBrush(Color.FromArgb(86, 204, 242));
        using var line = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

        string[] heads = ["SOURCES", "PEDALS", "OUTPUTS"];
        int w = Px(250);
        int[] hx = [Px(20), (canvas.Width - w) / 2, canvas.Width - w - Px(20)];
        for (int i = 0; i < 3; i++) g.DrawString(heads[i], Font, head, hx[i], Px(12));

        foreach (var (n, r) in rects)
        {
            using (var path = Rounded(r, Px(8))) { g.FillPath(box, path); g.DrawPath(edge, path); }
            var text = new RectangleF(r.Left + Px(16), r.Top + Px(6), r.Width - Px(32), Font.Height);
            g.DrawString(n.Title, Font, Brushes.White, text, line);
            text.Y += Font.Height;
            string? error = n.Error;
            g.DrawString(error ?? n.KnobText ?? n.Sub, Font, error != null ? bad : grey, text, line);
            if (n.KnobText != null)
            {
                var sl = Slider(r);
                g.FillRectangle(track, sl);
                g.FillRectangle(knob, sl.Left, sl.Top, (int)(sl.Width * n.Value), sl.Height);
            }
            float level = Math.Min(1, MathF.Sqrt(n.Peak));   // square root: quiet sound still shows
            g.FillRectangle(meter, r.Left + Px(16), r.Bottom - Px(8), (r.Width - Px(32)) * level, Px(3));
        }

        for (int i = 0; i < cables.Length; i++)
            if (rects.TryGetValue(cables[i].From, out var a) && rects.TryGetValue(cables[i].To, out var b))
                DrawCable(g, OutJack(a), InJack(b), CableColors[i % CableColors.Length]);
        if (dragFrom != null && rects.TryGetValue(dragFrom, out var from))
            DrawCable(g, OutJack(from), mouse, Color.White);

        using var hole = new SolidBrush(Color.FromArgb(12, 12, 14));
        using var ring = new Pen(Color.FromArgb(190, 196, 208), 2 * s);
        foreach (var (n, r) in rects)
        {
            if (n.HasIn) Jack(InJack(r));
            if (n.HasOut) Jack(OutJack(r));
        }
        void Jack(Point p)
        {
            int rad = Px(7);
            g.FillEllipse(hole, p.X - rad, p.Y - rad, rad * 2, rad * 2);
            g.DrawEllipse(ring, p.X - rad, p.Y - rad, rad * 2, rad * 2);
        }
    }

    void DrawCable(Graphics g, Point a, Point b, Color color)
    {
        float bend = Math.Max(Px(60), Math.Abs(b.X - a.X) / 2f), sag = Px(40);
        using var shadow = new Pen(Color.FromArgb(90, 0, 0, 0), 7 * S) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var pen = new Pen(color, 4 * S) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        PointF c1 = new(a.X + bend, a.Y + sag), c2 = new(b.X - bend, b.Y + sag);
        g.DrawBezier(shadow, a, c1, c2, b);
        g.DrawBezier(pen, a, c1, c2, b);
    }

    static GraphicsPath Rounded(Rectangle r, int d)
    {
        var p = new GraphicsPath();
        p.AddArc(r.Left, r.Top, d * 2, d * 2, 180, 90);
        p.AddArc(r.Right - d * 2, r.Top, d * 2, d * 2, 270, 90);
        p.AddArc(r.Right - d * 2, r.Bottom - d * 2, d * 2, d * 2, 0, 90);
        p.AddArc(r.Left, r.Bottom - d * 2, d * 2, d * 2, 90, 90);
        p.CloseFigure();
        return p;
    }

    // ---- mouse: drag cables, turn knobs, right-click for the box menu ----

    void OnDown(object? sender, MouseEventArgs e)
    {
        mouse = e.Location;
        if (e.Button == MouseButtons.Right)
        {
            var hit = rects.FirstOrDefault(p => p.Value.Contains(e.Location)).Key;
            if (hit != null) ShowNodeMenu(hit, e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        foreach (var (n, r) in rects)
        {
            if (n.HasOut && Near(e.Location, OutJack(r))) { dragFrom = n; return; }
            if (n.HasIn && Near(e.Location, InJack(r)))
            {
                // Pulling the plug: the newest cable into this jack comes off and follows the mouse.
                var c = board.Engine.Cables.LastOrDefault(c => c.To == n);
                if (c != null) { board.Disconnect(c); dragFrom = c.From; }
                return;
            }
            if (n.KnobText != null && Rectangle.Inflate(Slider(r), 0, Px(6)).Contains(e.Location)) { knobNode = n; TurnKnob(e.X); return; }
        }
    }

    void OnMove(object? sender, MouseEventArgs e)
    {
        mouse = e.Location;
        if (knobNode != null) TurnKnob(e.X);
        if (dragFrom != null) canvas.Invalidate();
    }

    void OnUp(object? sender, MouseEventArgs e)
    {
        if (dragFrom != null)
        {
            var target = rects.FirstOrDefault(p => p.Key.HasIn && Rectangle.Inflate(p.Value, Px(16), 0).Contains(e.Location)).Key;
            if (target != null) board.Connect(dragFrom, target);
            dragFrom = null;
        }
        if (knobNode != null) { board.SaveKnobs(); knobNode = null; }
        canvas.Invalidate();
    }

    void TurnKnob(int x)
    {
        var sl = Slider(rects[knobNode!]);
        knobNode!.Value = Math.Clamp((x - sl.Left) / (float)sl.Width, 0, 1);
    }

    void ShowNodeMenu(Node n, Point at)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Unplug every cable", null, (_, _) =>
        {
            foreach (var c in board.Engine.Cables.Where(c => c.From == n || c.To == n)) board.Disconnect(c);
        });
        if (n is AppSource { ProcessName: not null }) menu.Items.Add("Remove this app", null, (_, _) => board.RemoveApp(n));
        menu.Show(canvas, at);
    }
}
