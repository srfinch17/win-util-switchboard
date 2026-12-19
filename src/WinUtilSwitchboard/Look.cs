using System.Drawing.Drawing2D;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinUtilSwitchboard;

enum Pattern { None, Grid, Tolex, Weave, Brushed, Wood, Scanlines, Tweed, Dots, Horizon }
enum CableLook { Rubber, Cloth, Neon, Wire }
enum BoxLook { Pedal, Amp, Panel, Hud }

/// <summary>Where a sound started. A cable, a jack and a box's little screen take the colour of what is flowing through them.</summary>
[Flags] enum Sig { None = 0, Voice = 1, Sounds = 2, Apps = 4, Tone = 8 }

/// <summary>
/// One skin: every colour, the fonts, the texture behind the boxes, how a box and a cable are drawn. A theme is only
/// data, so a copy saved as a .json file in the themes folder can be edited by hand and shows up in the Theme menu.
/// </summary>
sealed class Theme
{
    public string Name { get; set; } = "Night Shift";
    public string About { get; set; } = "";

    // the board behind everything
    public Color Back { get; set; } = Themes.H("#14161B");
    public Color Back2 { get; set; } = Themes.H("#0E1014");
    public Pattern Pattern { get; set; } = Pattern.Grid;
    public Color PatternInk { get; set; } = Color.FromArgb(10, 255, 255, 255);

    // a box
    public BoxLook BoxLook { get; set; } = BoxLook.Pedal;
    public Color Box { get; set; } = Themes.H("#2C303A");
    public Color Box2 { get; set; } = Themes.H("#23262E");
    public Color Edge { get; set; } = Themes.H("#505664");
    public Color Trim { get; set; } = Themes.H("#505664");     // piping on an amp, corner brackets on a HUD
    public int Radius { get; set; } = 8;
    public bool Screws { get; set; }
    public Color Well { get; set; } = Themes.H("#101216");     // the dark window a box's little screen sits in
    public Color Knob { get; set; } = Themes.H("#3A3F4B");
    /// <summary>A box colour per pedal kind ("volume", "pitch", "robot", "echo"), for boards where each pedal is its own enamel.</summary>
    public Dictionary<string, Color>? Pedals { get; set; }

    // words and lights
    public Color Text { get; set; } = Color.White;
    public Color Dim { get; set; } = Themes.H("#969CA8");
    public Color Heading { get; set; } = Themes.H("#78808C");
    public Color Accent { get; set; } = Themes.H("#56CCF2");
    public Color Warn { get; set; } = Themes.H("#F2C94C");
    public Color Bad { get; set; } = Themes.H("#FF786E");
    public Color Lamp { get; set; } = Themes.H("#6FCF97");
    public Color JackRing { get; set; } = Themes.H("#BEC4D0");
    public Color JackHole { get; set; } = Themes.H("#0C0C0E");
    public Color Plug { get; set; } = Themes.H("#1B1B1D");     // the barrel of a cable's plug
    public string Font { get; set; } = "Segoe UI";
    public string HeadFont { get; set; } = "Segoe UI";
    public bool Caps { get; set; }

    // what is flowing: one colour per kind of sound
    public Color Voice { get; set; } = Themes.H("#56CCF2");
    public Color Sounds { get; set; } = Themes.H("#F2994A");
    public Color Apps { get; set; } = Themes.H("#BB86FC");
    public Color Tone { get; set; } = Themes.H("#6FCF97");
    public Color Mixed { get; set; } = Color.White;
    public Color Idle { get; set; } = Themes.H("#4A4F5C");     // a cable or screen with nothing in it
    public CableLook Cable { get; set; } = CableLook.Rubber;
    public float CableWidth { get; set; } = 4.5f;
    public float Glow { get; set; } = 0.8f;                    // 0 = no glow, 1 = a lot

    // the strips of buttons above and below
    public Color Bar { get; set; } = Themes.H("#1B1E24");
    public Color BarText { get; set; } = Themes.H("#C8CCD4");
    public Color Button { get; set; } = Themes.H("#2C303A");
    public Color ButtonText { get; set; } = Themes.H("#E6E8EC");

    public Color Signal(Sig s) => s switch
    {
        Sig.None => Idle, Sig.Voice => Voice, Sig.Sounds => Sounds, Sig.Apps => Apps, Sig.Tone => Tone, _ => Mixed,
    };
}

sealed class ColorJson : JsonConverter<Color>
{
    public override Color Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => Themes.H(reader.GetString() ?? "#FF00FF");
    public override void Write(Utf8JsonWriter writer, Color c, JsonSerializerOptions options) =>
        writer.WriteStringValue(c.A == 255 ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}");
}

static class Themes
{
    /// <summary>"#RRGGBB" or "#AARRGGBB". A colour that cannot be read comes back magenta, so the mistake is easy to see.</summary>
    public static Color H(string s)
    {
        try
        {
            s = s.Trim().TrimStart('#');
            if (s.Length is not (6 or 8)) return Color.Magenta;   // "#FFF" would otherwise be read as a dark blue
            uint v = Convert.ToUInt32(s, 16);
            return s.Length == 8 ? Color.FromArgb((int)v) : Color.FromArgb(255, Color.FromArgb((int)v));
        }
        catch (Exception e) when (e is FormatException or OverflowException or ArgumentException) { return Color.Magenta; }
    }

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new ColorJson(), new JsonStringEnumConverter() } };

    public static readonly Theme[] BuiltIn =
    [
        new()
        {
            About = "The house look: dark, calm, every sound a clear colour.",
        },
        new()
        {
            Name = "Tangerine Stack", About = "A loud British amp: orange covering, cream panel, basket-weave grille, black block letters.",
            Back = H("#2A2019"), Back2 = H("#1B1410"), Pattern = Pattern.Weave, PatternInk = H("#665038"),
            BoxLook = BoxLook.Amp, Box = H("#F6EEDD"), Box2 = H("#E6D9BF"), Edge = H("#141414"), Trim = H("#E8751A"), Radius = 4, Screws = true,
            Well = H("#1A1410"), Knob = H("#141414"),
            Text = H("#141414"), Dim = H("#5E5546"), Heading = H("#F08A2E"), Accent = H("#E8751A"), Lamp = H("#FF4A26"),
            JackRing = H("#D9D2C4"), JackHole = H("#000000"), Font = "Bahnschrift", HeadFont = "Bahnschrift", Caps = true,
            Voice = H("#FF8A1F"), Sounds = H("#FFE08A"), Apps = H("#7FD1C7"), Tone = H("#B5E86B"), Mixed = H("#FFFFFF"), Idle = H("#5A4A3C"),
            Cable = CableLook.Rubber, Glow = 0.9f,
            Bar = H("#E8751A"), BarText = H("#141414"), Button = H("#F6EEDD"), ButtonText = H("#141414"),
        },
        new()
        {
            Name = "Plexi Gold", About = "The black stack with the gold panel and white piping.",
            Back = H("#141414"), Back2 = H("#090909"), Pattern = Pattern.Tolex, PatternInk = Color.FromArgb(34, 255, 255, 255),
            BoxLook = BoxLook.Amp, Box = H("#D2AE52"), Box2 = H("#A98632"), Edge = H("#0A0A0A"), Trim = H("#F5F0E0"), Radius = 3, Screws = true,
            Well = H("#17130A"), Knob = H("#0F0F0F"),
            Text = H("#17130A"), Dim = H("#4E3F16"), Heading = H("#D2AE52"), Accent = H("#F5F0E0"), Lamp = H("#FF3B2F"),
            JackRing = H("#E0E0E0"), JackHole = H("#000000"), Font = "Georgia", HeadFont = "Segoe Script", Caps = false,
            Voice = H("#FFD75E"), Sounds = H("#FF5A4E"), Apps = H("#6EC8FF"), Tone = H("#9BE38B"), Mixed = H("#FFFFFF"), Idle = H("#3C3C3C"),
            Cable = CableLook.Rubber, Glow = 0.8f,
            Bar = H("#0E0E0E"), BarText = H("#D2AE52"), Button = H("#D2AE52"), ButtonText = H("#17130A"),
        },
        new()
        {
            Name = "Stompbox Row", About = "A pedalboard on a plank: every kind of pedal in its own enamel, braided patch cables.",
            Back = H("#5E3D23"), Back2 = H("#3C2613"), Pattern = Pattern.Wood, PatternInk = Color.FromArgb(70, 30, 16, 6),
            BoxLook = BoxLook.Pedal, Box = H("#DCDCDC"), Box2 = H("#B4B4B4"), Edge = H("#2A2A2A"), Trim = H("#2A2A2A"), Radius = 10, Screws = true,
            Well = H("#101010"), Knob = H("#111111"),
            Pedals = new() { ["volume"] = H("#F2C230"), ["pitch"] = H("#7B3FD1"), ["robot"] = H("#3CC466"), ["echo"] = H("#1F5FBF"), ["fuzz"] = H("#D8432B"), ["wobble"] = H("#19B5A5"), ["phone"] = H("#8A8F98") },
            Text = H("#111111"), Dim = H("#444444"), Heading = H("#F0DFC4"), Accent = H("#FFFFFF"), Lamp = H("#FF2D2D"),
            JackRing = H("#EDEDED"), JackHole = H("#000000"), Font = "Bahnschrift", HeadFont = "Bahnschrift", Caps = true,
            Voice = H("#FFE14A"), Sounds = H("#FF6B3D"), Apps = H("#5ED0FF"), Tone = H("#7DFF8A"), Mixed = H("#FFFFFF"), Idle = H("#1C1C1C"),
            Cable = CableLook.Cloth, CableWidth = 5f, Glow = 0.8f,
            Bar = H("#2A1A0C"), BarText = H("#F0DFC4"), Button = H("#DCDCDC"), ButtonText = H("#111111"),
        },
        new()
        {
            Name = "Operator 1920", About = "The telephone exchange this app is named for: bakelite, brass and cloth cords.",
            Back = H("#3A2A1C"), Back2 = H("#241910"), Pattern = Pattern.Wood, PatternInk = Color.FromArgb(60, 18, 10, 4),
            BoxLook = BoxLook.Panel, Box = H("#1E1E1E"), Box2 = H("#101010"), Edge = H("#B08D3C"), Trim = H("#B08D3C"), Radius = 2, Screws = true,
            Well = H("#0A0A0A"), Knob = H("#2C2C2C"),
            Text = H("#EDE3C8"), Dim = H("#B9AA84"), Heading = H("#D9C48A"), Accent = H("#D9B24A"), Lamp = H("#FFB84A"),
            JackRing = H("#C9A24A"), JackHole = H("#000000"), Font = "Georgia", HeadFont = "Georgia", Caps = false,
            Voice = H("#E2503E"), Sounds = H("#E6C15A"), Apps = H("#5FAF95"), Tone = H("#8FB0E0"), Mixed = H("#FFF8E6"), Idle = H("#5A4630"),
            Cable = CableLook.Cloth, CableWidth = 5f, Glow = 0.6f,
            Bar = H("#241910"), BarText = H("#EDE3C8"), Button = H("#1E1E1E"), ButtonText = H("#EDE3C8"),
        },
        new()
        {
            Name = "Glass HUD", About = "A see-through control wall from a film about the future: thin light, corner brackets, no solid boxes.",
            Back = H("#031019"), Back2 = H("#01060C"), Pattern = Pattern.Grid, PatternInk = Color.FromArgb(26, 57, 198, 255),
            BoxLook = BoxLook.Hud, Box = H("#0A2A44"), Box2 = H("#0A2A44"), Edge = H("#39C6FF"), Trim = H("#9BE8FF"), Radius = 0,
            Well = H("#021019"), Knob = H("#06243A"),
            Text = H("#D9F6FF"), Dim = H("#6FB6D6"), Heading = H("#39C6FF"), Accent = H("#9BE8FF"), Lamp = H("#39C6FF"),
            JackRing = H("#9BE8FF"), JackHole = H("#01060C"), Font = "Consolas", HeadFont = "Consolas", Caps = true,
            Voice = H("#39C6FF"), Sounds = H("#FFB347"), Apps = H("#C77DFF"), Tone = H("#5CFFB0"), Mixed = H("#FFFFFF"), Idle = H("#12405E"),
            Cable = CableLook.Wire, CableWidth = 2f, Glow = 1f,
            Bar = H("#020A12"), BarText = H("#39C6FF"), Button = H("#06243A"), ButtonText = H("#9BE8FF"),
        },
        new()
        {
            Name = "Neon Arcade", About = "1986, after dark: neon tubes for cables and a glowing road to the horizon.",
            Back = H("#1A0B2E"), Back2 = H("#08030F"), Pattern = Pattern.Horizon, PatternInk = H("#FF3CAC"),
            BoxLook = BoxLook.Pedal, Box = H("#27114A"), Box2 = H("#150926"), Edge = H("#FF3CAC"), Trim = H("#00F0FF"), Radius = 12,
            Well = H("#0B0418"), Knob = H("#150926"),
            Text = H("#FFFFFF"), Dim = H("#C9A7FF"), Heading = H("#00F0FF"), Accent = H("#FF3CAC"), Lamp = H("#00F0FF"),
            JackRing = H("#FFFFFF"), JackHole = H("#08030F"), Font = "Bahnschrift", HeadFont = "Bahnschrift", Caps = true,
            Voice = H("#00F0FF"), Sounds = H("#FF3CAC"), Apps = H("#FFE14A"), Tone = H("#7CFF6B"), Mixed = H("#FFFFFF"), Idle = H("#3A2466"),
            Cable = CableLook.Neon, CableWidth = 3.5f, Glow = 1f,
            Bar = H("#12072A"), BarText = H("#FF3CAC"), Button = H("#27114A"), ButtonText = H("#00F0FF"),
        },
        new()
        {
            Name = "Studio Rack", About = "Daylight in the control room: brushed aluminium rack units, black screws, one orange pointer.",
            Back = H("#C9CDD2"), Back2 = H("#A9AEB5"), Pattern = Pattern.Brushed, PatternInk = Color.FromArgb(26, 0, 0, 0),
            BoxLook = BoxLook.Panel, Box = H("#ECEEF1"), Box2 = H("#D0D4D9"), Edge = H("#6E747C"), Trim = H("#6E747C"), Radius = 2, Screws = true,
            Well = H("#15181C"), Knob = H("#2A2E33"),
            Text = H("#16181B"), Dim = H("#4C5259"), Heading = H("#2A2E33"), Accent = H("#D9541E"), Warn = H("#B36B00"), Bad = H("#D32F2F"), Lamp = H("#22B95F"),
            JackRing = H("#2A2E33"), JackHole = H("#000000"), Font = "Segoe UI", HeadFont = "Segoe UI Semibold", Caps = true,
            Voice = H("#0B5CB8"), Sounds = H("#B5400F"), Apps = H("#7A2FB8"), Tone = H("#15803D"), Mixed = H("#16181B"), Idle = H("#7B8189"),
            Cable = CableLook.Rubber, Glow = 0.4f,
            Bar = H("#2A2E33"), BarText = H("#ECEEF1"), Button = H("#ECEEF1"), ButtonText = H("#16181B"),
        },
        new()
        {
            Name = "Tweed '59", About = "A small old combo amp: tweed cloth, an oxblood panel, cream knobs.",
            Back = H("#CDAC6E"), Back2 = H("#B38F55"), Pattern = Pattern.Tweed, PatternInk = Color.FromArgb(90, 110, 78, 34),
            BoxLook = BoxLook.Amp, Box = H("#6E2020"), Box2 = H("#4A1313"), Edge = H("#2A0C0C"), Trim = H("#E9D9B0"), Radius = 5, Screws = true,
            Well = H("#1C0D08"), Knob = H("#E9D9B0"),
            Text = H("#F6EBCF"), Dim = H("#D6C49C"), Heading = H("#3B2A12"), Accent = H("#FFC857"), Lamp = H("#FF5A36"),
            JackRing = H("#DADADA"), JackHole = H("#000000"), Font = "Georgia", HeadFont = "Georgia", Caps = false,
            Voice = H("#1F4E8C"), Sounds = H("#B3261E"), Apps = H("#1E6B4A"), Tone = H("#6B1F7A"), Mixed = H("#1A1A1A"), Idle = H("#7A6238"),
            Cable = CableLook.Cloth, CableWidth = 5f, Glow = 0.4f,
            Bar = H("#3B2A12"), BarText = H("#F6EBCF"), Button = H("#F6EBCF"), ButtonText = H("#3B2A12"),
        },
        new()
        {
            Name = "Phosphor", About = "A green screen terminal: scanlines, one glowing colour, amber for the sound effects.",
            Back = H("#031207"), Back2 = H("#000000"), Pattern = Pattern.Scanlines, PatternInk = Color.FromArgb(70, 0, 0, 0),
            BoxLook = BoxLook.Hud, Box = H("#06200E"), Box2 = H("#06200E"), Edge = H("#33FF66"), Trim = H("#33FF66"), Radius = 0,
            Well = H("#000000"), Knob = H("#06200E"),
            Text = H("#7CFF9B"), Dim = H("#2FA84F"), Heading = H("#33FF66"), Accent = H("#B6FFCB"), Warn = H("#FFB000"), Lamp = H("#33FF66"),
            JackRing = H("#33FF66"), JackHole = H("#000000"), Font = "Consolas", HeadFont = "Consolas", Caps = false,
            Voice = H("#33FF66"), Sounds = H("#FFB000"), Apps = H("#39D0FF"), Tone = H("#B6FFCB"), Mixed = H("#FFFFFF"), Idle = H("#0E3A1A"),
            Cable = CableLook.Wire, CableWidth = 2f, Glow = 1f,
            Bar = H("#020A04"), BarText = H("#33FF66"), Button = H("#06200E"), ButtonText = H("#7CFF9B"),
        },
    ];

    static string Folder(string dir) => Path.Combine(dir, "themes");

    /// <summary>The ten built in, then every readable .json file in the themes folder that has a name of its own.</summary>
    public static List<Theme> Load(string dir)
    {
        var all = BuiltIn.ToList();
        if (!Directory.Exists(Folder(dir))) return all;
        foreach (var f in Directory.GetFiles(Folder(dir), "*.json").Order())
        {
            try
            {
                if (new FileInfo(f).Length > 1_000_000) continue;
                if (JsonSerializer.Deserialize<Theme>(File.ReadAllText(f), Json) is not { Name.Length: > 0 } t) continue;
                // A typed number is not trusted: a cable 500 wide takes a second to draw, and the window stops answering.
                t.Radius = Math.Clamp(t.Radius, 0, 30);
                t.CableWidth = float.IsFinite(t.CableWidth) ? Math.Clamp(t.CableWidth, 1f, 12f) : 4.5f;
                t.Glow = float.IsFinite(t.Glow) ? Math.Clamp(t.Glow, 0f, 1f) : 0.8f;
                t.Font ??= "Segoe UI"; t.HeadFont ??= t.Font; t.About ??= "";
                // A file cannot take a built-in theme's place: one with no name of its own would silently become "Night Shift".
                if (BuiltIn.Any(x => x.Name.Equals(t.Name, StringComparison.OrdinalIgnoreCase))) continue;
                all.RemoveAll(x => x.Name.Equals(t.Name, StringComparison.OrdinalIgnoreCase));
                all.Add(t);
            }
            catch (Exception) { }   // any file that cannot be read or understood is skipped: a theme must never stop the app from starting
        }
        return all;
    }

    public static string ToJson(Theme t) => JsonSerializer.Serialize(t, Json);
    public static Theme? FromJson(string json) => JsonSerializer.Deserialize<Theme>(json, Json);

    /// <summary>Writes a theme to the themes folder under a new name, ready to be edited. Returns the file.</summary>
    public static string SaveCopy(string dir, Theme t)
    {
        Directory.CreateDirectory(Folder(dir));
        // Cleaned before looking for a free name, so a second copy of "AC/DC" cannot land on the first one's file.
        string clean = string.Concat(t.Name.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
        if (clean.Length == 0) clean = "theme";
        string name = "My " + clean;
        for (int i = 2; File.Exists(Path.Combine(Folder(dir), name + ".json")); i++) name = $"My {clean} {i}";
        var copy = FromJson(ToJson(t))!;
        copy.Name = name;
        string path = Path.Combine(Folder(dir), name + ".json");
        File.WriteAllText(path, ToJson(copy));
        return path;
    }

    // ---- colour arithmetic ----

    public static Color Blend(Color a, Color b, float t) =>
        Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    public static Color Alpha(Color c, float a) => Color.FromArgb((int)(255 * Math.Clamp(a, 0, 1)), c);

    /// <summary>How bright a colour looks, 0 to 1 (the standard formula a screen-contrast check uses).</summary>
    public static double Luminance(Color c)
    {
        static double Lin(int v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }
    public static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    // ---- the texture behind the boxes: a small tile, repeated ----

    public static Bitmap? Tile(Theme t)
    {
        var ink = t.PatternInk;
        var rnd = new Random(7);
        Bitmap Make(int w, int h, Action<Graphics> draw)
        {
            var b = new Bitmap(w, h);
            using var g = Graphics.FromImage(b);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            draw(g);
            return b;
        }
        switch (t.Pattern)
        {
            case Pattern.Grid:
                return Make(32, 32, g => { using var p = new Pen(ink); g.DrawLine(p, 0, 0, 32, 0); g.DrawLine(p, 0, 0, 0, 32); });
            case Pattern.Tolex:   // the pebbled covering of an amp
                return Make(96, 96, g =>
                {
                    for (int i = 0; i < 700; i++)
                    {
                        using var b = new SolidBrush(Color.FromArgb(rnd.Next(ink.A / 3, ink.A + 1), i % 3 == 0 ? Color.Black : ink));
                        g.FillEllipse(b, rnd.Next(96), rnd.Next(96), rnd.Next(1, 4), rnd.Next(1, 3));
                    }
                });
            case Pattern.Weave:   // basket-weave grille cloth
                return Make(24, 24, g =>
                {
                    using var p = new Pen(ink, 2);
                    using var dark = new Pen(Color.FromArgb(120, 0, 0, 0), 1);
                    for (int i = 2; i < 12; i += 4) { g.DrawLine(p, 0, i, 11, i); g.DrawLine(p, 12, 12 + i, 23, 12 + i); g.DrawLine(p, 12 + i, 0, 12 + i, 11); g.DrawLine(p, i, 12, i, 23); }
                    g.DrawLine(dark, 12, 0, 12, 24); g.DrawLine(dark, 0, 12, 24, 12);
                });
            case Pattern.Brushed:
                return Make(256, 64, g =>
                {
                    for (int i = 0; i < 260; i++)
                    {
                        using var p = new Pen(Color.FromArgb(rnd.Next(4, ink.A + 1), i % 2 == 0 ? Color.White : Color.Black));
                        int y = rnd.Next(64), x = rnd.Next(-60, 256);
                        int len = rnd.Next(40, 200);
                        g.DrawLine(p, x, y, x + len, y); g.DrawLine(p, x - 256, y, x - 256 + len, y);   // twice, so the tile has no seam
                    }
                });
            case Pattern.Wood:
                return Make(256, 96, g =>
                {
                    for (int i = 0; i < 18; i++)
                    {
                        using var p = new Pen(Color.FromArgb(rnd.Next(ink.A / 3, ink.A + 1), ink), rnd.Next(1, 3));
                        float y = rnd.Next(96), amp = rnd.Next(1, 5), phase = (float)rnd.NextDouble() * 6;
                        int waves = rnd.Next(1, 3);   // whole waves across the tile, so the grain meets itself at the seam
                        var pts = Enumerable.Range(0, 33).Select(k => new PointF(k * 8, y + amp * MathF.Sin(phase + k / 32f * waves * 2 * MathF.PI))).ToArray();
                        g.DrawCurve(p, pts);
                    }
                });
            case Pattern.Scanlines:
                return Make(4, 3, g => { using var b = new SolidBrush(ink); g.FillRectangle(b, 0, 0, 4, 1); });
            case Pattern.Tweed:
                return Make(12, 12, g =>
                {
                    using var p = new Pen(ink, 2);
                    g.DrawLine(p, -2, 14, 14, -2); g.DrawLine(p, -8, 8, 8, -8); g.DrawLine(p, 4, 20, 20, 4);
                    using var q = new Pen(Color.FromArgb(ink.A / 2, 255, 255, 255), 1);
                    g.DrawLine(q, -2, -2, 14, 14);
                });
            case Pattern.Dots:
                return Make(14, 14, g => { using var b = new SolidBrush(ink); g.FillEllipse(b, 5, 5, 4, 4); });
            default:
                return null;   // None, and Horizon (which moves, so it is drawn each frame)
        }
    }
}
