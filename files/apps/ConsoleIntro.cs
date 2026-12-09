// Console-style boot intro: plays a short video full screen, then starts the real shell (Playnite) and stays
// alive until it exits (Windows restarts the shell process if it ends, so we must not exit early).
//   ConsoleIntro.exe <program-to-start> [args...]      intro.frames (packed JPEG frames) is read from this exe's folder
//   ConsoleIntro.exe --test                            just play the intro
//   ConsoleIntro.exe --playnite-horizontal <program>   also switch Playnite fullscreen to its horizontal layout first
//   (it always keeps Playnite full screen under the apps it starts, and runs before-playnite.ps1 from its folder first)
//   ConsoleIntro.exe --start-explorer <program>        once Playnite is on screen, start Explorer behind it (taskbar,
//                                                      Store apps, notifications) so the desktop is never seen
// Any key, mouse click or controller button skips the intro.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

public static class ConsoleIntro
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);

    [STAThread]
    public static int Main(string[] args)
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        string video = Path.Combine(dir, "intro.frames");
        bool test = args.Length > 0 && args[0] == "--test";
        bool startExplorer = false, horizontal = false;
        while (args.Length > 0 && args[0].StartsWith("--") && args[0] != "--test")
        {
            if (args[0] == "--playnite-horizontal") horizontal = true;
            else if (args[0] == "--start-explorer") startExplorer = true;
            args = args.Skip(1).ToArray();
        }
        if (!test) PlayniteSettings(horizontal);
        var before = test ? null : BeforePlaynite(dir);
        if (File.Exists(video)) { try { PlayIntro(video); } catch (Exception e) { Log("intro error: " + e); } } else Log("no intro.frames");
        if (test || args.Length == 0) return 0;

        if (before != null) before.WaitForExit(10000);
        var psi = new ProcessStartInfo(args[0], string.Join(" ", args.Skip(1).Select(a => a.Contains(" ") ? "\"" + a + "\"" : a)))
        { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(args[0]) ?? dir };
        var p = Process.Start(psi);
        // a new console's Welcome comes straight after the intro, over Playnite while it loads (it exits at once if already seen)
        string welcome = @"C:\ProgramData\Welcome\Welcome.exe";
        if (File.Exists(welcome)) try { Process.Start(new ProcessStartInfo(welcome, "--first-run --now") { UseShellExecute = false }); } catch (Exception e) { Log("welcome: " + e.Message); }
        if (startExplorer) StartExplorerBehindPlaynite();
        // Stay alive as long as the shell app runs; Playnite restarts itself through a new process, so follow by name.
        string name = Path.GetFileNameWithoutExtension(args[0]);
        p.WaitForExit();
        while (true)
        {
            System.Threading.Thread.Sleep(3000);
            if (Process.GetProcessesByName(name).Length == 0 && Process.GetProcessesByName("Playnite.FullscreenApp").Length == 0
                && Process.GetProcessesByName("Playnite.DesktopApp").Length == 0) break;
        }
        return 0;
    }

    // Wait until Playnite's full-screen window is up (or 45 s), then start Explorer as the desktop underneath it.
    static void StartExplorerBehindPlaynite()
    {
        try
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 45)
            {
                if (Process.GetProcessesByName("Playnite.FullscreenApp").Any(x => x.MainWindowHandle != IntPtr.Zero)) break;
                System.Threading.Thread.Sleep(500);
            }
            System.Threading.Thread.Sleep(3000);
            if (Process.GetProcessesByName("explorer").Length == 0)
            {
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false });
                Log("explorer started behind Playnite after " + (int)sw.Elapsed.TotalSeconds + " s");
            }
        }
        catch (Exception e) { Log("start explorer: " + e.Message); }
    }

    // Playnite saves its in-memory settings on exit, so toggles in the theme can stick; reset these every boot:
    // staying full screen under apps it starts (minimized, closing an app showed the desktop), and the horizontal layout.
    static void PlayniteSettings(bool horizontal)
    {
        try
        {
            string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Playnite", "fullscreenConfig.json");
            if (!File.Exists(f)) return;
            string s = File.ReadAllText(f);
            string t = !horizontal ? s : System.Text.RegularExpressions.Regex.Replace(s, "(\"HorizontalLayout\"\\s*:\\s*)false", "${1}true");
            t = System.Text.RegularExpressions.Regex.Replace(t, "(\"MinimizeAfterGameStartup\"\\s*:\\s*)true", "${1}false");
            if (t != s) { File.WriteAllText(f, t); Log("Playnite settings reset"); }
        }
        catch (Exception e) { Log("Playnite settings: " + e.Message); }
    }

    // before-playnite.ps1 next to this exe (my-console's Selene settings), run while the intro plays
    static Process BeforePlaynite(string dir)
    {
        string f = Path.Combine(dir, "before-playnite.ps1");
        if (!File.Exists(f)) return null;
        try { return Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + f + "\"") { UseShellExecute = false, CreateNoWindow = true }); }
        catch (Exception e) { Log("before-playnite: " + e.Message); return null; }
    }

    static void Log(string m)
    {
        try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "ConsoleIntro.log"), DateTime.Now.ToString("s") + " " + m + Environment.NewLine); } catch { }
    }

    // intro.frames: [u32 count][u32 fps] then per frame [u32 length][JPEG bytes]. Plain JPEG frames need no codecs.
    static void PlayIntro(string path)
    {
        var frames = new System.Collections.Generic.List<byte[]>(); int fps;
        using (var r = new BinaryReader(File.OpenRead(path)))
        {
            int count = r.ReadInt32(); fps = r.ReadInt32();
            for (int i = 0; i < count; i++) frames.Add(r.ReadBytes(r.ReadInt32()));
        }
        if (frames.Count == 0 || fps <= 0) return;
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        var img = new System.Windows.Controls.Image { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        var win = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, WindowState = WindowState.Maximized,
            Topmost = true, Background = Brushes.Black, Content = img, Cursor = Cursors.None, ShowInTaskbar = false
        };
        Action done = () => { if (win.IsVisible) win.Close(); };
        win.KeyDown += (s, e) => done();
        win.MouseDown += (s, e) => done();
        Func<int, System.Windows.Media.Imaging.BitmapSource> decode = i =>
        {
            var bi = new System.Windows.Media.Imaging.BitmapImage();
            bi.BeginInit(); bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bi.StreamSource = new MemoryStream(frames[i]); bi.EndInit(); bi.Freeze();
            return bi;
        };
        var clock = new Stopwatch();
        var pads = new XGAMEPAD[4]; var seen = new bool[4];
        int shown = -1;
        var tick = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(1000.0 / fps / 2) };
        tick.Tick += (s, e) =>
        {
            int f = (int)(clock.Elapsed.TotalSeconds * fps);
            if (f >= frames.Count) { tick.Stop(); done(); return; }
            if (f != shown) { img.Source = decode(f); shown = f; }
            for (int i = 0; i < 4; i++)
            {
                XSTATE st; if (XInputGetState(i, out st) != 0) continue;
                if (seen[i] && st.Pad.Buttons != 0 && st.Pad.Buttons != pads[i].Buttons) { done(); return; }
                pads[i] = st.Pad; seen[i] = true;
            }
        };
        win.Loaded += (s, e) => { img.Source = decode(0); shown = 0; clock.Start(); tick.Start(); win.Activate(); Log("intro playing, " + frames.Count + " frames"); };
        app.Run(win);
    }
}
