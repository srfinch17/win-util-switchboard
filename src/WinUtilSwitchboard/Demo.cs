namespace WinUtilSwitchboard;

/// <summary>A made-up source for --demo: a note that comes in bursts, like someone talking or a beat. Nothing is heard.</summary>
sealed class DemoSource : Node
{
    readonly double hz, burstsPerSecond; long frame;
    public DemoSource(string id, string title, string sub, double hz, double burstsPerSecond)
    { Id = id; Title = title; Sub = sub; this.hz = hz; this.burstsPerSecond = burstsPerSecond; }
    public override bool HasIn => false;
    public override void Process(float[] input, float[] output)
    {
        for (int i = 0; i < output.Length; i += 2, frame++)
        {
            double t = frame / (double)Engine.Rate, beat = t * burstsPerSecond % 1;
            // every fourth burst is skipped, so there are pauses to see travel down the cable
            double loud = (int)(t * burstsPerSecond) % 4 == 3 ? 0 : Math.Exp(-5 * beat) * 0.6;
            output[i] = output[i + 1] = (float)(loud * Math.Sin(2 * Math.PI * hz * t));
        }
    }
}

/// <summary>A made-up output for --demo: takes sound and does nothing with it.</summary>
sealed class DemoSink : Node
{
    public DemoSink(string id, string title, string sub) { Id = id; Title = title; Sub = sub; }
    public override bool HasOut => false;
    public override void Process(float[] input, float[] output) { }
}

static class Demo
{
    /// <summary>A patched board of made-up devices in a scratch folder: something to look at with no real sound involved.</summary>
    public static Board Make()
    {
        string dir = Path.Combine(Path.GetTempPath(), "switchboard-demo");
        try { File.Delete(Path.Combine(dir, "board.json")); } catch (IOException) { }
        var b = new Board(dir, live: true,
        [
            new DemoSource("mic:demo", "Headset microphone", "Demo headset", 180, 3.1),
            new DemoSource("app:demo-game", "Game", "demo", 90, 1.3),
            new DemoSource("app:demo-music", "Music player", "demo", 520, 2),
            new DemoSink("out:demo-phones", "Headphones", "Demo headset"),
            new DemoSink("out:demo-cable", "CABLE Input", "Virtual cable"),
        ]);
        void Plug(string from, string to) => b.Connect(b.Find(from)!, b.Find(to)!);
        Plug("mic:demo", "pedal:pitch"); Plug("pedal:pitch", "pedal:echo"); Plug("pedal:echo", "out:demo-cable");
        Plug("soundboard", "out:demo-cable"); Plug("soundboard", "out:demo-phones");
        Plug("app:demo-music", "pedal:volume"); Plug("pedal:volume", "out:demo-phones");
        Plug("app:demo-game", "out:demo-phones");
        if (b.AddPedal("wobble") is { } wobble) { b.Disconnect(b.Engine.Cables.First(c => c.From.Id == "app:demo-game")); b.Connect(b.Find("app:demo-game")!, wobble); b.Connect(wobble, b.Find("out:demo-phones")!); }
        b.EditNote(b.Engine.Cables.First(c => c.From.Id == "mic:demo")).Tag = "my voice";
        b.EditNote(b.Engine.Cables.First(c => c.From.Id == "app:demo-music")).Tag = "music";
        b.SaveNotes();
        b.SetMuted(b.Find("pedal:robot")!, true);
        return b;
    }
}
