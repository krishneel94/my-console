// Display: a controller-friendly full-screen panel for HDR, brightness of normal (SDR) content in HDR, refresh rate,
// resolution and a test pattern (Playnite > Utilities). Drawn with WPF, so the graphics card does the work at 4K.
// Refresh rate and resolution changes go back by themselves after 15 s unless kept, so a mode the TV can't show
// never leaves you with a blank screen.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

static class Screen
{
    // ---- HDR and SDR brightness (DisplayConfig)
    [StructLayout(LayoutKind.Sequential)] struct LUID { public uint Low; public int High; }
    [StructLayout(LayoutKind.Sequential)] struct HEADER { public int type, size; public LUID adapter; public uint id; }
    [StructLayout(LayoutKind.Sequential)] struct COLOR_INFO { public HEADER h; public uint value; public int encoding; public uint bits; }
    [StructLayout(LayoutKind.Sequential)] struct COLOR_STATE { public HEADER h; public uint enable; }
    [StructLayout(LayoutKind.Sequential)] struct WHITE_GET { public HEADER h; public uint level; }
    [StructLayout(LayoutKind.Sequential)] struct WHITE_SET { public HEADER h; public uint level; public byte final; }
    [StructLayout(LayoutKind.Sequential)] struct PATH { public LUID srcAdapter; public uint srcId, srcMode, srcFlags; public LUID tgtAdapter; public uint tgtId, tgtMode; public int tech, rot, scale; public uint rateN, rateD; public int scan, avail; public uint tgtFlags, flags; }
    [StructLayout(LayoutKind.Sequential)] struct MODE { public uint type, id; public LUID adapter; public ulong a, b, c, d, e, f; }
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint np, [Out] PATH[] p, ref uint nm, [Out] MODE[] m, IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref COLOR_INFO i);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref WHITE_GET i);
    [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(ref COLOR_STATE i);
    [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(ref WHITE_SET i);

    static HEADER Target(int type, int size)
    {
        uint np, nm; GetDisplayConfigBufferSizes(2, out np, out nm);   // active paths only
        var p = new PATH[np]; var m = new MODE[nm]; QueryDisplayConfig(2, ref np, p, ref nm, m, IntPtr.Zero);
        return new HEADER { type = type, size = size, adapter = p[0].tgtAdapter, id = p[0].tgtId };   // the first active screen: the TV
    }
    public static bool HdrSupported, Hdr;
    public static void ReadHdr()
    {
        var i = new COLOR_INFO { h = Target(9, Marshal.SizeOf(typeof(COLOR_INFO))) };
        if (DisplayConfigGetDeviceInfo(ref i) == 0) { HdrSupported = (i.value & 1) != 0; Hdr = (i.value & 2) != 0; }
    }
    public static void SetHdr(bool on) { var s = new COLOR_STATE { h = Target(10, Marshal.SizeOf(typeof(COLOR_STATE))), enable = on ? 1u : 0u }; DisplayConfigSetDeviceInfo(ref s); ReadHdr(); }
    // Windows' "SDR content brightness" slider: 0-100 maps to 80-480 nits; the level is in 1/1000 of 80 nits
    public static int SdrBrightness()
    {
        var w = new WHITE_GET { h = Target(11, Marshal.SizeOf(typeof(WHITE_GET))) };
        return DisplayConfigGetDeviceInfo(ref w) == 0 ? (int)Math.Round((w.level * 80 / 1000.0 - 80) / 4) : 0;
    }
    public static void SetSdrBrightness(int v)
    {
        v = Math.Max(0, Math.Min(100, v));
        var w = new WHITE_SET { h = Target(-18, Marshal.SizeOf(typeof(WHITE_SET))), level = (uint)Math.Round((80 + v * 4) * 1000 / 80.0), final = 1 };   // undocumented, as Settings uses it
        DisplayConfigSetDeviceInfo(ref w);
    }

    // ---- resolution and refresh rate (DEVMODE)
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name; public short specVersion, driverVersion, size, driverExtra; public int fields;
        public int posX, posY, orientation, fixedOutput; public short color, duplex, yRes, ttOption, collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string form; public short logPixels; public int bits, width, height, flags, frequency;
        public int icmMethod, icmIntent, mediaType, ditherType, reserved1, reserved2, panningWidth, panningHeight;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string device, ref DEVMODE dm, IntPtr hwnd, int flags, IntPtr param);
    public static DEVMODE Current() { var d = new DEVMODE { size = (short)Marshal.SizeOf(typeof(DEVMODE)) }; EnumDisplaySettings(null, -1, ref d); return d; }
    public static List<DEVMODE> Modes()
    {
        var all = new List<DEVMODE>();
        for (int i = 0; ; i++) { var d = new DEVMODE { size = (short)Marshal.SizeOf(typeof(DEVMODE)) }; if (!EnumDisplaySettings(null, i, ref d)) break; if (d.bits == 32) all.Add(d); }
        return all.GroupBy(d => new { d.width, d.height, d.frequency }).Select(g => g.First()).ToList();
    }
    public static bool Apply(DEVMODE d) { d.fields = 0x80000 | 0x100000 | 0x400000; return ChangeDisplaySettingsEx(null, ref d, IntPtr.Zero, 1, IntPtr.Zero) == 0; }   // width, height, frequency; saved
}

class Panel : FrameworkElement
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);
    const ushort UP = 1, DOWN = 2, LEFT = 4, RIGHT = 8, A = 0x1000, B = 0x2000;

    static readonly bool Xbox = File.Exists(@"C:\ProgramData\AudioLab\controller.txt") && File.ReadAllText(@"C:\ProgramData\AudioLab\controller.txt").Trim() == "xbox";
    static readonly string KA = Xbox ? "A" : "✕", KB = Xbox ? "B" : "○";
    // Ink on black with a thin spectrum: the one place colour matters is how the TV shows it
    static readonly Brush Ink = Freeze(new SolidColorBrush(Color.FromRgb(240, 240, 236))), Mute = Freeze(new SolidColorBrush(Color.FromRgb(140, 140, 136))),
        Faint = Freeze(new SolidColorBrush(Color.FromRgb(70, 70, 68))), Sel = Freeze(new SolidColorBrush(Color.FromRgb(30, 30, 30))), Bg = Freeze(new SolidColorBrush(Color.FromRgb(6, 6, 6)));
    static readonly Brush Spectrum = Freeze(new LinearGradientBrush(new GradientStopCollection {
        new GradientStop(Color.FromRgb(255, 70, 70), 0), new GradientStop(Color.FromRgb(255, 200, 60), 0.25), new GradientStop(Color.FromRgb(80, 220, 120), 0.5),
        new GradientStop(Color.FromRgb(70, 160, 255), 0.75), new GradientStop(Color.FromRgb(190, 110, 255), 1) }, 0));
    static T Freeze<T>(T b) where T : Freezable { b.Freeze(); return b; }
    static readonly Typeface Light = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Light, FontStretches.Normal),
        Regular = new Typeface("Segoe UI"), Semi = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    readonly string[] rows = { "HDR", "Brightness in HDR", "Refresh rate", "Resolution", "Test pattern" };
    int sel, sdr, rateIdx, resIdx; bool pattern; string status = "";
    List<Screen.DEVMODE> modes; Screen.DEVMODE keepFrom; DateTime revertAt = DateTime.MaxValue;
    ushort last; DateTime repeatAt = DateTime.MaxValue; int held;
    public Window Host;

    public Panel()
    {
        Screen.ReadHdr(); sdr = Screen.SdrBrightness(); modes = Screen.Modes(); Pick();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) }; t.Tick += (s, e) => { Poll(); if (revertAt != DateTime.MaxValue) Tick(); }; t.Start();
        // HDR can change under us (Smart HDR Manager, a game, Windows Settings)
        var h = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; h.Tick += (s, e) => { bool was = Screen.Hdr; Screen.ReadHdr(); if (was != Screen.Hdr) { sdr = Screen.SdrBrightness(); InvalidateVisual(); } }; h.Start();
    }
    List<int> Rates() { var c = Screen.Current(); return modes.Where(m => m.width == c.width && m.height == c.height).Select(m => m.frequency).Distinct().OrderBy(f => f).ToList(); }
    List<Size> Resolutions() { return modes.Select(m => new Size(m.width, m.height)).Distinct().OrderByDescending(r => r.Width * r.Height).Take(6).ToList(); }
    void Pick() { var c = Screen.Current(); rateIdx = Math.Max(0, Rates().IndexOf(c.frequency)); resIdx = Math.Max(0, Resolutions().IndexOf(new Size(c.width, c.height))); }
    static string Rate(int f) { return f == 23 || f == 24 ? f + " Hz  (films)" : f + " Hz"; }

    // Changes the mode, then waits for a keep; otherwise goes back
    void TryMode(Screen.DEVMODE want)
    {
        keepFrom = Screen.Current();
        if (!Screen.Apply(want)) { status = "The TV doesn't take that mode"; return; }
        revertAt = DateTime.Now.AddSeconds(15); InvalidateVisual();
    }
    void Tick()
    {
        if (DateTime.Now < revertAt) { InvalidateVisual(); return; }
        revertAt = DateTime.MaxValue; Screen.Apply(keepFrom); Pick(); status = "Went back to the previous mode"; InvalidateVisual();
    }

    void Press(ushort b)
    {
        if (pattern) { if ((b & (A | B)) != 0) pattern = false; InvalidateVisual(); return; }
        if (revertAt != DateTime.MaxValue)   // waiting for a keep
        {
            if ((b & A) != 0) { revertAt = DateTime.MaxValue; status = "Kept"; Pick(); }
            if ((b & B) != 0) revertAt = DateTime.Now;
            InvalidateVisual(); return;
        }
        if ((b & B) != 0) { Host.Close(); return; }
        if ((b & UP) != 0) sel = (sel + rows.Length - 1) % rows.Length;
        if ((b & DOWN) != 0) sel = (sel + 1) % rows.Length;
        int d = (b & LEFT) != 0 ? -1 : (b & RIGHT) != 0 ? 1 : 0;
        if (d != 0 || (b & A) != 0)
        {
            status = "";
            if (sel == 0 && Screen.HdrSupported) { Screen.SetHdr(!Screen.Hdr); status = Screen.Hdr ? "HDR on" : "HDR off"; }
            else if (sel == 0) status = "This TV or cable doesn't report HDR";
            else if (sel == 1 && d != 0) { sdr = Math.Max(0, Math.Min(100, sdr + d * 5)); Screen.SetSdrBrightness(sdr); }
            else if (sel == 2 && d != 0) { var r = Rates(); if (r.Count > 0) { rateIdx = (rateIdx + d + r.Count) % r.Count; var c = Screen.Current(); c.frequency = r[rateIdx]; TryMode(c); } }
            else if (sel == 3 && d != 0) { var r = Resolutions(); resIdx = (resIdx + d + r.Count) % r.Count; var c = Screen.Current(); var best = modes.Where(m => m.width == (int)r[resIdx].Width && m.height == (int)r[resIdx].Height).OrderByDescending(m => m.frequency == c.frequency).ThenByDescending(m => m.frequency).First(); TryMode(best); }
            else if (sel == 4 && (b & A) != 0) pattern = true;
        }
        InvalidateVisual();
    }
    void Poll()
    {
        XSTATE s; ushort b = 0; for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0) { b |= s.Pad.Buttons; if (s.Pad.LY > 16000) b |= UP; if (s.Pad.LY < -16000) b |= DOWN; if (s.Pad.LX < -16000) b |= LEFT; if (s.Pad.LX > 16000) b |= RIGHT; }
        ushort pressed = (ushort)(b & ~last); last = b; int dir = b & 0xF;
        if (dir != held) { held = dir; repeatAt = DateTime.Now.AddMilliseconds(450); }
        else if (dir != 0 && DateTime.Now >= repeatAt) { repeatAt = DateTime.Now.AddMilliseconds(120); pressed |= (ushort)dir; }
        if (pressed != 0) Press(pressed);
    }
    public void Key(Key k) { ushort b = k == System.Windows.Input.Key.Up ? UP : k == System.Windows.Input.Key.Down ? DOWN : k == System.Windows.Input.Key.Left ? LEFT : k == System.Windows.Input.Key.Right ? RIGHT : k == System.Windows.Input.Key.Enter ? A : k == System.Windows.Input.Key.Escape ? B : (ushort)0; if (b != 0) Press(b); }

    FormattedText T(string s, Typeface f, double size, Brush b) { return new FormattedText(s, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, f, size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip); }

    protected override void OnRender(DrawingContext g)
    {
        double W = ActualWidth, H = ActualHeight, u = Math.Min(H / 1080, W / 1920), x0 = 130 * u;
        g.DrawRectangle(Bg, null, new Rect(0, 0, W, H));
        if (pattern) { Pattern(g, W, H, u); return; }
        g.DrawRectangle(Spectrum, null, new Rect(x0, 92 * u, 180 * u, 4 * u));
        g.DrawText(T("Display", Light, 84 * u, Ink), new Point(x0 - 4 * u, 110 * u));
        var c = Screen.Current();
        g.DrawText(T(c.width + " × " + c.height + "   ·   " + c.frequency + " Hz   ·   HDR " + (Screen.Hdr ? "on" : "off"), Regular, 26 * u, Mute), new Point(x0, 232 * u));
        string[] values = {
            !Screen.HdrSupported ? "Not available" : Screen.Hdr ? "On" : "Off",
            Screen.Hdr ? sdr + "" : "only with HDR on",
            Rates().Count > 0 ? Rate(Rates()[Math.Min(rateIdx, Rates().Count - 1)]) : c.frequency + " Hz",
            c.width + " × " + c.height,
            KA + " to show" };
        double top = 330 * u, rh = 104 * u, colW = W * 0.62 - x0;
        for (int i = 0; i < rows.Length; i++)
        {
            bool on = i == sel; var r = new Rect(x0 - 30 * u, top + i * rh, colW + 30 * u, rh - 12 * u);
            if (on) { g.DrawRoundedRectangle(Sel, null, r, 18 * u, 18 * u); g.DrawRectangle(Spectrum, null, new Rect(r.X, r.Bottom - 3 * u, r.Width, 3 * u)); }
            var label = T(rows[i], on ? Semi : Regular, 34 * u, on ? Ink : Mute); g.DrawText(label, new Point(x0, r.Y + (r.Height - label.Height) / 2));
            var v = T(values[i], Semi, 32 * u, on ? Ink : Mute); g.DrawText(v, new Point(r.Right - 30 * u - v.Width, r.Y + (r.Height - v.Height) / 2));
            if (i == 1 && Screen.Hdr) { double sw = colW * 0.32, sx = r.Right - 80 * u - v.Width - sw, sy = r.Y + r.Height / 2;
                g.DrawRectangle(Faint, null, new Rect(sx, sy - 3 * u, sw, 6 * u)); g.DrawRectangle(on ? Spectrum : Mute, null, new Rect(sx, sy - 3 * u, sw * sdr / 100, 6 * u)); }
        }
        string hint = revertAt != DateTime.MaxValue
            ? "Keep this?  " + KA + " keep   " + KB + " go back   ·   going back in " + Math.Max(0, (int)Math.Ceiling((revertAt - DateTime.Now).TotalSeconds)) + " s"
            : status.Length > 0 ? status
            : new[] { "Turns HDR on or off for the whole TV.", "How bright normal (non-HDR) pictures look while HDR is on.", "24 Hz plays films without judder; 60 or 120 for everything else.", "The TV's sharpest is usually best.", "Greys, colour bars and a gradient to check the picture." }[sel];
        var ht = T(hint, revertAt != DateTime.MaxValue ? Semi : Regular, 28 * u, revertAt != DateTime.MaxValue ? Ink : Mute); g.DrawText(ht, new Point(x0, top + rows.Length * rh + 30 * u));
        var keys = T("▲ ▼ choose     ◀ ▶ change     " + KA + " select     " + KB + " close", Regular, 24 * u, Faint); g.DrawText(keys, new Point(W - x0 - keys.Width, H - 90 * u));
    }

    // Near-black and near-white steps (can you tell 1 % from 0 %?), colour bars and a smooth gradient
    static void Pattern(DrawingContext g, double W, double H, double u)
    {
        double sw = W / 11;
        for (int i = 0; i <= 10; i++) { byte v = (byte)(i * 255 / 10); g.DrawRectangle(Freeze(new SolidColorBrush(Color.FromRgb(v, v, v))), null, new Rect(i * sw, 0, sw + 1, H * 0.3)); }
        for (int i = 0; i < 5; i++) { byte v = (byte)(i * 3); g.DrawRectangle(Freeze(new SolidColorBrush(Color.FromRgb(v, v, v))), null, new Rect(i * W / 10, H * 0.3, W / 10 + 1, H * 0.15)); }
        for (int i = 0; i < 5; i++) { byte v = (byte)(240 + i * 3); g.DrawRectangle(Freeze(new SolidColorBrush(Color.FromRgb(v, v, v))), null, new Rect(W / 2 + i * W / 10, H * 0.3, W / 10 + 1, H * 0.15)); }
        var bars = new[] { Colors.White, Colors.Yellow, Colors.Cyan, Colors.Lime, Colors.Magenta, Colors.Red, Colors.Blue };
        for (int i = 0; i < bars.Length; i++) g.DrawRectangle(Freeze(new SolidColorBrush(bars[i])), null, new Rect(i * W / bars.Length, H * 0.45, W / bars.Length + 1, H * 0.35));
        g.DrawRectangle(Freeze(new LinearGradientBrush(Colors.Black, Colors.White, 0)), null, new Rect(0, H * 0.8, W, H * 0.2));
    }
}

static class Program
{
    [STAThread]
    static void Main()
    {
        var p = new Panel();
        var w = new Window { Title = "Display", WindowStyle = WindowStyle.None, WindowState = WindowState.Maximized, Topmost = true, Background = Brushes.Black, Content = p, Cursor = Cursors.None };
        p.Host = w; w.KeyDown += (s, e) => p.Key(e.Key);
        new Application().Run(w);
    }
}
