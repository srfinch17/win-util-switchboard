using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace WinUtilSwitchboard;

/// <summary>
/// The cables: where each one runs (around the pedals, or through the pins a person put on it), the guitar plug at
/// each end, the name tag, and everything the mouse can do.
/// </summary>
sealed partial class MainForm
{
    readonly Dictionary<Cable, PointF[]> paths = [];
    Cable? pinCable; int pinIndex = -1;
    Node? carriedTo;      // the box that plug came out of: put back there, the cable keeps its pins too
    (Cable Cable, int Piece, Point At)? grab;   // a press on a cable; it becomes a pin once the mouse has moved
    CableNote? carried;   // the tag and look of a cable whose plug is in the hand, to go back on when it is plugged in again

    int PlugLength => Px(35);

    // ---- where a cable runs ----

    /// <summary>Several plugs in one jack sit side by side, a little apart, so each can be seen.</summary>
    float Fan(int index, int count) => (index - (count - 1) / 2f) * Px(14);

    void FindPaths(Cable[] cables)
    {
        paths.Clear();
        for (int i = 0; i < cables.Length; i++)
        {
            var c = cables[i];
            if (!rects.TryGetValue(c.From, out var a) || !rects.TryGetValue(c.To, out var b)) continue;
            var outs = cables.Where(x => x.From == c.From).ToArray();
            var ins = cables.Where(x => x.To == c.To).ToArray();
            PointF start = OutJack(a), end = InJack(b);
            start.Y += Fan(Array.IndexOf(outs, c), outs.Length); start.X += PlugLength;
            end.Y += Fan(Array.IndexOf(ins, c), ins.Length); end.X -= PlugLength;
            var pins = board.Note(c)?.Pins is { Count: > 0 } saved
                ? saved.Where(p => p is { Length: 2 }).Select(PinPoint).ToList()
                : Around(c, start, end, i);
            paths[c] = pins.Count == 0 ? Droop(start, end) : Through(start, pins, end);
        }
    }

    /// <summary>
    /// The pins a cable gets by itself so that it does not lie across a pedal: a cable from a source to an output, or
    /// from one pedal to another, crosses the pedal column through the nearest gap between two boxes.
    /// </summary>
    List<PointF> Around(Cable c, PointF start, PointF end, int index)
    {
        int from = Column(c.From), to = Column(c.To);
        var column = rects.Where(p => Column(p.Key) == 1).Select(p => p.Value).OrderBy(r => r.Top).ToList();
        if (column.Count == 0 || !(from == 1 && to == 1) && !(from == 0 && to == 2)) return [];
        int gap = Px(16), reach = Px(14) + PlugLength;
        float y;
        if (from == 1)
        {
            Rectangle a = rects[c.From], b = rects[c.To];
            y = b.Top > a.Top ? b.Top - gap / 2f : b.Bottom + gap / 2f;
        }
        else
        {
            var gaps = column.Select(r => r.Bottom + gap / 2f).Prepend(column[0].Top - gap / 2f);
            float want = (start.Y + end.Y) / 2;
            y = gaps.MinBy(v => Math.Abs(v - want));
        }
        y += (index % 3 - 1) * Px(3);   // cables sharing a gap lie beside each other, not on top
        float left = column[0].Left - reach, right = column[0].Right + reach;   // clear of the plugs, so a cable never doubles back on its own plug
        // pedal to pedal: out to the right, down beside the column, across through the gap, and along the left side to the jack
        return from == 1 ? [new(right, start.Y), new(right, y), new(left, y), new(left, end.Y)] : [new(left, y), new(right, y)];
    }

    /// <summary>A cable with nothing to go around: it hangs between its two ends.</summary>
    PointF[] Droop(PointF a, PointF b)
    {
        float bend = Math.Max(Px(50), Math.Abs(b.X - a.X) / 2f), sag = Math.Min(Px(34), Math.Abs(b.X - a.X) / 3f);   // a short cable hangs less
        PointF c1 = new(a.X + bend, a.Y + sag), c2 = new(b.X - bend, b.Y + sag);
        int n = FlowSteps * 2;
        var pts = new PointF[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float u = i / (float)n, v = 1 - u;
            pts[i] = new PointF(v * v * v * a.X + 3 * v * v * u * c1.X + 3 * v * u * u * c2.X + u * u * u * b.X,
                                v * v * v * a.Y + 3 * v * v * u * c1.Y + 3 * v * u * u * c2.Y + u * u * u * b.Y);
        }
        return pts;
    }

    /// <summary>From one end, by every pin in turn, to the other end, cut into equal pieces.</summary>
    PointF[] Through(PointF a, List<PointF> pins, PointF b)
    {
        // Straight runs with rounded corners, like a cable laid by hand: it cannot bulge sideways into a box.
        List<PointF> k = [a, .. pins, b];
        var fine = new List<PointF> { a };
        float round = Px(14);
        for (int i = 1; i < k.Count - 1; i++)
        {
            PointF before = k[i - 1], corner = k[i], after = k[i + 1];
            float into = MathF.Sqrt(Sq(corner, before)), outOf = MathF.Sqrt(Sq(after, corner));
            if (into < 1 || outOf < 1) continue;
            float d = Math.Min(round, Math.Min(into, outOf) / 2);
            PointF p1 = new(corner.X + (before.X - corner.X) * d / into, corner.Y + (before.Y - corner.Y) * d / into);
            PointF p2 = new(corner.X + (after.X - corner.X) * d / outOf, corner.Y + (after.Y - corner.Y) * d / outOf);
            // the bend is pulled out just far enough that its middle is exactly on the pin: the cable sits in its clip
            PointF pull = new(2 * corner.X - (p1.X + p2.X) / 2, 2 * corner.Y - (p1.Y + p2.Y) / 2);
            for (int j = 0; j <= 8; j++)
            {
                float u = j / 8f, v = 1 - u;
                fine.Add(new PointF(v * v * p1.X + 2 * v * u * pull.X + u * u * p2.X, v * v * p1.Y + 2 * v * u * pull.Y + u * u * p2.Y));
            }
        }
        fine.Add(b);
        // equal pieces along its length, so the sound inside moves at an even speed
        var far = new float[fine.Count];
        for (int i = 1; i < fine.Count; i++) far[i] = far[i - 1] + MathF.Sqrt(Sq(fine[i], fine[i - 1]));
        // many short pieces, so a corner stays a corner: 24 long pieces cut every bend off and missed the pins
        int n = Math.Clamp((int)(far[^1] / Px(6)), FlowSteps, 260);
        var pts = new PointF[n + 1];
        for (int i = 0, at = 0; i <= n; i++)
        {
            float want = far[^1] * i / n;
            while (at < fine.Count - 2 && far[at + 1] < want) at++;
            float span = far[at + 1] - far[at], f = span <= 0 ? 0 : Math.Clamp((want - far[at]) / span, 0, 1);
            pts[i] = new PointF(fine[at].X + (fine[at + 1].X - fine[at].X) * f, fine[at].Y + (fine[at + 1].Y - fine[at].Y) * f);
        }
        return pts;
    }

    /// <summary>Where a cable runs right now, as the points it is drawn through.</summary>
    internal PointF[] PathOf(Cable c) { LayoutNodes(); FindPaths(board.Engine.Cables); return paths[c]; }

    static float Sq(PointF a, PointF b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);

    CableLook LookOf(Cable c) => Enum.TryParse<CableLook>(board.Note(c)?.Look, true, out var look) ? look : theme.Cable;

    // ---- drawing ----

    /// <summary>The socket on a box, and the glow of the sound at it.</summary>
    void DrawJack(Graphics g, Point p, (Color Colour, float Level)[] plugs)
    {
        var t = theme; float s = S, rad = 7 * s;
        foreach (var (colour, level) in plugs)
        {
            if (level < 0.04f) continue;
            float spread = rad + (4 + 9 * level) * s;
            using var halo = new SolidBrush(Themes.Alpha(colour, 0.32f * level * Math.Max(0.5f, t.Glow)));
            g.FillEllipse(halo, p.X - spread, p.Y - spread, spread * 2, spread * 2);
        }
        if (plugs.Length > 0) return;   // a plug covers the socket
        using var hole = new SolidBrush(t.JackHole);
        using var ring = new Pen(t.JackRing, 2.2f * s);
        using var nut = new Pen(Themes.Alpha(Themes.Blend(t.JackRing, Color.Black, 0.45f), 0.9f), s);
        g.FillEllipse(hole, p.X - rad, p.Y - rad, rad * 2, rad * 2);
        g.DrawEllipse(ring, p.X - rad, p.Y - rad, rad * 2, rad * 2);
        g.DrawEllipse(nut, p.X - rad * 0.45f, p.Y - rad * 0.45f, rad * 0.9f, rad * 0.9f);
    }

    /// <summary>
    /// A guitar cable's plug. "at" is the mouth of the jack; the plug lies level, its body running away from the jack in
    /// direction "dir" (+1 right, -1 left). "bare" shows the metal tip too, for a plug that is in the hand.
    /// </summary>
    void DrawPlug(Graphics g, PointF at, int dir, Color colour, float level, bool bare)
    {
        var t = theme; float s = S;
        RectangleF Piece(float from, float to, float height) =>
            new(Math.Min(at.X + dir * from * s, at.X + dir * to * s), at.Y - height * s / 2, Math.Abs(to - from) * s, height * s);
        Color metal = t.JackRing, metalDark = Themes.Blend(metal, Color.Black, 0.5f), metalLight = Themes.Blend(metal, Color.White, 0.55f);
        LinearGradientBrush Metal(RectangleF r)
        {
            var b = new LinearGradientBrush(RectangleF.Inflate(r, 1, 1), metalLight, metalDark, 90f);
            b.InterpolationColors = new ColorBlend { Colors = [metalLight, metal, metalDark], Positions = [0f, 0.4f, 1f] };
            return b;
        }

        if (bare)
        {
            // the quarter-inch tip: a shaft, the dark ring, and the rounded point
            var shaft = Piece(-15, 0, 5.2f);
            using (var m = Metal(shaft)) g.FillRectangle(m, shaft);
            using (var dark = new SolidBrush(Color.FromArgb(230, 15, 15, 15))) g.FillRectangle(dark, Piece(-11.5f, -10, 5.2f));
            var point = Piece(-19.5f, -14, 5.8f);
            using (var m = Metal(point)) g.FillEllipse(m, point);
        }
        if (t.BoxLook == BoxLook.Hud)
        {
            // drawn in light, like everything else on a glass board
            using var line = new Pen(Themes.Alpha(t.Edge, 0.9f), 1.2f * s);
            using var glass = new SolidBrush(Themes.Alpha(t.Well, 0.85f));
            using var body = Skin.Rounded(Piece(5, 28, 13), 3 * s);
            g.FillRectangle(glass, Piece(0, 5, 8.5f)); g.DrawRectangle(line, Rectangle.Round(Piece(0, 5, 8.5f)));
            g.FillPath(glass, body); g.DrawPath(line, body);
            using var mark = new SolidBrush(Themes.Alpha(colour, 0.5f + 0.5f * level));
            g.FillRectangle(mark, Piece(19, 24, 13));
            using var tail = new Pen(Themes.Alpha(t.Edge, 0.9f), 1.2f * s);
            g.DrawLine(tail, at.X + dir * 28 * s, at.Y, at.X + dir * 35 * s, at.Y);
            return;
        }

        var collar = Piece(0, 6, 9);
        using (var m = Metal(collar)) g.FillRectangle(m, collar);
        var barrel = Piece(5, 28, 14);
        using (var shadow = Skin.Rounded(new RectangleF(barrel.X, barrel.Y + 2 * s, barrel.Width, barrel.Height), 3 * s))
        using (var dark = new SolidBrush(Color.FromArgb(lightBoard ? 60 : 110, 0, 0, 0))) g.FillPath(dark, shadow);
        using (var path = Skin.Rounded(barrel, 3 * s))
        using (var fill = new LinearGradientBrush(RectangleF.Inflate(barrel, 1, 1), Themes.Blend(t.Plug, Color.White, 0.28f), Themes.Blend(t.Plug, Color.Black, 0.35f), 90f))
        using (var rim = new Pen(Color.FromArgb(150, 0, 0, 0), s))
        {
            g.FillPath(fill, path);
            g.DrawPath(rim, path);
        }
        // grip lines, and a band in the colour of what this cable carries: it lights up with the sound
        using (var grip = new Pen(Color.FromArgb(70, 0, 0, 0), s))
            foreach (float x in new[] { 9f, 11.5f, 14f })
                g.DrawLine(grip, at.X + dir * x * s, barrel.Top + 2 * s, at.X + dir * x * s, barrel.Bottom - 2 * s);
        var band = Piece(19, 24, 14);
        Color lit = lightBoard ? colour : Themes.Blend(colour, Color.White, 0.5f * level);
        if (level > 0.05f && t.Glow > 0.05f)
            using (var halo = new SolidBrush(Themes.Alpha(colour, 0.3f * level * t.Glow))) g.FillEllipse(halo, RectangleF.Inflate(band, 5 * s, 4 * s));
        using (var paint = new SolidBrush(lit)) g.FillRectangle(paint, band);
        using (var shine = new Pen(Color.FromArgb(90, 255, 255, 255), s)) g.DrawLine(shine, barrel.Left + 3 * s, barrel.Top + 1.8f * s, barrel.Right - 3 * s, barrel.Top + 1.8f * s);
        // the rubber sleeve the cable comes out of
        using var boot = new SolidBrush(Themes.Blend(t.Plug, Color.Black, 0.3f));
        g.FillRectangle(boot, Piece(28, 35, 8));
    }

    void DrawCable(Graphics g, PointF[] pts, Color colour, float[]? sound, CableLook look)
    {
        var t = theme; float s = S, w = t.CableWidth * s;
        Pen Round(Color c, float width) => new(c, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

        // the cable itself, with nothing in it
        Color body = Themes.Blend(t.Idle, colour, sound == null ? 0.9f : lightBoard ? 0.3f : 0.4f);
        switch (look)
        {
            case CableLook.Neon:
                using (var far = Round(Themes.Alpha(colour, 0.10f), w * 3.4f)) g.DrawLines(far, pts);
                using (var near = Round(Themes.Alpha(colour, 0.16f), w * 2f)) g.DrawLines(near, pts);
                using (var tube = Round(Themes.Blend(body, colour, 0.3f), w * 0.8f)) g.DrawLines(tube, pts);
                break;
            case CableLook.Wire:
                using (var wire = Round(Themes.Blend(body, colour, 0.25f), Math.Max(1.2f * s, w * 0.6f))) g.DrawLines(wire, pts);
                break;
            default:
                var low = (PointF[])pts.Clone();
                for (int i = 0; i < low.Length; i++) low[i].Y += 2.5f * s;
                using (var shadow = Round(Color.FromArgb(lightBoard ? 60 : 95, 0, 0, 0), w + 2.5f * s)) g.DrawLines(shadow, low);
                using (var rubber = Round(body, w)) g.DrawLines(rubber, pts);
                if (look == CableLook.Cloth)
                {
                    // cloth-covered cord: a weave of darker and lighter thread
                    using var weave = new Pen(Color.FromArgb(120, 0, 0, 0), w) { DashPattern = [0.45f, 0.45f] };
                    using var thread = new Pen(Color.FromArgb(50, 255, 255, 255), w * 0.35f) { DashPattern = [1.2f, 1.4f] };
                    g.DrawLines(weave, pts); g.DrawLines(thread, pts);
                }
                else
                {
                    using var shine = Round(Color.FromArgb(40, 255, 255, 255), w * 0.25f);
                    var up = (PointF[])pts.Clone();
                    for (int i = 0; i < up.Length; i++) up[i].Y -= w * 0.22f;
                    g.DrawLines(shine, up);
                }
                break;
        }
        if (sound == null) return;

        // the sound inside it: each piece glows as loud as the sound that left the source that many pictures ago
        Color hot = lightBoard ? colour : Themes.Blend(colour, Color.White, 0.55f);
        int last = pts.Length - 1;   // a cable has at least FlowSteps pieces; each step of sound covers a run of them
        for (int i = 0; i < FlowSteps; i++)
        {
            float v = sound[i];
            if (v < 0.03f) continue;
            int from = i * last / FlowSteps, to = (i + 1) * last / FlowSteps;
            if (to <= from) continue;
            var run = pts[from..(to + 1)];
            if (t.Glow > 0.05f)
                using (var halo = new Pen(Themes.Alpha(colour, 0.30f * v * t.Glow), w * 2.6f + 2 * s) { LineJoin = LineJoin.Round }) g.DrawLines(halo, run);
            using var core = Round(Themes.Alpha(hot, 0.25f + 0.75f * v), Math.Max(1.5f * s, w * 0.55f));
            g.DrawLines(core, run);
        }
        // beads of light riding along with the sound, so the direction it travels is plain
        for (int k = 0; k < 3; k++)
        {
            int i = (frame + k * FlowSteps / 3) % FlowSteps;
            float v = sound[i];
            if (v < 0.06f) continue;
            float rad = w * (0.45f + 0.6f * v);
            var at = pts[i * last / FlowSteps];
            using var halo = new SolidBrush(Themes.Alpha(colour, 0.35f * v));
            using var bead = new SolidBrush(Themes.Alpha(lightBoard ? Themes.Blend(colour, Color.Black, 0.25f) : Color.White, 0.35f + 0.65f * v));
            g.FillEllipse(halo, at.X - rad * 2, at.Y - rad * 2, rad * 4, rad * 4);
            g.FillEllipse(bead, at.X - rad, at.Y - rad, rad * 2, rad * 2);
        }
    }

    /// <summary>The plugs, the pins and the name tags: drawn last, on top of the boxes.</summary>
    void DrawCableEnds(Graphics g, Cable[] cables)
    {
        var t = theme; float s = S;
        foreach (var c in cables)
        {
            if (!paths.TryGetValue(c, out var pts)) continue;
            Color colour = t.Signal(SigOf(c.From));
            var sound = flow.GetValueOrDefault(c);
            DrawPlug(g, new PointF(pts[0].X - PlugLength, pts[0].Y), 1, colour, sound?[0] ?? 0, false);
            DrawPlug(g, new PointF(pts[^1].X + PlugLength, pts[^1].Y), -1, colour, sound?[^1] ?? 0, false);

            var note = board.Note(c);
            if (note?.Pins is { Count: > 0 } pins)
                foreach (var p in pins.Where(p => p is { Length: 2 }))
                {
                    // a cable clip: a small ring the cable is held by
                    float x = PinPoint(p).X, y = PinPoint(p).Y, rad = 4.5f * s;
                    using var clip = new Pen(t.JackRing, 1.8f * s);
                    using var hole = new SolidBrush(Themes.Alpha(t.JackHole, 0.75f));
                    g.FillEllipse(hole, x - rad, y - rad, rad * 2, rad * 2);
                    g.DrawEllipse(clip, x - rad, y - rad, rad * 2, rad * 2);
                }
            if (!string.IsNullOrWhiteSpace(note?.Tag))
            {
                // the tag: a flag wrapped round the cable a little way from the source's plug
                string words = note.Tag.Trim();
                var at = pts[(pts.Length - 1) / 5];
                var size = g.MeasureString(words, face);
                var flag = new RectangleF(at.X - size.Width / 2 - 5 * s, at.Y - size.Height / 2 - 2 * s, size.Width + 10 * s, size.Height + 4 * s);
                using var path = Skin.Rounded(flag, 3 * s);
                using var under = Skin.Rounded(new RectangleF(flag.X, flag.Y + 2 * s, flag.Width, flag.Height), 3 * s);
                using (var shadow = new SolidBrush(Color.FromArgb(100, 0, 0, 0))) g.FillPath(shadow, under);
                using (var paper = new SolidBrush(t.Well)) g.FillPath(paper, path);
                using (var edge = new Pen(OnScreen(colour), 1.4f * s)) g.DrawPath(edge, path);
                using var ink = new SolidBrush(Themes.Contrast(OnScreen(colour), t.Well) >= 4.5 ? OnScreen(colour) : Color.FromArgb(240, 240, 240));
                using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(words, face, ink, flag, mid);
            }
        }
        if (dragFrom != null && rects.TryGetValue(dragFrom, out var from))
        {
            Color colour = t.Signal(SigOf(dragFrom));
            var jack = OutJack(from);
            DrawPlug(g, jack, 1, colour, 0, false);
            DrawPlug(g, new PointF(mouse.X - Px(19), mouse.Y), -1, colour, 0, true);   // tip first, toward the box it is going to
        }
    }

    PointF[] DragPath(Rectangle from) =>
        Droop(new PointF(OutJack(from).X + PlugLength, OutJack(from).Y), new PointF(mouse.X - Px(19) - PlugLength, mouse.Y));

    // ---- mouse: drag cables, pin them, turn knobs, click the lamp, right-click for a menu ----

    (Cable Cable, int Pin)? PinAt(Point p)
    {
        foreach (var c in board.Engine.Cables)
            if (board.Note(c)?.Pins is { } pins)
                for (int i = 0; i < pins.Count; i++)
                    if (pins[i] is { Length: 2 } pin && Sq(p, PinPoint(pin)) < Px(9) * Px(9)) return (c, i);
        return null;
    }

    /// <summary>The cable under the mouse, and how far along it (which piece), or null.</summary>
    (Cable Cable, int Piece)? CableAt(Point p)
    {
        if (rects.Values.Any(r => r.Contains(p))) return null;   // on a box, the box is what is meant
        (Cable, int)? best = null; float least = Px(8) * Px(8);
        foreach (var (c, pts) in paths)
            for (int i = 0; i < pts.Length; i++)
                if (Sq(p, pts[i]) is var d && d < least) { least = d; best = (c, i); }
        return best;
    }

    int NearestPiece(Cable c, PointF p) =>
        paths.TryGetValue(c, out var pts) ? Enumerable.Range(0, pts.Length).MinBy(i => Sq(p, pts[i])) : 0;

    float[] ToPin(PointF p) => [p.X / Math.Max(1, canvas.Width), (p.Y + scrollY) / S];

    internal void OnDown(MouseEventArgs e)
    {
        mouse = e.Location;
        if (e.Button == MouseButtons.Right)
        {
            if (InBand(e.Location)) return;
            if (PinAt(e.Location) is { } onPin) { ShowCableMenu(onPin.Cable, onPin.Pin, e.Location); return; }
            var hit = rects.FirstOrDefault(p => p.Value.Contains(e.Location)).Key;
            if (hit != null) ShowNodeMenu(hit, e.Location);
            else if (CableAt(e.Location) is { } onCable) ShowCableMenu(onCable.Cable, -1, e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        if (Thumb() is { Height: > 0 } thumb && e.X >= thumb.Left - Px(4))
        {
            // on the thumb: take hold of it. Above or below it: a page that way.
            if (e.Y >= thumb.Top && e.Y <= thumb.Bottom) thumbGrip = (int)(e.Y - thumb.Top);
            else ScrollBoard((e.Y < thumb.Top ? -1 : 1) * canvas.Height * 3 / 4);
            return;
        }
        if (InBand(e.Location)) return;
        // The nearest jack wins: in a narrow window a source's jack and a pedal's jack are only a few pixels apart.
        var jack = rects.SelectMany(p => new[] { (Node: p.Key, At: OutJack(p.Value), Out: true, Has: p.Key.HasOut), (Node: p.Key, At: InJack(p.Value), Out: false, Has: p.Key.HasIn) })
            .Where(j => j.Has && Near(e.Location, j.At)).OrderBy(j => Sq(e.Location, j.At)).FirstOrDefault();
        if (jack.Node != null)
        {
            if (jack.Out) { dragFrom = jack.Node; carried = null; return; }
            // Pulling the plug: the cable into this jack whose plug is nearest comes off and follows the mouse.
            var c = board.Engine.Cables.Where(c => c.To == jack.Node)
                .OrderBy(c => paths.TryGetValue(c, out var pts) ? Math.Abs(pts[^1].Y - e.Y) : 0).FirstOrDefault();
            if (c != null) Pull(c);
            return;
        }
        // the whole body of a plug in an input jack is a handle to pull it by
        foreach (var (cable, pts) in paths)
            if (e.X >= pts[^1].X - Px(2) && e.X <= pts[^1].X + PlugLength && Math.Abs(e.Y - pts[^1].Y) <= Px(8)) { Pull(cable); return; }
        if (PinAt(e.Location) is { } pin) { pinCable = pin.Cable; pinIndex = pin.Pin; return; }
        foreach (var (n, r) in rects)
        {
            if (Rectangle.Inflate(Switch(r), Px(5), Px(5)).Contains(e.Location)) { board.SetMuted(n, !n.Muted); ShowMicState(); return; }
            if (n.KnobText != null && KnobRect(r).Contains(e.Location)) { knobNode = n; knobFrom = e.Location; knobValue = n.Value; return; }
        }
        if (CableAt(e.Location) is { } on) grab = (on.Cable, on.Piece, e.Location);
    }

    /// <summary>The plug comes out of its jack and follows the mouse; what was written on the cable goes with it.</summary>
    void Pull(Cable c)
    {
        if (!board.Engine.Cables.Contains(c)) return;
        carried = board.Note(c) is { } n ? new CableNote { Tag = n.Tag, Look = n.Look, Pins = n.Pins } : null; carriedTo = c.To;
        board.Disconnect(c); dragFrom = c.From;
    }

    /// <summary>Taking hold of a cable puts a pin in it there. A cable that was finding its own way keeps the way it had.</summary>
    void PinGrabbed()
    {
        var (cable, piece, at) = grab!.Value; grab = null;
        if (!board.Engine.Cables.Contains(cable)) return;
        var note = board.EditNote(cable);
        if (note.Pins is not { Count: > 0 })
            note.Pins = paths.TryGetValue(cable, out var pts)
                ? Around(cable, pts[0], pts[^1], Array.IndexOf(board.Engine.Cables, cable)).Select(ToPin).ToList() : [];
        int index = note.Pins.Count(p => p is { Length: 2 } && NearestPiece(cable, PinPoint(p)) < piece);
        note.Pins.Insert(index, ToPin(at));
        pinCable = cable; pinIndex = index;
    }

    internal void OnMove(MouseEventArgs e)
    {
        mouse = e.Location;
        if (thumbGrip is { } grip && Thumb() is { Height: > 0 } thumb)
        {
            float top = Px(40), track = canvas.Height - top - face.Height - Px(18) - thumb.Height;
            ScrollBoard((int)((e.Y - grip - top) / Math.Max(1, track) * (boardTall - canvas.Height)) - scrollY);
            return;
        }
        // A knob turns as the mouse is dragged right or up, and back as it is dragged left or down.
        if (knobNode != null) knobNode.Value = Math.Clamp(knobValue + ((e.X - knobFrom.X) - (e.Y - knobFrom.Y)) / (float)Px(140), 0, 1);
        if (grab is { } g && Sq(e.Location, g.At) > Px(4) * Px(4)) PinGrabbed();   // a click alone changes nothing
        if (pinCable != null && board.Note(pinCable)?.Pins is { } pins && pinIndex >= 0 && pinIndex < pins.Count)
            pins[pinIndex] = ToPin(new PointF(Math.Clamp(e.X, 0, canvas.Width), Math.Clamp(e.Y, 0, canvas.Height)));
        if (dragFrom != null || pinCable != null) canvas.Invalidate();
        string? tip = e.Button == MouseButtons.None ? TipAt(e.Location) : null;
        if (tip == shownTip || headless) return;
        // Shown by hand after a pause: a tooltip set on the one canvas would not come back once Windows had timed it out.
        shownTip = tip;
        boardTip.Hide(canvas);
        tipWait.Stop();
        if (tip != null) tipWait.Start();
    }

    string? shownTip;
    readonly ToolTip boardTip = new();
    readonly System.Windows.Forms.Timer tipWait = new() { Interval = 450 };

    void WireBoardTips()
    {
        tipWait.Tick += (_, _) => { tipWait.Stop(); if (shownTip != null && !IsDisposed) boardTip.Show(shownTip, canvas, mouse.X + Px(14), mouse.Y + Px(18), 7000); };
        canvas.MouseLeave += (_, _) => { tipWait.Stop(); boardTip.Hide(canvas); shownTip = null; };
        canvas.MouseDown += (_, _) => { tipWait.Stop(); boardTip.Hide(canvas); };
        FormClosed += (_, _) => tipWait.Dispose();
    }

    internal void OnUp(MouseEventArgs e)
    {
        if (DropTarget(e.Location) is { } target && board.Connect(dragFrom!, target) && carried is { Empty: false })
        {
            var made = board.Engine.Cables.First(c => c.From == dragFrom && c.To == target);
            var note = board.EditNote(made);
            note.Tag = carried.Tag; note.Look = carried.Look; note.Pins = target == carriedTo ? carried.Pins : null;
            board.SaveNotes();
        }
        dragFrom = null; carried = null; carriedTo = null; grab = null; thumbGrip = null;
        if (pinCable != null) { board.SaveNotes(); pinCable = null; }
        if (knobNode != null) { board.SaveKnobs(); knobNode = null; }
        canvas.Invalidate();
    }

    // A menu can stay open while the board is reloaded under it, so every action looks its box or cable up again.
    Node? Now(Node n) => board.Engine.Nodes.FirstOrDefault(x => x.Id == n.Id);
    Cable? Now(Cable c) => board.Engine.Cables.FirstOrDefault(x => x.From.Id == c.From.Id && x.To.Id == c.To.Id);

    void ShowNodeMenu(Node n, Point at)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Unplug every cable", null, (_, _) =>
        {
            if (Now(n) is not { } now) return;
            foreach (var c in board.Engine.Cables.Where(c => c.From == now || c.To == now)) board.Disconnect(c);
        });
        if (Board.CanRemove(n)) menu.Items.Add(n.HasIn ? "Remove this pedal" : "Remove this app", null, (_, _) => { if (Now(n) is { } now) board.Remove(now); });
        if (n is Recorder rec)
            menu.Items.Add("Open the recordings folder", null, (_, _) => { Directory.CreateDirectory(rec.Dir); Process.Start("explorer.exe", rec.Dir); });
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(canvas, at);
    }

    void ShowCableMenu(Cable c, int pin, Point at)
    {
        var menu = new ContextMenuStrip();
        var note = board.Note(c);
        menu.Items.Add(string.IsNullOrWhiteSpace(note?.Tag) ? "Name this cable..." : "Change the name on the tag...", null, (_, _) =>
        {
            if (Ask("Name on the cable's tag (empty for no tag)", note?.Tag ?? "") is { } words && Now(c) is { } now) { board.EditNote(now).Tag = words.Length > 40 ? words[..40] : words; board.SaveNotes(); }
        });
        menu.Items.Add(new ToolStripSeparator());
        string? now = note?.Look;
        void Look(string label, string? value) =>
            menu.Items.Add(new ToolStripMenuItem(label, null, (_, _) => { if (Now(c) is { } now) { board.EditNote(now).Look = value; board.SaveNotes(); } }) { Checked = string.Equals(now, value, StringComparison.OrdinalIgnoreCase) });
        Look("Cable: the theme's own", null);
        Look("Cable: rubber", "Rubber"); Look("Cable: braided cloth", "Cloth"); Look("Cable: neon tube", "Neon"); Look("Cable: thin wire", "Wire");
        menu.Items.Add(new ToolStripSeparator());
        if (pin >= 0) menu.Items.Add("Remove this pin", null, (_, _) => { if (Now(c) is { } now && board.Note(now)?.Pins is { } pins && pin < pins.Count) { pins.RemoveAt(pin); board.SaveNotes(); } });
        if (note?.Pins is { Count: > 0 }) menu.Items.Add("Remove every pin (the cable finds its own way)", null, (_, _) => { if (Now(c) is { } now) { board.EditNote(now).Pins = null; board.SaveNotes(); } });
        menu.Items.Add("Unplug this cable", null, (_, _) => { if (Now(c) is { } now) board.Disconnect(now); });
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(canvas, at);
    }

    /// <summary>One line of text from the person, or null if they closed the box.</summary>
    string? Ask(string title, string start)
    {
        using var ask = new Form { Text = title, Icon = Skin.AppIcon,ClientSize = new Size(Px(420), Px(74)), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false };
        var box = new TextBox { Text = start, Dock = DockStyle.Top, MaxLength = 40 };
        var ok = new Button { Text = "OK", Dock = DockStyle.Bottom, Height = Px(32), DialogResult = DialogResult.OK };
        ask.Controls.Add(box); ask.Controls.Add(ok);
        ask.AcceptButton = ok;
        return ask.ShowDialog(this) == DialogResult.OK ? box.Text.Trim() : null;
    }
}
