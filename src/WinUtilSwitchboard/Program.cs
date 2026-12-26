using System.Reflection;

namespace WinUtilSwitchboard;

static class Program
{
    const string Help = """
        win-util-switchboard            open the switchboard
          --version                     print the version
          --status                      list every box (id and title) and every cable
          --connect <from> <to>         plug a cable; a box is named by its id or a piece of its title
          --disconnect <from> <to>      pull a cable
          --apps                        list the apps that can be added, the ones making sound first
          --add-app <process name>      add an app as a source (the name without .exe)
          --add-pedal <kind>            add one more pedal: volume, pitch, robot, echo, fuzz, wobble or phone
          --remove <box>                take an added app or a pedal off the board
          --sounds                      list the sound pads, in order
          --add-sound <file> [<start> <end>]
                                        make a new pad from a sound or video file; with two numbers, only that stretch (seconds)
          --mute <box>, --unmute <box>  flip the switch on a box (a pedal that is off passes sound straight through)
          --quit                        close the running switchboard, tray icon included
          --install                     copy this program into your user folder and add it to the Start Menu, without asking
          --uninstall                   remove it again (asks first)
          --demo                        a window of made-up devices, to look at the themes
          --run <seconds> [--play <n>]  run the saved board with no window (and press sound button n), then print how loud each box got (0 to 1)
        The switches change the saved board. An open window notices within a second or two.
        When run from PowerShell, add "| Out-String" to see the output.
        """;

    internal static readonly string SignalName = "win-util-switchboard " + Board.DefaultDir.Replace('\\', '/');

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] is "--install" or "--uninstall")
        {
            ApplicationConfiguration.Initialize();
            try
            {
                if (args[0] == "--uninstall") { Install.Remove(); return 0; }
                Install.Run();
                Console.WriteLine($"Installed version {Install.Version} to {Install.Dir}. It is in the Start Menu as 'Switchboard'.");
                return 0;
            }
            catch (Exception e) { Console.WriteLine("Error: " + e.Message); MessageBox.Show(e.Message, "Switchboard"); return 1; }
        }
        if (args.Length == 0)
        {
            if (Install.Loose)
            {
                // The downloaded file, opened from wherever it landed: offer to install it, once, before anything else.
                ApplicationConfiguration.Initialize();
                bool? install = Install.Offer();
                if (install == null) return 0;
                if (install == true)
                    try
                    {
                        Install.Run();
                        System.Diagnostics.Process.Start(Install.Exe);
                        return 0;
                    }
                    catch (Exception e) { MessageBox.Show("Switchboard could not be installed (" + e.Message + "). It will run from here for now.", "Switchboard"); }
            }
            // One window per board: a second start only brings the first one back from the tray.
            using var mutex = new Mutex(true, SignalName, out bool first);
            using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, SignalName + " show");
            using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, SignalName + " quit");
            if (!first) { wake.Set(); return 0; }
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm(wake: wake, quit: quit));
            return 0;
        }
        if (args[0] == "--demo")
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm(Demo.Make(), demo: true));
            return 0;
        }
        try
        {
            int code = Cli(args);
            if (Board.SaveError != null) { Console.WriteLine(Board.SaveError); return 1; }
            return code;
        }
        catch (Exception e) { Console.WriteLine("Error: " + e.Message); return 1; }
    }

    static int Cli(string[] a)
    {
        switch (a[0])
        {
            case "--version":
                Console.WriteLine(Assembly.GetExecutingAssembly().GetName().Version!.ToString(3));
                return 0;

            case "--status":
            {
                using var b = new Board(Board.DefaultDir, live: false);
                foreach (var n in b.Engine.Nodes) Console.WriteLine($"{Kind(n),-7} {Board.Name(n)}{(n.Muted ? "   (off)" : "")}   [{n.Id}]");
                foreach (var c in b.Engine.Cables) Console.WriteLine($"cable   {Board.Name(c.From)}  ->  {Board.Name(c.To)}");
                return 0;
            }

            case "--connect" or "--disconnect" when a.Length == 3:
            {
                using var b = new Board(Board.DefaultDir, live: false);
                Node? from = b.Find(a[1]), to = b.Find(a[2]);
                if (from == null || to == null)
                {
                    Console.WriteLine($"\"{(from == null ? a[1] : a[2])}\" matches no box, or more than one. Run --status and use a longer piece of the name, or the id.");
                    return 1;
                }
                if (to == b.Recorder)
                {
                    Console.WriteLine("The recorder is plugged in from the window. Its cable is never saved, so a recording cannot start by itself.");
                    return 1;
                }
                if (a[0] == "--connect")
                {
                    if (!b.Connect(from, to)) { Console.WriteLine("That cable cannot be plugged (wrong direction, or already there)."); return 1; }
                }
                else
                {
                    var c = b.Engine.Cables.FirstOrDefault(c => c.From == from && c.To == to);
                    if (c == null) { Console.WriteLine("There is no such cable."); return 1; }
                    b.Disconnect(c);
                }
                Console.WriteLine($"{a[0][2..]}: {Board.Name(from)}  ->  {Board.Name(to)}");
                return 0;
            }

            case "--quit":
            {
                bool running = EventWaitHandle.TryOpenExisting(SignalName + " quit", out var quit);
                quit?.Set();
                Console.WriteLine(running ? "Asked the switchboard to close." : "The switchboard is not running.");
                return 0;
            }

            case "--apps":
                foreach (var (name, hasSound) in AppSource.Choices()) Console.WriteLine(name + (hasSound ? "   (has sound)" : ""));
                return 0;

            case "--add-app" when a.Length == 2:
            {
                using var b = new Board(Board.DefaultDir, live: false);
                var n = b.AddApp(a[1]);
                Console.WriteLine(n == null ? "Not added: it is already on the board, or the name is empty." : $"Added app: {n.Title}");
                return n == null ? 1 : 0;
            }

            case "--add-pedal" when a.Length == 2:
            {
                using var b = new Board(Board.DefaultDir, live: false);
                var n = b.AddPedal(a[1].ToLowerInvariant());
                Console.WriteLine(n == null ? "No such pedal. The kinds are: " + string.Join(", ", Board.PedalKinds.Select(k => k.Kind)) + "." : $"Added pedal: {n.Title}   [{n.Id}]");
                return n == null ? 1 : 0;
            }

            case "--sounds":
            {
                using var b = new Board(Board.DefaultDir, live: false);
                for (int i = 0; i < b.Sounds.Length; i++) Console.WriteLine($"{i + 1,2}  {Path.GetFileName(b.Sounds[i])}");
                return 0;
            }

            case "--add-sound" when a.Length == 2 || a.Length == 4:
            {
                double start = 0, end = double.PositiveInfinity;
                if (a.Length == 4 && !(double.TryParse(a[2], out start) && double.TryParse(a[3], out end) && start >= 0 && end > start))
                {
                    Console.WriteLine("The start and the end are seconds into the file, the end after the start: --add-sound movie.mp4 12.5 15");
                    return 1;
                }
                using var b = new Board(Board.DefaultDir, live: false);
                string made = b.AddSound(Path.GetFullPath(a[1]), start, end);
                Console.WriteLine($"Added pad {b.Sounds.Length}: {Path.GetFileName(made)}");
                return 0;
            }

            case "--remove" or "--mute" or "--unmute" when a.Length == 2:
            {
                using var b = new Board(Board.DefaultDir, live: false);
                if (b.Find(a[1]) is not { } n) { Console.WriteLine($"\"{a[1]}\" matches no box, or more than one. Run --status and use a longer piece of the name, or the id."); return 1; }
                if (a[0] != "--remove") b.SetMuted(n, a[0] == "--mute");
                else if (Board.CanRemove(n)) b.Remove(n);
                else { Console.WriteLine("Only an added app or a pedal can be removed."); return 1; }
                Console.WriteLine($"{a[0][2..]}: {Board.Name(n)}");
                return 0;
            }

            case "--run" when (a.Length == 2 || a.Length == 4 && a[2] == "--play" && int.TryParse(a[3], out _))
                              && double.TryParse(a[1], out double seconds) && seconds is > 0 and <= 3600:
            {
                if (Mutex.TryOpenExisting(SignalName, out var open))
                {
                    open.Dispose();
                    Console.WriteLine("The switchboard is open, so --run would play everything twice. Close it first (--quit).");
                    return 1;
                }
                int play = a.Length == 4 ? int.Parse(a[3]) : 0;
                using var b = new Board(Board.DefaultDir, live: true);
                if (a.Length == 4 && (play < 1 || play > b.Sounds.Length)) Console.WriteLine($"There is no sound button {play}.");
                b.Play(play - 1);
                Thread.Sleep(TimeSpan.FromSeconds(seconds));
                foreach (var n in b.Engine.Nodes)
                    Console.WriteLine($"peak {n.MaxPeak:0.000}  average {Math.Sqrt(n.SumSquares / Math.Max(1, n.Samples)):0.000}  {Board.Name(n)}{(n is DeviceSink { Cushion: { HighMs: > 0 } c } ? $"   (cushion {c.LowMs:0} to {c.HighMs:0} ms, ran dry {c.RanDry - 1} times)" : "")}{(n is BufferedSource { RanDry: var dry, Backlogs: var late } && n.Samples > 0 && n.MaxPeak > 0 ? $"   (ran dry {dry} times, fell behind {late} times)" : "")}{(n.Error == null ? "" : "   ERROR: " + n.Error)}");
                return 0;
            }

            default:
                Console.WriteLine(Help);
                return a[0] is "--help" or "-h" or "/?" ? 0 : 1;
        }
    }

    static string Kind(Node n) => !n.HasIn ? "source" : !n.HasOut ? "output" : "pedal";
}
