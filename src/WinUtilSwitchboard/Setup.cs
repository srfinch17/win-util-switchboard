using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Win32;
using NAudio.CoreAudioApi;

namespace WinUtilSwitchboard;

/// <summary>
/// The app installs itself: the one downloaded file copies itself into the user's own folder, adds a Start Menu
/// shortcut and an entry under Windows' "Installed apps". No administrator rights and no installer program.
/// </summary>
static class Install
{
    public const string Name = "win-util-switchboard";
    public static readonly string Dir = Environment.GetEnvironmentVariable("SWITCHBOARD_INSTALL_DIR") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name);
    public static readonly string Exe = Path.Combine(Dir, Name + ".exe");
    static string Shortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Switchboard.lnk");
    const string Listing = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Name;

    public static string Version => Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);

    /// <summary>This is the downloaded file, run from wherever it landed: a single-file build that is not in the install folder.</summary>
    public static bool Loose => Environment.ProcessPath is { } me && !me.Equals(Exe, StringComparison.OrdinalIgnoreCase)
#pragma warning disable IL3000   // empty in a single-file build, which is the very thing asked here
        && Assembly.GetExecutingAssembly().Location.Length == 0;
#pragma warning restore IL3000

    /// <summary>Asks once. True: install (or update). False: run it this once. Null: the person closed the box.</summary>
    public static bool? Offer()
    {
        string? had = null;
        try { if (File.Exists(Exe)) had = FileVersionInfo.GetVersionInfo(Exe).ProductVersion?.Split('+')[0]; } catch (Exception) { }
        bool same = had == Version;
        var install = new TaskDialogButton(had == null ? "Install" : same ? "Install again" : "Update");
        var once = new TaskDialogButton("Run without installing");
        var page = new TaskDialogPage
        {
            Caption = "Switchboard " + Version,
            Heading = had == null ? "Install Switchboard on this PC?" : same ? $"Switchboard {Version} is already installed. Install it again?" : $"Update Switchboard from {had} to {Version}?",
            Text = "It goes into your own user folder and the Start Menu.\n\n" +
                   "No administrator password is needed and nothing else is installed. " +
                   "To remove it later: Windows Settings, Apps, Installed apps, Switchboard." +
                   (had == null ? "" : "\n\nYour sounds, pads and cables are kept."),
            Icon = new TaskDialogIcon(Skin.AppIcon),
            Buttons = { install, once },
            DefaultButton = install,
            AllowCancel = true,
        };
        var chose = TaskDialog.ShowDialog(page);
        return chose == install ? true : chose == once ? false : null;
    }

    /// <summary>Copies this file into place, replacing an older copy (which is asked to close first), and registers it.</summary>
    public static void Run()
    {
        string me = Environment.ProcessPath ?? throw new InvalidOperationException("Windows will not say where this program is.");
        StopRunning();
        Directory.CreateDirectory(Dir);
        if (!me.Equals(Exe, StringComparison.OrdinalIgnoreCase))
        {
            // Versions before 0.7 were many loose files. This one is a single file: the old pieces would only confuse it.
            foreach (string old in Directory.GetFiles(Dir).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".dll" or ".pdb" or ".json"))
                try { File.Delete(old); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            for (int i = 0; ; i++)
                try { File.Copy(me, Exe, true); break; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException && i < 24) { Thread.Sleep(250); }   // the old copy is still closing
            // The copy would carry the "came from the internet" mark, and Windows would warn again on every start.
            try { File.Delete(Exe + ":Zone.Identifier"); } catch (Exception) { }
        }
        // The entry under "Installed apps" first: whatever happens after, there is a way to remove what was copied.
        using (var key = Registry.CurrentUser.CreateSubKey(Listing))
        {
            key.SetValue("DisplayName", "Switchboard");
            key.SetValue("DisplayVersion", Version);
            key.SetValue("DisplayIcon", Exe);
            key.SetValue("InstallLocation", Dir);
            key.SetValue("UninstallString", $"\"{Exe}\" --uninstall");
            key.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024), RegistryValueKind.DWord);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
        WriteShortcut(Shortcut, Exe, "Soundboard and audio patch board");
    }

    // Windows' own shortcut writer, asked directly: the scripting one (WScript.Shell) fails on a user name outside the PC's code page.
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath(IntPtr file, int max, IntPtr data, int flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription(IntPtr name, int max);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory(IntPtr dir, int max);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments(IntPtr args, int max);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int show);
        void SetShowCmd(int show);
        void GetIconLocation(IntPtr path, int max, out int icon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int icon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, int reserved);
        void Resolve(IntPtr window, int flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    internal static void WriteShortcut(string link, string target, string says)
    {
        var shell = (IShellLinkW)new ShellLink();
        try
        {
            shell.SetPath(target);
            shell.SetWorkingDirectory(Path.GetDirectoryName(target)!);
            shell.SetDescription(says);
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)shell).Save(link, false);
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }

    /// <summary>What "Uninstall" under Windows' Installed apps runs. Asks first; the person's sounds stay unless they tick the box.</summary>
    public static void Remove()
    {
        var all = new TaskDialogVerificationCheckBox("Also move my sounds, recordings, themes and settings to the Recycle Bin");
        var yes = new TaskDialogButton("Remove");
        var page = new TaskDialogPage
        {
            Caption = "Switchboard", Heading = "Remove Switchboard from this PC?",
            Text = "The virtual cable (VB-CABLE), if you installed it, is a separate program: remove it under Installed apps too if you no longer want it.",
            Verification = all, Buttons = { yes, TaskDialogButton.Cancel }, DefaultButton = TaskDialogButton.Cancel, Icon = new TaskDialogIcon(Skin.AppIcon),
        };
        if (TaskDialog.ShowDialog(page) != yes) return;
        StopRunning();
        try { File.Delete(Shortcut); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Registry.CurrentUser.DeleteSubKeyTree(Listing, false);
        // To the Recycle Bin, not gone: a recording cannot be made again.
        if (all.Checked && Directory.Exists(Board.DefaultDir))
            try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(Board.DefaultDir, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { }
        MessageBox.Show("Switchboard is removed when you close this box." + (all.Checked ? "" : "\n\nYour sounds and settings are still in:\n" + Board.DefaultDir), "Switchboard");
        // A running program cannot delete its own file. So this is the very last act: a command prompt that keeps trying,
        // once a second for half a minute, until this program has gone and the folder with it.
        Sweep(Dir);
    }

    internal static void Sweep(string dir)
    {
        if (Directory.Exists(dir))
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c for /l %i in (1,1,30) do @(ping -n 2 127.0.0.1 >nul & rmdir /s /q \"{dir}\" 2>nul & if not exist \"{dir}\" exit)") { CreateNoWindow = true, UseShellExecute = false });
    }

    /// <summary>Asks the open switchboard to close (so a recording ends properly) and waits; a copy that will not go is stopped.</summary>
    static void StopRunning()
    {
        if (EventWaitHandle.TryOpenExisting(Program.SignalName + " quit", out var quit)) { quit.Set(); quit.Dispose(); }
        for (int i = 0; i < 40 && Mutex.TryOpenExisting(Program.SignalName, out var open); i++) { open?.Dispose(); Thread.Sleep(125); }
        foreach (var p in Process.GetProcessesByName(Name))
            using (p)
                try { if (p.Id != Environment.ProcessId && Exe.Equals(p.MainModule?.FileName, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(5000); } }
                catch (Exception) { }   // already gone, or not ours to stop
    }
}

/// <summary>Is a file signed, is the signature whole, and by whom. Asked of Windows itself (WinVerifyTrust).</summary>
static class Trust
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileInfo { public int Size; [MarshalAs(UnmanagedType.LPWStr)] public string Path; public IntPtr File, Subject; }

    [StructLayout(LayoutKind.Sequential)]
    struct Data
    {
        public int Size; public IntPtr Policy, Sip; public int Ui, Revocation, Choice; public IntPtr File;
        public int StateAction; public IntPtr State, Url; public int Flags, UiContext; public IntPtr Settings;
    }

    [DllImport("wintrust.dll")] static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref Data data);

    /// <summary>The name on a file's signature, or null when it has none or the file was changed after it was signed.</summary>
    public static string? Signer(string path)
    {
        var info = new FileInfo { Size = Marshal.SizeOf<FileInfo>(), Path = path };
        IntPtr at = Marshal.AllocHGlobal(info.Size);
        try
        {
            Marshal.StructureToPtr(info, at, false);
            var data = new Data { Size = Marshal.SizeOf<Data>(), Ui = 2, Choice = 1, File = at, Flags = 0x10 };   // no window, a file, no trip to the internet
            var check = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");   // "is this file's signature good"
            if (WinVerifyTrust(new IntPtr(-1), ref check, ref data) != 0) return null;
#pragma warning disable SYSLIB0057   // the newer loader does not read the signer out of a signed program
            using var cert = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            return cert.Subject;
        }
        catch (Exception) { return null; }
        finally { Marshal.DestroyStructure<FileInfo>(at); Marshal.FreeHGlobal(at); }
    }
}

/// <summary>
/// The virtual cable that lets voice chat hear the pads is VB-CABLE, a free driver from VB-Audio. It is never shipped
/// inside this app: when the person asks, it is fetched from VB-Audio's own site, its signature is checked, and
/// VB-Audio's own installer is opened.
/// </summary>
static class CableSetup
{
    // shortcut: the pack's number is in the address and VB-Audio raises it now and then; if this one goes, Fetch fails and the window offers the web page. Read the current address off that page if that bothers anyone.
    const string Pack = "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip";
    public const string Page = "https://vb-audio.com/Cable/";

    /// <summary>All of Windows' sound is being played into the cable, so the person hears nothing (the cable's installer can cause this).</summary>
    public static bool CableIsTheSpeaker()
    {
        try { using var e = new MMDeviceEnumerator(); using var d = e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); return d.FriendlyName.Contains("cable", StringComparison.OrdinalIgnoreCase); }
        catch (Exception) { return false; }
    }

    /// <summary>Downloads the pack, unpacks it and checks the installer's signature. Returns the installer's path; throws with a sentence for the person.</summary>
    public static async Task<string> Fetch(Action<string> say)
    {
        if (RuntimeInformation.OSArchitecture != Architecture.X64) throw new InvalidOperationException("This PC is not a 64-bit Intel or AMD one. Use the web page to pick the right download.");
        string dir = Path.Combine(Path.GetTempPath(), "switchboard-vbcable-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        say("Downloading from vb-audio.com...");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60), MaxResponseContentBufferSize = 30_000_000 };
        string zip = Path.Combine(dir, "vbcable.zip");
        await File.WriteAllBytesAsync(zip, await http.GetByteArrayAsync(Pack));
        ZipFile.ExtractToDirectory(zip, Path.Combine(dir, "pack"));   // refuses a zip whose paths try to leave the folder
        string setup = Path.Combine(dir, "pack", "VBCABLE_Setup_x64.exe");
        if (!File.Exists(setup)) throw new InvalidOperationException("The download did not hold VB-Audio's installer.");
        say("Checking its signature...");
        return Check(setup);
    }

    /// <summary>The installer is opened only if Windows says its signature is whole and the name on it is VB-Audio's.</summary>
    internal static string Check(string setup)
    {
        string who = Trust.Signer(setup) ?? throw new InvalidOperationException("The download's signature is missing or broken, so it was not opened.");
        if (!who.Contains("BUREL", StringComparison.OrdinalIgnoreCase) && !who.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The download is signed by someone other than VB-Audio, so it was not opened.");
        return setup;
    }
}

/// <summary>The "Voice chat" window: says plainly what the virtual cable is and who makes it, then does each step at a click.</summary>
sealed class VoiceChatForm : Form
{
    readonly Func<Board> board;
    readonly Action rescan;
    readonly FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
    string status = "";

    public VoiceChatForm(Func<Board> board, Action rescan)
    {
        this.board = board; this.rescan = rescan;
        Text = "Sounds in voice chat";
        Icon = Skin.AppIcon;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Controls.Add(flow);
    }

    float S => DeviceDpi / 96f;
    int Px(float v) => (int)(v * S);

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        ClientSize = new Size(Px(620), Px(640));
        flow.Padding = new Padding(Px(18), Px(12), Px(8), Px(12));
        Fill();
    }

    void Fill()
    {
        flow.SuspendLayout();
        foreach (Control c in flow.Controls.Cast<Control>().ToArray()) c.Dispose();
        flow.Controls.Clear();
        int wide = ClientSize.Width - Px(56);
        Label Words(string text, bool head = false, Color? ink = null)
        {
            var l = new Label { Text = text, UseMnemonic = false, AutoSize = true, MaximumSize = new Size(wide, 0), Margin = new Padding(0, head ? Px(12) : 0, 0, Px(5)), ForeColor = ink ?? SystemColors.ControlText };
            if (head) l.Font = new Font(Font.FontFamily, Font.Size * 1.2f, FontStyle.Bold);
            flow.Controls.Add(l);
            return l;
        }
        Button Key(string text, Action click, bool on = true)
        {
            var b = new Button { Text = text, AutoSize = true, MinimumSize = new Size(Px(250), Px(32)), Padding = new Padding(Px(8), 0, Px(8), 0), Margin = new Padding(0, Px(2), 0, Px(6)), Enabled = on };
            b.Click += (_, _) => click();
            flow.Controls.Add(b);
            return b;
        }
        Color good = Color.FromArgb(0, 120, 60), bad = Color.FromArgb(190, 30, 30);
        bool cable = board().VirtualCable != null;

        Words("Streaming? You can skip all of this.", head: true).Margin = new Padding(0, 0, 0, Px(5));
        Words("OBS and Streamlabs usually record what your speakers or headset play (\"Desktop Audio\"), pads included. Play a pad and watch that meter move.");

        Words("Voice chat needs one extra piece", head: true);
        Words("Discord and the voice chat inside games only listen to a microphone. To play pads or music to your friends there, the sound has to arrive as a microphone. " +
              "Windows cannot do that by itself, so Switchboard uses VB-CABLE: a free \"virtual cable\" made by VB-Audio (vb-audio.com), the people behind Voicemeeter.");
        Words("It adds sound devices called CABLE to Windows, and a small settings program of its own. Nothing of theirs starts by itself or keeps running. " +
              "Its driver carries Microsoft's hardware signature, which Windows insists on before it loads any driver. " +
              "It is donationware: free to use, and you can pay its maker what you like.");

        Words("Step 1: the cable", head: true);
        if (cable) Words("\u2713  VB-CABLE is installed.", ink: good);
        else
        {
            Key("Get VB-CABLE from vb-audio.com", GetCable);
            Words("Switchboard downloads it straight from VB-Audio, checks that the signature on it is theirs, and opens their installer. " +
                  "Windows asks \"allow this app to make changes?\" and names the publisher as BUREL VINCENT: that is the person who is VB-Audio. Say Yes " +
                  "(if it asks for a password, a parent has to type it). Click Install Driver. Then restart the PC, open Switchboard and come back to this window.");
            var page = new LinkLabel { Text = "Or open the VB-CABLE web page and do it by hand", AutoSize = true, Margin = new Padding(0, 0, 0, Px(5)) };
            page.LinkClicked += (_, _) => Open(CableSetup.Page);
            flow.Controls.Add(page);
        }
        if (CableSetup.CableIsTheSpeaker())
        {
            Words("Windows is now playing ALL its sound into the cable, so you hear nothing. The cable's installer sometimes causes this. " +
                  "Open the sound settings and, under Output, choose your speakers or headset.", ink: bad);
            Key("Open Windows sound settings", () => Open("ms-settings:sound"));
        }

        Words("Step 2: plug it in", head: true);
        Key("Plug in my pads and my microphone", () =>
        {
            status = !board().PlugVoiceChat(out var mic) ? "No virtual cable found yet."
                : mic != null ? $"\u2713  Done. The pads and \"{mic.Title}\" now have cables to CABLE Input. Wrong microphone? Drag its plug off, and drag a cable from the right one."
                : "\u2713  The pads are plugged in. No microphone was found, so your friends will hear the pads but not you: plug one in, press Rescan, and drag a cable from it to CABLE Input.";
            Fill();
        }, cable);
        if (!cable) Words("(After step 1.)", ink: SystemColors.GrayText);

        Words("Step 3: tell Discord or the game", head: true);
        Words("Discord: User Settings, Voice & Video, Input Device, choose CABLE Output. On the same page turn Noise Suppression off, or Discord cuts your sounds out.\n" +
              "A game or Steam: choose CABLE Output as the microphone.\n" +
              "Leave the output (what you hear) on your own speakers or headset.");
        Words("Keep Switchboard running while you chat (closing its window is fine). When it is not running, your friends hear nothing, not even your voice.");

        if (status.Length > 0) Words(status, ink: status.StartsWith('\u2713') ? good : bad).Margin = new Padding(0, Px(10), 0, 0);
        flow.ResumeLayout();
    }

    /// <summary>Back from Windows' sound settings, or from a restart-less install: what the window says is read again.</summary>
    protected override void OnActivated(EventArgs e) { base.OnActivated(e); if (flow.Controls.Count > 0 && Enabled) Fill(); }

    static void Open(string what) { try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true }); } catch (Exception) { } }

    async void GetCable()
    {
        try
        {
            Enabled = false;
            string setup = await CableSetup.Fetch(said => { status = said; Text = "Sounds in voice chat: " + said; });
            Process.Start(new ProcessStartInfo(setup) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(setup) });
            status = "\u2713  VB-Audio's installer is open. Click Install Driver there, then restart the PC.";
        }
        catch (System.ComponentModel.Win32Exception) { status = "Windows did not open the installer (was the permission question answered No?). Nothing was installed."; }
        catch (Exception e) { status = "That did not work: " + e.Message + "  Use the web page link instead."; }
        if (IsDisposed) return;
        Text = "Sounds in voice chat";
        Enabled = true;
        rescan();
        Fill();
    }
}
