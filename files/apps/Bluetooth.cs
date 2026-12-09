// Bluetooth: a controller-friendly full-screen panel to pair, connect and forget Bluetooth devices (Playnite > Media).
//   Bluetooth.exe           open the panel (D-pad/arrows move around the tiles, A/Enter acts, X scans, Y forgets, B/Esc closes)
//   Bluetooth.exe --list    write the paired devices to stdout (for checking)
//   Bluetooth.exe --pair-pad [seconds]   pair the first controller in pairing mode, no questions (first-time setup)
// Uses Windows' classic Bluetooth API, so it finds devices that pair the classic way (headphones, speakers, pads,
// most keyboards and mice); Bluetooth LE-only devices still pair from Windows' Settings.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

class Device
{
    public ulong Address; public string Name; public uint Class; public bool Connected, Paired;
    // Major device class from the Class of Device field
    public string Kind
    {
        get
        {
            uint major = (Class >> 8) & 0x1F, minor = (Class >> 2) & 0x3F;
            if (major == 4) return minor == 1 || minor == 2 || minor == 6 ? "Headphones" : "Speaker";
            if (major == 5) return (minor & 0x0F) == 1 || (minor & 0x0F) == 2 ? "Controller" : (minor & 0x30) == 0x10 ? "Keyboard" : (minor & 0x30) == 0x20 ? "Mouse" : "Accessory";
            return major == 2 ? "Phone" : major == 1 ? "Computer" : "Device";
        }
    }
    public bool IsAudio { get { return ((Class >> 8) & 0x1F) == 4; } }
}

static class Bt
{
    [StructLayout(LayoutKind.Sequential)] struct SYSTEMTIME { public ushort y, mo, dw, d, h, mi, s, ms; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVICE_INFO
    {
        public int dwSize; public ulong Address; public uint ulClassofDevice; public int fConnected, fRemembered, fAuthenticated;
        SYSTEMTIME lastSeen, lastUsed; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string szName;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct SEARCH_PARAMS { public int dwSize, fReturnAuthenticated, fReturnRemembered, fReturnUnknown, fReturnConnected, fIssueInquiry; public byte cTimeoutMultiplier; public IntPtr hRadio; }
    [StructLayout(LayoutKind.Sequential)] struct RADIO_PARAMS { public int dwSize; }
    [StructLayout(LayoutKind.Sequential)]
    public struct AUTH_PARAMS { public DEVICE_INFO deviceInfo; public int method, ioCapability, requirements; public uint numericValue; }
    [StructLayout(LayoutKind.Explicit, Size = 48)]
    struct AUTH_RESPONSE
    {
        [FieldOffset(0)] public ulong address; [FieldOffset(8)] public int method;
        [FieldOffset(12)] public ulong pin0; [FieldOffset(20)] public ulong pin1; [FieldOffset(28)] public byte pinLength;   // legacy PIN: 16 bytes + length
        [FieldOffset(12)] public uint numeric;   // numeric comparison / passkey
        [FieldOffset(44)] public byte negative;
    }
    public delegate bool AuthCallback(IntPtr context, ref AUTH_PARAMS p);

    [DllImport("bthprops.cpl")] static extern IntPtr BluetoothFindFirstRadio(ref RADIO_PARAMS p, out IntPtr radio);
    [DllImport("bthprops.cpl")] static extern IntPtr BluetoothFindFirstDevice(ref SEARCH_PARAMS p, ref DEVICE_INFO info);
    [DllImport("bthprops.cpl")] static extern bool BluetoothFindNextDevice(IntPtr find, ref DEVICE_INFO info);
    [DllImport("bthprops.cpl")] static extern bool BluetoothFindDeviceClose(IntPtr find);
    [DllImport("bthprops.cpl")] static extern int BluetoothRemoveDevice(ref ulong address);
    [DllImport("bthprops.cpl")] static extern int BluetoothSetServiceState(IntPtr radio, ref DEVICE_INFO info, ref Guid service, int flags);
    [DllImport("bthprops.cpl")] static extern int BluetoothAuthenticateDeviceEx(IntPtr hwnd, IntPtr radio, ref DEVICE_INFO info, IntPtr oob, int requirements);
    [DllImport("bthprops.cpl")] static extern int BluetoothRegisterForAuthenticationEx(ref DEVICE_INFO info, out IntPtr reg, AuthCallback cb, IntPtr context);
    [DllImport("bthprops.cpl")] static extern bool BluetoothUnregisterAuthentication(IntPtr reg);
    [DllImport("bthprops.cpl")] static extern int BluetoothSendAuthenticationResponseEx(IntPtr radio, ref AUTH_RESPONSE r);

    // Audio services Windows connects through: A2DP sink, AVRCP and hands-free
    static readonly Guid[] AudioServices = { new Guid("0000110b-0000-1000-8000-00805f9b34fb"), new Guid("0000110e-0000-1000-8000-00805f9b34fb"), new Guid("0000111e-0000-1000-8000-00805f9b34fb") };

    static IntPtr radio;
    public static bool HasRadio { get { if (radio == IntPtr.Zero) { var p = new RADIO_PARAMS { dwSize = 4 }; BluetoothFindFirstRadio(ref p, out radio); } return radio != IntPtr.Zero; } }

    static DEVICE_INFO Info(ulong address) { return new DEVICE_INFO { dwSize = Marshal.SizeOf(typeof(DEVICE_INFO)), Address = address }; }

    // Paired devices, plus nearby unpaired ones when scanning (inquiry of about 1.28 s x seconds)
    public static List<Device> Devices(int scanUnits)
    {
        var list = new List<Device>();
        if (!HasRadio) return list;
        var p = new SEARCH_PARAMS { dwSize = Marshal.SizeOf(typeof(SEARCH_PARAMS)), fReturnAuthenticated = 1, fReturnRemembered = 1, fReturnConnected = 1,
            fReturnUnknown = scanUnits > 0 ? 1 : 0, fIssueInquiry = scanUnits > 0 ? 1 : 0, cTimeoutMultiplier = (byte)scanUnits, hRadio = radio };
        var info = Info(0); var find = BluetoothFindFirstDevice(ref p, ref info);
        if (find == IntPtr.Zero) return list;
        do list.Add(new Device { Address = info.Address, Name = info.szName.Length > 0 ? info.szName.Replace(" Wireless Controller", "") : info.Address.ToString("X12"), Class = info.ulClassofDevice, Connected = info.fConnected != 0, Paired = info.fAuthenticated != 0 || info.fRemembered != 0 });
        while (BluetoothFindNextDevice(find, ref info));
        BluetoothFindDeviceClose(find);
        return list.OrderByDescending(d => d.Connected).ThenByDescending(d => d.Paired).ThenBy(d => d.Name).ToList();
    }

    public static string Forget(Device d) { ulong a = d.Address; int e = BluetoothRemoveDevice(ref a); return e == 0 ? null : "Windows said no (" + e + ")"; }

    // Windows connects headphones and speakers while their audio services are on; turning them off disconnects
    public static string SetAudio(Device d, bool on)
    {
        var info = Info(d.Address); info.ulClassofDevice = d.Class; int err = 0;
        foreach (var g in AudioServices) { var s = g; int e = BluetoothSetServiceState(radio, ref info, ref s, on ? 1 : 0); if (e != 0 && e != 87 && e != 1060) err = e; }   // 87 / 1060: the device lacks that service
        return err == 0 ? null : "Windows said no (" + err + ")";
    }

    // Pairs without Windows' own dialog: "just works" and numeric comparison are accepted, old devices get PIN 0000,
    // and a keyboard's passkey goes to show() so it can be typed on the keyboard.
    public static string Pair(Device d, Action<string> show)
    {
        var info = Info(d.Address); info.ulClassofDevice = d.Class; IntPtr reg;
        AuthCallback cb = (IntPtr ctx, ref AUTH_PARAMS p) =>
        {
            var r = new AUTH_RESPONSE { address = d.Address, method = p.method };
            if (p.method == 1) { r.pin0 = 0x30303030; r.pinLength = 4; }                   // legacy PIN "0000"
            else if (p.method == 4) { show("Type " + p.numericValue.ToString("000000") + " on the keyboard, then Enter"); r.numeric = p.numericValue; }
            else if (p.method == 5) r.negative = 1;                                         // asks us to type a code we can't know
            else r.numeric = p.numericValue;                                                // just works / numeric comparison
            BluetoothSendAuthenticationResponseEx(radio, ref r);
            return true;
        };
        BluetoothRegisterForAuthenticationEx(ref info, out reg, cb, IntPtr.Zero);
        try
        {
            int e = BluetoothAuthenticateDeviceEx(IntPtr.Zero, radio, ref info, IntPtr.Zero, 4);   // MITM not required, general bonding
            GC.KeepAlive(cb);
            if (e != 0 && e != 183) return "Pairing failed (" + e + "). Put the device in pairing mode and try again.";   // 183: already paired
            if (d.IsAudio) SetAudio(d, true);
            return null;
        }
        finally { BluetoothUnregisterAuthentication(reg); }
    }
}

class Panel : Form
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    const ushort UP = 1, DOWN = 2, LEFT = 4, RIGHT = 8, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;
    const int Cols = 4;

    // Button names as printed on the pad (Audio Lab's controller.txt, written by setup)
    static readonly bool Xbox = File.Exists(@"C:\ProgramData\AudioLab\controller.txt") && File.ReadAllText(@"C:\ProgramData\AudioLab\controller.txt").Trim() == "xbox";
    static readonly string KA = Xbox ? "A" : "✕", KB = Xbox ? "B" : "○", KX = Xbox ? "X" : "□", KY = Xbox ? "Y" : "△";
    // Warm black with one amber "signal" accent; green means connected. (Audio Lab is the cool blue one.)
    static readonly Color paper = Color.FromArgb(14, 13, 11), tile = Color.FromArgb(27, 25, 22), tileOn = Color.FromArgb(44, 39, 31), line = Color.FromArgb(58, 53, 46),
        ink = Color.FromArgb(246, 240, 228), mute = Color.FromArgb(160, 150, 134), faint = Color.FromArgb(92, 85, 75), amber = Color.FromArgb(255, 176, 32),
        green = Color.FromArgb(110, 220, 140), red = Color.FromArgb(255, 105, 80);
    const string Face = "Bahnschrift";

    List<Device> devices = new List<Device>();
    int sel; string status = ""; volatile bool busy, scanning; ulong forgetArmed; DateTime scanStart;
    ushort lastButtons; DateTime repeatAt = DateTime.MaxValue; int heldDir;

    public Panel()
    {
        Text = "Bluetooth"; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; BackColor = paper; DoubleBuffered = true; KeyPreview = true; TopMost = true;
        var t = new System.Windows.Forms.Timer { Interval = 33 }; t.Tick += (s, e) => { Poll(); if (scanning) Invalidate(); }; t.Start();
        var r = new System.Windows.Forms.Timer { Interval = 3000 }; r.Tick += (s, e) => { if (!busy) Refresh(Bt.Devices(0)); }; r.Start();   // connection changes
        KeyDown += (s, e) =>
        {
            var k = e.KeyCode; ushort b = k == Keys.Up ? UP : k == Keys.Down ? DOWN : k == Keys.Left ? LEFT : k == Keys.Right ? RIGHT : k == Keys.Enter || k == Keys.Space ? A :
                k == Keys.Escape ? B : k == Keys.X ? X : k == Keys.Y || k == Keys.Delete ? Y : (ushort)0;
            if (b != 0) Press(b);
        };
        status = Bt.HasRadio ? "" : "No Bluetooth adapter found";
        Refresh(Bt.Devices(0));
    }

    void Refresh(List<Device> list)
    {
        ulong keep = devices.Count > sel ? devices[sel].Address : 0;
        foreach (var d in devices.Where(d => !d.Paired && list.All(n => n.Address != d.Address))) list.Add(d);   // keep what a scan found
        devices = list; sel = Math.Max(0, devices.FindIndex(d => d.Address == keep)); Invalidate();
    }
    void Busy(string msg, Func<string> work, int scan = 0)
    {
        if (busy) return; busy = true; scanning = scan > 0; scanStart = DateTime.Now; status = msg; Invalidate();
        new Thread(() =>
        {
            string r; try { r = work(); } catch (Exception e) { r = e.Message; }
            var list = Bt.Devices(scan);
            BeginInvoke((Action)(() => { busy = scanning = false; status = r ?? ""; Refresh(list); }));
        }) { IsBackground = true }.Start();
    }

    void Press(ushort b)
    {
        if ((b & B) != 0) { if (busy) status = "Wait a moment"; else Close(); Invalidate(); return; }
        if (busy) return;
        int n = devices.Count, before = sel;
        if (n > 0)
        {
            if ((b & LEFT) != 0 && sel % Cols > 0) sel--;
            if ((b & RIGHT) != 0 && sel % Cols < Cols - 1 && sel + 1 < n) sel++;
            if ((b & UP) != 0 && sel >= Cols) sel -= Cols;
            if ((b & DOWN) != 0) sel = Math.Min(n - 1, sel + Cols);
        }
        if (sel != before) forgetArmed = 0;
        if ((b & X) != 0) Busy("Looking for devices in pairing mode", () => null, 8);
        var d = n > sel ? devices[sel] : null;
        if (d != null && (b & A) != 0)
        {
            if (!d.Paired) Busy("Pairing " + d.Name, () => Bt.Pair(d, m => { status = m; BeginInvoke((Action)Invalidate); }) ?? d.Name + " paired");
            else if (d.IsAudio) Busy((d.Connected ? "Disconnecting " : "Connecting ") + d.Name, () => Bt.SetAudio(d, !d.Connected));
            else status = d.Connected ? d.Name + " is connected" : "Turn " + d.Name + " on and it connects by itself";
        }
        if (d != null && (b & Y) != 0 && d.Paired)
        {
            if (forgetArmed != d.Address) { forgetArmed = d.Address; status = "Press " + KY + " again to forget " + d.Name; }
            else { forgetArmed = 0; Busy("Forgetting " + d.Name, () => Bt.Forget(d) ?? d.Name + " forgotten"); }
        }
        Invalidate();
    }
    void Poll()
    {
        XSTATE s; ushort b = 0; for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0) { b |= s.Pad.Buttons; if (s.Pad.LY > 16000) b |= UP; if (s.Pad.LY < -16000) b |= DOWN; if (s.Pad.LX < -16000) b |= LEFT; if (s.Pad.LX > 16000) b |= RIGHT; }
        ushort pressed = (ushort)(b & ~lastButtons); lastButtons = b;
        int dir = b & 0xF;
        if (dir != heldDir) { heldDir = dir; repeatAt = DateTime.Now.AddMilliseconds(450); }
        else if (dir != 0 && DateTime.Now >= repeatAt) { repeatAt = DateTime.Now.AddMilliseconds(130); pressed |= (ushort)dir; }
        if (pressed != 0) Press(pressed);
    }

    // ---- drawing
    static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
        return p;
    }
    static void Fill(Graphics g, Color c, RectangleF r, float rad) { using (var p = Round(r, rad)) using (var br = new SolidBrush(c)) g.FillPath(br, p); }
    static void Outline(Graphics g, Color c, float w, RectangleF r, float rad) { using (var p = Round(r, rad)) using (var pen = new Pen(c, w)) g.DrawPath(pen, p); }
    static void Draw(Graphics g, string s, Font f, Color c, float x, float y) { using (var br = new SolidBrush(c)) g.DrawString(s, f, br, x, y); }
    static string Fit(Graphics g, string s, Font f, float w) { if (g.MeasureString(s, f).Width <= w) return s; while (s.Length > 1 && g.MeasureString(s + "…", f).Width > w) s = s.Substring(0, s.Length - 1); return s.TrimEnd() + "…"; }

    // Line icons for each kind of device, drawn in a box of size z centred on (cx, cy)
    static void Glyph(Graphics g, string kind, float cx, float cy, float z, Color c)
    {
        using (var pen = new Pen(c, z * 0.06f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            Func<float, float, float, float, RectangleF> R = (x, y, w, h) => new RectangleF(cx + x * z, cy + y * z, w * z, h * z);
            Action<RectangleF, float> box = (r, rad) => { using (var p = Round(r, rad * z)) g.DrawPath(pen, p); };
            switch (kind)
            {
                case "Controller":
                    box(R(-0.48f, -0.24f, 0.96f, 0.5f), 0.25f);
                    g.DrawLine(pen, cx - 0.3f * z, cy, cx - 0.14f * z, cy); g.DrawLine(pen, cx - 0.22f * z, cy - 0.08f * z, cx - 0.22f * z, cy + 0.08f * z);
                    foreach (var o in new[] { new PointF(0.2f, -0.06f), new PointF(0.3f, 0.04f) }) g.DrawEllipse(pen, cx + (o.X - 0.03f) * z, cy + (o.Y - 0.03f) * z, 0.06f * z, 0.06f * z);
                    break;
                case "Headphones":
                    g.DrawArc(pen, R(-0.38f, -0.42f, 0.76f, 0.76f), 180, 180);
                    box(R(-0.44f, -0.02f, 0.18f, 0.34f), 0.08f); box(R(0.26f, -0.02f, 0.18f, 0.34f), 0.08f);
                    break;
                case "Speaker":
                    box(R(-0.28f, -0.42f, 0.56f, 0.84f), 0.1f); g.DrawEllipse(pen, R(-0.17f, -0.02f, 0.34f, 0.34f)); g.DrawEllipse(pen, R(-0.06f, -0.3f, 0.12f, 0.12f));
                    break;
                case "Keyboard":
                    box(R(-0.48f, -0.22f, 0.96f, 0.44f), 0.06f);
                    for (int row = 0; row < 2; row++) for (int k = 0; k < 6; k++) g.DrawLine(pen, cx + (-0.36f + k * 0.144f) * z, cy + (-0.08f + row * 0.1f) * z, cx + (-0.34f + k * 0.144f) * z, cy + (-0.08f + row * 0.1f) * z);
                    g.DrawLine(pen, cx - 0.2f * z, cy + 0.12f * z, cx + 0.2f * z, cy + 0.12f * z);
                    break;
                case "Mouse":
                    box(R(-0.2f, -0.36f, 0.4f, 0.72f), 0.2f); g.DrawLine(pen, cx, cy - 0.36f * z, cx, cy - 0.12f * z);
                    break;
                case "Phone":
                    box(R(-0.2f, -0.42f, 0.4f, 0.84f), 0.08f); g.DrawLine(pen, cx - 0.05f * z, cy + 0.32f * z, cx + 0.05f * z, cy + 0.32f * z);
                    break;
                default:   // a screen
                    box(R(-0.46f, -0.32f, 0.92f, 0.56f), 0.05f); g.DrawLine(pen, cx - 0.16f * z, cy + 0.38f * z, cx + 0.16f * z, cy + 0.38f * z);
                    break;
            }
        }
    }

    // Radar in the header: rings, and a sweep while scanning
    void Radar(Graphics g, float cx, float cy, float r, float u)
    {
        using (var pen = new Pen(line, 1.5f * u)) for (int i = 1; i <= 3; i++) g.DrawEllipse(pen, cx - r * i / 3, cy - r * i / 3, r * 2 * i / 3, r * 2 * i / 3);
        if (scanning)
        {
            float a = (float)((DateTime.Now - scanStart).TotalSeconds * 140 % 360);
            using (var p = new GraphicsPath()) { p.AddPie(cx - r, cy - r, r * 2, r * 2, a - 50, 50); using (var br = new PathGradientBrush(p) { CenterColor = Color.FromArgb(150, amber), SurroundColors = new[] { Color.FromArgb(0, amber) } }) g.FillPath(br, p); }
            using (var pen = new Pen(amber, 2.5f * u)) g.DrawLine(pen, cx, cy, cx + r * (float)Math.Cos(a * Math.PI / 180), cy + r * (float)Math.Sin(a * Math.PI / 180));
        }
        // the devices around you, as blips
        for (int i = 0; i < devices.Count; i++)
        {
            double ang = (i * 137.5) * Math.PI / 180; float dist = r * (devices[i].Connected ? 0.33f : devices[i].Paired ? 0.66f : 0.95f);
            using (var br = new SolidBrush(devices[i].Connected ? green : devices[i].Paired ? faint : amber)) g.FillEllipse(br, cx + dist * (float)Math.Cos(ang) - 5 * u, cy + dist * (float)Math.Sin(ang) - 5 * u, 10 * u, 10 * u);
        }
        using (var br = new SolidBrush(ink)) g.FillEllipse(br, cx - 6 * u, cy - 6 * u, 12 * u, 12 * u);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float W = ClientSize.Width, H = ClientSize.Height, u = Math.Min(H / 1080f, W / 1920f), x0 = 110 * u;
        Func<string, float, FontStyle, Font> F = (face, px, st) => new Font(face, px * u, st, GraphicsUnit.Pixel);
        using (var huge = F(Face, 120, FontStyle.Bold)) using (var label = F(Face, 22, FontStyle.Regular)) using (var name = F(Face, 30, FontStyle.Bold))
        using (var small = F(Face, 22, FontStyle.Regular)) using (var chip = F(Face, 18, FontStyle.Bold)) using (var body = F("Segoe UI", 22, FontStyle.Regular))
        {
            // header: big condensed word, a count line, the radar on the right
            Draw(g, "BLUETOOTH", huge, ink, x0 - 8 * u, 50 * u);
            int connected = devices.Count(d => d.Connected), paired = devices.Count(d => d.Paired), found = devices.Count - paired;
            string counts = connected + " CONNECTED   ·   " + paired + " PAIRED" + (found > 0 ? "   ·   " + found + " NEARBY" : "");
            Draw(g, counts, label, amber, x0, 205 * u);
            Radar(g, W - x0 - 130 * u, 150 * u, 110 * u, u);

            // device tiles
            float top = 290 * u, gap = 24 * u, tw = (W - 2 * x0 - gap * (Cols - 1)) / Cols, th = 270 * u;
            int rows = Math.Max(1, (int)((H - 170 * u - top + gap) / (th + gap)));
            int firstRow = Math.Max(0, sel / Cols - rows + 1);
            if (devices.Count == 0) Draw(g, busy ? "" : "Nothing paired yet. Put a device in pairing mode and press " + KX + ".", body, mute, x0, top);
            for (int i = firstRow * Cols; i < Math.Min(devices.Count, (firstRow + rows) * Cols); i++)
            {
                var d = devices[i]; bool on = i == sel; int c = i % Cols, row = i / Cols - firstRow;
                var r = new RectangleF(x0 + c * (tw + gap), top + row * (th + gap), tw, th);
                Fill(g, on ? tileOn : tile, r, 14 * u);
                if (on) Outline(g, amber, 3 * u, r, 14 * u);
                Color state = d.Connected ? green : d.Paired ? mute : amber;
                string st = d.Connected ? "CONNECTED" : d.Paired ? "PAIRED" : "NEW";
                var csz = g.MeasureString(st, chip);
                Fill(g, Color.FromArgb(d.Paired && !d.Connected ? 40 : 60, state), new RectangleF(r.Right - csz.Width - 40 * u, r.Y + 20 * u, csz.Width + 22 * u, csz.Height + 8 * u), 6 * u);
                Draw(g, st, chip, state, r.Right - csz.Width - 29 * u, r.Y + 24 * u);
                Glyph(g, d.Kind, r.X + 84 * u, r.Y + 96 * u, 120 * u, on ? ink : mute);
                Draw(g, Fit(g, d.Name, name, tw - 48 * u), name, on ? ink : Color.FromArgb(222, 214, 200), r.X + 24 * u, r.Bottom - 96 * u);
                bool twin = devices.Count(o => o.Name == d.Name) > 1;   // two pads of the same model: tell them apart
                Draw(g, d.Kind.ToUpper() + (twin ? "  ·  " + d.Address.ToString("X12").Substring(8) : ""), small, faint, r.X + 25 * u, r.Bottom - 52 * u);
            }

            // status strip and button hints
            float sy = H - 96 * u;
            using (var pen = new Pen(line, 1.5f * u)) g.DrawLine(pen, x0, sy - 18 * u, W - x0, sy - 18 * u);
            string shown = status.Length > 0 ? status : scanning ? "" : "Put a device in pairing mode, press " + KX + " to look for it, then " + KA + " to pair";
            bool bad = status.Contains("failed") || status.Contains("said no") || status.StartsWith("No ");
            Draw(g, shown + (busy ? new string('.', 1 + (int)(DateTime.Now.Millisecond / 334)) : ""), body, bad ? red : status.Length > 0 ? ink : mute, x0, sy);
            var cur = devices.Count > sel ? devices[sel] : null;
            string act = cur == null ? null : !cur.Paired ? "PAIR" : cur.IsAudio ? (cur.Connected ? "DISCONNECT" : "CONNECT") : null;
            var keys = new List<string>(); if (act != null) { keys.Add(KA); keys.Add(act); }
            keys.AddRange(new[] { KX, "SCAN" }); if (cur != null && cur.Paired) { keys.Add(KY); keys.Add("FORGET"); } keys.AddRange(new[] { KB, "CLOSE" });
            float kx = W - x0;
            for (int k = keys.Count - 2; k >= 0; k -= 2)
            {
                float ww = g.MeasureString(keys[k + 1], label).Width, kw = g.MeasureString(keys[k], label).Width;
                kx -= ww; Draw(g, keys[k + 1], label, mute, kx, sy + 2 * u);
                kx -= kw + 10 * u; Draw(g, keys[k], label, amber, kx, sy + 2 * u);
                kx -= 36 * u;
            }
        }
    }

    // Hands-off pairing for first-time setup, for up to `seconds`: a pad that's already paired only needs turning on, and
    // the first new pad put in pairing mode is paired. Exit 0 when a pad works, 1 none came, 2 no Bluetooth radio.
    static int PairPad(int seconds)
    {
        Func<bool> works = () => { XSTATE s; for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0) return true; return Bt.Devices(0).Any(d => d.Connected && d.Kind == "Controller"); };
        if (works()) { Console.WriteLine("A controller is already connected."); return 0; }
        if (!Bt.HasRadio) { Console.WriteLine("This PC has no Bluetooth."); return 2; }
        var paired = Bt.Devices(0).FirstOrDefault(d => d.Paired && d.Kind == "Controller");
        if (paired != null) Console.WriteLine("Turn on your controller: press " + (Xbox ? "the Xbox button" : "PS") + ".\nPairing a new one? Hold " + (Xbox ? "its pair button" : "Create and PS") + " until the light flashes quickly.");
        var end = DateTime.Now.AddSeconds(seconds);
        while (DateTime.Now < end)
        {
            var pad = Bt.Devices(3).FirstOrDefault(d => !d.Paired && d.Kind == "Controller");   // a ~4 s inquiry
            if (works()) { Console.WriteLine("A controller is already connected."); return 0; }
            if (pad == null) continue;
            string err = Bt.Pair(pad, m => { });
            Console.WriteLine(err ?? "Paired " + pad.Name + ".");
            if (err == null) return 0;
        }
        if (paired == null) Console.WriteLine("No controller in pairing mode was found.");
        return 1;
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--list")
        {
            Console.WriteLine(Bt.HasRadio ? "radio ok" : "no radio");
            foreach (var d in Bt.Devices(args.Length > 1 ? int.Parse(args[1]) : 0))
                Console.WriteLine("{0:X12}  {1,-10} {2,-10} {3}", d.Address, d.Connected ? "connected" : d.Paired ? "paired" : "new", d.Kind, d.Name);
            return 0;
        }
        if (args.Length > 0 && args[0] == "--pair-pad") return PairPad(args.Length > 1 ? int.Parse(args[1]) : 60);
        SetProcessDPIAware(); Application.EnableVisualStyles(); Application.Run(new Panel()); return 0;
    }
}
