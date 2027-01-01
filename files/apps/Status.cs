// Console status: a light per part of the console (the pad, its helpers, sound, streaming, the scheduled jobs), with
// a line saying what's wrong when something is. Only parts that are installed show. ✕ checks again, ○ closes,
// the D-pad scrolls. The keyboard works too (Enter, Esc, arrows).
//   Status.exe --text            the rows as text, for checking over SSH
//   Status.exe --snapshot <png>  draws the screen into a picture instead of showing it
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

class Status : Form
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    static readonly bool Xbox = File.Exists(@"C:\ProgramData\AudioLab\controller.txt") && File.ReadAllText(@"C:\ProgramData\AudioLab\controller.txt").Trim() == "xbox";
    static readonly string KA = Xbox ? "A" : "✕", KB = Xbox ? "B" : "○";
    static readonly Color bg = Color.FromArgb(18, 19, 21), card = Color.FromArgb(34, 37, 42), ink = Color.FromArgb(242, 243, 245),
        mute = Color.FromArgb(140, 146, 156), good = Color.FromArgb(30, 215, 96), warn = Color.FromArgb(255, 176, 32), bad = Color.FromArgb(255, 92, 80);

    class Row { public string Name, State, Why; public int Level; }   // 0 fine, 1 worth a look, 2 broken
    List<Row> rows = new List<Row>(); string checkedAt = "Checking…"; int top; ushort last; DateTime repeatAt = DateTime.MaxValue; volatile bool busy;

    Status()
    {
        Text = "Console status"; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; BackColor = bg; DoubleBuffered = true; KeyPreview = true; TopMost = true;
        Recheck(); var t = new System.Windows.Forms.Timer { Interval = 33 }; t.Tick += (s, e) => Poll(); t.Start();
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); else if (e.KeyCode == Keys.Enter) Recheck(); else if (e.KeyCode == Keys.Down) Shift(1); else if (e.KeyCode == Keys.Up) Shift(-1); };
    }

    void Recheck()
    {
        if (busy) return; busy = true; checkedAt = "Checking…"; Invalidate();
        new Thread(() => { var r = Check(); BeginInvoke((Action)(() => { rows = r; checkedAt = "Checked " + DateTime.Now.ToString("HH:mm:ss"); busy = false; Shift(0); Invalidate(); })); }) { IsBackground = true }.Start();
    }
    void Shift(int d) { top = Math.Max(0, Math.Min(Math.Max(0, rows.Count - Fit()), top + d)); Invalidate(); }
    int Fit() { float u = Math.Min(ClientSize.Height / 1080f, ClientSize.Width / 1920f); return Math.Max(1, (int)((ClientSize.Height - 400 * u) / (104 * u))); }

    void Poll()
    {
        XSTATE s; ushort b = 0; for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0) b |= s.Pad.Buttons;
        ushort down = (ushort)(b & ~last); last = b;
        if ((down & 0x2000) != 0) { Close(); return; }
        if ((down & 0x1000) != 0) Recheck();
        int dir = (b & 2) != 0 ? 1 : (b & 1) != 0 ? -1 : 0;   // D-pad down / up, repeating while held
        if ((down & 3) != 0) { Shift(dir); repeatAt = DateTime.Now.AddMilliseconds(350); }
        else if (dir != 0 && DateTime.Now >= repeatAt) { Shift(dir); repeatAt = DateTime.Now.AddMilliseconds(120); }
    }

    // ---- the checks ----

    static Row R(string name, int level, string state, string why) { return new Row { Name = name, Level = level, State = state, Why = why }; }
    static Dictionary<string, string> Commands()   // running programs: name -> command line (the first copy)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try { using (var q = new ManagementObjectSearcher("SELECT Name, CommandLine FROM Win32_Process")) foreach (ManagementObject p in q.Get()) { var n = Path.GetFileNameWithoutExtension(p["Name"] + ""); if (!d.ContainsKey(n)) d[n] = p["CommandLine"] + ""; } }
        catch { foreach (var p in Process.GetProcesses()) if (!d.ContainsKey(p.ProcessName)) d[p.ProcessName] = ""; }
        return d;
    }
    // scheduled tasks: name -> { status, last run, last result }
    static Dictionary<string, string[]> Tasks()
    {
        var d = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var p = Process.Start(new ProcessStartInfo("schtasks.exe", "/query /fo csv /v /nh") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true, StandardOutputEncoding = Encoding.Default });
            string line;
            while ((line = p.StandardOutput.ReadLine()) != null)
            {
                var f = Csv(line); if (f.Count < 7 || !f[1].StartsWith("\\") || f[1].IndexOf('\\', 1) > 0) continue;   // top-level tasks only
                if (!d.ContainsKey(f[1].Substring(1))) d[f[1].Substring(1)] = new[] { f[3], f[5], f[6] };
            }
        }
        catch { }
        return d;
    }
    static List<string> Csv(string l)
    {
        var f = new List<string>(); var sb = new StringBuilder(); bool q = false;
        foreach (char c in l) { if (c == '"') q = !q; else if (c == ',' && !q) { f.Add(sb.ToString()); sb.Clear(); } else sb.Append(c); }
        f.Add(sb.ToString()); return f;
    }
    static string Read(string path) { try { return File.ReadAllText(path).Trim(); } catch { return ""; } }

    static List<Row> Check()
    {
        var rows = new List<Row>(); var run = Commands(); var tasks = Tasks();
        string pf = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory), "Program Files"), pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        Func<string, bool> up = n => run.ContainsKey(n);
        // a program that a sign-in task starts: running, or why not
        Action<string, string, string, string> app = (name, proc, task, what) =>
        {
            if (up(proc)) { rows.Add(R(name, 0, "Running", what)); return; }
            string[] t; string why = tasks.TryGetValue(task, out t) ? (t[0] == "Disabled" ? "Its sign-in task \"" + task + "\" is turned off." : "Not running. It starts when you sign in; restarting the PC brings it back.") : "Not running, and no sign-in task starts it.";
            rows.Add(R(name, 2, "Stopped", why));
        };

        // the pad
        // its folder is admins-only, so the task or the running program tells it's there
        if (tasks.ContainsKey("DS4Windows") || up("DS4Windows") || File.Exists(Path.Combine(pf, @"DS4Windows\DS4Windows.exe")))
        {
            app("DS4Windows", "DS4Windows", "DS4Windows", "Turns the PlayStation pad into an Xbox pad for games and apps.");
            if (up("viiper") || Read(Path.Combine(roaming, @"DS4Windows\Profiles.xml")).Contains("Viiper"))   // DS4Windows 5 (VIIPER) only
                rows.Add(up("viiper") ? R("VIIPER", 0, "Running", "The virtual pad, speaker and mic behind DS4Windows.") : R("VIIPER", up("DS4Windows") ? 2 : 1, "Stopped", "DS4Windows starts it; restart DS4Windows if the pad doesn't work."));
            var pads = Pads();
            if (pads == null) rows.Add(R("Controller", up("DS4Windows") ? 1 : 2, "Unknown", "DS4Windows didn't answer, so the pad's state isn't known."));
            else if (pads.Count == 0) rows.Add(R("Controller", 1, "Off", "No pad is connected. Press PS to turn it on."));
            else foreach (var kv in pads)
                {
                    byte v = kv.Value; string charge = v == 0xEE ? "charging" : v == 0xEF ? "charged" : "battery " + new[] { "empty", "almost empty", "low", "medium", "high", "full" }[Math.Min((int)v, 5)];
                    rows.Add(R("Controller " + (kv.Key + 1), v <= 2 && v != 0 ? 1 : 0, "Connected", "Connected, " + charge + "."));
                }
            string profile = Read(Path.Combine(roaming, @"DS4Windows\Profiles\Default.xml"));
            if (profile.Contains("<EnableMicrophonePassthrough>true</EnableMicrophonePassthrough>"))
            {
                int peak = MicPeak("DualSens");
                rows.Add(peak < 0 ? R("Pad mic", 1, "Missing", "Windows has no pad mic right now. It appears when the pad is on.")
                    : peak > 300 ? R("Pad mic", 0, "Hearing", "The pad's mic is sending sound.")
                    : R("Pad mic", 1, "Silent", "The pad's mic sent only silence just now. Say something and check again; if it stays silent, restart DS4Windows."));
            }
        }
        // the console's own helpers
        if (File.Exists(@"C:\ProgramData\ConsolePad\ConsolePad.exe"))
        {
            string cmd; bool on = run.TryGetValue("ConsolePad", out cmd);
            app("ConsolePad", "ConsolePad", "Console Pad", "The keyboard, PS app switcher and pad cards" + (on && cmd.Contains("--listen") ? ", and it's listening for \"hey console\"." : "."));
        }
        string handy = Path.Combine(local, @"Handy\handy.exe");
        if (File.Exists(handy)) app("Handy", "handy", "Handy", "Voice typing (R3), offline.");
        if (File.Exists(Path.Combine(pf86, @"Joyxoff\Joyxoff.exe"))) app("JoyXoff", "Joyxoff", "JoyXoff", "The pointer and keys in apps that don't read the pad.");
        if (File.Exists(Path.Combine(local, @"Playnite\Playnite.FullscreenApp.exe")))
            rows.Add(up("Playnite.FullscreenApp") ? R("Playnite", 0, "Running", "The console's home screen.") : R("Playnite", 1, "Closed", "The home screen isn't open. Signing out and in brings it back."));
        // sound
        if (File.Exists(@"C:\ProgramData\AudioLab\AudioLab.exe"))
        {
            string cmd; bool watching = run.TryGetValue("AudioLab", out cmd) && cmd.Contains("--watch");
            rows.Add(watching ? R("Sound watcher", 0, "Running", "Keeps the TV as the output and switches the upmix for stereo and surround.")
                : R("Sound watcher", 2, "Stopped", "Audio Lab's watcher isn't running, so the upmix won't follow what's playing. Its sign-in task is \"Sound Output\"."));
        }
        if (File.Exists(Path.Combine(pf, @"EqualizerAPO\EqualizerAPO.dll"))) rows.Add(Eapo(Read(@"C:\ProgramData\AudioLab\output.txt")));
        string snd = Read(@"C:\ProgramData\AudioLab\tv-sound.txt");   // Audio Lab's check of the TV's sound card
        if (File.Exists(@"C:\ProgramData\AudioLab\output.txt"))
            rows.Add(snd.Length == 0 ? R("TV sound", 0, "OK", "The TV's sound card is working.")
                : R("TV sound", 2, snd.StartsWith("restart:") ? "Needs a restart" : "Problem", snd.Substring(snd.IndexOf(':') + 1).Trim() + (snd.StartsWith("restart:") ? ". Restart the PC (Utilities > Power)." : ".")));
        // remote play
        Action<string, string, string> service = (name, svc, what) =>
        {
            try { using (var s = new ServiceController(svc)) { var st = s.Status; rows.Add(st == ServiceControllerStatus.Running ? R(name, 0, "Running", what) : R(name, 2, "Stopped", "Its service (" + svc + ") is " + st.ToString().ToLower() + ".")); } }
            catch { }   // not installed
        };
        service("Sunshine", "SunshineService", "Game streaming to Moonlight.");
        service("Tailscale", "Tailscale", "Reaches this PC from anywhere, for Moonlight and SSH.");
        if (File.Exists(@"C:\ProgramData\LocalLLM\swap\llama-swap.exe"))
            rows.Add(!up("llama-swap") && up("LocalAI") ? R("Local AI", 0, "Paused", "Off the graphics card while a video or game runs; back when it closes.")
                : !up("llama-swap") ? R("Local AI", 2, "Stopped", "The chat page on port 8080 isn't running. Its sign-in task is \"Local AI\".")
                : R("Local AI", 0, up("llama-server") ? "Loaded" : "Ready", "Chat page on port 8080" + (up("llama-server") ? ", model in the graphics card's memory." : "; the model loads on the first message.")));
        // scheduled jobs
        foreach (var t in new[] { new[] { "TV Wake", "Turns the TV on when the PC starts or wakes." }, new[] { "Drive Health", "Checks the drives daily." },
            new[] { "NuvioDeck Patch", "Puts NuvioDeck's controller fixes back after an update." }, new[] { "Equalizer APO attach", "Reattaches the sound tuning when Windows renames the TV output." },
            new[] { "my-console Update", "Installs new my-console releases." } })
        {
            string[] s; if (!tasks.TryGetValue(t[0], out s)) continue;
            string res = s[2].Trim(), when = s[1].Contains("1999") || s[1] == "N/A" ? "never" : s[1];
            if (s[0] == "Disabled") rows.Add(R(t[0], 1, "Off", "This task is turned off."));
            else if (res == "0" || res == "267009") rows.Add(R(t[0], 0, "OK", t[1] + " Last ran " + when + "."));
            else if (res == "267011") rows.Add(R(t[0], 0, "Waiting", t[1] + " It hasn't needed to run yet."));
            else rows.Add(R(t[0], 2, "Failed", "Its last run (" + when + ") ended with code " + res + "."));
        }
        if (File.Exists(@"C:\ProgramData\Drives\drives.json"))
        {
            string alert = Read(@"C:\ProgramData\Drives\alert.txt");
            rows.Add(alert.Length == 0 ? R("Drives", 0, "Healthy", "No drive needs attention.") : R("Drives", alert.Contains("failing") || alert.Contains("can't read") ? 2 : 1, "Attention", alert));
        }
        return rows;
    }

    // Equalizer APO on the output Audio Lab uses (the TV): what eapo-attach.ps1 checks
    static Row Eapo(string match)
    {
        const string eapo = "{EACD2258-FCAC-4FF4-B36D-419E924A6D79}", fx5 = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},5", name = "{a45c254e-df1c-4efd-8020-67d146a850e0},2";
        if (match.Length == 0) return R("Equalizer APO", 1, "Unknown", "Audio Lab hasn't picked an output yet.");
        try
        {
            using (var render = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render"))
                foreach (var id in render.GetSubKeyNames())
                    using (var k = render.OpenSubKey(id)) using (var p = k.OpenSubKey("Properties")) using (var fx = k.OpenSubKey("FxProperties"))
                    {
                        if (Convert.ToInt32(k.GetValue("DeviceState", 0)) != 1 || p == null || !(p.GetValue(name) + "").ToLower().Contains(match.ToLower())) continue;
                        return fx != null && (fx.GetValue(fx5) + "") == eapo ? R("Equalizer APO", 0, "Attached", "On " + p.GetValue(name) + ": the upmix and your tuning apply.")
                            : R("Equalizer APO", 2, "Not attached", "Not on " + p.GetValue(name) + ", so the upmix and tuning are off. Restarting the PC reattaches it.");
                    }
        }
        catch { }
        return R("Equalizer APO", 1, "No output", "No active output named \"" + match + "\" (is the TV on?).");
    }

    // Each connected pad's battery from DS4Windows' DSU server (port 26760); null when it doesn't answer
    static SortedDictionary<int, byte> Pads()
    {
        try
        {
            using (var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                udp.Connect(IPAddress.Loopback, 26760); udp.Client.ReceiveTimeout = 800;
                var p = new byte[28]; Encoding.ASCII.GetBytes("DSUC").CopyTo(p, 0);
                BitConverter.GetBytes((ushort)1001).CopyTo(p, 4); BitConverter.GetBytes((ushort)12).CopyTo(p, 6);
                BitConverter.GetBytes(0x100001).CopyTo(p, 16); BitConverter.GetBytes(4).CopyTo(p, 20); p[25] = 1; p[26] = 2; p[27] = 3;
                uint c = 0xFFFFFFFF; foreach (byte x in p) { c ^= x; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; }
                BitConverter.GetBytes(~c).CopyTo(p, 8); udp.Send(p, p.Length);
                var pads = new SortedDictionary<int, byte>(); var from = new IPEndPoint(IPAddress.Any, 0);
                for (int i = 0; i < 4; i++)
                {
                    byte[] r;
                    try { r = udp.Receive(ref from); } catch (SocketException) { if (i == 0) return null; break; }   // no answer at all: DS4Windows isn't there
                    if (r.Length >= 31 && r[21] == 2) pads[r[20]] = r[30];
                }
                return pads;
            }
        }
        catch (SocketException) { return null; }
    }

    // The loudest sample in 1.5 s from the mic whose name has `mic` in it; -1 when there's no such mic
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WAVEINCAPS { public ushort Mid, Pid; public uint Driver; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public uint Formats; public ushort Channels, Reserved; }
    [StructLayout(LayoutKind.Sequential)] struct WAVEFORMATEX { public ushort Tag, Channels; public uint Rate, BytesPerSec; public ushort Align, Bits, Extra; }
    [StructLayout(LayoutKind.Sequential)] struct WAVEHDR { public IntPtr Data; public int Length, Recorded; public IntPtr User; public int Flags, Loops; public IntPtr Next, Reserved; }
    [DllImport("winmm.dll")] static extern int waveInGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int waveInGetDevCaps(IntPtr id, ref WAVEINCAPS c, int size);
    [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, IntPtr id, ref WAVEFORMATEX f, IntPtr cb, IntPtr inst, int flags);
    [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);
    static int MicPeak(string mic)
    {
        int dev = -1;
        for (int i = 0; i < waveInGetNumDevs() && dev < 0; i++) { var c = new WAVEINCAPS(); if (waveInGetDevCaps((IntPtr)i, ref c, Marshal.SizeOf(c)) == 0 && c.Name.IndexOf(mic, StringComparison.OrdinalIgnoreCase) >= 0) dev = i; }
        var fmt = new WAVEFORMATEX { Tag = 1, Channels = 1, Rate = 16000, BytesPerSec = 32000, Align = 2, Bits = 16 };
        IntPtr h; if (dev < 0 || waveInOpen(out h, (IntPtr)dev, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0) return -1;
        int hs = Marshal.SizeOf(typeof(WAVEHDR)), size = 48000, peak = 0; IntPtr hdr = Marshal.AllocHGlobal(hs), data = Marshal.AllocHGlobal(size);
        Marshal.StructureToPtr(new WAVEHDR { Data = data, Length = size }, hdr, false);
        waveInPrepareHeader(h, hdr, hs); waveInAddBuffer(h, hdr, hs); waveInStart(h);
        for (int i = 0; i < 40 && (((WAVEHDR)Marshal.PtrToStructure(hdr, typeof(WAVEHDR))).Flags & 1) == 0; i++) Thread.Sleep(50);
        waveInReset(h);
        var w = (WAVEHDR)Marshal.PtrToStructure(hdr, typeof(WAVEHDR)); var b = new byte[Math.Max(0, w.Recorded)]; Marshal.Copy(data, b, 0, b.Length);
        for (int i = 0; i + 1 < b.Length; i += 2) peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(b, i)));
        waveInUnprepareHeader(h, hdr, hs); waveInClose(h); Marshal.FreeHGlobal(data); Marshal.FreeHGlobal(hdr);
        return peak;
    }

    // ---- drawing ----

    protected override void OnPaint(PaintEventArgs e) { Draw(e.Graphics, ClientSize.Width, ClientSize.Height, rows, checkedAt, top, Fit()); }
    static void Draw(Graphics g, float W, float H, List<Row> rows, string checkedAt, int top, int fit)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; g.Clear(bg);
        float u = Math.Min(H / 1080f, W / 1920f), x = 200 * u, y = 110 * u;
        using (var title = new Font("Segoe UI Semibold", 56 * u, GraphicsUnit.Pixel)) using (var big = new Font("Segoe UI Semibold", 30 * u, GraphicsUnit.Pixel))
        using (var text = new Font("Segoe UI", 24 * u, GraphicsUnit.Pixel)) using (var small = new Font("Segoe UI", 24 * u, GraphicsUnit.Pixel))
        using (var inkB = new SolidBrush(ink)) using (var muteB = new SolidBrush(mute))
        {
            g.DrawString("Console status", title, inkB, x - 4 * u, y);
            int broken = rows.Count(r => r.Level == 2), look = rows.Count(r => r.Level == 1);
            string sum = rows.Count == 0 ? "" : broken > 0 ? broken + " need fixing" + (look > 0 ? ", " + look + " worth a look" : "") : look > 0 ? look + " worth a look, the rest are fine" : "Everything is running";
            g.DrawString(checkedAt + (sum.Length > 0 ? "    " + sum : ""), small, muteB, x, y + 80 * u);
            float cy = y + 140 * u, cw = W - 2 * x, ch = 92 * u;
            for (int i = top; i < rows.Count && i < top + fit; i++)
            {
                var r = rows[i]; Color c = r.Level == 2 ? bad : r.Level == 1 ? warn : good;
                using (var br = new SolidBrush(card)) g.FillRectangle(br, x - 30 * u, cy, cw + 60 * u, ch);
                using (var br = new SolidBrush(c)) { g.FillRectangle(br, x - 30 * u, cy, 8 * u, ch); g.FillEllipse(br, x, cy + 22 * u, 18 * u, 18 * u); }
                g.DrawString(r.Name, big, inkB, x + 36 * u, cy + 12 * u);
                using (var br = new SolidBrush(c)) { var sz = g.MeasureString(r.State, big); g.DrawString(r.State, big, br, x + cw - sz.Width, cy + 12 * u); }
                g.DrawString(r.Why, text, muteB, new RectangleF(x + 36 * u, cy + 52 * u, cw - 36 * u, 34 * u));
                cy += ch + 12 * u;
            }
            string hint = KA + "  check again        " + KB + "  back" + (rows.Count > fit ? "        D-pad  scroll (" + (top + 1) + "–" + Math.Min(rows.Count, top + fit) + " of " + rows.Count + ")" : "");
            var hs = g.MeasureString(hint, small);
            g.DrawString(hint, small, muteB, (W - hs.Width) / 2, H - 90 * u);
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        SetProcessDPIAware();
        if (args.Length > 0 && args[0] == "--text")
        {
            foreach (var r in Check()) Console.WriteLine("{0,-6} {1,-22} {2,-12} {3}", new[] { "ok", "look", "BROKEN" }[r.Level], r.Name, r.State, r.Why);
            return 0;
        }
        if (args.Length > 1 && args[0] == "--snapshot")
        {
            var rows = Check(); var sc = Screen.PrimaryScreen.Bounds;
            using (var bmp = new Bitmap(sc.Width, sc.Height)) using (var g = Graphics.FromImage(bmp))
            {
                float u = Math.Min(sc.Height / 1080f, sc.Width / 1920f);
                Draw(g, sc.Width, sc.Height, rows, "Checked " + DateTime.Now.ToString("HH:mm:ss"), 0, Math.Max(1, (int)((sc.Height - 400 * u) / (104 * u))));
                bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
            }
            return 0;
        }
        Application.EnableVisualStyles(); Application.Run(new Status()); return 0;
    }
}
