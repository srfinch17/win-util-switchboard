using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace WinUtilSwitchboard;

/// <summary>The current theme, shared by the two strips and everything on them.</summary>
static class Skin
{
    public static Theme Theme = Themes.BuiltIn[0];

    /// <summary>The app's own picture, in every size Windows asks for: title bars, the taskbar, the tray.</summary>
    public static readonly Icon AppIcon = new(typeof(Skin).Assembly.GetManifestResourceStream("app.ico")!);

    public static GraphicsPath Rounded(RectangleF r, float d)
    {
        var p = new GraphicsPath();
        d = Math.Max(0.5f, Math.Min(d, Math.Min(r.Width, r.Height) / 2));
        p.AddArc(r.Left, r.Top, d * 2, d * 2, 180, 90);
        p.AddArc(r.Right - d * 2, r.Top, d * 2, d * 2, 270, 90);
        p.AddArc(r.Right - d * 2, r.Bottom - d * 2, d * 2, d * 2, 0, 90);
        p.AddArc(r.Left, r.Bottom - d * 2, d * 2, d * 2, 90, 90);
        p.CloseFigure();
        return p;
    }

    /// <summary>A colour to draw on the dark wells: lightened when it would not stand out there.</summary>
    public static Color OnWell(Color c) => Themes.Contrast(c, Theme.Well) >= 3 ? c : Themes.Blend(c, Color.White, 0.55f);

    /// <summary>A keyboard key, drawn as a little keycap. Returns its width.</summary>
    public static float Keycap(Graphics g, string key, Font font, float x, float midY, float s)
    {
        var t = Theme;
        float w = g.MeasureString(key, font).Width + 6 * s, h = font.Height + 3 * s;
        var r = new RectangleF(x, midY - h / 2, w, h);
        using var path = Rounded(r, 3 * s);
        using var under = Rounded(new RectangleF(r.X, r.Y + 2 * s, r.Width, r.Height), 3 * s);
        using (var shadow = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) g.FillPath(shadow, under);
        using (var cap = new SolidBrush(t.Well)) g.FillPath(cap, path);
        using (var edge = new Pen(Themes.Alpha(t.BarText, 0.45f), s)) g.DrawPath(edge, path);
        Color ink = Themes.Contrast(t.BarText, t.Well) >= 4.5 ? t.BarText : Color.FromArgb(235, 235, 235);
        using var brush = new SolidBrush(ink);
        using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(key, font, brush, r, mid);
        return w;
    }
}

/// <summary>
/// One of the two strips, drawn as a faceplate: a bevelled plate with a screw in each corner. The top one carries the
/// nameplate on the left and the hotkeys as keycaps on the right; the controls sit between.
/// </summary>
sealed class Strip : FlowLayoutPanel
{
    public string? Nameplate;
    public (string Key, string Does)[] Keys = [];
    public Font? HeadFont;
    public bool Plain;   // no bevel and no screws: the pads' own area, which scrolls

    public Strip() { DoubleBuffered = true; ResizeRedraw = true; WrapContents = false; }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var t = Skin.Theme; var g = e.Graphics; float s = DeviceDpi / 96f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        g.Clear(t.Bar);
        if (Plain) return;
        bool light = Themes.Luminance(t.Bar) > 0.3;
        // bevel: a line of light on the upper edge, of shade on the lower
        using (var hi = new Pen(Color.FromArgb(light ? 90 : 38, 255, 255, 255), s)) g.DrawLine(hi, 0, s / 2, Width, s / 2);
        using (var lo = new Pen(Color.FromArgb(130, 0, 0, 0), 2 * s)) g.DrawLine(lo, 0, Height - s, Width, Height - s);
        using (var lo2 = new Pen(Color.FromArgb(60, 0, 0, 0), s)) g.DrawLine(lo2, 0, 0, Width, 0);

        using var screw = new SolidBrush(Themes.Blend(t.Bar, light ? Color.Black : Color.White, 0.35f));
        using var slot = new Pen(Color.FromArgb(170, 0, 0, 0), s);
        float rad = 3 * s, inset = 9 * s;
        foreach (var (x, y, tilt) in new[] { (inset, inset, 1f), (Width - inset, inset, -1f), (inset, Height - inset, -1f), (Width - inset, Height - inset, 1f) })
        {
            g.FillEllipse(screw, x - rad, y - rad, rad * 2, rad * 2);
            g.DrawLine(slot, x - rad * 0.7f, y - rad * 0.7f * tilt, x + rad * 0.7f, y + rad * 0.7f * tilt);
        }

        if (Nameplate != null && HeadFont != null)
        {
            // the badge an amp wears: a dark plate, a thin line around it, the name in the theme's heading face
            using var big = new Font(HeadFont.FontFamily, HeadFont.Size * 1.25f, FontStyle.Bold);
            string name = t.Caps ? Nameplate.ToUpperInvariant() : Nameplate;
            float w = g.MeasureString(name, big).Width + 22 * s, h = Math.Min(Height - 14 * s, big.Height + 10 * s);
            var plate = new RectangleF(22 * s, (Height - h) / 2, w, h);
            using var path = Skin.Rounded(plate, 4 * s);
            using (var fill = new LinearGradientBrush(RectangleF.Inflate(plate, 1, 1), Themes.Blend(t.Well, Color.White, 0.10f), t.Well, 90f)) g.FillPath(fill, path);
            using (var line = new Pen(Skin.OnWell(t.Accent), 1.4f * s)) g.DrawPath(line, path);
            using var ink = new SolidBrush(Skin.OnWell(t.Accent));
            using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(name, big, ink, plate, mid);
        }

        if (Keys.Length > 0)
        {
            // right-aligned, and only as many as fit beside the last control
            float free = Controls.Count == 0 ? 0 : Controls.Cast<Control>().Where(c => c.Visible).Max(c => c.Right) + 14 * s;
            using var small = new Font(Font.FontFamily, Font.Size * 0.88f);
            using var ink = new SolidBrush(t.BarText);
            float x = Width - 24 * s, midY = Height / 2f;
            foreach (var (key, does) in Keys.Reverse())
            {
                float wDoes = g.MeasureString(does, small).Width, wKey = g.MeasureString(key, small).Width + 6 * s, need = wDoes + wKey + 14 * s;
                if (x - need < free) break;
                x -= wDoes;
                g.DrawString(does, small, ink, x, midY - small.Height / 2f);
                x -= wKey + 3 * s;
                Skin.Keycap(g, key, small, x, midY, s);
                x -= 12 * s;
            }
        }
    }
}

enum Kind { Tool, Pad, AddPad }

/// <summary>
/// A control on a strip. A Tool is a raised key with its picture in a round well. A Pad is a drum pad: a picture of
/// its sound on a dark screen, the sound's name, its key, and a glow in the sound-effects colour while it plays.
/// </summary>
sealed class SkinButton : Button
{
    public Kind Kind;
    public string Glyph = "";     // Segoe MDL2 Assets picture on a Tool
    public string? Icon;          // a Pad: one emoji
    public float[]? Wave;         // a Pad with no picture: the shape of its sound, 0 to 1
    public string Keys = "";      // "Ctrl+Alt+1" under a pad's name
    public bool KeyTaken;         // another program has that key: said in the warning colour
    public bool DropHere;         // a pad being dragged would land here
    public Color? Lamp;           // a Tool with a lamp in place of its picture (the microphones key)
    public float Level;           // a Pad: how loud its sound is right now, 0 to 1
    bool over, down;
    bool lit;
    public void SetLit(bool on) { if (lit != on) { lit = on; Invalidate(); } }

    public SkinButton() => SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

    protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { over = down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

    float S => DeviceDpi / 96f;

    /// <summary>The corner of a pad that opens its menu with a plain click, for people who never right-click.</summary>
    public Rectangle MenuCorner => new(Width - (int)(36 * S), 0, (int)(36 * S), (int)(30 * S));

    public override Size GetPreferredSize(Size proposed)
    {
        if (Kind != Kind.Tool) return new Size((int)(138 * S), (int)(104 * S));
        string shown = Skin.Theme.Caps ? Text.ToUpperInvariant() : Text;
        return new Size(TextRenderer.MeasureText(shown, Font).Width + (int)(52 * S), (int)(38 * S));
    }

    static readonly Font emoji = new("Segoe UI Emoji", 21f), icons = new("Segoe MDL2 Assets", 9.5f), plus = new("Segoe MDL2 Assets", 17f);

    protected override void OnPaint(PaintEventArgs e)
    {
        var t = Skin.Theme; var g = e.Graphics; float s = S;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        g.Clear(t.Bar);
        bool pad = Kind != Kind.Tool;
        Color accent = Kind == Kind.Pad ? t.Sounds : Lamp ?? t.Accent;
        bool glow = Kind == Kind.Pad && (lit || down);
        Color face = t.Button;
        if (glow) face = Themes.Blend(face, accent, 0.22f + 0.25f * Level);
        else if (down) face = Themes.Blend(face, Color.Black, 0.2f);
        else if (over) face = Themes.Blend(face, Themes.Luminance(face) > 0.4 ? Color.Black : Color.White, 0.09f);

        var r = new RectangleF(2 * s, 2 * s + (down ? 1.5f * s : 0), Width - 4 * s, Height - 7 * s);
        float round = (pad ? 9 : 7) * s;
        using var path = Skin.Rounded(r, round);
        using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var text = new SolidBrush(t.ButtonText);
        using var line = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        string shown = t.Caps ? Text.ToUpperInvariant() : Text;

        if (Kind == Kind.AddPad)
        {
            // not a pad yet: an empty place, drawn as a dashed outline
            using var dash = new Pen(Themes.Alpha(t.BarText, over ? 0.9f : 0.5f), 1.5f * s) { DashPattern = [4, 3] };
            if (over || down) using (var fill = new SolidBrush(Themes.Alpha(t.Button, 0.6f))) g.FillPath(fill, path);
            g.DrawPath(dash, path);
            using var ink = new SolidBrush(Themes.Alpha(t.BarText, over ? 1f : 0.75f));
            g.DrawString("\uE710", plus, ink, new RectangleF(r.X, r.Y, r.Width, r.Height - 22 * s), mid);
            g.DrawString(shown, Font, ink, new RectangleF(r.X, r.Bottom - 34 * s, r.Width, 24 * s), mid);
            return;
        }

        if (glow)
            for (int i = 3; i >= 1; i--)
                using (var halo = new Pen(Themes.Alpha(accent, (0.10f + 0.12f * Level) * Math.Max(0.5f, t.Glow)), i * 2.5f * s))
                using (var around = Skin.Rounded(r, round)) g.DrawPath(halo, around);
        using (var under = Skin.Rounded(new RectangleF(r.X, r.Y + (down ? 1.5f : 3.5f) * s, r.Width, r.Height), round))
        using (var dark = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.FillPath(dark, under);
        using (var fill = new LinearGradientBrush(RectangleF.Inflate(r, 1, 1), Themes.Blend(face, Color.White, 0.12f), Themes.Blend(face, Color.Black, 0.16f), 90f)) g.FillPath(fill, path);
        using (var edge = new Pen(glow || DropHere ? accent : Themes.Blend(t.Button, t.ButtonText, Focused ? 0.7f : 0.35f), (glow ? 1.6f : DropHere ? 3f : 1f) * s)) g.DrawPath(edge, path);
        using (var shine = new Pen(Color.FromArgb(55, 255, 255, 255), s)) g.DrawLine(shine, r.Left + round, r.Top + 1.2f * s, r.Right - round, r.Top + 1.2f * s);

        Color ink0 = Skin.OnWell(accent);
        using var inkBrush = new SolidBrush(glow ? Themes.Blend(ink0, Color.White, 0.4f) : ink0);
        if (pad)
        {
            // the screen: a picture of the sound, or the shape of its wave when its name gave no picture
            var screen = new RectangleF(r.Left + 7 * s, r.Top + 7 * s, r.Width - 14 * s, 48 * s);
            using (var glass = Skin.Rounded(screen, 5 * s))
            using (var hole = new SolidBrush(t.Well)) g.FillPath(hole, glass);
            if (Icon != null) g.DrawString(Icon, emoji, inkBrush, new RectangleF(screen.X, screen.Y + 2 * s, screen.Width, screen.Height), mid);
            else if (Wave is { Length: > 0 } wave)
            {
                float step = (screen.Width - 24 * s) / wave.Length, cy = screen.Top + screen.Height / 2;
                using var bar = new Pen(inkBrush.Color, Math.Max(1.5f * s, step * 0.55f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                for (int i = 0; i < wave.Length; i++)
                {
                    float x = screen.Left + 12 * s + (i + 0.5f) * step, h = Math.Max(1.5f * s, wave[i] * (screen.Height / 2 - 8 * s));
                    g.DrawLine(bar, x, cy - h, x, cy + h);
                }
            }
            else g.DrawString("\uE8D6", plus, inkBrush, screen, mid);   // not read yet: a note
            if (over)
            {
                // three dots in the corner: the menu, for a plain click
                using var dots = new SolidBrush(Themes.Alpha(Color.White, 0.8f));
                for (int i = 0; i < 3; i++) g.FillEllipse(dots, screen.Right - (19 - i * 6) * s, screen.Top + 6 * s, 3.2f * s, 3.2f * s);
            }
            using var bold = new Font(Font, FontStyle.Bold);
            using var small = new Font(Font.FontFamily, Font.Size * 0.8f);
            using var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            Color quiet = KeyTaken && Themes.Contrast(t.Warn, face) >= 3 ? t.Warn : Themes.Blend(t.ButtonText, t.Button, 0.35f);
            using var dim = new SolidBrush(quiet);
            float top = screen.Bottom + 2 * s, left = r.Left + 5 * s, wide = r.Width - 10 * s;
            bool keyed = Keys.Length > 0;
            g.DrawString(shown, bold, text, new RectangleF(left, top + (keyed ? 0 : 7 * s), wide, bold.Height + 2 * s), centre);
            if (keyed) g.DrawString(Keys, small, dim, new RectangleF(left, top + bold.Height + s, wide, small.Height + s), centre);
            return;
        }

        // the round well on the left: a picture or a lamp
        float d = 24 * s, wy = r.Top + r.Height / 2;
        var well = new RectangleF(r.Left + 7 * s, wy - d / 2, d, d);
        using (var hole = new SolidBrush(t.Well)) g.FillEllipse(hole, well);
        if (Lamp is { } lamp)
        {
            var bulb = RectangleF.Inflate(well, -6 * s, -6 * s);
            using (var halo = new SolidBrush(Themes.Alpha(lamp, 0.35f))) g.FillEllipse(halo, RectangleF.Inflate(bulb, 3.5f * s, 3.5f * s));
            using (var on = new SolidBrush(lamp)) g.FillEllipse(on, bulb);
            using (var spark = new SolidBrush(Color.FromArgb(170, 255, 255, 255))) g.FillEllipse(spark, bulb.X + bulb.Width * 0.2f, bulb.Y + bulb.Height * 0.16f, bulb.Width * 0.32f, bulb.Height * 0.32f);
        }
        else g.DrawString(Glyph, icons, inkBrush, new RectangleF(well.X, well.Y + s, d, d), mid);
        float from = well.Right + 6 * s;
        g.DrawString(shown, Font, text, new RectangleF(from, r.Top, r.Right - from - 6 * s, r.Height), line);
    }
}

/// <summary>A small slider on a strip: how loud the pads are.</summary>
sealed class Fader : Control
{
    public float Value = 1;
    public event Action? Moved, Released;

    public Fader() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); Cursor = Cursors.Hand; }

    float S => DeviceDpi / 96f;
    float Left0 => 36 * S;
    float Right0 => Width - 12 * S;

    void Take(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        Value = Math.Clamp((e.X - Left0) / Math.Max(1, Right0 - Left0), 0, 1);
        Invalidate(); Moved?.Invoke();
    }
    protected override void OnMouseDown(MouseEventArgs e) { Take(e); base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { Take(e); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Released?.Invoke(); base.OnMouseUp(e); }

    static readonly Font icons = new("Segoe MDL2 Assets", 11f);

    protected override void OnPaint(PaintEventArgs e)
    {
        var t = Skin.Theme; var g = e.Graphics; float s = S, y = Height / 2f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        g.Clear(t.Bar);
        using var ink = new SolidBrush(t.BarText);
        using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(Value < 0.01f ? "\uE74F" : "\uE767", icons, ink, new RectangleF(4 * s, 0, 28 * s, Height), mid);   // a speaker, crossed out at nothing
        float x = Left0 + (Right0 - Left0) * Value;
        using (var track = new Pen(t.Well, 5 * s) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(track, Left0, y, Right0, y);
        using (var rim = new Pen(Themes.Alpha(t.BarText, 0.35f), s)) g.DrawLine(rim, Left0, y + 3 * s, Right0, y + 3 * s);
        if (Value > 0.01f) using (var fill = new Pen(Skin.OnWell(t.Sounds), 5 * s) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(fill, Left0, y, x, y);
        using var knob = new SolidBrush(t.ButtonText);
        using var edge = new Pen(Color.FromArgb(150, 0, 0, 0), s);
        g.FillEllipse(knob, x - 7 * s, y - 7 * s, 14 * s, 14 * s); g.DrawEllipse(edge, x - 7 * s, y - 7 * s, 14 * s, 14 * s);
    }
}

/// <summary>The line between the board and the soundboard: drag it to give one of them more room.</summary>
sealed class Divider : Splitter
{
    public Divider() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); Cursor = Cursors.HSplit; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var t = Skin.Theme; var g = e.Graphics; float s = DeviceDpi / 96f;
        g.Clear(Themes.Blend(t.Bar, Color.Black, 0.35f));
        using var grip = new SolidBrush(Themes.Alpha(t.BarText, 0.7f));
        for (int i = -2; i <= 2; i++) g.FillEllipse(grip, Width / 2f + i * 7 * s - 1.5f * s, Height / 2f - 1.5f * s, 3 * s, 3 * s);
    }
}
