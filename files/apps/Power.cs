// Power: a full-screen controller menu to sleep, restart or shut down the PC, turn the pads off, or restart into the
// BIOS (Playnite > Utilities). Left/Right picks, A acts (restart, shut down and BIOS ask for a second press), Up/Down set the sleep time, B closes.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class Menu : Form
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    // Bluetooth: connected pads are disconnected the way DS4Windows does it (IOCTL_BTH_DISCONNECT_DEVICE on the radio)
    [StructLayout(LayoutKind.Sequential)] struct SYSTEMTIME { public ushort y, mo, dw, d, h, mi, s, ms; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DEVICE_INFO { public int dwSize; public ulong Address; public uint Class; public int fConnected, fRemembered, fAuthenticated; SYSTEMTIME a, b; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string szName; }
    [StructLayout(LayoutKind.Sequential)]
    struct SEARCH_PARAMS { public int dwSize, fReturnAuthenticated, fReturnRemembered, fReturnUnknown, fReturnConnected, fIssueInquiry; public byte cTimeoutMultiplier; public IntPtr hRadio; }
    [StructLayout(LayoutKind.Sequential)] struct RADIO_PARAMS { public int dwSize; }
    [DllImport("bthprops.cpl")] static extern IntPtr BluetoothFindFirstRadio(ref RADIO_PARAMS p, out IntPtr radio);
    [DllImport("bthprops.cpl")] static extern IntPtr BluetoothFindFirstDevice(ref SEARCH_PARAMS p, ref DEVICE_INFO info);
    [DllImport("bthprops.cpl")] static extern bool BluetoothFindNextDevice(IntPtr find, ref DEVICE_INFO info);
    [DllImport("bthprops.cpl")] static extern bool BluetoothFindDeviceClose(IntPtr find);
    [DllImport("kernel32.dll")] static extern bool DeviceIoControl(IntPtr h, uint code, ref ulong address, int inSize, IntPtr outBuf, int outSize, out int returned, IntPtr overlapped);

    static int PadsOff()
    {
        var rp = new RADIO_PARAMS { dwSize = 4 }; IntPtr radio; if (BluetoothFindFirstRadio(ref rp, out radio) == IntPtr.Zero) return 0;
        var p = new SEARCH_PARAMS { dwSize = Marshal.SizeOf(typeof(SEARCH_PARAMS)), fReturnConnected = 1, hRadio = radio };
        var info = new DEVICE_INFO { dwSize = Marshal.SizeOf(typeof(DEVICE_INFO)) }; int n = 0, ret;
        var find = BluetoothFindFirstDevice(ref p, ref info);
        if (find == IntPtr.Zero) return 0;
        do
        {
            bool pad = ((info.Class >> 8) & 0x1F) == 5 && (((info.Class >> 2) & 0x0F) == 1 || ((info.Class >> 2) & 0x0F) == 2);   // peripheral: joystick / gamepad
            ulong a = info.Address;
            if (info.fConnected != 0 && pad && DeviceIoControl(radio, 0x41000C, ref a, 8, IntPtr.Zero, 0, out ret, IntPtr.Zero)) n++;
        } while (BluetoothFindNextDevice(find, ref info));
        BluetoothFindDeviceClose(find);
        return n;
    }

    static readonly bool Xbox = File.Exists(@"C:\ProgramData\AudioLab\controller.txt") && File.ReadAllText(@"C:\ProgramData\AudioLab\controller.txt").Trim() == "xbox";
    static readonly string KA = Xbox ? "A" : "✕", KB = Xbox ? "B" : "○";
    // Graphite and white, red only for shutting down
    static readonly Color bg = Color.FromArgb(18, 19, 21), disc = Color.FromArgb(34, 37, 42), discOn = Color.FromArgb(58, 62, 70), ink = Color.FromArgb(242, 243, 245),
        mute = Color.FromArgb(140, 146, 156), red = Color.FromArgb(255, 92, 80);
    static readonly string[] Names = { "Sleep", "Restart", "Shut down", "Controllers off", "BIOS" };
    static readonly int[] Times = { 15, 30, 60, 120, 0 };   // minutes without use before the PC sleeps; 0: never

    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, IntPtr scheme, ref Guid sub, ref Guid setting, out uint value);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
    static int SleepMinutes()
    {
        IntPtr s; if (PowerGetActiveScheme(IntPtr.Zero, out s) != 0) return 0;
        Guid sub = new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20"), idle = new Guid("29f6c1db-86da-48c5-9fdb-f2b67b1f44da"); uint v;
        uint r = PowerReadACValueIndex(IntPtr.Zero, s, ref sub, ref idle, out v); LocalFree(s);
        return r == 0 ? (int)(v / 60) : 0;
    }
    static string SleepText(int m) { return m == 0 ? "Never sleeps on its own" : "Sleeps after " + (m < 60 ? m + " minutes" : m / 60 + (m == 60 ? " hour" : " hours")) + " without use"; }

    int sel, sleepMin = SleepMinutes(); int armed = -1; string note = ""; ushort last; DateTime repeatAt = DateTime.MaxValue; int held;

    Menu()
    {
        Text = "Power"; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; BackColor = bg; DoubleBuffered = true; KeyPreview = true; TopMost = true;
        var t = new Timer { Interval = 33 }; t.Tick += (s, e) => Poll(); t.Start();
        KeyDown += (s, e) => Press(e.KeyCode == Keys.Up ? 1 : e.KeyCode == Keys.Down ? 2 : e.KeyCode == Keys.Left ? 4 : e.KeyCode == Keys.Right ? 8 : e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space ? 0x1000 : e.KeyCode == Keys.Escape ? 0x2000 : 0);
    }

    void Press(int b)
    {
        if ((b & 0x2000) != 0) { Close(); return; }
        if ((b & 4) != 0 && sel > 0) { sel--; armed = -1; note = ""; }
        if ((b & 8) != 0 && sel < Names.Length - 1) { sel++; armed = -1; note = ""; }
        if ((b & 3) != 0) SetSleep((b & 1) != 0 ? 1 : -1);
        if ((b & 0x1000) != 0) Act();
        Invalidate();
    }

    // Steps through Times from the current setting; the same as Settings > Power, so Windows and SoundKeepAlive follow it
    void SetSleep(int d)
    {
        int i = Array.IndexOf(Times, sleepMin); if (i < 0) i = 1;
        i = Math.Max(0, Math.Min(Times.Length - 1, i + d)); if (Times[i] == sleepMin) return;
        var p = Process.Start(new ProcessStartInfo("powercfg.exe", "/change standby-timeout-ac " + Times[i]) { CreateNoWindow = true, UseShellExecute = false });
        p.WaitForExit(5000); sleepMin = SleepMinutes(); note = "";
    }

    void Act()
    {
        if ((sel == 1 || sel == 2 || sel == 4) && armed != sel) { armed = sel; note = "Press " + KA + " again to " + (sel == 4 ? "restart into the BIOS" : Names[sel].ToLower()); return; }
        if (sel == 0) { Hide(); Application.SetSuspendState(PowerState.Suspend, false, false); Close(); }
        else if (sel == 1 || sel == 2) { Hide(); Process.Start(new ProcessStartInfo("shutdown.exe", (sel == 1 ? "/r" : "/s") + " /t 0") { CreateNoWindow = true, UseShellExecute = false }); Close(); }
        else if (sel == 3) { int n = PadsOff(); if (n > 0) Close(); else note = "No Bluetooth controllers are connected"; }
        else { Process.Start(new ProcessStartInfo("schtasks.exe", "/run /tn \"Restart to BIOS\"") { CreateNoWindow = true, UseShellExecute = false }); note = "Restarting into the BIOS…"; }
    }

    void Poll()
    {
        XSTATE s; int b = 0; for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0) { b |= s.Pad.Buttons; if (s.Pad.LX < -16000) b |= 4; if (s.Pad.LX > 16000) b |= 8; if (s.Pad.LY > 16000) b |= 1; if (s.Pad.LY < -16000) b |= 2; }
        int pressed = b & ~last; last = (ushort)b;
        int dir = b & 15;
        if (dir != held) { held = dir; repeatAt = DateTime.Now.AddMilliseconds(450); }
        else if (dir != 0 && DateTime.Now >= repeatAt) { repeatAt = DateTime.Now.AddMilliseconds(160); pressed |= dir; }
        if (pressed != 0) Press(pressed);
    }

    // Line icons in a box of size z centred on (cx, cy)
    static void Glyph(Graphics g, int which, float cx, float cy, float z, Color c)
    {
        using (var pen = new Pen(c, z * 0.08f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            float r = z * 0.38f;
            switch (which)
            {
                case 0:   // moon
                    using (var moon = new GraphicsPath())
                    {
                        moon.AddEllipse(cx - r, cy - r, r * 2, r * 2);
                        using (var cut = new GraphicsPath()) { cut.AddEllipse(cx - r * 0.35f, cy - r * 1.25f, r * 2, r * 2); var reg = new Region(moon); reg.Exclude(cut); using (var br = new SolidBrush(c)) g.FillRegion(br, reg); }
                    }
                    break;
                case 1:   // circular arrow
                    g.DrawArc(pen, cx - r, cy - r, r * 2, r * 2, -60, 300);
                    float ax = cx + r * (float)Math.Cos(-60 * Math.PI / 180), ay = cy + r * (float)Math.Sin(-60 * Math.PI / 180);
                    g.DrawLines(pen, new[] { new PointF(ax - z * 0.16f, ay - z * 0.02f), new PointF(ax, ay), new PointF(ax + z * 0.02f, ay + z * 0.16f) });
                    break;
                case 2:   // power
                    g.DrawArc(pen, cx - r, cy - r * 0.8f, r * 2, r * 2, -55, 290);
                    g.DrawLine(pen, cx, cy - r * 1.05f, cx, cy + r * 0.1f);
                    break;
                case 3:   // pad with a slash
                    using (var p = new GraphicsPath())
                    {
                        float w = z * 0.86f, h = z * 0.46f, d = h;
                        p.AddArc(cx - w / 2, cy - h / 2, d, d, 90, 180); p.AddArc(cx + w / 2 - d, cy - h / 2, d, d, 270, 180); p.CloseFigure(); g.DrawPath(pen, p);
                    }
                    g.DrawLine(pen, cx - z * 0.46f, cy + z * 0.42f, cx + z * 0.46f, cy - z * 0.42f);
                    break;
                default:  // chip with pins
                    g.DrawRectangle(pen, cx - r * 0.8f, cy - r * 0.8f, r * 1.6f, r * 1.6f);
                    for (int i = -1; i <= 1; i++)
                    {
                        float o = i * r * 0.5f;
                        g.DrawLine(pen, cx + o, cy - r * 0.8f, cx + o, cy - r * 1.15f); g.DrawLine(pen, cx + o, cy + r * 0.8f, cx + o, cy + r * 1.15f);
                        g.DrawLine(pen, cx - r * 0.8f, cy + o, cx - r * 1.15f, cy + o); g.DrawLine(pen, cx + r * 0.8f, cy + o, cx + r * 1.15f, cy + o);
                    }
                    break;
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float W = ClientSize.Width, H = ClientSize.Height, u = Math.Min(H / 1080f, W / 1920f);
        using (var label = new Font("Segoe UI Semibold", 30 * u, GraphicsUnit.Pixel)) using (var small = new Font("Segoe UI", 24 * u, GraphicsUnit.Pixel))
        {
            float d = 220 * u, gap = 90 * u, x = (W - (d * Names.Length + gap * (Names.Length - 1))) / 2, cy = H * 0.46f;
            for (int i = 0; i < Names.Length; i++)
            {
                bool on = i == sel, hot = on && armed == i; float cx = x + d / 2, grow = on ? 1.1f : 1f, r = d / 2 * grow;
                using (var br = new SolidBrush(hot && (i == 2 || i == 4) ? red : on ? discOn : disc)) g.FillEllipse(br, cx - r, cy - r, r * 2, r * 2);
                if (on) using (var pen = new Pen(ink, 4 * u)) g.DrawEllipse(pen, cx - r - 10 * u, cy - r - 10 * u, (r + 10 * u) * 2, (r + 10 * u) * 2);
                Glyph(g, i, cx, cy, d * 0.42f * grow, on ? ink : mute);
                var sz = g.MeasureString(Names[i], label);
                using (var br = new SolidBrush(on ? ink : mute)) g.DrawString(Names[i], label, br, cx - sz.Width / 2, cy + d / 2 + 50 * u);
                x += d + gap;
            }
            var st = SleepText(sleepMin) + "     ▲ ▼"; var ss = g.MeasureString(st, small);
            using (var br = new SolidBrush(mute)) g.DrawString(st, small, br, (W - ss.Width) / 2, H * 0.74f);
            string hint = note.Length > 0 ? note : KA + "  select        ▲ ▼  sleep time        " + KB + "  back";
            var hs = g.MeasureString(hint, small);
            using (var br = new SolidBrush(note.Length > 0 ? ink : mute)) g.DrawString(hint, small, br, (W - hs.Width) / 2, H * 0.82f);
        }
    }

    [STAThread]
    static void Main() { SetProcessDPIAware(); Application.EnableVisualStyles(); Application.Run(new Menu()); }
}
