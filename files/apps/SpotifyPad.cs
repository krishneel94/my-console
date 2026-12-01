using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using Windows.Media.Control;

// Controller support for the Spotify desktop app, which has none: while Spotify is the app in front, the pad drives
// Spotify's own shortcuts and the mouse pointer. Does nothing in other apps, or while JoyXoff is running (its profiles
// act on the pad in every app, so both would act on every press).
//   Left stick pointer · A click · B back · X play/pause · Y search (on-screen keyboard) · LB/RB previous/next track
//   LT/RT volume · D-pad arrows · right stick scroll · Start Enter · View shows/hides these hints
//   Keyboard: D-pad/stick move · A type · X backspace · Y space · Start search · B close
// A controller-driven keyboard that never takes focus, so what it types goes to Spotify's search box.
class Osk : Form
{
    public static readonly string[] Rows = { "1234567890", "qwertyuiop", "asdfghjkl'", "zxcvbnm,.-" };
    public static readonly string[] Specials = { "space", "delete", "search" };
    public int Row, Col;
    public Osk()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; DoubleBuffered = true;
        BackColor = Color.FromArgb(24, 24, 24); StartPosition = FormStartPosition.Manual;
        var sc = Screen.PrimaryScreen.Bounds; Width = sc.Width * 55 / 100; Height = Width * 32 / 100;
        Location = new Point(sc.X + (sc.Width - Width) / 2, sc.Bottom - Height - sc.Height / 20);
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x8; return p; } }   // no activate, tool window, topmost
    public int Cols(int row) { return row < Rows.Length ? Rows[row].Length : Specials.Length; }
    public void Step(int dr, int dc)
    {
        int n = Rows.Length + 1, frac = (Col * 1000 + 500) / Cols(Row);
        if (dr != 0) { Row = (Row + dr + n) % n; Col = Math.Min(Cols(Row) - 1, frac * Cols(Row) / 1000); }
        Col = (Col + dc + Cols(Row)) % Cols(Row); Invalidate();
    }
    public string Current { get { return Row < Rows.Length ? Rows[Row][Col].ToString() : Specials[Col]; } }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float pad = Width / 80f, kh = (Height - pad * 7) / 5.6f;
        using (var f = new Font("Segoe UI", kh * 0.38f, GraphicsUnit.Pixel)) using (var small = new Font("Segoe UI", kh * 0.2f, GraphicsUnit.Pixel))
        {
            for (int r = 0; r <= Rows.Length; r++)
                for (int c = 0; c < Cols(r); c++)
                {
                    float kw = (Width - pad * (Cols(r) + 1)) / Cols(r), x = pad + c * (kw + pad), y = pad + r * (kh + pad);
                    bool on = r == Row && c == Col;
                    using (var b = new SolidBrush(on ? Color.FromArgb(30, 215, 96) : Color.FromArgb(48, 48, 48))) g.FillRectangle(b, x, y, kw, kh);
                    var t = r < Rows.Length ? Rows[r][c].ToString() : Specials[c]; var sz = g.MeasureString(t, f);
                    g.DrawString(t, f, on ? Brushes.Black : Brushes.White, x + (kw - sz.Width) / 2, y + (kh - sz.Height) / 2);
                }
            g.DrawString("A type    X delete    Y space    Start search    B close", small, Brushes.Gray, pad, pad + 5 * (kh + pad));
        }
    }
}

// The button list, shown in a corner when Spotify comes to the front and on View.
class Hints : Form
{
    static readonly string[] Lines = { "Left stick  pointer", "A  click", "B  back", "X  play / pause", "Y  search", "LB / RB  previous / next",
        "LT / RT  volume", "Right stick  scroll", "View  hide this" };
    public DateTime Until = DateTime.MaxValue;
    public Hints()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; DoubleBuffered = true;
        BackColor = Color.FromArgb(24, 24, 24); Opacity = 0.96; StartPosition = FormStartPosition.Manual;
        var sc = Screen.PrimaryScreen.Bounds; Width = sc.Width * 24 / 100; Height = Width * 80 / 100;
        Location = new Point(sc.Right - Width - sc.Width / 40, sc.Bottom - Height - sc.Height / 8);
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x8 | 0x20; return p; } }   // also click-through
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float pad = Width / 14f, lh = (Height - pad * 2) / Lines.Length;
        using (var f = new Font("Segoe UI", lh * 0.6f, GraphicsUnit.Pixel)) using (var bold = new Font("Segoe UI", lh * 0.6f, FontStyle.Bold, GraphicsUnit.Pixel))
            for (int i = 0; i < Lines.Length; i++)
            {
                var parts = Lines[i].Split(new[] { "  " }, 2, StringSplitOptions.None); float y = pad + i * lh;
                g.DrawString(parts[0], bold, Brushes.LightGreen, pad, y);
                g.DrawString(parts[1], f, Brushes.White, pad + Width * 0.4f, y);
            }
    }
    public void Toggle() { if (Visible) Hide(); else Flash(DateTime.MaxValue); }
    public void Flash(DateTime until) { Until = until; Show(); }
}

public static class SpotifyPad
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public MOUSEINPUT mi; [FieldOffset(8)] public KEYBDINPUT ki; }

    const ushort UP = 0x1, DOWN = 0x2, LEFT = 0x4, RIGHT = 0x8, START = 0x10, BACK = 0x20, LB = 0x100, RB = 0x200, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;
    const ushort VK_CTRL = 0x11, VK_ALT = 0x12;
    static readonly int Size = Marshal.SizeOf(typeof(INPUT));

    static void Mouse(uint flags, int dx = 0, int dy = 0, int data = 0)
    {
        SendInput(1, new[] { new INPUT { type = 0, mi = new MOUSEINPUT { dx = dx, dy = dy, data = (uint)data, flags = flags } } }, Size);
    }
    static void Type(char ch)
    {
        SendInput(2, new[] { new INPUT { type = 1, ki = new KEYBDINPUT { scan = ch, flags = 4 } }, new INPUT { type = 1, ki = new KEYBDINPUT { scan = ch, flags = 6 } } }, Size);
    }
    static INPUT Key(ushort vk, bool up)
    {
        bool ext = vk >= 0x21 && vk <= 0x28;   // page/arrow keys
        return new INPUT { type = 1, ki = new KEYBDINPUT { vk = vk, flags = (ext ? 1u : 0) | (up ? 2u : 0) } };
    }
    static void Press(ushort vk, ushort mod = 0)
    {
        var list = new System.Collections.Generic.List<INPUT>();
        if (mod != 0) list.Add(Key(mod, false));
        list.Add(Key(vk, false)); list.Add(Key(vk, true));
        if (mod != 0) list.Add(Key(mod, true));
        SendInput((uint)list.Count, list.ToArray(), Size);
    }
    // Play/pause and track changes go through Windows' media controls, aimed at Spotify's session: its Space shortcut
    // is swallowed whenever a button has keyboard focus.
    static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op)
    {
        for (int i = 0; i < 200 && op.Status == Windows.Foundation.AsyncStatus.Started; i++) Thread.Sleep(10);
        return op.Status == Windows.Foundation.AsyncStatus.Completed ? op.GetResults() : default(T);
    }
    static void Media(Func<GlobalSystemMediaTransportControlsSession, Windows.Foundation.IAsyncOperation<bool>> act)
    {
        try
        {
            var mgr = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            if (mgr != null) foreach (var s in mgr.GetSessions())
                if (s.SourceAppUserModelId.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0) { Wait(act(s)); return; }
        }
        catch { }
    }
    // Spotify's search box sits at the top centre of its window; its keyboard shortcut changes between versions
    static void ClickSearch()
    {
        IntPtr w = GetForegroundWindow(); RECT r; if (!GetWindowRect(w, out r)) return;
        SetCursorPos((r.Left + r.Right) / 2, r.Top + (int)(32 * GetDpiForWindow(w) / 96.0));
        Mouse(0x2); Mouse(0x4); Thread.Sleep(150);
    }
    static bool SpotifyInFront()
    {
        uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        try { return Process.GetProcessById((int)pid).ProcessName.Equals("Spotify", StringComparison.OrdinalIgnoreCase); } catch { return false; }
    }
    static double Axis(short v) { double a = Math.Abs((double)v) / 32767; if (a < 0.24) return 0; a = (a - 0.24) / 0.76; return Math.Sign(v) * a * a; }

    [STAThread]
    public static void Main()
    {
        SetProcessDPIAware();
        var osk = new Osk(); osk.CreateControl(); var hints = new Hints(); hints.CreateControl();
        ushort last = 0; DateTime repeat = DateTime.MaxValue; ushort held = 0; double sx = 0, sy = 0, scroll = 0;
        int frame = 0; bool active = false;
        while (true)
        {
            Thread.Sleep(16);
            if (frame++ % 30 == 0)
            {
                bool was = active; active = SpotifyInFront() && Process.GetProcessesByName("Joyxoff").Length == 0;
                if (active && !was) hints.Flash(DateTime.Now.AddSeconds(8));
            }
            XSTATE s; ushort b = 0; XGAMEPAD p = new XGAMEPAD(); bool any = false;
            for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0)
            {
                any = true; b |= s.Pad.Buttons; p.LT = Math.Max(p.LT, s.Pad.LT); p.RT = Math.Max(p.RT, s.Pad.RT);   // any connected pad
                if (Math.Abs((int)s.Pad.LX) > Math.Abs((int)p.LX)) p.LX = s.Pad.LX; if (Math.Abs((int)s.Pad.LY) > Math.Abs((int)p.LY)) p.LY = s.Pad.LY;
                if (Math.Abs((int)s.Pad.RY) > Math.Abs((int)p.RY)) p.RY = s.Pad.RY;
            }
            ushort down = (ushort)(b & ~last), up = (ushort)(~b & last); last = b;
            Application.DoEvents();
            if (!active && osk.Visible) osk.Hide();
            if (hints.Visible && (!active || osk.Visible || DateTime.Now >= hints.Until)) hints.Hide();
            if (!active || !any) { if ((up & A) != 0) Mouse(0x4); continue; }   // never leave the button held
            if (osk.Visible)
            {
                int dr = 0, dc = 0; bool kfire = false; ushort kdir = (ushort)(b & (UP | DOWN | LEFT | RIGHT));
                if (p.LY > 16000) kdir |= UP; if (p.LY < -16000) kdir |= DOWN; if (p.LX < -16000) kdir |= LEFT; if (p.LX > 16000) kdir |= RIGHT;
                if (kdir != held) { held = kdir; repeat = DateTime.Now.AddMilliseconds(350); kfire = kdir != 0; }
                else if (kdir != 0 && DateTime.Now >= repeat) { repeat = DateTime.Now.AddMilliseconds(90); kfire = true; }
                if (kfire) { if ((kdir & UP) != 0) dr = -1; if ((kdir & DOWN) != 0) dr = 1; if ((kdir & LEFT) != 0) dc = -1; if ((kdir & RIGHT) != 0) dc = 1; osk.Step(dr, dc); }
                if ((down & A) != 0) { var k = osk.Current; if (k == "space") Type(' '); else if (k == "delete") Press(0x08); else if (k == "search") { Press(0x0D); osk.Hide(); } else Type(k[0]); }
                if ((down & X) != 0) Press(0x08);
                if ((down & Y) != 0) Type(' ');
                if ((down & START) != 0) { Press(0x0D); osk.Hide(); }
                if ((down & B) != 0) { Press(0x1B); osk.Hide(); }   // Escape also closes Spotify's search list
                continue;
            }

            // pointer and scroll
            sx += Axis(p.LX) * 22; sy -= Axis(p.LY) * 22;
            if ((int)sx != 0 || (int)sy != 0) { Mouse(0x1, (int)sx, (int)sy); sx -= (int)sx; sy -= (int)sy; }
            scroll += Axis(p.RY) * 40; if (Math.Abs(scroll) >= 40) { Mouse(0x800, data: (int)scroll); scroll = 0; }

            if ((down & A) != 0) Mouse(0x2); if ((up & A) != 0) Mouse(0x4);   // left button follows A
            if ((down & B) != 0) Press(0x25, VK_ALT);                          // back
            if ((down & X) != 0) Media(m => m.TryTogglePlayPauseAsync());      // play / pause
            if ((down & Y) != 0) { ClickSearch(); osk.Row = 1; osk.Col = 0; osk.Show(); held = 0; }   // search
            if ((down & LB) != 0) Media(m => m.TrySkipPreviousAsync());        // previous track
            if ((down & RB) != 0) Media(m => m.TrySkipNextAsync());            // next track
            if ((down & START) != 0) Press(0x0D);
            if ((down & BACK) != 0) hints.Toggle();

            // D-pad and triggers repeat while held
            ushort dir = (ushort)(b & (UP | DOWN | LEFT | RIGHT)); bool nlt = p.LT > 120, nrt = p.RT > 120;
            ushort state = (ushort)(dir | (nlt ? 0x40 : 0) | (nrt ? 0x80 : 0));
            bool fire = false;
            if (state != held) { held = state; repeat = DateTime.Now.AddMilliseconds(400); fire = state != 0; }
            else if (state != 0 && DateTime.Now >= repeat) { repeat = DateTime.Now.AddMilliseconds(110); fire = true; }
            if (fire)
            {
                if ((dir & UP) != 0) Press(0x26); if ((dir & DOWN) != 0) Press(0x28);
                if ((dir & LEFT) != 0) Press(0x25); if ((dir & RIGHT) != 0) Press(0x27);
                if (nlt) Press(0x28, VK_CTRL); if (nrt) Press(0x26, VK_CTRL);   // volume down / up
            }
        }
    }
}
