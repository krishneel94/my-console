// Welcome: the first-start pages on the TV (a welcome, connect a controller, the buttons, sign-ins), handing over to
// Selene's own profile steps on a new console. Shown once at the first
// sign-in after setup, while Playnite is in front; Playnite > Utilities > Welcome opens it again.
//   Welcome.exe --first-run   exit unless this is the first time (done.txt empty) and Playnite is in front
// Right / A goes on, Left goes back, B twice leaves. The keyboard works too (arrows, Enter, Esc).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

class Welcome : Form
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, int f, IntPtr e);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    const int UP = 1, DOWN = 2, LEFT = 4, RIGHT = 8, A = 0x1000, B = 0x2000;

    const string Dir = @"C:\ProgramData\Welcome", Done = Dir + @"\done.txt";
    static readonly bool Xbox = File.Exists(@"C:\ProgramData\AudioLab\controller.txt") && File.ReadAllText(@"C:\ProgramData\AudioLab\controller.txt").Trim() == "xbox";
    static readonly string KA = Xbox ? "A" : "✕", KB = Xbox ? "B" : "○", KY = Xbox ? "Y" : "△", Start = Xbox ? "Menu" : "Options";
    static readonly Color bg = Color.FromArgb(18, 19, 21), card = Color.FromArgb(34, 37, 42), cardOn = Color.FromArgb(58, 62, 70),
        ink = Color.FromArgb(242, 243, 245), mute = Color.FromArgb(140, 146, 156);

    static string Local(string p) { return Environment.ExpandEnvironmentVariables(p); }
    // Sign-ins: name, how it goes with only a controller, the app (shown only when installed)
    static readonly string[][] Apps = {
        new[] { "YouTube", "Sign in, and it shows a code. Enter it at yt.be/activate on your phone.", @"%LOCALAPPDATA%\Programs\VacuumTube\VacuumTube.exe", "--fullscreen" },
        new[] { "NuvioDeck", "Sign in to your Nuvio account. L3 + " + Start + " opens the keyboard; R3 in it types what you say.", @"C:\Program Files\NuvioDeck\NuvioDeck.exe", "" },
        new[] { "Spotify", "Log in with your email and ask for a code instead of a password.", @"%APPDATA%\Spotify\Spotify.exe", "" },
        new[] { "Steam", "Scan the code on screen with the Steam app on your phone. No typing.", @"%ProgramFiles(x86)%\Steam\steam.exe", "-gamepadui", "steamwebhelper" },
        new[] { "Epic Games", "Sign in with your email. L3 + " + Start + " opens the keyboard.", @"%ProgramFiles(x86)%\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe", "", "EpicWebHelper" },
    };
    static readonly string[][] Buttons = Xbox ? new[] {
        new[] { "A", "Start a tile, or click in apps" }, new[] { "B", "Back" }, new[] { "Y", "Search" },
        new[] { "L3 + Menu", "On-screen keyboard. In it, R3 types what you say" }, new[] { "Left stick", "Mouse pointer in apps" },
    } : new[] {
        new[] { "✕", "Start a tile, or click in apps" }, new[] { "○", "Back" }, new[] { "△", "Search" },
        new[] { "PS", "Switch apps. Press it twice for the last one" }, new[] { "Mute", "Close the app in front" },
        new[] { "L3 + Options", "On-screen keyboard. In it, R3 types what you say" }, new[] { "Left stick", "Mouse pointer in apps" },
        new[] { "Touchpad swipe", "Volume" },
    };

    readonly List<string[]> apps = new List<string[]>();
    readonly List<int> pages = new List<int>();   // 4 welcome, 0 controller, 1 buttons, 2 sign-ins, 3 done
    int page, row; bool leaving; ushort last; int held; DateTime repeatAt = DateTime.MaxValue;
    string padNote = "";
    Process pairing;

    static readonly string SeleneData = Environment.ExpandEnvironmentVariables(@"%APPDATA%\Playnite\ExtensionsData\cd424c29-97f4-4dd0-aa66-4d8e01cc8724");
    static bool SelenePending { get { return Directory.Exists(SeleneData) && !File.Exists(Path.Combine(SeleneData, "profiles.json")); } }

    static bool PadConnected() { XSTATE s; for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0) return true; return false; }

    Welcome()
    {
        Text = "Welcome"; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; BackColor = bg; DoubleBuffered = true; KeyPreview = true; TopMost = true;
        foreach (var a in Apps) if (File.Exists(Local(a[2]))) apps.Add(a);
        pages.Add(4);   // the welcome itself
        if (!PadConnected()) pages.Add(0);
        pages.Add(1); if (apps.Count > 0) pages.Add(2); pages.Add(3);
        var t = new System.Windows.Forms.Timer { Interval = 33 }; t.Tick += (s, e) => Poll(); t.Start();
        KeyDown += (s, e) => Press(e.KeyCode == Keys.Up ? UP : e.KeyCode == Keys.Down ? DOWN : e.KeyCode == Keys.Left ? LEFT : e.KeyCode == Keys.Right ? RIGHT
            : e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space ? A : e.KeyCode == Keys.Escape ? B : 0);
        FormClosed += (s, e) => StopPairing();
        Shown += (s, e) => { Front(Handle); ShowPage(); };
    }

    int Page { get { return pages[page]; } }

    void ShowPage()
    {
        row = 0;
        if (Page == 0) StartPairing(); else StopPairing();
        Invalidate();
    }

    // Pairs the first controller put in pairing mode while this page is up (Bluetooth.exe --pair-pad, 20 s at a time)
    void StartPairing()
    {
        if (pairing != null && !pairing.HasExited) return;
        var bt = @"C:\ProgramData\Bluetooth\Bluetooth.exe"; if (!File.Exists(bt)) return;
        pairing = Process.Start(new ProcessStartInfo(bt, "--pair-pad 20") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
    }
    void StopPairing() { try { if (pairing != null && !pairing.HasExited) pairing.Kill(); } catch { } pairing = null; }

    void Next() { if (page < pages.Count - 1) { page++; leaving = false; ShowPage(); } else Finish(); }
    void Finish()
    {
        try { Directory.CreateDirectory(Dir); File.WriteAllText(Done, DateTime.Now.ToString("s")); } catch { }
        foreach (var q in Process.GetProcessesByName("Playnite.FullscreenApp")) if (q.MainWindowHandle != IntPtr.Zero) { Front(q.MainWindowHandle); break; }   // the pad goes back to Playnite (Selene's profile steps)
        Close();
    }

    void Press(int b)
    {
        if (b == 0) return;
        if ((b & B) != 0) { if (leaving || Page == 3) Finish(); else { leaving = true; Invalidate(); } return; }
        leaving = false;
        if ((b & LEFT) != 0 && page > 0) { page--; ShowPage(); return; }
        if (Page == 2 && (b & (UP | DOWN)) != 0) { row = Math.Max(0, Math.Min(apps.Count - 1, row + ((b & DOWN) != 0 ? 1 : -1))); Invalidate(); return; }
        if (Page == 2 && (b & A) != 0) { Open(apps[row]); return; }
        if ((b & (A | RIGHT)) != 0) Next();
        Invalidate();
    }

    // Opens an app and comes back on this page when it closes (Mute or the app's own exit)
    void Open(string[] app)
    {
        Process p;
        try { p = Process.Start(new ProcessStartInfo(Local(app[2]), app[3]) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Local(app[2])) }); }
        catch { return; }
        // hand the front to the app while Welcome still has it (Windows won't let a background start take it), then step aside
        TopMost = false;
        var names = new List<string> { Path.GetFileNameWithoutExtension(Local(app[2])) }; if (app.Length > 4) names.Add(app[4]);   // and the process that draws its window
        Func<IntPtr> window = () => { foreach (var n in names) foreach (var q in Process.GetProcessesByName(n)) { q.Refresh(); if (q.MainWindowHandle != IntPtr.Zero) return q.MainWindowHandle; } return IntPtr.Zero; };
        IntPtr win = IntPtr.Zero;
        for (var end = DateTime.Now.AddSeconds(15); win == IntPtr.Zero && DateTime.Now < end; Thread.Sleep(250)) win = window();
        away = true;
        if (win != IntPtr.Zero) Front(win);
        Hide();
        // back when the app's window closes (Steam and Epic stay running in the tray), or when it exits
        new Thread(() =>
        {
            Func<bool> open = () => window() != IntPtr.Zero;
            for (var wait = DateTime.Now.AddSeconds(30); !open() && DateTime.Now < wait; ) Thread.Sleep(500);   // still starting
            while (open()) Thread.Sleep(1000);
            BeginInvoke((Action)(() => { away = false; TopMost = true; Show(); Front(Handle); }));
        }) { IsBackground = true }.Start();
    }

    // Windows only lets the window in front pass the front on; joining its input (and the target's) lets us, as Console Pad does
    static void Front(IntPtr h)
    {
        uint pid, them = GetWindowThreadProcessId(GetForegroundWindow(), out pid), me = GetCurrentThreadId(), to = GetWindowThreadProcessId(h, out pid);
        AttachThreadInput(me, them, true); AttachThreadInput(me, to, true);
        keybd_event(0x12, 0, 0, IntPtr.Zero); SetForegroundWindow(h); keybd_event(0x12, 0, 2, IntPtr.Zero);
        AttachThreadInput(me, to, false); AttachThreadInput(me, them, false);
    }

    bool away;   // an app Welcome opened is in front
    DateTime refront = DateTime.MinValue;
    void Poll()
    {
        if (Visible && !away && GetForegroundWindow() != Handle && DateTime.Now > refront) { refront = DateTime.Now.AddSeconds(1); Front(Handle); }
        if (Page == 0)
        {
            if (PadConnected()) { Next(); return; }
            if (pairing != null && pairing.HasExited)
            {
                var o = pairing.StandardOutput.ReadToEnd().Trim();
                padNote = pairing.ExitCode == 2 ? "This PC has no Bluetooth. Use the USB cable." : o.StartsWith("Paired") || o.StartsWith("Press") ? o : "";
                pairing = null; if (!padNote.StartsWith("This PC")) StartPairing();
                Invalidate();
            }
        }
        if (!Visible) return;
        XSTATE s; int b = 0;
        for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0)
        {
            b |= s.Pad.Buttons & 0xF000; int d = s.Pad.Buttons & 15;
            if (s.Pad.LX < -16000) d |= LEFT; if (s.Pad.LX > 16000) d |= RIGHT; if (s.Pad.LY > 16000) d |= UP; if (s.Pad.LY < -16000) d |= DOWN;
            b |= d;
        }
        int pressed = b & ~last; last = (ushort)b;
        int dir = b & 15;
        if (dir != held) { held = dir; repeatAt = DateTime.Now.AddMilliseconds(450); }
        else if (dir != 0 && DateTime.Now >= repeatAt) { repeatAt = DateTime.Now.AddMilliseconds(160); pressed |= dir; }
        Press(pressed);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float W = ClientSize.Width, H = ClientSize.Height, u = Math.Min(H / 1080f, W / 1920f), x = 260 * u, y = 190 * u;
        using (var title = new Font("Segoe UI Semibold", 64 * u, GraphicsUnit.Pixel)) using (var big = new Font("Segoe UI Semibold", 34 * u, GraphicsUnit.Pixel))
        using (var text = new Font("Segoe UI", 34 * u, GraphicsUnit.Pixel)) using (var small = new Font("Segoe UI", 26 * u, GraphicsUnit.Pixel))
        using (var sym = new Font("Segoe UI Symbol", 36 * u, GraphicsUnit.Pixel))
        using (var inkB = new SolidBrush(ink)) using (var muteB = new SolidBrush(mute))
        {
            string head, hint;
            switch (Page)
            {
                case 0:
                    head = "Connect a controller"; hint = "No controller? Enter skips with the keyboard";
                    g.DrawString("Plug it in with its USB cable,", text, inkB, x, y + 150 * u);
                    g.DrawString(Xbox ? "or hold its pair button until the light flashes quickly." : "or hold Create and PS until the light flashes quickly.", text, inkB, x, y + 205 * u);
                    g.DrawString(Xbox ? "Already paired? Press the Xbox button." : "Already paired? Press PS.", text, inkB, x, y + 260 * u);
                    g.DrawString(padNote.StartsWith("Paired") || padNote.StartsWith("This PC") ? padNote : "Looking for it…", small, muteB, x, y + 340 * u);
                    break;
                case 1:
                    head = "The buttons"; hint = KA + "  next        " + KB + "  do this later";
                    for (int i = 0; i < Buttons.Length; i++)
                    {
                        float ry = y + 140 * u + i * 66 * u;
                        g.DrawString(Buttons[i][0], Buttons[i][0].Length == 1 && Buttons[i][0][0] > 0x2000 ? sym : big, inkB, x, ry);
                        g.DrawString(Buttons[i][1], text, muteB, x + 380 * u, ry);
                    }
                    break;
                case 2:
                    head = "Sign in"; hint = KA + "  open        D-pad →  next        " + KB + "  do this later";
                    for (int i = 0; i < apps.Count; i++)
                    {
                        float ry = y + 130 * u + i * 118 * u; bool on = i == row;
                        using (var br = new SolidBrush(on ? cardOn : card)) g.FillRectangle(br, x - 30 * u, ry - 14 * u, W - 2 * x + 60 * u, 104 * u);
                        if (on) using (var pen = new Pen(ink, 3 * u)) g.DrawRectangle(pen, x - 30 * u, ry - 14 * u, W - 2 * x + 60 * u, 104 * u);
                        g.DrawString(apps[i][0], big, inkB, x, ry);
                        g.DrawString(apps[i][1], small, on ? inkB : muteB, x, ry + 46 * u);
                    }
                    g.DrawString("Close an app with " + (Xbox ? "its own exit" : "Mute") + " to come back here.", small, muteB, x, y + 130 * u + apps.Count * 118 * u + 6 * u);
                    break;
                case 4:
                    head = "Welcome!"; hint = KA + "  start        " + KB + "  do this later";
                    g.DrawString("A few quick things to get your console ready:", text, inkB, x, y + 150 * u);
                    g.DrawString((PadConnected() ? "" : "your controller, ") + "the buttons, your apps, then your profile.", text, muteB, x, y + 205 * u);
                    break;
                default:
                    if (SelenePending)
                    {
                        head = "Next: your profile"; hint = KA + "  continue";
                        g.DrawString("Pick a name, a picture and a look.", text, inkB, x, y + 150 * u);
                        g.DrawString("This is in Playnite > Utilities > Welcome if you want it again.", text, muteB, x, y + 205 * u);
                    }
                    else
                    {
                        head = "That's it"; hint = KA + "  done";
                        g.DrawString("Playnite > Utilities > Welcome shows this again.", text, inkB, x, y + 150 * u);
                        g.DrawString("Sound, picture and Bluetooth have their own tiles there too.", text, muteB, x, y + 205 * u);
                    }
                    break;
            }
            g.DrawString(head, title, inkB, x - 4 * u, y);
            if (leaving) hint = "Press " + KB + " again to do this later: it's in Playnite > Utilities > Welcome.";
            var hs = g.MeasureString(hint, small);
            g.DrawString(hint, small, leaving ? inkB : muteB, (W - hs.Width) / 2, H - 120 * u);
            float dot = 14 * u, dx = (W - pages.Count * dot * 2.4f) / 2;
            for (int i = 0; i < pages.Count; i++) using (var br = new SolidBrush(i == page ? ink : card)) g.FillEllipse(br, dx + i * dot * 2.4f, H - 170 * u, dot, dot);
        }
    }

    static bool PlayniteInFront()
    {
        uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        try { return Process.GetProcessById((int)pid).ProcessName.StartsWith("Playnite"); } catch { return false; }
    }

    [STAThread]
    static void Main(string[] args)
    {
        bool created; using (var one = new Mutex(true, "my-console-welcome", out created)) { if (!created) return; Run(args); }
    }

    static void Run(string[] args)
    {
        if (args.Length > 0 && args[0] == "--first-run")
        {
            if (File.Exists(Done) && new FileInfo(Done).Length > 0) return;
            if (Array.IndexOf(args, "--now") >= 0) { SetProcessDPIAware(); Application.EnableVisualStyles(); Application.Run(new Welcome()); return; }   // started by the boot (ConsoleIntro), right after the intro
            var end = DateTime.Now.AddMinutes(2);   // never over an app someone already opened; it tries again at the next sign-in
            while (!PlayniteInFront()) { if (DateTime.Now > end) return; Thread.Sleep(2000); }
        }
        SetProcessDPIAware(); Application.EnableVisualStyles(); Application.Run(new Welcome());
    }
}
