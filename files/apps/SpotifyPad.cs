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
//   LT/RT volume · D-pad arrows · right stick scroll · View search too (it opens the keyboard elsewhere) · Start shows/hides the hints
//   Keyboard: D-pad/stick move · A type · X backspace · Y space · Start search · B close
// A controller-driven keyboard that never takes focus, so what it types goes to Spotify's search box.
class Osk : Form
{
    public static readonly string[] Rows = { "1234567890", "qwertyuiop", "asdfghjkl'", "zxcvbnm,.-" };
    public static readonly string[] Specials = { "\u2190", "\u2192", "space", "delete", "enter" };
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
        using (var f = new Font("Segoe UI", kh * 0.38f, GraphicsUnit.Pixel))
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
            // shortcut bar, with the same button icons as the hints card
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float bh = kh * 0.42f, cy = pad + 5 * (kh + pad) + bh * 0.6f, bx = pad;
            using (var label = new Font("Segoe UI", bh * 0.62f, GraphicsUnit.Pixel)) using (var tiny = new Font("Segoe UI Semibold", bh * 0.5f, GraphicsUnit.Pixel))
                foreach (var h in new[] { new[] { "A", "Type" }, new[] { "X", "Delete" }, new[] { "Y", "Space" }, new[] { "LB RB", "Move cursor" }, new[] { "Start", "Enter" }, new[] { "B", "Close" } })
                {
                    string text = h[1]; bx = Hints.Badge(g, h[0], bx, cy, bh, tiny) + bh * 0.25f;
                    g.DrawString(text, label, Brushes.Gray, bx, cy - g.MeasureString(text, label).Height / 2);
                    bx += g.MeasureString(text, label).Width + bh * 0.9f;
                }
        }
    }
}

// The button list: a see-through card in the corner that shows when Spotify comes to the front; Start hides it or
// brings it back. PlayStation pads get their shapes and names, others the Xbox letters.
class Hints : Form
{
    public static bool PlayStation;
    static readonly string[,] Rows = {
        { "A", "Click" }, { "B", "Back" }, { "X", "Play / pause" }, { "Y", "Search (or View)" }, { "LS", "Move pointer" }, { "RS", "Scroll" },
        { "LB RB", "Previous / next" }, { "LT RT", "Volume" }, { "Start", "Hide this" } };
    public static string Label(string k)
    {
        if (!PlayStation) return k;
        switch (k) { case "LB": return "L1"; case "RB": return "R1"; case "LT": return "L2"; case "RT": return "R2"; case "LS": return "L"; case "RS": return "R"; case "View": return "Create"; case "Start": return "Options";
            case "A": return "Cross"; case "B": return "Circle"; case "X": return "Square"; case "Y": return "Triangle"; }
        return k;
    }
    // face buttons: Xbox letter colours, or the PlayStation shape colours
    static Color Face(string k)
    {
        if (PlayStation) switch (k) { case "A": return Color.FromArgb(124, 178, 232); case "B": return Color.FromArgb(255, 102, 102); case "X": return Color.FromArgb(255, 105, 180); default: return Color.FromArgb(64, 226, 160); }
        switch (k) { case "A": return Color.FromArgb(107, 190, 70); case "B": return Color.FromArgb(230, 72, 72); case "X": return Color.FromArgb(64, 140, 230); default: return Color.FromArgb(240, 190, 40); }
    }
    public Hints()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; DoubleBuffered = true;
        StartPosition = FormStartPosition.Manual;
        var sc = Screen.PrimaryScreen.Bounds; Width = sc.Width * 21 / 100; Height = Width * 92 / 100;
        Location = new Point(sc.Right - Width - sc.Width / 40, sc.Bottom - Height - sc.Height / 7);
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80000 | 0x80 | 0x8 | 0x20; return p; } }   // no activate, layered, tool window, topmost, click-through
    static System.Drawing.Drawing2D.GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new System.Drawing.Drawing2D.GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }
    public static float Badge(Graphics g, string k, float x, float cy, float h, Font f)
    {
        if (k.Length == 1)   // face button
        {
            var c = Face(k); var r = new RectangleF(x, cy - h / 2, h, h);
            using (var b = new SolidBrush(Color.FromArgb(200, 40, 40, 40))) g.FillEllipse(b, r);
            using (var pen = new Pen(c, h / 12))
            {
                float m = h * 0.26f, l = r.X + m, t = r.Y + m, w = h - 2 * m;
                if (!PlayStation) { var sz = g.MeasureString(k, f); using (var b = new SolidBrush(c)) g.DrawString(k, f, b, r.X + (h - sz.Width) / 2, r.Y + (h - sz.Height) / 2); }
                else if (k == "A") { g.DrawLine(pen, l, t, l + w, t + w); g.DrawLine(pen, l + w, t, l, t + w); }
                else if (k == "B") g.DrawEllipse(pen, l, t, w, w);
                else if (k == "X") g.DrawRectangle(pen, l, t, w, w);
                else g.DrawPolygon(pen, new[] { new PointF(l + w / 2, t), new PointF(l + w, t + w * 0.9f), new PointF(l, t + w * 0.9f) });
            }
            return x + h;
        }
        foreach (var part in k.Split(' '))   // shoulder buttons, sticks, View: grey pills
        {
            var t = Label(part); var sz = g.MeasureString(t, f); float w = Math.Max(h, sz.Width + h * 0.5f);
            using (var path = Round(new RectangleF(x, cy - h / 2, w, h), h / 2)) using (var b = new SolidBrush(Color.FromArgb(200, 52, 52, 52))) g.FillPath(b, path);
            g.DrawString(t, f, Brushes.WhiteSmoke, x + (w - sz.Width) / 2, cy - sz.Height / 2);
            x += w + h * 0.2f;
        }
        return x - h * 0.2f;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr w, IntPtr dst, ref Point at, ref Size size, IntPtr src, ref Point from, int key, ref BLEND b, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr w);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr w, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    // per-pixel alpha, so only the background is see-through and the text stays solid
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e); if (!Visible) return;
        using (var bmp = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp)) Draw(g);
            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), hbm = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(mem, hbm);
            var size = new Size(Width, Height); var at = Location; var zero = Point.Empty; var b = new BLEND { Alpha = 255, Format = 1 };
            UpdateLayeredWindow(Handle, screen, ref at, ref size, mem, ref zero, 0, ref b, 2);
            SelectObject(mem, old); DeleteObject(hbm); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
        }
    }
    void Draw(Graphics g)
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        using (var path = Round(new RectangleF(0, 0, Width - 1, Height - 1), Width / 16f)) using (var bg = new SolidBrush(Color.FromArgb(195, 12, 12, 12))) g.FillPath(bg, path);
        float pad = Width / 16f, head = Height * 0.11f, lh = (Height - pad * 2 - head) / Rows.GetLength(0), h = lh * 0.86f;
        using (var border = new Pen(Color.FromArgb(110, 90, 90, 90), Width / 300f)) using (var path = Round(new RectangleF(1, 1, Width - 3, Height - 3), Width / 16f)) g.DrawPath(border, path);
        using (var title = new Font("Segoe UI Semibold", head * 0.62f, GraphicsUnit.Pixel)) using (var green = new SolidBrush(Color.FromArgb(30, 215, 96)))
            g.DrawString("Controller", title, green, pad, pad * 0.6f);
        using (var f = new Font("Segoe UI", h * 0.74f, GraphicsUnit.Pixel)) using (var small = new Font("Segoe UI Semibold", h * 0.5f, GraphicsUnit.Pixel))
        using (var grey = new SolidBrush(Color.FromArgb(225, 225, 225)))
            for (int i = 0; i < Rows.GetLength(0); i++)
            {
                float cy = pad + head + i * lh + lh / 2;
                Badge(g, Rows[i, 0], pad, cy, h, small);
                var sz = g.MeasureString(Rows[i, 1].Replace("View", Label("View")), f);
                g.DrawString(Rows[i, 1].Replace("View", Label("View")), f, grey, pad + Width * 0.3f, cy - sz.Height / 2);
            }
    }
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
    public static void Main(string[] args)
    {
        SetProcessDPIAware(); Hints.PlayStation = Array.IndexOf(args, "--playstation") >= 0;
        var osk = new Osk(); osk.CreateControl(); var hints = new Hints(); hints.CreateControl(); bool wantHints = false;
        ushort last = 0; DateTime repeat = DateTime.MaxValue; ushort held = 0; double sx = 0, sy = 0, scroll = 0;
        int frame = 0; bool active = false;
        while (true)
        {
            Thread.Sleep(16);
            if (frame++ % 30 == 0)
            {
                bool was = active; active = SpotifyInFront() && Process.GetProcessesByName("Joyxoff").Length == 0;
                if (active && !was) wantHints = true;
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
            bool show = active && wantHints && !osk.Visible;   // out of the way while the keyboard is open
            if (show != hints.Visible) { if (show) hints.Show(); else hints.Hide(); }
            if (!active || !any) { if ((up & A) != 0) Mouse(0x4); continue; }   // never leave the button held
            if (osk.Visible)
            {
                int dr = 0, dc = 0; bool kfire = false; ushort kdir = (ushort)(b & (UP | DOWN | LEFT | RIGHT));
                if (p.LY > 16000) kdir |= UP; if (p.LY < -16000) kdir |= DOWN; if (p.LX < -16000) kdir |= LEFT; if (p.LX > 16000) kdir |= RIGHT;
                if (kdir != held) { held = kdir; repeat = DateTime.Now.AddMilliseconds(350); kfire = kdir != 0; }
                else if (kdir != 0 && DateTime.Now >= repeat) { repeat = DateTime.Now.AddMilliseconds(90); kfire = true; }
                if (kfire) { if ((kdir & UP) != 0) dr = -1; if ((kdir & DOWN) != 0) dr = 1; if ((kdir & LEFT) != 0) dc = -1; if ((kdir & RIGHT) != 0) dc = 1; osk.Step(dr, dc); }
                if ((down & A) != 0) { var k = osk.Current; if (k == "space") Type(' '); else if (k == "delete") Press(0x08); else if (k == "\u2190") Press(0x25); else if (k == "\u2192") Press(0x27); else if (k == "enter") { Press(0x0D); osk.Hide(); } else Type(k[0]); }
                if ((down & LB) != 0) Press(0x25); if ((down & RB) != 0) Press(0x27);   // text cursor
                if ((down & X) != 0) Press(0x08);
                if ((down & Y) != 0) Type(' ');
                if ((down & START) != 0) { Press(0x0D); osk.Hide(); }
                if ((down & (B | BACK)) != 0) { Press(0x1B); osk.Hide(); }   // Escape also closes Spotify's search list
                continue;
            }

            // pointer and scroll
            sx += Axis(p.LX) * 22; sy -= Axis(p.LY) * 22;
            if ((int)sx != 0 || (int)sy != 0) { Mouse(0x1, (int)sx, (int)sy); sx -= (int)sx; sy -= (int)sy; }
            scroll += Axis(p.RY) * 40; if (Math.Abs(scroll) >= 40) { Mouse(0x800, data: (int)scroll); scroll = 0; }

            if ((down & A) != 0) Mouse(0x2); if ((up & A) != 0) Mouse(0x4);   // left button follows A
            if ((down & B) != 0) Press(0x25, VK_ALT);                          // back
            if ((down & X) != 0) Media(m => m.TryTogglePlayPauseAsync());      // play / pause
            if ((down & (Y | BACK)) != 0) { ClickSearch(); osk.Row = 1; osk.Col = 0; osk.Show(); held = 0; }   // search
            if ((down & LB) != 0) Media(m => m.TrySkipPreviousAsync());        // previous track
            if ((down & RB) != 0) Media(m => m.TrySkipNextAsync());            // next track
            if ((down & START) != 0) wantHints = !wantHints;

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
