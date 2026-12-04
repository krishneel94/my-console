// Bluetooth: a controller-friendly full-screen panel to pair, connect and forget Bluetooth devices (Playnite > Media).
//   Bluetooth.exe           open the panel (D-pad/arrows move, A/Enter acts, X scans, Y forgets, B/Esc closes)
//   Bluetooth.exe --list    write the paired devices to stdout (for checking)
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
        do list.Add(new Device { Address = info.Address, Name = info.szName.Length > 0 ? info.szName : info.Address.ToString("X12"), Class = info.ulClassofDevice, Connected = info.fConnected != 0, Paired = info.fAuthenticated != 0 || info.fRemembered != 0 });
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
    const ushort UP = 1, DOWN = 2, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;

    // Button names as printed on the pad (Audio Lab's controller.txt, written by setup)
    static readonly bool Xbox = File.Exists(@"C:\ProgramData\AudioLab\controller.txt") && File.ReadAllText(@"C:\ProgramData\AudioLab\controller.txt").Trim() == "xbox";
    static readonly string KA = Xbox ? "A" : "✕", KB = Xbox ? "B" : "○", KX = Xbox ? "X" : "□", KY = Xbox ? "Y" : "△";
    static readonly Color bgTop = Color.FromArgb(16, 20, 30), bgBottom = Color.FromArgb(6, 7, 11), ink = Color.FromArgb(244, 246, 250), mute = Color.FromArgb(150, 160, 176),
        faint = Color.FromArgb(84, 94, 112), accent = Color.FromArgb(96, 165, 255), accent2 = Color.FromArgb(150, 120, 255), hot = Color.FromArgb(255, 110, 90), track = Color.FromArgb(46, 54, 70);

    List<Device> devices = new List<Device>();
    int sel; string status = ""; volatile bool busy; ulong forgetArmed; Bitmap backdrop;
    ushort lastButtons; DateTime repeatAt = DateTime.MaxValue; int heldDir;

    public Panel()
    {
        Text = "Bluetooth"; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; BackColor = bgBottom; DoubleBuffered = true; KeyPreview = true; TopMost = true;
        var t = new System.Windows.Forms.Timer { Interval = 33 }; t.Tick += (s, e) => Poll(); t.Start();
        var r = new System.Windows.Forms.Timer { Interval = 3000 }; r.Tick += (s, e) => { if (!busy) Refresh(Bt.Devices(0)); }; r.Start();   // connection changes
        KeyDown += (s, e) =>
        {
            var k = e.KeyCode; ushort b = k == Keys.Up ? UP : k == Keys.Down ? DOWN : k == Keys.Enter || k == Keys.Space ? A : k == Keys.Escape ? B : k == Keys.X ? X : k == Keys.Y || k == Keys.Delete ? Y : (ushort)0;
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
        if (busy) return; busy = true; status = msg; Invalidate();
        new Thread(() =>
        {
            string r; try { r = work(); } catch (Exception e) { r = e.Message; }
            var list = Bt.Devices(scan);
            BeginInvoke((Action)(() => { busy = false; status = r ?? ""; Refresh(list); }));
        }) { IsBackground = true }.Start();
    }

    void Press(ushort b)
    {
        if ((b & B) != 0) { if (busy) status = "Wait a moment"; else Close(); Invalidate(); return; }
        if (busy) return;
        if ((b & UP) != 0 && devices.Count > 0) sel = (sel + devices.Count - 1) % devices.Count;
        if ((b & DOWN) != 0 && devices.Count > 0) sel = (sel + 1) % devices.Count;
        if ((b & (UP | DOWN)) != 0) forgetArmed = 0;
        if ((b & X) != 0) Busy("Scanning for devices in pairing mode...", () => null, 8);
        var d = devices.Count > sel ? devices[sel] : null;
        if (d != null && (b & A) != 0)
        {
            if (!d.Paired) Busy("Pairing " + d.Name + "...", () => Bt.Pair(d, m => { status = m; BeginInvoke((Action)Invalidate); }) ?? d.Name + " paired");
            else if (d.IsAudio) Busy((d.Connected ? "Disconnecting " : "Connecting ") + d.Name + "...", () => Bt.SetAudio(d, !d.Connected));
            else status = d.Connected ? d.Name + " is connected" : "Turn " + d.Name + " on and it connects by itself";
        }
        if (d != null && (b & Y) != 0 && d.Paired)
        {
            if (forgetArmed != d.Address) { forgetArmed = d.Address; status = "Press " + KY + " again to forget " + d.Name; }
            else { forgetArmed = 0; Busy("Forgetting " + d.Name + "...", () => Bt.Forget(d) ?? d.Name + " forgotten"); }
        }
        Invalidate();
    }
    void Poll()
    {
        XSTATE s; ushort b = 0; for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0) { b |= s.Pad.Buttons; if (s.Pad.LY > 16000) b |= UP; if (s.Pad.LY < -16000) b |= DOWN; }
        ushort pressed = (ushort)(b & ~lastButtons); lastButtons = b;
        int dir = b & 3;
        if (dir != heldDir) { heldDir = dir; repeatAt = DateTime.Now.AddMilliseconds(450); }
        else if (dir != 0 && DateTime.Now >= repeatAt) { repeatAt = DateTime.Now.AddMilliseconds(110); pressed |= (ushort)dir; }
        if (pressed != 0) Press(pressed);
    }

    // ---- drawing (same look as Audio Lab)
    static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
        return p;
    }
    static void Fill(Graphics g, Color c, RectangleF r, float rad) { using (var p = Round(r, rad)) using (var br = new SolidBrush(c)) g.FillPath(br, p); }
    static void Draw(Graphics g, string s, Font f, Color c, float x, float y) { using (var br = new SolidBrush(c)) g.DrawString(s, f, br, x, y); }
    static void TextRight(Graphics g, string s, Font f, Color c, float right, float y) { Draw(g, s, f, c, right - g.MeasureString(s, f).Width, y); }
    static void Glow(Graphics g, Color c, float cx, float cy, float r, int alpha)
    {
        using (var p = new GraphicsPath()) { p.AddEllipse(cx - r, cy - r, r * 2, r * 2); using (var br = new PathGradientBrush(p) { CenterColor = Color.FromArgb(alpha, c), SurroundColors = new[] { Color.FromArgb(0, c) } }) g.FillPath(br, p); }
    }
    static float Key(Graphics g, string key, string what, Font f, float x, float y, float u)
    {
        var sz = g.MeasureString(key, f); float w = sz.Width + 24 * u;
        Fill(g, track, new RectangleF(x, y, w, sz.Height + 6 * u), (sz.Height + 6 * u) / 2); Draw(g, key, f, ink, x + 12 * u, y + 3 * u);
        Draw(g, what, f, mute, x + w + 10 * u, y + 3 * u);
        return x + w + 10 * u + g.MeasureString(what, f).Width + 34 * u;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float W = ClientSize.Width, H = ClientSize.Height, u = Math.Min(H / 1080f, W / 1920f), x0 = 120 * u, y = 76 * u;
        if (backdrop == null || backdrop.Width != (int)W || backdrop.Height != (int)H)
        {
            if (backdrop != null) backdrop.Dispose();
            backdrop = new Bitmap(Math.Max(1, (int)W), Math.Max(1, (int)H), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var bg = Graphics.FromImage(backdrop))
            {
                using (var br = new LinearGradientBrush(new PointF(0, 0), new PointF(0, H), bgTop, bgBottom)) bg.FillRectangle(br, 0, 0, W, H);
                Glow(bg, accent, W * 0.78f, H * 0.5f, H * 0.75f, 34); Glow(bg, accent2, W * 0.1f, -H * 0.1f, H * 0.6f, 22);
            }
        }
        g.DrawImageUnscaled(backdrop, 0, 0);
        Func<float, Font> font = px => new Font("Segoe UI", px * u * 4 / 3f, GraphicsUnit.Pixel);
        using (var eyebrow = new Font("Segoe UI Semibold", 15 * u * 4 / 3f, GraphicsUnit.Pixel)) using (var title = new Font("Segoe UI Light", 54 * u * 4 / 3f, GraphicsUnit.Pixel))
        using (var f = new Font("Segoe UI Semibold", 24 * u * 4 / 3f, GraphicsUnit.Pixel)) using (var small = font(16))
        {
            Draw(g, "DEVICES", eyebrow, accent, x0, y);
            Draw(g, "Bluetooth", title, ink, x0 - 6 * u, y + 26 * u);
            float top = y + 190 * u, bottom = H - 170 * u, colW = (W - 2 * x0) * 0.62f, rowH = 96 * u;
            int fit = Math.Max(1, (int)((bottom - top) / rowH)), first = Math.Max(0, Math.Min(sel - fit / 2, devices.Count - fit));
            if (devices.Count == 0) Draw(g, busy ? "" : "No devices yet. Put one in pairing mode and press " + KX + " to scan.", f, mute, x0, top);
            for (int i = first; i < Math.Min(devices.Count, first + fit); i++)
            {
                var d = devices[i]; bool on = i == sel; var r = new RectangleF(x0 - 30 * u, top + (i - first) * rowH, colW + 30 * u, rowH - 10 * u);
                if (on)
                {
                    using (var br = new LinearGradientBrush(r, Color.FromArgb(70, accent), Color.FromArgb(14, accent2), 0f)) using (var p = Round(r, 22 * u)) g.FillPath(br, p);
                    using (var pen = new Pen(Color.FromArgb(90, accent), 1.5f * u)) using (var p = Round(r, 22 * u)) g.DrawPath(pen, p);
                }
                float mid = r.Y + r.Height / 2;
                Fill(g, d.Connected ? Color.FromArgb(80, 220, 140) : d.Paired ? faint : accent, new RectangleF(x0, mid - 6 * u, 12 * u, 12 * u), 6 * u);
                Draw(g, d.Name, f, on ? ink : Color.FromArgb(200, 208, 220), x0 + 30 * u, mid - 34 * u);
                bool twin = devices.Count(o => o.Name == d.Name) > 1;   // two pads of the same model: tell them apart
                Draw(g, d.Kind + (twin ? "  ·  " + d.Address.ToString("X12").Substring(8) : ""), small, on ? Color.FromArgb(185, 200, 225) : faint, x0 + 31 * u, mid + 4 * u);
                TextRight(g, d.Connected ? "Connected" : d.Paired ? "Paired" : "New", f, on ? ink : mute, r.Right - 34 * u, mid - 17 * u);
            }
            var cur = devices.Count > sel ? devices[sel] : null;
            string act = cur == null ? null : !cur.Paired ? "pair" : cur.IsAudio ? (cur.Connected ? "disconnect" : "connect") : null;
            float hx = x0 + colW + 70 * u;
            using (var big = font(22))
            {
                Draw(g, "Pairing a device", big, ink, hx, top);
                Draw(g, "1  Put it in pairing mode (usually hold its\n    power or Bluetooth button until it blinks)\n2  Press " + KX + " to scan\n3  Pick it and press " + KA, small, mute, hx, top + 50 * u);
                Draw(g, "Pads, keyboards and mice connect by themselves\nonce paired: just turn them on.", small, faint, hx, top + 230 * u);
            }
            if (status.Length > 0) Draw(g, status, f, status.Contains("failed") || status.Contains("said no") || status.StartsWith("No ") ? hot : ink, x0, bottom + 20 * u);
            var keys = new List<string> { "▲ ▼", "choose" }; if (act != null) { keys.Add(KA); keys.Add(act); }
            keys.AddRange(new[] { KX, "scan" }); if (cur != null && cur.Paired) { keys.Add(KY); keys.Add("forget"); } keys.AddRange(new[] { KB, "close" });
            float total = 0; for (int k = 0; k < keys.Count; k += 2) total += g.MeasureString(keys[k], small).Width + 34 * u + g.MeasureString(keys[k + 1], small).Width + 34 * u;
            float kx = W - x0 - total + 34 * u; for (int k = 0; k < keys.Count; k += 2) kx = Key(g, keys[k], keys[k + 1], small, kx, H - 76 * u, u);
        }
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
        SetProcessDPIAware(); Application.EnableVisualStyles(); Application.Run(new Panel()); return 0;
    }
}
