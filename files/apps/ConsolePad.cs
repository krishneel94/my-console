using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

// On-screen keyboard for the controller, in any app: L3+Start opens it over the app in front (Start alone in a browser) (JoyXoff's own keyboard
// stays on L3+X, for the sign-in screen and admin prompts this one can't reach). It types into the app's own box like
// a real keyboard. The keyboard holds focus, so JoyXoff switches to its empty profile (files\joyxoff\console-keyboard.txt)
// and leaves the pad to it, and it hands focus back to the app for each key press.
// Each key on the bottom row shows the button that also does it (X backspace, Y space, LB/RB cursor, LT shift, twice
// for caps lock, RT symbols, R3 voice typing, B done, Start enter); A presses the key under the cursor.
// Voice typing uses Parakeet on the pad's mic (--voice), else Handy if it's installed, else Windows' own (Win+H); R3 again stops it.
// With --spotify it also shows Spotify's button card, and Y or View in Spotify opens the keyboard in its search box.
// PS (DS4Windows sends it as F24, a key nothing else uses, so Windows' own Guide handling stays out of it) shows the open apps: Left/Right (D-pad or
// stick) pick one, PS again or A switches, B cancels. Holding PS, picking and letting go also switches.
// With --listen it hears "hey console, ..." on the pad's mic: "show me the controls" shows what the buttons do in the app in
// front, "open <tile>" starts a Playnite tile, "close" closes the app in front.
class Keyboard : Form
{
    static readonly string[] Letters = { "1234567890", "qwertyuiop", "asdfghjkl'", "zxcvbnm,.-" };
    static readonly string[] Shifted = { "!@#$%^&*()", "QWERTYUIOP", "ASDFGHJKL\"", "ZXCVBNM<>_" };
    static readonly string[] Symbols = { "1234567890", "@#$%&*-+=/", "!?:;\"'()_\\", "~`^|<>[]{}" };
    // bottom row: each key shows the button that also does it, so there's no separate list of shortcuts
    static readonly string[] Specials = { "shift", "&123", "\u2190", "\u2192", "space", "backspace", "tab", "paste", "voice", "done", "enter" };
    static readonly string[] Buttons = { "LT", "RT", "LB", "RB", "Y", "X", null, null, "R3", "B", "Start" };
    static readonly float[] Widths = { 1.5f, 1.5f, 1.1f, 1.1f, 2.2f, 2.0f, 1, 1.1f, 1.7f, 1.5f, 1.9f };
    public int Row, Col, Shift;   // Shift: 0 off, 1 next letter, 2 caps lock
    public bool Sym;
    DateTime shiftAt;
    string[] Rows { get { return Sym ? Symbols : Shift > 0 ? Shifted : Letters; } }
    public void Reset() { Row = 1; Col = 0; Shift = 0; Sym = false; Invalidate(); }
    public void Typed() { if (Shift == 1) { Shift = 0; Invalidate(); } }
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
        Text = "Console keyboard";   // the JoyXoff profile looks for this window
        BackColor = Color.FromArgb(24, 24, 24); StartPosition = FormStartPosition.Manual;
        var sc = Screen.PrimaryScreen.Bounds; Width = sc.Width * 55 / 100; Height = Width * 28 / 100;
        Location = new Point(sc.X + (sc.Width - Width) / 2, sc.Bottom - Height - sc.Height / 20);
    }
    // at the bottom, or at the top when the text box (at height y) would be under it
    public void Place(int y)
    {
        var sc = Screen.PrimaryScreen.Bounds; int bottom = sc.Bottom - Height - sc.Height / 20;
        Top = y > bottom - sc.Height / 20 ? sc.Top + sc.Height / 20 : bottom;
    }
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80 | 0x8; return p; } }   // tool window, topmost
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
        float pad = Width / 80f, kh = (Height - pad * 6) / 5;
        using (var f = new Font("Segoe UI", kh * 0.38f, GraphicsUnit.Pixel)) using (var tiny = new Font("Segoe UI Semibold", kh * 0.27f, GraphicsUnit.Pixel))
        {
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
    static readonly Dictionary<int, DateTime> since = new Dictionary<int, DateTime>();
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
                if (r[21] != 2) { since.Remove(r[20]); continue; }   // slot not connected
                answered.Add(r[20]); if (!since.ContainsKey(r[20])) since[r[20]] = DateTime.Now;
                // DS4Windows answers 0% until the pad's first report: a "low" in its first seconds is not real
                if (r[30] <= 2 && (DateTime.Now - since[r[20]]).TotalSeconds < 10) continue;
                byte old; if (!Levels.TryGetValue(r[20], out old) || old != r[30]) changed = true; Levels[r[20]] = r[30];
            }
        }
        catch { }
        if ((DateTime.Now - asked).TotalSeconds > 1)   // pads that didn't answer the last ask are gone
            foreach (var slot in Levels.Keys.Where(k => !answered.Contains(k)).ToList()) { Levels.Remove(slot); changed = true; }
        return changed;
    }
}

// Top-left badge with each pad's battery, shown while Playnite is in front (Selene keeps its clock top right).
class BatteryBadge : Overlay
{
    public BatteryBadge() { var sc = Screen.PrimaryScreen.Bounds; Width = sc.Width * 14 / 100; Height = sc.Height * 6 / 100; Location = new Point(sc.Left + sc.Width / 40, sc.Top + sc.Height / 30); }
    protected override void Draw(Graphics g)
    {
        float h = Height, cell = h * 2.3f, x = 0;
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

// The app switcher: a row of cards for the open apps, newest first. It takes focus while it's up, so JoyXoff and the
// apps behind it leave the pad alone.
class Switcher : Overlay
{
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p, int flags, StringBuilder s, ref int n);
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle &= ~0x08000000; return p; } }   // unlike the other overlays, it can take focus
    public class App { public IntPtr Window; public string Title; public Bitmap Icon; public bool Top; }
    public List<App> Apps = new List<App>(); public int Sel;
    public Switcher() { var sc = Screen.PrimaryScreen.Bounds; Width = sc.Width * 84 / 100; Height = sc.Height * 30 / 100; Location = new Point(sc.Left + (sc.Width - Width) / 2, sc.Top + (sc.Height - Height) / 2); }
    // Top-level windows a person would switch to, in Windows' front-to-back order
    public void List(IntPtr front)
    {
        foreach (var a in Apps) if (a.Icon != null) a.Icon.Dispose();
        Apps.Clear(); uint me = (uint)Process.GetCurrentProcess().Id;
        EnumWindows((h, l) =>
        {
            int ex = GetWindowLong(h, -20), cloaked; uint pid; var t = new StringBuilder(256);
            if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero || (ex & 0x80) != 0 && (ex & 0x40000) == 0) return true;   // owned, or a tool window
            if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;   // hidden by Windows (other desktops, suspended apps)
            GetWindowText(h, t, 256); GetWindowThreadProcessId(h, out pid);
            if (t.Length == 0 || pid == me || t.ToString() == "Program Manager") return true;
            Bitmap icon = null; var path = new StringBuilder(1024); int n = path.Capacity; IntPtr p = OpenProcess(0x1000, false, pid);
            if (p != IntPtr.Zero) { if (QueryFullProcessImageName(p, 0, path, ref n)) try { using (var i = System.Drawing.Icon.ExtractAssociatedIcon(path.ToString())) icon = i.ToBitmap(); } catch { } CloseHandle(p); }
            Apps.Add(new App { Window = h, Title = t.ToString(), Icon = icon, Top = (ex & 0x8) != 0 });
            return true;
        }, IntPtr.Zero);
        // the app in front first, always-on-top windows (a remote-desktop panel, say) last, so a tap goes back to a real app
        var rest = Apps.Where(a => a.Window != front);
        Apps = Apps.Where(a => a.Window == front).Concat(rest.Where(a => !a.Top)).Concat(rest.Where(a => a.Top)).ToList();
        Sel = Apps.Count > 1 ? 1 : 0;   // the app before the one in front
    }
    public void Step(int d) { if (Apps.Count > 0) { Sel = (Sel + d + Apps.Count) % Apps.Count; if (Visible) Redraw(); } }
    protected override void Draw(Graphics g)
    {
        float h = Height, cw = h * 0.82f, gap = h * 0.08f; int shown = Math.Max(1, Math.Min(Apps.Count, (int)((Width + gap) / (cw + gap))));
        int first = Math.Max(0, Math.Min(Sel - shown / 2, Apps.Count - shown)); float x = (Width - shown * cw - (shown - 1) * gap) / 2;
        using (var f = new Font("Segoe UI", h * 0.065f, GraphicsUnit.Pixel)) using (var ink = new SolidBrush(Color.FromArgb(240, 240, 240)))
            for (int i = first; i < first + shown && i < Apps.Count; i++, x += cw + gap)
            {
                bool on = i == Sel; var r = new RectangleF(x, h * 0.08f, cw, h * 0.84f);
                using (var path = Pad.Round(r, h * 0.05f)) using (var bg = new SolidBrush(on ? Color.FromArgb(235, 58, 62, 70) : Color.FromArgb(215, 24, 26, 30))) g.FillPath(bg, path);
                if (on) using (var pen = new Pen(Color.FromArgb(240, 240, 240), h * 0.012f)) using (var path = Pad.Round(r, h * 0.05f)) g.DrawPath(pen, path);
                float iz = cw * 0.42f;
                if (Apps[i].Icon != null) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(Apps[i].Icon, x + (cw - iz) / 2, r.Y + h * 0.12f, iz, iz); }
                g.DrawString(Apps[i].Title, f, ink, new RectangleF(x + cw * 0.08f, r.Y + h * 0.12f + iz + h * 0.06f, cw * 0.84f, f.Height * 2.05f),   // two lines at most
                    new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit });
            }
    }
}

// Top-right notice when a pad connects or drops or its battery runs low, like a console's; it never takes focus.
class Toast : Overlay
{
    string title, detail, icon;
    public Toast() { var sc = Screen.PrimaryScreen.Bounds; Width = sc.Width * 21 / 100; Height = sc.Height * 8 / 100; Location = new Point(sc.Right - Width - sc.Width / 40, sc.Top + sc.Height / 30); }
    public void Say(string t, string d, string i = "\uE7FC") { title = t; detail = d; icon = i; if (Visible) Redraw(); else Show(); }   // a game controller, or another Segoe MDL2 glyph
    public void Detail(string d) { if (Visible && d != detail) { detail = d; Redraw(); } }
    protected override void Draw(Graphics g)
    {
        float h = Height, x = h * 0.95f;
        using (var path = Pad.Round(new RectangleF(0, 0, Width - 1, h - 1), h * 0.22f)) using (var bg = new SolidBrush(Color.FromArgb(215, 18, 18, 18))) g.FillPath(bg, path);
        using (var icon = new Font("Segoe MDL2 Assets", h * 0.4f, GraphicsUnit.Pixel)) using (var white = new SolidBrush(Color.FromArgb(240, 240, 240)))
        {
            var sz = g.MeasureString(this.icon, icon); g.DrawString(this.icon, icon, white, (x - sz.Width) / 2 + h * 0.06f, (h - sz.Height) / 2);
            using (var f = new Font("Segoe UI Semibold", h * 0.25f, GraphicsUnit.Pixel)) g.DrawString(title, f, white, x, detail == null ? h * 0.3f : h * 0.14f);
        }
        if (detail != null) using (var f = new Font("Segoe UI", h * 0.21f, GraphicsUnit.Pixel)) using (var grey = new SolidBrush(Color.FromArgb(170, 170, 170))) g.DrawString(detail, f, grey, x, h * 0.52f);
    }
    // DSU battery code in words
    public static string Charge(byte v) { return v == 0xEE ? "Charging" : v == 0xEF ? "Charged" : "Battery " + new[] { "empty", "almost empty", "low", "medium", "high", "full" }[Math.Min((int)v, 5)]; }
}

// The controls card: what the buttons do in the app in front, from controls.txt next to this program.
class Controls : Overlay
{
    class Section { public string[] Apps; public string Title; public List<string[]> Rows = new List<string[]>(); }
    readonly List<Section> sections = new List<Section>();
    readonly List<Section> shown = new List<Section>();
    float lh;
    public Controls()
    {
        Section s = null;
        try
        {
            foreach (var raw in File.ReadAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "controls.txt")))
            {
                var l = raw.Trim(); if (l.Length == 0 || l[0] == '#') continue;
                int end = l.IndexOf(']');
                if (l[0] == '[' && end > 0) { s = new Section { Apps = l.Substring(1, end - 1).Split(',').Select(a => a.Trim()).ToArray(), Title = l.Substring(end + 1).Trim() }; sections.Add(s); continue; }
                int bar = l.IndexOf('|'); if (s == null || bar < 0) continue;
                var k = l.Substring(0, bar).Trim();
                if (!Pad.PlayStation && (k == "Guide" || k == "Mute")) continue;   // the PlayStation pad's own
                s.Rows.Add(new[] { k, l.Substring(bar + 1).Trim() });
            }
        }
        catch { }
    }
    public bool Any { get { return sections.Count > 0; } }
    // picks the app's rows (and the ones for everywhere), then sizes and places the card
    public void For(string app)
    {
        shown.Clear();
        var own = sections.FirstOrDefault(x => x.Apps.Any(a => a.Equals(app, StringComparison.OrdinalIgnoreCase))) ?? sections.FirstOrDefault(x => x.Apps.Contains("?"));
        if (own != null) shown.Add(own);
        shown.AddRange(sections.Where(x => x.Apps.Contains("*")));
        var sc = Screen.PrimaryScreen.Bounds; lh = sc.Height * 0.045f; Width = sc.Width * 30 / 100;
        Height = (int)(lh * (shown.Sum(x => x.Rows.Count + 1) + 0.6f));
        Location = new Point(sc.Right - Width - sc.Width / 40, sc.Top + (sc.Height - Height) / 2);
    }
    protected override void Draw(Graphics g)
    {
        float r = Width / 30f, pad = lh * 0.6f, h = lh * 0.68f, y = lh * 0.3f;
        using (var path = Pad.Round(new RectangleF(0, 0, Width - 1, Height - 1), r)) using (var bg = new SolidBrush(Color.FromArgb(215, 12, 12, 12))) g.FillPath(bg, path);
        using (var border = new Pen(Color.FromArgb(110, 90, 90, 90), Width / 400f)) using (var path = Pad.Round(new RectangleF(1, 1, Width - 3, Height - 3), r)) g.DrawPath(border, path);
        using (var title = new Font("Segoe UI Semibold", lh * 0.5f, GraphicsUnit.Pixel)) using (var f = new Font("Segoe UI", h * 0.7f, GraphicsUnit.Pixel))
        using (var small = new Font("Segoe UI Semibold", h * 0.5f, GraphicsUnit.Pixel)) using (var green = new SolidBrush(Color.FromArgb(30, 215, 96))) using (var grey = new SolidBrush(Color.FromArgb(225, 225, 225)))
            foreach (var sec in shown)
            {
                g.DrawString(sec.Title, title, green, pad, y + (lh - title.Height) / 2); y += lh;
                foreach (var row in sec.Rows)
                {
                    Pad.Badge(g, row[0], pad, y + lh / 2, h, small);
                    g.DrawString(row[1], f, grey, pad + Width * 0.3f, y + (lh - f.Height) / 2); y += lh;
                }
            }
    }
}

// Parakeet (NVIDIA's offline speech to text, through sherpa-onnx's C API) in parakeet\ next to this program: it writes
// down what's said after "hey console" and what voice typing hears. The structs mirror sherpa-onnx 2.0.4's c-api.h.
static class Parakeet
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)] struct Transducer { public string Encoder, Decoder, Joiner; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)] struct One { public string Model; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)] struct Two { public string A, B; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)] struct Whisper { public string Encoder, Decoder, Language, Task; public int Tail, TokenTimes, SegmentTimes; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)] struct SenseVoice { public string Model, Language; public int Itn; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)] struct Moonshine { public string A, B, C, D, E; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)] struct Canary { public string Encoder, Decoder, Source, Target; public int Punctuation; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)] struct FunAsrNano { public string A, B, C, D, E, F; public int MaxNew; public float Temperature, TopP; public int Seed; public string Language; public int Itn; public string Hotwords; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)] struct Qwen3 { public string A, B, C, D; public int MaxTotal, MaxNew; public float Temperature, TopP; public int Seed; public string Hotwords; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)] struct Cohere { public string Encoder, Decoder, Language; public int Punctuation, Itn; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)] struct Model
    {
        public Transducer Transducer; public One Paraformer, NemoCtc; public Whisper Whisper; public One Tdnn;
        public string Tokens; public int Threads, Debug; public string Provider, ModelType, ModelingUnit, BpeVocab, TeleSpeech;
        public SenseVoice SenseVoice; public Moonshine Moonshine; public Two FireRed; public One Dolphin, ZipformerCtc; public Canary Canary;
        public One Wenet, Omnilingual, MedAsr; public FunAsrNano FunAsrNano; public One FireRedCtc; public Qwen3 Qwen3; public Cohere Cohere; public One W2vBert, Kaldi;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)] struct Config
    {
        public int Rate, Dim; public Model Model; public string LmModel; public float LmScale;
        public string Decoding; public int MaxActivePaths; public string Hotwords; public float HotwordsScore; public string RuleFsts, RuleFars; public float BlankPenalty;
        public string HrDict, HrLexicon, HrRuleFsts; public string FstGraph; public int FstMaxActive;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string path);
    [DllImport("sherpa-onnx-c-api.dll")] static extern IntPtr SherpaOnnxCreateOfflineRecognizer(ref Config c);
    [DllImport("sherpa-onnx-c-api.dll")] static extern IntPtr SherpaOnnxCreateOfflineStream(IntPtr r);
    [DllImport("sherpa-onnx-c-api.dll")] static extern void SherpaOnnxAcceptWaveformOffline(IntPtr s, int rate, float[] samples, int n);
    [DllImport("sherpa-onnx-c-api.dll")] static extern void SherpaOnnxDecodeOfflineStream(IntPtr r, IntPtr s);
    [DllImport("sherpa-onnx-c-api.dll")] static extern IntPtr SherpaOnnxGetOfflineStreamResultAsJson(IntPtr s);
    [DllImport("sherpa-onnx-c-api.dll")] static extern void SherpaOnnxDestroyOfflineStreamResultJson(IntPtr j);
    [DllImport("sherpa-onnx-c-api.dll")] static extern void SherpaOnnxDestroyOfflineStream(IntPtr s);
    static IntPtr rec;
    public static bool Ready { get { return rec != IntPtr.Zero; } }
    public static bool Load()
    {
        if (rec != IntPtr.Zero) return true;
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "parakeet"), m = Path.Combine(dir, "model") + "\\";
        if (!File.Exists(Path.Combine(dir, "sherpa-onnx-c-api.dll")) || !File.Exists(m + "tokens.txt")) return false;
        try
        {
            LoadLibrary(Path.Combine(dir, "onnxruntime.dll")); LoadLibrary(Path.Combine(dir, "sherpa-onnx-c-api.dll"));   // by full path: Vosk owns SetDllDirectory
            var c = new Config { Rate = 16000, Dim = 80, Decoding = "greedy_search", MaxActivePaths = 4 };
            c.Model.Transducer = new Transducer { Encoder = m + "encoder.int8.onnx", Decoder = m + "decoder.int8.onnx", Joiner = m + "joiner.int8.onnx" };
            c.Model.Tokens = m + "tokens.txt"; c.Model.Threads = 2; c.Model.Provider = "cpu"; c.Model.ModelType = "nemo_transducer";
            rec = SherpaOnnxCreateOfflineRecognizer(ref c);
        }
        catch { rec = IntPtr.Zero; }
        return Ready;
    }
    // 16 kHz 16-bit mono sound in, the words out ("" if none)
    public static string Text(byte[] pcm)
    {
        if (!Ready || pcm.Length < 3200) return "";
        var f = new float[pcm.Length / 2]; for (int i = 0; i < f.Length; i++) f[i] = BitConverter.ToInt16(pcm, i * 2) / 32768f;
        IntPtr st = SherpaOnnxCreateOfflineStream(rec);
        try
        {
            SherpaOnnxAcceptWaveformOffline(st, 16000, f, f.Length); SherpaOnnxDecodeOfflineStream(rec, st);
            IntPtr j = SherpaOnnxGetOfflineStreamResultAsJson(st);
            try
            {
                var r = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Marshal.PtrToStringAnsi(j));
                object t; return r.TryGetValue("text", out t) ? ("" + t).Trim() : "";
            }
            finally { SherpaOnnxDestroyOfflineStreamResultJson(j); }
        }
        finally { SherpaOnnxDestroyOfflineStream(st); }
    }
}

// The pad's mic: "hey console, ..." (Vosk hears the wake word, Parakeet the rest; Intent works out the command, so
// other wordings work too) and voice typing (Parakeet), both offline.
static class Listener
{
    public static volatile string Heard;   // the command heard ("controls", "hide", "close" or "open\t<tile>"), for the main loop
    public static volatile string Typed;   // what voice typing heard, for the main loop to type
    public static volatile bool Dictating, Woken;   // voice typing records; "console" was just heard (a "Listening" card)
    static volatile bool stop, always;   // always: listen for "hey console" (the mic stays on), else only while voice typing
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool SetDllDirectory(string path);
    [DllImport("libvosk.dll")] static extern void vosk_set_log_level(int level);
    [DllImport("libvosk.dll", CharSet = CharSet.Ansi)] static extern IntPtr vosk_model_new(string path);
    [DllImport("libvosk.dll")] static extern IntPtr vosk_recognizer_new(IntPtr model, float rate);
    [DllImport("libvosk.dll")] static extern int vosk_recognizer_accept_waveform(IntPtr r, byte[] data, int length);
    [DllImport("libvosk.dll")] static extern IntPtr vosk_recognizer_result(IntPtr r);
    [DllImport("libvosk.dll", CharSet = CharSet.Ansi)] static extern IntPtr vosk_recognizer_new_grm(IntPtr model, float rate, string grammar);
    [DllImport("libvosk.dll")] static extern IntPtr vosk_recognizer_partial_result(IntPtr r);
    [DllImport("libvosk.dll")] static extern void vosk_recognizer_reset(IntPtr r);
    // Vosk only listens for "console" (a recognizer that knows nothing else hears it far better than one that writes
    // down everything: "council", "he's also"); Parakeet then writes down the whole phrase. Without Parakeet, Vosk's
    // free-form recognizer (rec) does that, less well.
    static IntPtr rec, wake;
    static bool LoadVosk()
    {
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "vosk");
        if (!File.Exists(Path.Combine(dir, "libvosk.dll"))) return false;
        try
        {
            SetDllDirectory(dir); vosk_set_log_level(-1); IntPtr model = vosk_model_new(Path.Combine(dir, "model"));
            if (model != IntPtr.Zero) { wake = vosk_recognizer_new_grm(model, 16000f, "[\"hey console\", \"console\", \"[unk]\"]"); if (!Parakeet.Ready) rec = vosk_recognizer_new(model, 16000f); }
        }
        catch { }
        return wake != IntPtr.Zero;
    }
    // Feeds 16 kHz mono sound to the wake recognizer: whether "console" is in what it has so far. Where in the sentence
    // it can't tell ("I think the console..."): Parakeet's transcript decides that.
    static bool Wake(byte[] b, int n)
    {
        bool end = vosk_recognizer_accept_waveform(wake, b, n) != 0;
        return Marshal.PtrToStringAnsi(end ? vosk_recognizer_result(wake) : vosk_recognizer_partial_result(wake)).Contains("console");
    }
    // Loudness of 100 ms of sound, for telling when someone stops talking
    static double Level(byte[] b) { double sum = 0; for (int i = 0; i + 1 < b.Length; i += 2) { int v = BitConverter.ToInt16(b, i); sum += v * (double)v; } return Math.Sqrt(sum / (b.Length / 2)); }
    static string Free(byte[] b, int n)   // Vosk's own transcript when a phrase ends, else null
    {
        if (vosk_recognizer_accept_waveform(rec, b, n) == 0) return null;
        var m = System.Text.RegularExpressions.Regex.Match(Marshal.PtrToStringAnsi(vosk_recognizer_result(rec)), "\"text\"\\s*:\\s*\"([^\"]*)\"");
        return m.Success && m.Groups[1].Value.Length > 0 ? m.Groups[1].Value : null;
    }
    // Voice typing: R3 starts it, R3 again (or a minute) stops it and the words come back in Typed
    public static bool CanDictate { get { return Parakeet.Ready; } }
    public static void Dictate(bool on) { if (on) { stop = false; Dictating = true; } else stop = true; }
    public static string Words(string t) { return System.Text.RegularExpressions.Regex.Replace(t.ToLowerInvariant(), "[^a-z0-9' ]", " "); }   // Parakeet adds capitals and punctuation
    public static bool Start(string mic, bool listen)
    {
        Parakeet.Load(); always = listen && LoadVosk();
        if (!always && !Parakeet.Ready) return false;   // no speech files: no listening
        var pipe = new Pipe();
        new Thread(() => Capture(mic, pipe)) { IsBackground = true }.Start();
        new Thread(() => Hear(pipe)) { IsBackground = true }.Start();
        return true;
    }
    public static void Hear(Stream pipe)
    {
        var buf = new byte[3200]; var recent = new Queue<byte[]>(); MemoryStream said = null, typing = null; DateTime from = DateTime.MinValue; bool again = false;
        var levels = new Queue<double>(); int quiet = 0, loud = 0;   // the last 3 s of loudness; 100 ms chunks below / above the room's noise since the wake word
        while (true)
        {
            if (pipe.Read(buf, 0, buf.Length) < buf.Length) return;   // a test's sound ran out
            if (Dictating)
            {
                if (typing == null) { typing = new MemoryStream(); from = DateTime.Now; }
                typing.Write(buf, 0, buf.Length);
                if (stop || (DateTime.Now - from).TotalSeconds > 60) { Typed = Parakeet.Text(typing.ToArray()); typing = null; Dictating = false; }
                continue;
            }
            if (!always) continue;
            bool woke = Wake(buf, buf.Length); double level = Level(buf);
            levels.Enqueue(level); if (levels.Count > 30) levels.Dequeue(); double floor = levels.Min();   // the room (a TV, too): the quietest moment lately
            if (rec != IntPtr.Zero)   // no Parakeet: Vosk's transcript of the phrase
            {
                string text = Free(buf, buf.Length); if (woke) { from = DateTime.Now; Woken = true; }
                if (text != null) { string cmd = Intent.Parse(text, Tiles.Names(), (DateTime.Now - from).TotalSeconds < 8); if (cmd != null) Heard = cmd; Woken = false; }
                continue;
            }
            if (said == null)
            {
                recent.Enqueue((byte[])buf.Clone()); if (recent.Count > 30) recent.Dequeue();   // the last 3 s: "console" is heard after it's said
                if (!woke) continue;
                said = new MemoryStream(); foreach (var c in recent) said.Write(c, 0, c.Length); recent.Clear(); from = DateTime.Now; again = false; Woken = true; quiet = loud = 0;
                continue;
            }
            said.Write(buf, 0, buf.Length);
            if (level > floor * 2.5 + 200) { loud++; quiet = 0; } else quiet++;
            bool end = quiet >= 7 && loud > 0 || said.Length > 8 * 32000;   // 0.7 s of quiet after some talk, or 8 s
            if (!end) continue;
            string heard = Intent.Parse(Words(Parakeet.Text(said.ToArray())), Tiles.Names());
            if (heard == null && !again && said.Length < 6 * 32000) { again = true; quiet = loud = 0; continue; }   // "hey console", a pause, then the rest
            if (heard != null) Heard = heard;
            said = null; Woken = false; vosk_recognizer_reset(wake);   // or its "console" from this phrase starts the next
        }
    }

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

    // Records the mic whose name has `mic` in it, 16 kHz mono, into the pipe; waits while it's gone (the pad is off)
    static void Capture(string mic, Pipe pipe)
    {
        int hs = Marshal.SizeOf(typeof(WAVEHDR)), flags = (int)Marshal.OffsetOf(typeof(WAVEHDR), "Flags"); const int n = 4, size = 3200;   // 100 ms buffers
        var buf = new byte[size];
        while (true)
        {
            if (!always && !Dictating) { Thread.Sleep(100); continue; }   // the mic is opened only while something listens
            int dev = -1;
            for (int i = 0; i < waveInGetNumDevs() && dev < 0; i++) { var c = new WAVEINCAPS(); if (waveInGetDevCaps((IntPtr)i, ref c, Marshal.SizeOf(c)) == 0 && c.Name.IndexOf(mic, StringComparison.OrdinalIgnoreCase) >= 0) dev = i; }
            var fmt = new WAVEFORMATEX { Tag = 1, Channels = 1, Rate = 16000, BytesPerSec = 32000, Align = 2, Bits = 16 };
            IntPtr h;
            if (dev < 0 || waveInOpen(out h, (IntPtr)dev, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0) { Thread.Sleep(10000); continue; }
            var hdrs = new IntPtr[n];
            for (int i = 0; i < n; i++)
            {
                hdrs[i] = Marshal.AllocHGlobal(hs); Marshal.StructureToPtr(new WAVEHDR { Data = Marshal.AllocHGlobal(size), Length = size }, hdrs[i], false);
                waveInPrepareHeader(h, hdrs[i], hs); waveInAddBuffer(h, hdrs[i], hs);
            }
            waveInStart(h);
            DateTime heard = DateTime.Now;
            for (int next = 0; (DateTime.Now - heard).TotalSeconds < 5 && (always || Dictating); )   // nothing for 5 s: the pad went away
            {
                var w = (WAVEHDR)Marshal.PtrToStructure(hdrs[next], typeof(WAVEHDR));
                if ((w.Flags & 1) == 0) { Thread.Sleep(20); continue; }   // WHDR_DONE
                if (w.Recorded > 0) { Marshal.Copy(w.Data, buf, 0, w.Recorded); pipe.Write(buf, 0, w.Recorded); heard = DateTime.Now; }
                Marshal.WriteInt32(hdrs[next], flags, w.Flags & ~1); waveInAddBuffer(h, hdrs[next], hs);
                next = (next + 1) % n;
            }
            waveInReset(h);
            foreach (var p in hdrs) { waveInUnprepareHeader(h, p, hs); Marshal.FreeHGlobal(((WAVEHDR)Marshal.PtrToStructure(p, typeof(WAVEHDR))).Data); Marshal.FreeHGlobal(p); }
            waveInClose(h);
        }
    }

    // The recorded sound for the recognizer, which reads it as an endless stream
    internal class Pipe : Stream
    {
        readonly Queue<byte[]> q = new Queue<byte[]>(); byte[] cur; int at;
        public override void Write(byte[] b, int o, int n)
        {
            var c = new byte[n]; Buffer.BlockCopy(b, o, c, 0, n);
            lock (q) { q.Enqueue(c); if (q.Count > 100) q.Dequeue(); Monitor.Pulse(q); }   // keeps the last 10 s if it falls behind
        }
        public override int Read(byte[] b, int o, int n)   // fills the whole request: the recognizer takes a short read as the end
        {
            for (int done = 0; done < n; )
            {
                if (cur == null || at >= cur.Length) { lock (q) { while (q.Count == 0) Monitor.Wait(q); cur = q.Dequeue(); } at = 0; }
                int k = Math.Min(n - done, cur.Length - at); Buffer.BlockCopy(cur, at, b, o + done, k); at += k; done += k;
            }
            return n;
        }
        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return true; } }
        public override long Length { get { return -1; } }
        public override long Position { get { return 0; } set { } }
        public override void Flush() { }
        public override long Seek(long o, SeekOrigin s) { return 0; }
        public override void SetLength(long v) { }
    }
}

// The command in what was heard, only right after "hey console" (the TV talks too): "controls", "hide", "open\t<tile>" or null
static class Intent
{
    static readonly string[] Wake = { "console", "consul", "counsel", "consoles", "council", "councils", "cancel", "consol" }, Before = { "hey", "hi", "ok", "okay", "a", "the", "so", "yo" };
    static readonly string[] OpenVerbs = { "open", "launch", "start", "play", "run", "put" };
    static readonly string[] Controls = { "controls", "control", "buttons", "button", "controller", "help" };
    public static string Parse(string text, IEnumerable<string> tiles, bool woke = false)
    {
        var w = text.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        int at = -1;
        for (int i = 0; i < Math.Min(3, w.Count) && at < 0; i++) if ((Wake.Contains(w[i]) || Sound(Squash(w[i])) == "knsl" || Sound(Squash(w[i])) == "kns") && (i == 0 || Before.Contains(w[i - 1]))) at = i;   // "council", "cancel", "kinso": what the models often hear
        if (at < 0 && woke)   // the wake listener heard "console": the command starts at its first verb
        {
            int v = w.FindIndex(x => OpenVerbs.Contains(x) || x == "show" || x == "hide" || x == "close" || x == "what" || x == "how" || x == "help");
            at = (v < 0 ? Math.Min(2, w.Count) : v) - 1;
        }
        else if (at < 0) return null;
        var cmd = w.Skip(at + 1).ToList();
        if (cmd.Count == 0) return null;
        bool aboutControls = cmd.Any(Controls.Contains) || cmd.Contains("how") && cmd.Contains("use") || cmd.Contains("what") && cmd.Contains("do");
        if (cmd.Contains("hide") || (cmd[0] == "hi" || cmd[0] == "high") && aboutControls || (cmd.Contains("close") || cmd.Contains("dismiss")) && (aboutControls || cmd.Contains("that") || cmd.Contains("card"))) return "hide";
        if (cmd[0] == "close" || cmd[0] == "quit" || cmd[0] == "exit") return "close";
        if (OpenVerbs.Contains(cmd[0]) && !aboutControls)
        {
            string want = Squash(string.Join("", cmd.Skip(1).Where(x => x != "the" && x != "up" && x != "on" && x != "my")));
            string best = null; double score = 0.6;   // close enough, or nothing
            foreach (var t in tiles) { double sc = Math.Max(Like(want, Squash(t)), Like(Sound(want), Sound(Squash(t))) - 0.2); if (sc > score) { score = sc; best = t; } }
            return best == null ? null : "open\t" + best;
        }
        return aboutControls ? "controls" : null;
    }
    static string Squash(string s) { return new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }
    // roughly how it sounds, for names the model doesn't know ("coding" for Kodi): consonants only, c and k alike, no -ing
    static string Sound(string s)
    {
        s = s.Replace("ph", "f").Replace('c', 'k').Replace('q', 'k').Replace('z', 's');
        if (s.Length > 4 && s.EndsWith("ng")) s = s.Substring(0, s.Length - 2);
        var o = new StringBuilder(); foreach (char ch in s) if ("aeiouy".IndexOf(ch) < 0 && (o.Length == 0 || o[o.Length - 1] != ch)) o.Append(ch);
        return o.ToString();
    }
    // 1 for the same letters, less the more edits it takes ("you tube" is YouTube, "nuvio deck" is NuvioDeck)
    static double Like(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0) return 0;
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++) for (int j = 1; j <= b.Length; j++)
            d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        return 1 - (double)d[a.Length, b.Length] / Math.Max(a.Length, b.Length);
    }
}

// Playnite's tiles, from the lists ConsoleMedia adds them from, so "open <tile>" can start one
static class Tiles
{
    static readonly string[] Lists = { @"%APPDATA%\Playnite\Extensions\ConsoleMedia\entries.json", @"C:\ProgramData\my-console\media.json", @"C:\ProgramData\my-console\added\games.json" };
    static List<Dictionary<string, object>> All()
    {
        var all = new List<Dictionary<string, object>>(); var js = new System.Web.Script.Serialization.JavaScriptSerializer();
        foreach (var f in Lists)
            try { foreach (var e in js.Deserialize<List<Dictionary<string, object>>>(File.ReadAllText(Environment.ExpandEnvironmentVariables(f)))) if (e.ContainsKey("name") && e.ContainsKey("path")) all.Add(e); }
            catch { }
        return all;
    }
    public static IEnumerable<string> Names() { return All().Select(e => e["name"] + ""); }
    public static void Open(string name)
    {
        var e = All().LastOrDefault(x => (x["name"] + "") == name); if (e == null) return;   // your own list wins over the defaults
        string exe = Environment.ExpandEnvironmentVariables(e["path"] + ""), args = e.ContainsKey("args") ? Environment.ExpandEnvironmentVariables(e["args"] + "") : "";
        try { Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) }); } catch { }
    }
}

static class Pad
{
    public static bool PlayStation;
    public static string Label(string k)
    {
        if (!PlayStation) return k;
        switch (k) { case "LB": return "L1"; case "RB": return "R1"; case "LT": return "L2"; case "RT": return "R2"; case "LS": return "L"; case "RS": return "R"; case "View": return "Create"; case "Start": return "Options"; case "Guide": return "PS";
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
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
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
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] struct GUITHREADINFO { public int cb, flags; public IntPtr active, focus, capture, menu, move, caret; public RECT rc; }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point p);
    // where the text box is: the app's text cursor if Windows knows it, else the pointer, which just clicked the box
    static int TextY(IntPtr w)
    {
        uint pid; var g = new GUITHREADINFO { cb = Marshal.SizeOf(typeof(GUITHREADINFO)) };
        if (GetGUIThreadInfo(GetWindowThreadProcessId(w, out pid), ref g) && g.caret != IntPtr.Zero)
        {
            var p = new Point(0, g.rc.Bottom); if (ClientToScreen(g.caret, ref p)) return p.Y;
        }
        return Cursor.Position.Y;
    }

    // Apps that swallow Alt+F4 (VacuumTube's TV interface takes every key) but close when asked:
    // the controller's close button (Alt+F4) still closes them.
    static readonly string[] IgnoreAltF4 = { "VacuumTube" };
    static HookProc altF4Hook;   // kept referenced so it isn't garbage collected
    static volatile bool psHeld;   // F24 down, i.e. PS held
    static readonly IntPtr Ours = (IntPtr)0x5043;   // marks our own F24 (StillHere) so it isn't taken for PS
    static IntPtr OnKey(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0 && Marshal.ReadInt32(l) == 0x87 && Marshal.ReadIntPtr(l, 16) != Ours) psHeld = (int)w == 0x100 || (int)w == 0x104;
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

    const ushort UP = 0x1, DOWN = 0x2, LEFT = 0x4, RIGHT = 0x8, START = 0x10, BACK = 0x20, L3 = 0x40, R3 = 0x80, LB = 0x100, RB = 0x200, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;
    const ushort LT = 0x400, RT = 0x800;   // triggers, as spare bits (XInputGetState leaves these two unused)
    const ushort VK_CTRL = 0x11, VK_WIN = 0x5B;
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
    static void StillHere() { var k = Key(0x87, true); k.ki.extra = Ours; SendInput(1, new[] { k }, Size); }
    static bool Pushed(short stick) { return Math.Abs((int)stick) > 8000; }
    static void Mouse(uint flags) { SendInput(1, new[] { new INPUT { type = 0, mi = new MOUSEINPUT { flags = flags } } }, Size); }
    // Spotify's search box sits at the top centre of its window; its keyboard shortcut changes between versions
    static void ClickSearch(IntPtr w)
    {
        RECT r; if (!GetWindowRect(w, out r)) return;
        SetCursorPos((r.Left + r.Right) / 2, r.Top + (int)(32 * GetDpiForWindow(w) / 96.0));
        Mouse(0x2); Mouse(0x4); Thread.Sleep(150); Press(0x41, VK_CTRL);   // and select what's already in it
    }
    // what Alt+F4 does, but never to Playnite (the console's home screen)
    static void CloseFront()
    {
        IntPtr w = GetForegroundWindow(); uint pid; GetWindowThreadProcessId(w, out pid);
        try { if (!Process.GetProcessById((int)pid).ProcessName.StartsWith("Playnite")) PostMessage(w, 0x10, IntPtr.Zero, IntPtr.Zero); } catch { }
    }
    static string FrontApp()
    {
        uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        try { return Process.GetProcessById((int)pid).ProcessName; } catch { return ""; }
    }
    static bool InFront(string app)
    {
        IntPtr w = GetForegroundWindow(); uint pid; GetWindowThreadProcessId(w, out pid);
        if (IsIconic(w)) return false;   // a minimized window can still count as the one in front
        try { return Process.GetProcessById((int)pid).ProcessName.Equals(app, StringComparison.OrdinalIgnoreCase); } catch { return false; }
    }
    static readonly string Handy = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + @"\Handy\handy.exe";
    static bool Voice()   // starts or stops dictation into the app in front; true if it's ours or Handy's (which need stopping)
    {
        if (Listener.CanDictate) { Listener.Dictate(!Listener.Dictating); return true; }
        if (!System.IO.File.Exists(Handy)) { Press(0x48, VK_WIN); return false; }
        Process.Start(Handy, "--toggle-transcription"); return true;
    }
    // Windows only lets the app in front hand over focus; joining its input queue for a moment makes this process count.
    static void Front(IntPtr h)
    {
        uint pid, them = GetWindowThreadProcessId(GetForegroundWindow(), out pid), me = GetCurrentThreadId();
        uint to = GetWindowThreadProcessId(h, out pid);   // and the target's, or switching between two other apps can land on one of ours
        AttachThreadInput(me, them, true); AttachThreadInput(me, to, true); SetForegroundWindow(h); AttachThreadInput(me, to, false); AttachThreadInput(me, them, false);
    }

    // No taskbar on a console: even auto-hidden it slides up when the pointer (left stick) reaches the bottom or an app
    // flashes, and leaves a strip. Explorer shows it again after a restart of its own, hence the regular check.
    static void HideTaskbars()
    {
        foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            for (IntPtr h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, cls, null); h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, cls, null))
                if (IsWindowVisible(h)) ShowWindow(h, 0);
    }

    [STAThread]
    public static void Main(string[] args)
    {
        SetProcessDPIAware(); Pad.PlayStation = Array.IndexOf(args, "--playstation") >= 0;
        bool spotifyCard = Array.IndexOf(args, "--spotify") >= 0, wantCard = false, spotify = false;
        var kb = new Keyboard();
        var card = new Card(); card.CreateControl(); var badge = new BatteryBadge(); badge.CreateControl(); bool playnite = false; DateTime nextAsk = DateTime.MinValue, badgeUntil = DateTime.MinValue;
        altF4Hook = OnKey; IntPtr hook = SetWindowsHookEx(13, altF4Hook, GetModuleHandle(null), 0);   // WH_KEYBOARD_LL
        IntPtr target = IntPtr.Zero; var pending = new List<KeyValuePair<Action, bool>>(); ushort last = 0, held = 0; DateTime repeat = DateTime.MaxValue, nextPoke = DateTime.MinValue; int frame = 0;
        DateTime listenUntil = DateTime.MinValue;   // Handy listening (it doesn't stop by itself)
        var toast = new Toast(); toast.CreateControl(); int pads = -1, toastSlot = -1; DateTime toastUntil = DateTime.MinValue, nextDriveSay = DateTime.MinValue; var lowSaid = new HashSet<int>();
        Action<string, int> say = (text, slot) => { toast.Say(text, null); toastSlot = slot; toastUntil = DateTime.Now.AddSeconds(4); };
        var controls = new Controls(); controls.CreateControl(); DateTime controlsUntil = DateTime.MinValue;
        int mi = Array.IndexOf(args, "--mic"); string mic = mi >= 0 && mi + 1 < args.Length ? args[mi + 1] : "DualSens";   // waveIn cuts names at 31 letters
        bool listen = Array.IndexOf(args, "--listen") >= 0 && controls.Any;
        if (listen || Array.IndexOf(args, "--voice") >= 0) Listener.Start(mic, listen);
        bool woken = false, dictating = false;
        var sw = new Switcher(); sw.CreateControl(); bool guideWas = false, moved = false; DateTime guideAt = DateTime.MinValue; IntPtr swFrom = IntPtr.Zero; ushort swHeld = 0; DateTime swRepeat = DateTime.MaxValue;
        Action<IntPtr> switchTo = h => { if (h != IntPtr.Zero) { if (IsIconic(h)) ShowWindow(h, 9); Front(h); } sw.Hide(); };   // while the switcher still has focus, so Windows lets it hand focus on
        Action close = () => { SetForegroundWindow(target); kb.Hide(); };
        // a key press goes to the app: focus to it (allowed, the keyboard is in front), the key, focus back
        Action<Action> toApp = send => { SetForegroundWindow(target); Thread.Sleep(40); send(); Thread.Sleep(60); Front(kb.Handle); };
        while (true)
        {
            Thread.Sleep(16); Application.DoEvents();
            if (frame++ % 30 == 0)
            {
                if (frame % 120 == 1) HideTaskbars();
                // Windows drops a keyboard hook that once answered too slowly (the PC busy), without a word, and PS goes dead
                if (frame % 3600 == 1 && !psHeld) { UnhookWindowsHookEx(hook); hook = SetWindowsHookEx(13, altF4Hook, GetModuleHandle(null), 0); }
                if (kb.Visible && GetForegroundWindow() != kb.Handle) kb.Hide();   // another app came to the front
                bool was = spotify; spotify = spotifyCard && InFront("Spotify");
                if (spotify && !was) wantCard = true;
                bool wasPlaynite = playnite; playnite = InFront("Playnite.FullscreenApp");
                if (DateTime.Now >= nextAsk || playnite && !wasPlaynite) { Batteries.Ask(); nextAsk = DateTime.Now.AddSeconds(30); }   // and on coming back to Playnite
                if (playnite && !wasPlaynite) badgeUntil = DateTime.Now.AddSeconds(6);
                // the daily drive check's warning, back in Playnite only (never over a video), once a day
                if (playnite && !wasPlaynite && DateTime.Now >= nextDriveSay)
                {
                    string alert = ""; try { alert = System.IO.File.ReadAllText(@"C:\ProgramData\Drives\alert.txt").Trim(); } catch { }
                    if (alert.Length > 0) { toast.Say("A drive needs attention", "Utilities > Drives", "\uEDA2"); toastSlot = -1; toastUntil = DateTime.Now.AddSeconds(12); nextDriveSay = DateTime.Now.AddHours(24); }
                }
            }
            // A window over Playnite stops Windows from showing it at full speed, so the badge only flashes up for a few seconds
            // (coming back to Playnite, a level changing) and stays only while a pad is low.
            bool newLevels = Batteries.Read();
            if (newLevels) badgeUntil = DateTime.Now.AddSeconds(6);
            byte lv;
            if (newLevels && toastSlot >= 0 && Batteries.Levels.TryGetValue(toastSlot, out lv)) toast.Detail(Toast.Charge(lv));
            foreach (var kv in Batteries.Levels) if (kv.Value <= 2 && lowSaid.Add(kv.Key)) say("Controller " + (kv.Key + 1) + " battery low", kv.Key);
            lowSaid.RemoveWhere(k => !Batteries.Levels.TryGetValue(k, out lv) || lv > 2);   // say it again next time it runs low
            if (toast.Visible && DateTime.Now > toastUntil) toast.Hide();
            bool low = Batteries.Levels.Values.Any(v => v <= 2), showBadge = playnite && !kb.Visible && Batteries.Levels.Count > 0 && (low || DateTime.Now < badgeUntil);
            if (showBadge != badge.Visible) { if (showBadge) badge.Show(); else badge.Hide(); } else if (newLevels && showBadge) badge.Redraw();
            bool show = spotify && wantCard && !kb.Visible;
            if (show != card.Visible) { if (show) card.Show(); else card.Hide(); }
            XSTATE s; ushort b = 0; short lx = 0, ly = 0; bool used = false, guide = psHeld; int now = 0;
            for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0)   // any connected pad
            {
                now |= 1 << i;
                b |= s.Pad.Buttons; if (s.Pad.LT > 100) b |= LT; if (s.Pad.RT > 100) b |= RT;
                if (Math.Abs((int)s.Pad.LX) > Math.Abs((int)lx)) lx = s.Pad.LX; if (Math.Abs((int)s.Pad.LY) > Math.Abs((int)ly)) ly = s.Pad.LY;
                used |= s.Pad.Buttons != 0 || s.Pad.LT > 30 || s.Pad.RT > 30 || Pushed(s.Pad.LX) || Pushed(s.Pad.LY) || Pushed(s.Pad.RX) || Pushed(s.Pad.RY);
            }
            for (int i = 0; i < 4 && pads >= 0; i++) if (((now ^ pads) >> i & 1) != 0)
            {
                bool on = (now >> i & 1) != 0; say("Controller " + (i + 1) + (on ? " connected" : " disconnected"), on ? i : -1);
                if (on) { Batteries.Ask(); nextAsk = DateTime.Now.AddSeconds(12); }   // and again once its real level is in
            }
            pads = now;
            if (used && DateTime.Now >= nextPoke) { StillHere(); nextPoke = DateTime.Now.AddSeconds(30); }
            ushort down = (ushort)(b & ~last); last = b;
            // "Listening" while voice typing records or after "hey console"; then the words go to the app in front
            bool nowDictating = Listener.Dictating, nowWoken = Listener.Woken;
            if (nowDictating && !dictating || nowWoken && !woken) { toast.Say("Listening\u2026", nowDictating ? Pad.Label("R3") + " to stop" : null, "\uE720"); toastSlot = -1; toastUntil = DateTime.Now.AddSeconds(nowDictating ? 61 : 9); }
            if (!nowDictating && dictating || !nowWoken && woken) toastUntil = DateTime.Now;
            dictating = nowDictating; woken = nowWoken;
            string typed = Listener.Typed;
            if (typed != null) { Listener.Typed = null; listenUntil = DateTime.MinValue; foreach (char ch in typed.Length > 0 ? typed + " " : "") Type(ch); }
            string heard = Listener.Heard;
            if (heard != null)
            {
                Listener.Heard = null;
                if (heard == "controls") { controls.For(FrontApp()); controls.Show(); controls.Redraw(); controlsUntil = DateTime.Now.AddSeconds(20); }
                else { controls.Hide(); if (heard.StartsWith("open\t")) Tiles.Open(heard.Substring(5)); else if (heard == "close") CloseFront(); }
            }
            if (controls.Visible && (down != 0 || DateTime.Now > controlsUntil)) controls.Hide();   // any button closes it
            // the app switcher: PS opens it, Left/Right picks, PS again or Cross switches, Circle cancels.
            // Holding PS works too: move while holding and let go to switch. PS twice is the previous app.
            bool opened = false;
            if (guide && !guideWas && guideAt == DateTime.MinValue && !kb.Visible) { swFrom = GetForegroundWindow(); sw.List(swFrom); guideAt = DateTime.Now; moved = false; swHeld = 0; opened = true; }
            if (guideAt != DateTime.MinValue)
            {
                ushort sdir = (ushort)(b & (LEFT | RIGHT)); if (lx < -16000) sdir |= LEFT; if (lx > 16000) sdir |= RIGHT;
                bool step = false;
                if (sdir != swHeld) { swHeld = sdir; swRepeat = DateTime.Now.AddMilliseconds(350); step = sdir != 0; }
                else if (sdir != 0 && DateTime.Now >= swRepeat) { swRepeat = DateTime.Now.AddMilliseconds(150); step = true; }
                if (step) { sw.Step((sdir & LEFT) != 0 ? -1 : 1); if (guide) moved = true; }
                if (!sw.Visible && sw.Apps.Count > 0) { sw.Show(); sw.Redraw(); Front(sw.Handle); }
                IntPtr pick = sw.Apps.Count > 0 ? sw.Apps[sw.Sel].Window : IntPtr.Zero;
                if (guide && !guideWas && !opened || !guide && guideWas && moved || (down & A) != 0) { switchTo(pick); guideAt = DateTime.MinValue; }
                else if ((down & B) != 0) { switchTo(swFrom); guideAt = DateTime.MinValue; }
                guideWas = guide; continue;   // the pad belongs to the switcher while it's up
            }
            guideWas = guide;
            if (!kb.Visible)
            {
                // Start alone in a browser too: its JoyXoff profile leaves Start free, and Enter is on the keyboard
                bool open = (down & START) != 0 && ((b & L3) != 0 || InFront("msedge") || InFront("firefox"));
                bool r3 = (down & R3) != 0 && (b & L3) == 0;
                if (listenUntil > DateTime.MinValue && (r3 || DateTime.Now > listenUntil)) { Voice(); listenUntil = DateTime.MinValue; }
                else if (r3 && InFront("NuvioDeck") && Voice()) listenUntil = DateTime.Now.AddSeconds(60);   // its own keyboard has no voice key
                if (spotify && (b & L3) == 0)
                {
                    if ((down & START) != 0) wantCard = !wantCard;
                    if ((down & (Y | BACK)) != 0) { ClickSearch(GetForegroundWindow()); open = true; }
                }
                if (open && InFront("kodi")) open = false;   // Kodi has its own keyboard and reads the pad itself
                if (open)
                {
                    target = GetForegroundWindow(); kb.Reset(); kb.Place(TextY(target)); held = 0; pending.Clear();
                    kb.Show(); Front(kb.Handle); spotify = false;
                }
                continue;
            }
            ushort dir = (ushort)(b & (UP | DOWN | LEFT | RIGHT));
            if (ly > 16000) dir |= UP; if (ly < -16000) dir |= DOWN; if (lx < -16000) dir |= LEFT; if (lx > 16000) dir |= RIGHT;
            bool fire = false;
            if (dir != held) { held = dir; repeat = DateTime.Now.AddMilliseconds(350); fire = dir != 0; }
            else if (dir != 0 && DateTime.Now >= repeat) { repeat = DateTime.Now.AddMilliseconds(90); fire = true; }
            if (fire) kb.Step((dir & UP) != 0 ? -1 : (dir & DOWN) != 0 ? 1 : 0, (dir & LEFT) != 0 ? -1 : (dir & RIGHT) != 0 ? 1 : 0);
            Action send = null; bool finish = false;
            if ((down & A) != 0)
            {
                var k = kb.Current;
                if (k == "space") send = () => Press(0x20); else if (k == "backspace") send = () => Press(0x08);
                else if (k == "\u2190") send = () => Press(0x25); else if (k == "\u2192") send = () => Press(0x27);
                else if (k == "tab") send = () => Press(0x09); else if (k == "paste") send = () => Press(0x56, VK_CTRL);
                else if (k == "enter") down |= START; else if (k == "voice") down |= R3; else if (k == "done") down |= B;
                else if (k == "shift") kb.ToggleShift(); else if (k == "&123") kb.ToggleSymbols();
                else { send = () => Type(k[0]); kb.Typed(); }
            }
            if ((down & X) != 0) send = () => Press(0x08);
            if ((down & Y) != 0) send = () => Press(0x20);
            if ((down & LB) != 0) send = () => Press(0x25); if ((down & RB) != 0) send = () => Press(0x27);
            if ((down & LT) != 0) kb.ToggleShift(); if ((down & RT) != 0) kb.ToggleSymbols();
            if ((down & START) != 0) { send = () => { close(); Thread.Sleep(40); Press(0x0D); }; finish = true; }
            else if ((down & R3) != 0) { send = () => { close(); Thread.Sleep(80); if (Voice()) listenUntil = DateTime.Now.AddSeconds(60); }; finish = true; }
            else if ((down & (B | BACK)) != 0) { send = close; finish = true; }
            // done once the buttons are let go: the app (or JoyXoff for it) would take a button still held down as its own
            // queued, so rolling from one button to the next while typing fast loses nothing
            if (send != null) pending.Add(new KeyValuePair<Action, bool>(send, finish));
            if (pending.Count > 0 && b == 0)
            {
                foreach (var p in pending) { if (p.Value) { p.Key(); break; } toApp(p.Key); }
                pending.Clear();
            }
        }
    }
}
