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
          --run <seconds>               run the saved board with no window, then print how loud each box got (0 to 1)
        The switches change the saved board. Close the window first, or it will not see the change.
        When run from PowerShell, add "| Out-String" to see the output.
        """;

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());
            return 0;
        }
        try { return Cli(args); }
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
                foreach (var n in b.Engine.Nodes) Console.WriteLine($"{Kind(n),-7} {n.Title}   [{n.Id}]");
                foreach (var c in b.Engine.Cables) Console.WriteLine($"cable   {c.From.Title}  ->  {c.To.Title}");
                return 0;
            }

            case "--connect" or "--disconnect" when a.Length == 3:
            {
                using var b = new Board(Board.DefaultDir, live: false);
                Node? from = b.Find(a[1]), to = b.Find(a[2]);
                if (from == null || to == null)
                {
                    Console.WriteLine($"No single box matches \"{(from == null ? a[1] : a[2])}\". Run --status for the names.");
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
                Console.WriteLine($"{a[0][2..]}: {from.Title}  ->  {to.Title}");
                return 0;
            }

            case "--apps":
                foreach (var (name, hasSound) in AppSource.Choices()) Console.WriteLine(name + (hasSound ? "   (has sound)" : ""));
                return 0;

            case "--add-app" when a.Length == 2:
            {
                using var b = new Board(Board.DefaultDir, live: false);
                Console.WriteLine(b.AddApp(a[1]) == null ? "Already on the board." : $"Added app: {a[1]}");
                return 0;
            }

            case "--run" when a.Length == 2 && double.TryParse(a[1], out double seconds):
            {
                using var b = new Board(Board.DefaultDir, live: true);
                Thread.Sleep(TimeSpan.FromSeconds(seconds));
                foreach (var n in b.Engine.Nodes)
                    Console.WriteLine($"peak {n.MaxPeak:0.000}  average {Math.Sqrt(n.SumSquares / Math.Max(1, n.Samples)):0.000}  {n.Title}{(n.Error == null ? "" : "   ERROR: " + n.Error)}");
                return 0;
            }

            default:
                Console.WriteLine(Help);
                return a[0] is "--help" or "-h" or "/?" ? 0 : 1;
        }
    }

    static string Kind(Node n) => !n.HasIn ? "source" : !n.HasOut ? "output" : "pedal";
}
