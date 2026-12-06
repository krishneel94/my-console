using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Automation;
using System.Windows.Automation.Text;

// On-screen keyboard for the controller, in any app: L3+Start opens it over the app in front (JoyXoff's own keyboard
// stays on L3+X, for the sign-in screen and admin prompts this one can't reach). It takes focus while open, so JoyXoff
// switches to its empty profile (files\joyxoff\console-keyboard.txt) and leaves the pad to it. Where Windows can reach
// the app's box (UI Automation: browsers, WebView2 apps like NuvioDeck, WPF), typing shows up in that box as it happens;
// elsewhere the keyboard shows the text itself and writes it into the box on B or Start. Either way it starts with what
// is already in the box. B is done, Start presses Enter too, View cancels.
// Each key on the bottom row shows the button that also does it (X delete, Y space, LB/RB cursor, LT shift, twice for
// caps lock, RT symbols, B done, Start enter); A types the key under the cursor. Tab puts the text back and moves to
// the app's next box; paste inserts the clipboard.
// With --spotify it also shows Spotify's button card, and Y or View in Spotify opens the keyboard in its search box.
class Keyboard : Form
{
    static readonly string[] Letters = { "1234567890", "qwertyuiop", "asdfghjkl'", "zxcvbnm,.-" };
    static readonly string[] Shifted = { "!@#$%^&*()", "QWERTYUIOP", "ASDFGHJKL\"", "ZXCVBNM<>_" };
    static readonly string[] Symbols = { "1234567890", "@#$%&*-+=/", "!?:;\"'()_\\", "~`^|<>[]{}" };
    // bottom row: each key shows the button that also does it, so there's no separate list of shortcuts
    static readonly string[] Specials = { "shift", "&123", "\u2190", "\u2192", "space", "delete", "tab", "paste", "cancel", "done", "enter" };
    static readonly string[] Buttons = { "LT", "RT", "LB", "RB", "Y", "X", null, null, "View", "B", "Start" };
    static readonly float[] Widths = { 1.5f, 1.5f, 1.1f, 1.1f, 2.3f, 1.6f, 1, 1.1f, 2.1f, 1.5f, 2.1f };
    public int Row, Col, Caret, Shift;   // Shift: 0 off, 1 next letter, 2 caps lock
    public bool Sym;
    DateTime shiftAt;
    public string Typed = "", Original;   // Original: the text that was in the app's box, if it could be read
    public AutomationElement Box;   // the app's box, when typing can show up in it directly
    string shown;   // what the app's box holds
    string[] Rows { get { return Sym ? Symbols : Shift > 0 ? Shifted : Letters; } }
    public void Reset(string original, AutomationElement box)
    {
        Original = shown = original; Box = box; Typed = original ?? ""; Caret = Typed.Length; Row = 1; Col = 0; Shift = 0; Sym = false;
        Fit(); Invalidate();
    }
    // with typing going into the app's box there's no text row of its own
    float pad, kh;
    void Fit()
    {
        var sc = Screen.PrimaryScreen.Bounds; Height = (int)(pad * (Box == null ? 7 : 6) + kh * (Box == null ? 6 : 5));
        Location = new Point(sc.X + (sc.Width - Width) / 2, sc.Bottom - Height - sc.Height / 20);
    }
    // Copies the text into the app's box and puts its cursor where the keyboard's is; on failure the keyboard shows the text itself
    public void Sync()
    {
        if (Box == null) return;
        try
        {
            if (Typed != shown) { ((ValuePattern)Box.GetCurrentPattern(ValuePattern.Pattern)).SetValue(Typed); shown = Typed; }
            object tp;
            if (Box.TryGetCurrentPattern(TextPattern.Pattern, out tp))
            {
                var r = ((TextPattern)tp).DocumentRange;
                r.MoveEndpointByRange(TextPatternRangeEndpoint.End, r, TextPatternRangeEndpoint.Start); r.Move(TextUnit.Character, Caret); r.Select();
            }
        }
        catch { Box = null; Original = shown ?? ""; Fit(); Invalidate(); }
    }
    public void Restore() { if (Box != null && shown != (Original ?? "")) { Typed = Original ?? ""; Sync(); } }
    public void ToggleShift()
    {
        if (Sym) Sym = false;
        bool quick = (DateTime.Now - shiftAt).TotalMilliseconds < 400;   // a second tap right away locks caps
        Shift = Shift == 0 ? 1 : Shift == 1 && quick ? 2 : 0;
        shiftAt = DateTime.Now; Invalidate();
    }
    public void ToggleSymbols() { Sym = !Sym; Shift = 0; Invalidate(); }
    public Keyboard()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; DoubleBuffered = true;
        Text = "Console keyboard";   // the NuvioDeck keyboard fix looks for this window
        BackColor = Color.FromArgb(24, 24, 24); StartPosition = FormStartPosition.Manual;
        Width = Screen.PrimaryScreen.Bounds.Width * 55 / 100; pad = Width / 80f; kh = (Width * 0.34f - pad * 7) / 6; Fit();
    }
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80 | 0x8; return p; } }   // tool window, topmost
    public bool OpenAsked;   // NuvioDeck's search box asked for a keyboard (files\nuviodeck\keyboard.cs)
    protected override void WndProc(ref Message m) { if (m.Msg == 0x8001) OpenAsked = true; base.WndProc(ref m); }
    public void Insert(string t) { Typed = Typed.Insert(Caret, t); Caret += t.Length; if (Shift == 1) Shift = 0; Invalidate(); }
    public void Delete() { if (Caret > 0) { Typed = Typed.Remove(--Caret, 1); Invalidate(); } }
    public void MoveCaret(int d) { Caret = Math.Max(0, Math.Min(Typed.Length, Caret + d)); Invalidate(); }
    public int Cols(int row) { return row < Rows.Length ? Rows[row].Length : Specials.Length; }
    public void Step(int dr, int dc)
    {
        int n = Rows.Length + 1;
        if (dr != 0)   // the key in the next row under the middle of this one
        {
            float mid = (Span(Row, Col)[0] + Span(Row, Col)[1]) / 2; Row = (Row + dr + n) % n;
            for (Col = 0; Col < Cols(Row) - 1 && Span(Row, Col)[1] < mid; Col++) { }
        }
        Col = (Col + dc + Cols(Row)) % Cols(Row); Invalidate();
    }
    float W(int row, int col) { return row < Rows.Length ? 1 : Widths[col]; }
    float[] Span(int row, int col)   // a key's left and right edge, as parts of the row's width
    {
        float total = 0, left = 0;
        for (int c = 0; c < Cols(row); c++) { if (c < col) left += W(row, c); total += W(row, c); }
        return new[] { left / total, (left + W(row, col)) / total };
    }
    public string Current { get { return Row < Rows.Length ? Rows[Row][Col].ToString() : Specials[Col]; } }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var f = new Font("Segoe UI", kh * 0.38f, GraphicsUnit.Pixel)) using (var tiny = new Font("Segoe UI Semibold", kh * 0.27f, GraphicsUnit.Pixel))
        {
            if (Box == null)   // what has been typed, with the cursor
            {
                using (var box = new SolidBrush(Color.FromArgb(40, 40, 40))) g.FillRectangle(box, pad, pad, Width - 2 * pad, kh);
                var before = g.MeasureString(Typed.Substring(0, Caret) + ".", f).Width - g.MeasureString(".", f).Width;
                g.DrawString(Typed, f, Brushes.White, pad * 2, pad + (kh - f.Height) / 2);
                using (var caret = new Pen(Color.FromArgb(30, 215, 96), kh / 24)) g.DrawLine(caret, pad * 2 + before + 2, pad + kh * 0.2f, pad * 2 + before + 2, pad + kh * 0.8f);
                g.TranslateTransform(0, kh + pad);
            }
            for (int r = 0; r <= Rows.Length; r++)
                for (int c = 0; c < Cols(r); c++)
                {
                    float room = Width - pad * (Cols(r) + 1), x = pad + c * pad + Span(r, c)[0] * room, kw = (Span(r, c)[1] - Span(r, c)[0]) * room, y = pad + r * (kh + pad);
                    bool on = r == Row && c == Col, lit = r == Rows.Length && (c == 0 && Shift > 0 || c == 1 && Sym);   // shift / symbols in use
                    using (var b = new SolidBrush(on ? Color.FromArgb(30, 215, 96) : lit ? Color.FromArgb(70, 110, 85) : Color.FromArgb(48, 48, 48))) g.FillRectangle(b, x, y, kw, kh);
                    if (r < Rows.Length) { var t = Rows[r][c].ToString(); var sz = g.MeasureString(t, f); g.DrawString(t, f, on ? Brushes.Black : Brushes.White, x + (kw - sz.Width) / 2, y + (kh - sz.Height) / 2); continue; }
                    var label = Specials[c] == "&123" && Sym ? "abc" : Specials[c] == "shift" && Shift == 2 ? "CAPS" : Specials[c];
                    float w = KeyLabel(g, label, Buttons[c], f, tiny, kh, 0, 0, false);
                    KeyLabel(g, label, Buttons[c], f, tiny, kh, x + (kw - w) / 2, y, true, on);
                }
        }
    }
    // A key's word with its button beside it; returns the width, and draws only when asked
    static float KeyLabel(Graphics g, string text, string button, Font f, Font tiny, float kh, float x, float y, bool draw, bool on = false)
    {
        float bh = kh * 0.5f, gap = button == null ? 0 : bh * 0.3f, tw = g.MeasureString(text, f).Width, end = x + tw + gap;
        if (button != null) end = Pad.Badge(g, button, end, y + kh / 2, bh, tiny, !draw);
        if (draw) g.DrawString(text, f, on ? Brushes.Black : Brushes.White, x, y + (kh - f.Height) / 2);
        return end - x;
    }
}


// Spotify's buttons (JoyXoff's Spotify profile, files\joyxoff\spotify.txt): a see-through card in the corner that shows
// when Spotify comes to the front; Start hides it or brings it back.
// A click-through, see-through window that never takes focus; subclasses draw it with per-pixel alpha.
abstract class Overlay : Form
{
    protected Overlay() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80000 | 0x80 | 0x8 | 0x20; return p; } }   // no activate, layered, tool window, topmost, click-through
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr w, IntPtr dst, ref Point at, ref Size size, IntPtr src, ref Point from, int key, ref BLEND b, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr w);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr w, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    protected abstract void Draw(Graphics g);
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (Visible) Redraw(); }
    public void Redraw()
    {
        using (var bmp = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp)) { g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; Draw(g); }
            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), hbm = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(mem, hbm);
            var size = new Size(Width, Height); var at = Location; var zero = Point.Empty; var b = new BLEND { Alpha = 255, Format = 1 };
            UpdateLayeredWindow(Handle, screen, ref at, ref size, mem, ref zero, 0, ref b, 2);
            SelectObject(mem, old); DeleteObject(hbm); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
        }
    }
}

class Card : Overlay
{
    static readonly string[,] Rows = {
        { "A", "Click" }, { "B", "Back" }, { "X", "Play / pause" }, { "Y", "Search (or View)" }, { "LS", "Move pointer" }, { "RS", "Scroll" },
        { "LB RB", "Previous / next" }, { "LT RT", "Volume" }, { "Start", "Hide this" } };
    public Card()
    {
        var sc = Screen.PrimaryScreen.Bounds; Width = sc.Width * 21 / 100; Height = Width * 92 / 100;
        Location = new Point(sc.Right - Width - sc.Width / 40, sc.Bottom - Height - sc.Height / 7);
    }
    protected override void Draw(Graphics g)
    {
        using (var path = Pad.Round(new RectangleF(0, 0, Width - 1, Height - 1), Width / 16f)) using (var bg = new SolidBrush(Color.FromArgb(195, 12, 12, 12))) g.FillPath(bg, path);
        float pad = Width / 16f, head = Height * 0.11f, lh = (Height - pad * 2 - head) / Rows.GetLength(0), h = lh * 0.86f;
        using (var border = new Pen(Color.FromArgb(110, 90, 90, 90), Width / 300f)) using (var path = Pad.Round(new RectangleF(1, 1, Width - 3, Height - 3), Width / 16f)) g.DrawPath(border, path);
        using (var title = new Font("Segoe UI Semibold", head * 0.62f, GraphicsUnit.Pixel)) using (var green = new SolidBrush(Color.FromArgb(30, 215, 96)))
            g.DrawString("Controller", title, green, pad, pad * 0.6f);
        using (var f = new Font("Segoe UI", h * 0.74f, GraphicsUnit.Pixel)) using (var small = new Font("Segoe UI Semibold", h * 0.5f, GraphicsUnit.Pixel))
        using (var grey = new SolidBrush(Color.FromArgb(225, 225, 225)))
            for (int i = 0; i < Rows.GetLength(0); i++)
            {
                float cy = pad + head + i * lh + lh / 2;
                Pad.Badge(g, Rows[i, 0], pad, cy, h, small);
                var sz = g.MeasureString(Rows[i, 1].Replace("View", Pad.Label("View")), f);
                g.DrawString(Rows[i, 1].Replace("View", Pad.Label("View")), f, grey, pad + Width * 0.3f, cy - sz.Height / 2);
            }
    }
}

// Button names and icons: PlayStation shapes and names with --playstation, otherwise the Xbox letters.
// Each connected pad's battery, read from DS4Windows' DSU server (the cemuhook protocol, local only, port 26760).
static class Batteries
{
    // DSU battery codes: 1 dying, 2 low, 3 medium, 4 high, 5 full, 0xEE charging, 0xEF charged
    public static readonly Dictionary<int, byte> Levels = new Dictionary<int, byte>();
    static UdpClient udp; static uint[] crcTable; static DateTime asked; static readonly HashSet<int> answered = new HashSet<int>();
    static uint Crc(byte[] b)
    {
        if (crcTable == null) { crcTable = new uint[256]; for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; crcTable[n] = c; } }
        uint r = 0xFFFFFFFF; foreach (byte x in b) r = crcTable[(r ^ x) & 0xFF] ^ (r >> 8); return ~r;
    }
    public static void Ask()
    {
        try
        {
            if (udp == null) { udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)); udp.Connect(IPAddress.Loopback, 26760); }
            var p = new byte[28]; Encoding.ASCII.GetBytes("DSUC").CopyTo(p, 0);
            BitConverter.GetBytes((ushort)1001).CopyTo(p, 4); BitConverter.GetBytes((ushort)12).CopyTo(p, 6);
            BitConverter.GetBytes(0x100001).CopyTo(p, 16); BitConverter.GetBytes(4).CopyTo(p, 20); p[24] = 0; p[25] = 1; p[26] = 2; p[27] = 3;   // controller info for slots 0-3
            BitConverter.GetBytes(Crc(p)).CopyTo(p, 8);
            asked = DateTime.Now; answered.Clear(); udp.Send(p, p.Length);
        }
        catch { }
    }
    // Reads whatever answers arrived; true when something changed
    public static bool Read()
    {
        bool changed = false;
        try
        {
            var from = new IPEndPoint(IPAddress.Any, 0);
            while (udp != null && udp.Available > 0)
            {
                var r = udp.Receive(ref from);
                if (r.Length < 31 || Encoding.ASCII.GetString(r, 0, 4) != "DSUS" || BitConverter.ToInt32(r, 16) != 0x100001) continue;
                if (r[21] == 2) { byte old; if (!Levels.TryGetValue(r[20], out old) || old != r[30]) changed = true; Levels[r[20]] = r[30]; answered.Add(r[20]); }   // slot connected
            }
        }
        catch { }
        if ((DateTime.Now - asked).TotalSeconds > 1)   // pads that didn't answer the last ask are gone
            foreach (var slot in Levels.Keys.Where(k => !answered.Contains(k)).ToList()) { Levels.Remove(slot); changed = true; }
        return changed;
    }
}

// Top-right badge with each pad's battery, shown while Playnite is in front.
class BatteryBadge : Overlay
{
    public BatteryBadge() { var sc = Screen.PrimaryScreen.Bounds; Width = sc.Width * 14 / 100; Height = sc.Height * 6 / 100; Location = new Point(sc.Right - Width - sc.Width / 40, sc.Top + sc.Height / 30); }
    protected override void Draw(Graphics g)
    {
        float h = Height, cell = h * 2.3f, x = Width - cell * Batteries.Levels.Count;
        foreach (var kv in Batteries.Levels.OrderBy(k => k.Key))
        {
            byte v = kv.Value; bool charging = v >= 0xEE; int bars = charging ? 4 : Math.Max(0, Math.Min(4, v - 1));
            Color c = charging ? Color.FromArgb(110, 220, 140) : bars <= 1 ? Color.FromArgb(255, 95, 80) : Color.FromArgb(235, 235, 235);
            using (var path = Pad.Round(new RectangleF(x, 0, cell - h * 0.2f, h - 1), h * 0.3f)) using (var bg = new SolidBrush(Color.FromArgb(185, 12, 12, 12))) g.FillPath(bg, path);
            // a battery: outline, nub, and up to four bars
            float bx = x + h * 0.35f, by = h * 0.3f, bw = cell - h * 1.0f, bh = h * 0.4f;
            using (var pen = new Pen(c, h * 0.06f)) g.DrawRectangle(pen, bx, by, bw, bh);
            using (var br = new SolidBrush(c))
            {
                g.FillRectangle(br, bx + bw, by + bh * 0.3f, h * 0.07f, bh * 0.4f);
                float gap = h * 0.05f, seg = (bw - gap * 5) / 4;
                for (int i = 0; i < bars; i++) g.FillRectangle(br, bx + gap + i * (seg + gap), by + gap, seg, bh - gap * 2);
            }
            x += cell;
        }
    }
}

static class Pad
{
    public static bool PlayStation;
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
    public static System.Drawing.Drawing2D.GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new System.Drawing.Drawing2D.GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }
    public static float Badge(Graphics g, string k, float x, float cy, float h, Font f, bool measure = false)
    {
        if (k.Length == 1)   // face button
        {
            if (measure) return x + h;
            var c = Face(k); var r = new RectangleF(x, cy - h / 2, h, h);
            using (var b = new SolidBrush(Color.FromArgb(210, 22, 22, 22))) g.FillEllipse(b, r);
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
            if (!measure) using (var path = Round(new RectangleF(x, cy - h / 2, w, h), h / 2)) using (var b = new SolidBrush(Color.FromArgb(210, 22, 22, 22))) g.FillPath(b, path);
            if (!measure) g.DrawString(t, f, Brushes.WhiteSmoke, x + (w - sz.Width) / 2, cy - sz.Height / 2);
            x += w + h * 0.2f;
        }
        return x - h * 0.2f;
    }
}

public static class ConsolePad
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, uint thread);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);

    // Apps that swallow Alt+F4 (VacuumTube's TV interface takes every key) but close when asked:
    // the controller's close button (Alt+F4) still closes them.
    static readonly string[] IgnoreAltF4 = { "VacuumTube" };
    static HookProc altF4Hook;   // kept referenced so it isn't garbage collected
    static IntPtr OnKey(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0 && (int)w == 0x104 && Marshal.ReadInt32(l) == 0x73)   // WM_SYSKEYDOWN F4, i.e. Alt+F4
        {
            IntPtr front = GetForegroundWindow(); uint pid; GetWindowThreadProcessId(front, out pid);
            try { if (Array.IndexOf(IgnoreAltF4, Process.GetProcessById((int)pid).ProcessName) >= 0) PostMessage(front, 0x10, IntPtr.Zero, IntPtr.Zero); } catch { }
        }
        return CallNextHookEx(IntPtr.Zero, code, w, l);
    }

    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public MOUSEINPUT mi; [FieldOffset(8)] public KEYBDINPUT ki; }

    const ushort UP = 0x1, DOWN = 0x2, LEFT = 0x4, RIGHT = 0x8, START = 0x10, BACK = 0x20, L3 = 0x40, LB = 0x100, RB = 0x200, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;
    const ushort LT = 0x400, RT = 0x800;   // triggers, as spare bits (XInputGetState leaves these two unused)
    const ushort VK_CTRL = 0x11;
    static readonly int Size = Marshal.SizeOf(typeof(INPUT));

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
    // Windows doesn't count the pad as activity, so apps that read it themselves (games, Playnite) would get the
    // screensaver and sleep mid-use. A lone F24 key-up counts as input and nothing reacts to it.
    static void StillHere() { SendInput(1, new[] { Key(0x87, true) }, Size); }
    static bool Pushed(short stick) { return Math.Abs((int)stick) > 8000; }
    static void Mouse(uint flags) { SendInput(1, new[] { new INPUT { type = 0, mi = new MOUSEINPUT { flags = flags } } }, Size); }
    // The app's focused box, when UI Automation can write to it (one line, not read-only)
    static AutomationElement LiveBox(out string text)
    {
        text = null;
        try
        {
            var e = AutomationElement.FocusedElement; object p;
            var type = e == null ? null : e.Current.ControlType;
            if ((type == ControlType.Edit || type == ControlType.ComboBox) && e.TryGetCurrentPattern(ValuePattern.Pattern, out p) && !((ValuePattern)p).Current.IsReadOnly)
            {
                text = ((ValuePattern)p).Current.Value ?? "";
                if (text.Length <= 500 && text.IndexOf('\n') < 0) return e;
            }
        }
        catch { }
        return null;
    }
    static void Open(Keyboard kb) { string t; var box = LiveBox(out t); kb.Reset(box != null ? t : Grab(), box); }
    // The text already in the app's box (select all, copy; the clipboard is put back), or null when there's no
    // one-line box: then the selection is dropped so typing doesn't replace a whole page or note.
    static string Grab()
    {
        string saved = null, got = null;
        try { if (Clipboard.ContainsText()) saved = Clipboard.GetText(); Clipboard.Clear(); } catch { }
        Press(0x41, VK_CTRL); Press(0x43, VK_CTRL); Thread.Sleep(150);
        try { if (Clipboard.ContainsText()) { var t = Clipboard.GetText(); if (t.Length <= 500 && t.IndexOf('\n') < 0) got = t; } } catch { }
        if (got == null) Press(0x27);   // Right: collapse the selection
        try { if (saved != null) Clipboard.SetText(saved); else Clipboard.Clear(); } catch { }
        return got;
    }
    // Writes the keyboard's text into the app's box, replacing what was there when it could be read
    static void Put(Keyboard kb)
    {
        string text = kb.Typed, was = kb.Original;
        if (text == (was ?? "")) return;
        if (was != null) { Press(0x41, VK_CTRL); if (text.Length == 0) Press(0x2E); }
        foreach (var ch in text) Type(ch);
    }
    // Spotify's search box sits at the top centre of its window; its keyboard shortcut changes between versions
    static void ClickSearch(IntPtr w)
    {
        RECT r; if (!GetWindowRect(w, out r)) return;
        SetCursorPos((r.Left + r.Right) / 2, r.Top + (int)(32 * GetDpiForWindow(w) / 96.0));
        Mouse(0x2); Mouse(0x4); Thread.Sleep(150); Press(0x41, VK_CTRL);   // and select what's already in it
    }
    static bool InFront(string app)
    {
        IntPtr w = GetForegroundWindow(); uint pid; GetWindowThreadProcessId(w, out pid);
        if (IsIconic(w)) return false;   // a minimized window can still count as the one in front
        try { return Process.GetProcessById((int)pid).ProcessName.Equals(app, StringComparison.OrdinalIgnoreCase); } catch { return false; }
    }
    // Windows only lets the app in front hand over focus; joining its input queue for a moment makes this process count.
    static void Front(IntPtr h)
    {
        uint pid, them = GetWindowThreadProcessId(GetForegroundWindow(), out pid), me = GetCurrentThreadId();
        AttachThreadInput(me, them, true); SetForegroundWindow(h); AttachThreadInput(me, them, false);
    }

    [STAThread]
    public static void Main(string[] args)
    {
        SetProcessDPIAware(); Pad.PlayStation = Array.IndexOf(args, "--playstation") >= 0;
        bool spotifyCard = Array.IndexOf(args, "--spotify") >= 0, wantCard = false, spotify = false;
        var kb = new Keyboard(); kb.Handle.ToInt64();   // create its window now: keyboard.cs finds it by title while it is hidden
        var card = new Card(); card.CreateControl(); var badge = new BatteryBadge(); badge.CreateControl(); bool playnite = false; DateTime nextAsk = DateTime.MinValue, badgeUntil = DateTime.MinValue;
        altF4Hook = OnKey; SetWindowsHookEx(13, altF4Hook, GetModuleHandle(null), 0);   // WH_KEYBOARD_LL
        IntPtr target = IntPtr.Zero; ushort last = 0, held = 0; DateTime repeat = DateTime.MaxValue, nextPoke = DateTime.MinValue; int frame = 0;
        DateTime closed = DateTime.MinValue;
        Action close = () => { Press(0x12); SetForegroundWindow(target); kb.Hide(); closed = DateTime.Now; };   // an Alt tap lets us hand focus back
        while (true)
        {
            Thread.Sleep(16); Application.DoEvents();
            if (frame++ % 30 == 0)
            {
                if (kb.Visible && GetForegroundWindow() != kb.Handle) kb.Hide();   // another app came to the front
                bool was = spotify; spotify = spotifyCard && InFront("Spotify");
                if (spotify && !was) wantCard = true;
                bool wasPlaynite = playnite; playnite = InFront("Playnite.FullscreenApp");
                if (DateTime.Now >= nextAsk || playnite && !wasPlaynite) { Batteries.Ask(); nextAsk = DateTime.Now.AddSeconds(30); }   // and on coming back to Playnite
                if (playnite && !wasPlaynite) badgeUntil = DateTime.Now.AddSeconds(6);
            }
            // A window over Playnite stops Windows from showing it at full speed, so the badge only flashes up for a few seconds
            // (coming back to Playnite, a level changing) and stays only while a pad is low.
            bool newLevels = Batteries.Read();
            if (newLevels) badgeUntil = DateTime.Now.AddSeconds(6);
            bool low = Batteries.Levels.Values.Any(v => v <= 2), showBadge = playnite && !kb.Visible && Batteries.Levels.Count > 0 && (low || DateTime.Now < badgeUntil);
            if (showBadge != badge.Visible) { if (showBadge) badge.Show(); else badge.Hide(); } else if (newLevels && showBadge) badge.Redraw();
            bool show = spotify && wantCard && !kb.Visible;
            if (show != card.Visible) { if (show) card.Show(); else card.Hide(); }
            XSTATE s; ushort b = 0; short lx = 0, ly = 0; bool used = false;
            for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0)   // any connected pad
            {
                b |= s.Pad.Buttons; if (s.Pad.LT > 100) b |= LT; if (s.Pad.RT > 100) b |= RT;
                if (Math.Abs((int)s.Pad.LX) > Math.Abs((int)lx)) lx = s.Pad.LX; if (Math.Abs((int)s.Pad.LY) > Math.Abs((int)ly)) ly = s.Pad.LY;
                used |= s.Pad.Buttons != 0 || s.Pad.LT > 30 || s.Pad.RT > 30 || Pushed(s.Pad.LX) || Pushed(s.Pad.LY) || Pushed(s.Pad.RX) || Pushed(s.Pad.RY);
            }
            if (used && DateTime.Now >= nextPoke) { StillHere(); nextPoke = DateTime.Now.AddSeconds(30); }
            ushort down = (ushort)(b & ~last); last = b;
            if (!kb.Visible)
            {
                // NuvioDeck asks again when its box gets focus back from the keyboard: not straight after closing
                bool open = (down & START) != 0 && (b & L3) != 0 || kb.OpenAsked && (DateTime.Now - closed).TotalSeconds > 2; kb.OpenAsked = false;
                if (spotify && (b & L3) == 0)
                {
                    if ((down & START) != 0) wantCard = !wantCard;
                    if ((down & (Y | BACK)) != 0) { ClickSearch(GetForegroundWindow()); open = true; }
                }
                if (open) { target = GetForegroundWindow(); Open(kb); held = 0; kb.Show(); Front(kb.Handle); spotify = false; }
                continue;
            }
            ushort dir = (ushort)(b & (UP | DOWN | LEFT | RIGHT));
            if (ly > 16000) dir |= UP; if (ly < -16000) dir |= DOWN; if (lx < -16000) dir |= LEFT; if (lx > 16000) dir |= RIGHT;
            bool fire = false;
            if (dir != held) { held = dir; repeat = DateTime.Now.AddMilliseconds(350); fire = dir != 0; }
            else if (dir != 0 && DateTime.Now >= repeat) { repeat = DateTime.Now.AddMilliseconds(90); fire = true; }
            if (fire) kb.Step((dir & UP) != 0 ? -1 : (dir & DOWN) != 0 ? 1 : 0, (dir & LEFT) != 0 ? -1 : (dir & RIGHT) != 0 ? 1 : 0);
            bool enter = (down & START) != 0, done = (down & B) != 0, cancel = (down & BACK) != 0, tab = false;
            if ((down & A) != 0)
            {
                var k = kb.Current;
                if (k == "space") kb.Insert(" "); else if (k == "delete") kb.Delete(); else if (k == "\u2190") kb.MoveCaret(-1);
                else if (k == "\u2192") kb.MoveCaret(1); else if (k == "enter") enter = true; else if (k == "done") done = true; else if (k == "cancel") cancel = true; else if (k == "shift") kb.ToggleShift();
                else if (k == "&123") kb.ToggleSymbols(); else if (k == "tab") tab = true;
                else if (k == "paste") { if (Clipboard.ContainsText()) kb.Insert(Clipboard.GetText().Replace("\r", "").Replace("\n", " ")); }
                else kb.Insert(k);
            }
            if ((down & X) != 0) kb.Delete();
            if ((down & Y) != 0) kb.Insert(" ");
            if ((down & LB) != 0) kb.MoveCaret(-1); if ((down & RB) != 0) kb.MoveCaret(1);
            if ((down & LT) != 0) kb.ToggleShift(); if ((down & RT) != 0) kb.ToggleSymbols();
            kb.Sync();
            if (cancel) { kb.Restore(); close(); }
            else if (done || enter) { close(); Thread.Sleep(200); if (kb.Box == null) Put(kb); if (enter) Press(0x0D); }
            else if (tab)   // fill this box, move to the app's next one, and stay open for it
            {
                Press(0x12); SetForegroundWindow(target); Thread.Sleep(200);
                if (kb.Box == null) Put(kb); Press(0x09); Thread.Sleep(150);
                Open(kb); Front(kb.Handle);
            }
        }
    }
}
