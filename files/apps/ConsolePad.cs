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
// With --listen it hears "hey console, ..." on the pad's mic and does what commands.txt next to it says (and your own
// lines in my-console\commands.txt): pause, volume, open a tile, close, type, what can I say, and so on. For 8 s after
// a command the next one works without "hey console".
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
    public class App { public IntPtr Window; public string Title, Name = ""; public Bitmap Icon; public bool Top; }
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
            Bitmap icon = null; var path = new StringBuilder(1024); int n = path.Capacity; IntPtr p = OpenProcess(0x1000, false, pid); string name = "";
            if (p != IntPtr.Zero) { if (QueryFullProcessImageName(p, 0, path, ref n)) try { name = Path.GetFileNameWithoutExtension(path.ToString()); using (var i = System.Drawing.Icon.ExtractAssociatedIcon(path.ToString())) icon = i.ToBitmap(); } catch { } CloseHandle(p); }
            Apps.Add(new App { Window = h, Title = t.ToString(), Name = name, Icon = icon, Top = (ex & 0x8) != 0 });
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

// "What can I say": the voice commands for the app in front, from commands.txt, in two columns
class Help : Overlay
{
    List<string> lines = new List<string>(); string title = ""; float lh;
    public void For(string app)
    {
        var rules = Intent.For(app).Where(kv => kv.Key.Verb != "none" && kv.Value.Count > 0).ToList();
        var own = rules.FirstOrDefault(kv => !kv.Key.Apps.Contains("*")).Key;
        title = "Say \u201chey console, \u2026\u201d" + (own != null && own.Title.Length > 0 ? " in " + own.Title : "");
        lines = rules.Select(kv => System.Text.RegularExpressions.Regex.Replace(kv.Value[0], "<[a-z]+>", "\u2026")).Distinct().ToList();
        var sc = Screen.PrimaryScreen.Bounds; lh = sc.Height * 0.034f; Width = sc.Width * 46 / 100;
        Height = (int)(lh * ((lines.Count + 1) / 2 + 2.2f));
        Location = new Point(sc.Left + (sc.Width - Width) / 2, sc.Top + (sc.Height - Height) / 2);
    }
    protected override void Draw(Graphics g)
    {
        float r = Width / 40f, pad = lh * 0.8f;
        using (var path = Pad.Round(new RectangleF(0, 0, Width - 1, Height - 1), r)) using (var bg = new SolidBrush(Color.FromArgb(225, 12, 12, 12))) g.FillPath(bg, path);
        using (var t = new Font("Segoe UI Semibold", lh * 0.62f, GraphicsUnit.Pixel)) using (var f = new Font("Segoe UI", lh * 0.55f, GraphicsUnit.Pixel))
        using (var green = new SolidBrush(Color.FromArgb(30, 215, 96))) using (var grey = new SolidBrush(Color.FromArgb(225, 225, 225)))
        {
            g.DrawString(title, t, green, pad, lh * 0.4f);
            int half = (lines.Count + 1) / 2;
            for (int i = 0; i < lines.Count; i++) g.DrawString(lines[i], f, grey, pad + (i < half ? 0 : Width / 2f), lh * (1.7f + i % half));
        }
    }
}

// Windows' volume for the speakers in use (the default output), 0 to 1
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator { int EnumAudioEndpoints(int f, int m, out IntPtr c); int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d); }
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice { int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioEndpointVolume
{
    int RegisterControlChangeNotify(IntPtr n); int UnregisterControlChangeNotify(IntPtr n); int GetChannelCount(out int n);
    int SetMasterVolumeLevel(float db, ref Guid ctx); int SetMasterVolumeLevelScalar(float v, ref Guid ctx); int GetMasterVolumeLevel(out float db); int GetMasterVolumeLevelScalar(out float v);
    int SetChannelVolumeLevel(int c, float db, ref Guid ctx); int SetChannelVolumeLevelScalar(int c, float v, ref Guid ctx); int GetChannelVolumeLevel(int c, out float db); int GetChannelVolumeLevelScalar(int c, out float v);
    int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid ctx); int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
}
static class Volume
{
    static IAudioEndpointVolume Get()
    {
        var en = (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
        IMMDevice d; en.GetDefaultAudioEndpoint(0, 1, out d); object o; var iid = typeof(IAudioEndpointVolume).GUID;
        d.Activate(ref iid, 23, IntPtr.Zero, out o); return (IAudioEndpointVolume)o;
    }
    // "up 20", "down", "set 30", "mute", "unmute": the level after, in percent, or -1
    public static int Do(string how, int? n)
    {
        try
        {
            var v = Get(); var none = Guid.Empty; float now; v.GetMasterVolumeLevelScalar(out now);
            var a = how.Split(' '); int step = n ?? (a.Length > 1 ? int.Parse(a[1]) : 10), pct = (int)Math.Round(now * 100);
            if (a[0] == "mute" || a[0] == "unmute") { v.SetMute(a[0] == "mute", ref none); return a[0] == "mute" ? 0 : pct; }
            step = Math.Min(Math.Abs(step), 20);   // "a lot" stays bearable; "set" goes no higher than 80
            pct = a[0] == "set" ? Math.Min(n ?? pct, Math.Max(pct, 80)) : a[0] == "up" ? pct + step : pct - step; pct = Math.Max(0, Math.Min(100, pct));
            v.SetMasterVolumeLevelScalar(pct / 100f, ref none); v.SetMute(false, ref none); return pct;
        }
        catch { return -1; }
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
    public static volatile Command Heard;   // the command heard, for the main loop
    public static volatile string Typed;   // what voice typing heard, for the main loop to type
    public static volatile bool Dictating, Woken, Confirming;   // voice typing records; "console" was just heard (a "Listening" card); a "yes" is wanted
    static volatile bool stop, always, auto;   // always: listen for "hey console" (the mic stays on), else only while voice typing; auto: typing stops when you do
    static long follow, prompt;
    // until when a command works without "hey console" (just after one), and when the last question was asked
    public static DateTime FollowUntil { get { return new DateTime(Interlocked.Read(ref follow)); } set { Interlocked.Exchange(ref follow, value.Ticks); } }
    public static DateTime PromptAt { get { return new DateTime(Interlocked.Read(ref prompt)); } set { Interlocked.Exchange(ref prompt, value.Ticks); } }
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
    public static void Dictate(bool on, bool untilQuiet = false) { if (on) { stop = false; auto = untilQuiet; Dictating = true; } else stop = true; }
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
        var buf = new byte[3200]; var recent = new Queue<byte[]>(); MemoryStream said = null, typing = null; DateTime from = DateTime.MinValue; bool again = false, woken = false;
        var levels = new Queue<double>(); int quiet = 0, loud = 0;   // the last 3 s of loudness; 100 ms chunks below / above the room's noise since the wake word
        while (true)
        {
            if (pipe.Read(buf, 0, buf.Length) < buf.Length) return;   // a test's sound ran out
            double level = Level(buf);
            levels.Enqueue(level); if (levels.Count > 30) levels.Dequeue(); double floor = levels.Min();   // the room (a TV, too): the quietest moment lately
            bool talk = level > floor * 2.5 + 200;
            if (Dictating)
            {
                if (typing == null) { typing = new MemoryStream(); from = DateTime.Now; quiet = loud = 0; }
                typing.Write(buf, 0, buf.Length);
                if (talk) { loud++; quiet = 0; } else quiet++;
                double secs = (DateTime.Now - from).TotalSeconds;
                bool done = auto && (loud > 2 && quiet >= 15 || loud == 0 && secs > 8);   // started by voice: 1.5 s of quiet after talking ends it
                if (stop || done || secs > 60) { Typed = loud > 0 || !auto ? Parakeet.Text(typing.ToArray()) : ""; typing = null; Dictating = false; }
                continue;
            }
            if (!always) continue;
            bool woke = Wake(buf, buf.Length);
            if (rec != IntPtr.Zero)   // no Parakeet: Vosk's transcript of the phrase
            {
                string text = Free(buf, buf.Length); if (woke) { from = DateTime.Now; Woken = true; }
                if (text != null) { var cmd = Intent.Parse(text, ConsolePad.FrontApp(), (DateTime.Now - from).TotalSeconds < 8); if (cmd != null && (!cmd.Miss || cmd.Loud)) Heard = cmd; Woken = false; }
                continue;
            }
            if (said == null)
            {
                recent.Enqueue((byte[])buf.Clone()); if (recent.Count > 30) recent.Dequeue();   // the last 3 s: "console" is heard after it's said
                bool next = !woke && talk && DateTime.Now < FollowUntil;   // just after a command: talking starts the next one
                if (!woke && !next) continue;
                said = new MemoryStream(); foreach (var c in next ? recent.Skip(recent.Count - 3) : recent) said.Write(c, 0, c.Length);
                recent.Clear(); from = DateTime.Now; again = false; woken = woke; quiet = loud = 0;   // no card yet: the wake listener also hears "console" in TV talk
                continue;
            }
            said.Write(buf, 0, buf.Length);
            if (talk) { loud++; quiet = 0; } else quiet++;
            if (woke && !woken) woken = true;
            bool end = quiet >= 7 && loud > 0 || said.Length > 8 * 32000;   // 0.7 s of quiet after some talk, or 8 s
            if (!end) continue;
            var heard = Intent.Parse(Parakeet.Text(said.ToArray()), ConsolePad.FrontApp(), false, !woken, Confirming && from > PromptAt);
            if ((heard == null || heard.Miss) && woken && !again && said.Length < 6 * 32000) { again = true; quiet = loud = 0; Woken = heard != null && heard.Loud; continue; }   // "hey console", a pause, then the rest: the card shows once Parakeet heard it said to the console
            if (heard != null && (!heard.Miss || heard.Loud)) Heard = heard;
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

// A line of commands.txt: the ways to say it and what it does, for the apps of its section
class Rule { public string[] Apps; public string Title, Name, Verb = "", Args = ""; public bool Confirm, Own; public List<string> Says = new List<string>(); }

// What was heard and what to do about it. Miss: "hey console" and nothing it knows (Loud: said to it, not "the console").
class Command { public string Verb = "", Args = "", Heard = "", Shown = ""; public int? N; public bool Confirm, Sure, Miss, Loud; public double Score; }

// Finds the command in what was heard, from commands.txt next to this program and your own in my-console.
static class Intent
{
    static readonly string[] Wake = { "console", "consul", "counsel", "consoles", "council", "councils", "cancel", "consol" }, Before = { "hey", "hi", "ok", "okay", "a", "the", "so", "yo" };
    static readonly string[] Filler = { "the", "a", "an", "my", "it", "it's", "this", "please", "um", "uh", "just", "now", "kindly" };
    static readonly string[][] Lead = { new[] { "can", "you" }, new[] { "could", "you" }, new[] { "would", "you" }, new[] { "will", "you" }, new[] { "can", "u" }, new[] { "i", "want", "to" }, new[] { "i", "wanna" }, new[] { "i'd", "like", "to" }, new[] { "let's" }, new[] { "lets" }, new[] { "go", "ahead", "and" } };
    static readonly string[] Yes = { "yes", "yeah", "yep", "yup", "sure", "confirm", "do", "it", "haan", "ha", "ok", "okay" };
    public static List<Rule> Rules = new List<Rule>();
    public static int Load(params string[] files)
    {
        var all = new List<Rule>(); bool own = false;
        foreach (var f in files) { try { Read(File.ReadAllLines(f), own, all); } catch { } own = true; }   // the first is the shipped file
        Rules = all; return all.Count;   // swapped in whole: the listener reads it meanwhile
    }
    static void Read(string[] lines, bool own, List<Rule> rules)
    {
        string[] apps = { "*" }; string title = "";
        foreach (var raw in lines)
        {
            var l = raw.Trim(); if (l.Length == 0 || l[0] == '#') continue;
            int end = l.IndexOf(']');
            if (l[0] == '[' && end > 0) { apps = l.Substring(1, end - 1).Split(',').Select(a => a.Trim()).ToArray(); title = l.Substring(end + 1).Trim(); continue; }
            var parts = l.Split('|'); string say = parts[0], name = null; int colon = say.IndexOf(':');
            if (colon > 0 && say.Substring(0, colon).All(char.IsLetterOrDigit)) { name = say.Substring(0, colon).Trim().ToLowerInvariant(); say = say.Substring(colon + 1); }
            string verb = parts.Length > 1 ? parts[1].Trim() : "";
            var r = name == null ? null : rules.FirstOrDefault(x => x.Name == name && x.Apps.SequenceEqual(apps));
            if (r == null) { if (verb.Length == 0 && name == null) continue; r = new Rule { Apps = apps, Title = title, Name = name }; rules.Add(r); }
            r.Says.AddRange(say.Split(',').Select(x => string.Join(" ", Tokens(x).Select(t => t[1]))).Where(x => x.Length > 0));
            if (verb.Length > 0 && (own || r.Verb.Length == 0))
            {
                int sp = verb.IndexOf(' '); r.Verb = (sp < 0 ? verb : verb.Substring(0, sp)).ToLowerInvariant(); r.Args = sp < 0 ? "" : verb.Substring(sp + 1).Trim();
                r.Confirm = parts.Length > 2 && parts[2].Trim().ToLowerInvariant() == "confirm"; r.Own = own;
            }
        }
    }
    // The rules for the app in front: its own section's (with [*]'s ways to say the same name), then [*]'s others
    public static List<KeyValuePair<Rule, List<string>>> For(string app)
    {
        Func<Rule, bool> star = x => x.Apps.Contains("*"), mine = x => x.Apps.Any(a => a.Equals(app, StringComparison.OrdinalIgnoreCase));
        var Rules = Intent.Rules; var list = new List<KeyValuePair<Rule, List<string>>>(); var named = new HashSet<string>();
        foreach (var r in Rules.Where(mine)) { if (r.Name != null) named.Add(r.Name); list.Add(new KeyValuePair<Rule, List<string>>(r, r.Says.Concat(Rules.Where(x => star(x) && x.Name != null && x.Name == r.Name).SelectMany(x => x.Says)).ToList())); }
        foreach (var r in Rules.Where(x => star(x) && !mine(x) && (x.Name == null || !named.Contains(x.Name)))) list.Add(new KeyValuePair<Rule, List<string>>(r, r.Says));
        return list.Where(kv => kv.Key.Verb.Length > 0).ToList();
    }
    // Each word as it was said and as it's matched: [said, lower case without punctuation]
    static List<string[]> Tokens(string text)
    {
        return text.Split(new[] { ' ', '\t', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(t => new[] { t, System.Text.RegularExpressions.Regex.Replace(t.ToLowerInvariant(), "[^a-z0-9'<>]", "") }).Where(t => t[1].Length > 0).ToList();
    }
    // follow: just after a command, no "hey console" needed (but a closer match); confirming: "console, yes" counts (a bare
    // yes could be the TV)
    public static Command Parse(string text, string app, bool woke = false, bool follow = false, bool confirming = false)
    {
        var w = Tokens(text); int at = -1;
        for (int i = 0; i < Math.Min(3, w.Count) && at < 0; i++) if ((Wake.Contains(w[i][1]) || Sound(Squash(w[i][1])) == "knsl" || Sound(Squash(w[i][1])) == "kns") && (i == 0 || Before.Contains(w[i - 1][1]))) at = i;   // "council", "cancel", "kinso": what the models often hear
        bool loud = at == 0 || at > 0 && new[] { "hey", "hi", "ok", "okay", "yo" }.Contains(w[at - 1][1]);
        if (at < 0 && !woke && !follow) return null;
        var starts = at >= 0 ? new[] { at + 1 } : woke ? new[] { 0, 1, 2 } : new[] { 0 };   // the wake listener heard "console" somewhere in the first words
        Command best = null;
        foreach (int s in starts)
        {
            if (s > w.Count) continue;
            var cmd = w.Skip(s).ToList();
            for (bool cut = true; cut; ) { cut = false; foreach (var l in Lead) if (cmd.Count > l.Length && cmd.Take(l.Length).Select(t => t[1]).SequenceEqual(l)) { cmd.RemoveRange(0, l.Length); cut = true; } }
            if (confirming && at >= 0 && cmd.Count > 0 && cmd.Count <= 3 && cmd.All(t => Yes.Contains(t[1])) && cmd.Any(t => t[1] != "do" && t[1] != "it")) return new Command { Verb = "yes", Heard = Join(cmd), Score = 1 };
            var c = Match(cmd, app); if (c != null && (best == null || c.Score > best.Score)) best = c;
        }
        if (best != null && best.Score >= (at < 0 && follow ? 0.85 : 0.75)) return best;
        if (at < 0) return null;
        return new Command { Miss = true, Loud = loud, Heard = Join(w.Skip(at + 1).ToList()) };
    }
    static string Join(List<string[]> w) { return string.Join(" ", w.Select(t => t[0])); }
    static Command Match(List<string[]> cmd, string app)
    {
        if (cmd.Count == 0) return null;
        Command best = null; string all = Squash(string.Join("", cmd.Where(t => !Filler.Contains(t[1])).Select(t => t[1])));
        foreach (var kv in For(app))
            foreach (var say in kv.Value)
            {
                var p = say.Split(' '); var slots = new Dictionary<string, List<string[]>>(); int lit = p.Count(x => x[0] != '<' && !Filler.Contains(x));
                if (lit == 0) continue;
                double sum = Fit(p, 0, cmd, 0, slots), score = sum < 0 ? 0 : sum / lit;
                if (!p.Any(x => x[0] == '<')) score = Math.Max(score, Like(all, Squash(string.Join("", p.Where(x => !Filler.Contains(x))))));
                int? n = null; List<string[]> nw;
                if (slots.TryGetValue("<n>", out nw)) { n = Num(nw.Select(t => t[1]).ToList()); if (n == null) continue; }
                bool mine = !kv.Key.Apps.Contains("*");
                score += (mine ? 0.05 : 0) + (mine && kv.Key.Says.Contains(say) ? 0.01 : 0) + (kv.Key.Own ? 0.03 : 0) - (slots.Count > 0 ? 0.02 : 0);
                if (best != null && score <= best.Score) continue;
                string args = kv.Key.Args, shown = say;
                foreach (var sl in slots)
                {
                    string v = sl.Key == "<text>" ? Join(sl.Value) : sl.Key == "<n>" ? n + "" : string.Join(" ", sl.Value.Select(t => t[0])).Trim(' ', '.', ',', '?', '!');
                    args = args.Replace(sl.Key, kv.Key.Verb == "uri" ? Uri.EscapeDataString(v) : v); shown = shown.Replace(sl.Key, v);
                }
                best = new Command { Verb = kv.Key.Verb, Args = args, N = n, Confirm = kv.Key.Confirm, Heard = Join(cmd), Score = score, Shown = shown };
            }
        return best;
    }
    // How well the words w[j..] fit the phrase p[i..]: the sum of each word's likeness, or -1. A slot takes one word or
    // more; small words can be left out on either side.
    static double Fit(string[] p, int i, List<string[]> w, int j, Dictionary<string, List<string[]>> slots)
    {
        if (i == p.Length) { while (j < w.Count && Filler.Contains(w[j][1])) j++; return j == w.Count ? 0 : -1; }
        if (p[i][0] == '<')
        {
            double best = -1; Dictionary<string, List<string[]>> keep = null;
            for (int k = j + 1; k <= w.Count; k++)
            {
                var s = new Dictionary<string, List<string[]>>(); double r = Fit(p, i + 1, w, k, s);
                if (r > best) { best = r; keep = s; s[p[i]] = w.GetRange(j, k - j); }
            }
            if (keep != null) foreach (var kv in keep) slots[kv.Key] = kv.Value;
            return best;
        }
        double bestLit = -1; Dictionary<string, List<string[]>> got = null;
        if (j < w.Count)
        {
            double l = w[j][1] == p[i] ? 1 : Like(Squash(p[i]), Squash(w[j][1]));
            if (l >= 0.6) { var s = new Dictionary<string, List<string[]>>(); double r = Fit(p, i + 1, w, j + 1, s); if (r >= 0) { bestLit = r + (Filler.Contains(p[i]) ? 0 : l); got = s; } }
        }
        if (Filler.Contains(p[i])) { var s = new Dictionary<string, List<string[]>>(); double r = Fit(p, i + 1, w, j, s); if (r > bestLit) { bestLit = r; got = s; } }
        if (j < w.Count && Filler.Contains(w[j][1])) { var s = new Dictionary<string, List<string[]>>(); double r = Fit(p, i, w, j + 1, s); if (r > bestLit) { bestLit = r; got = s; } }
        if (got != null) foreach (var kv in got) slots[kv.Key] = kv.Value;
        return bestLit;
    }
    static readonly string[] Ones = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen" };
    static readonly string[] Tens = { "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };
    // 30, "thirty", "thirty five", "a hundred", "ten percent"
    public static int? Num(List<string> w)
    {
        w = w.Where(x => x != "percent" && x != "a" && x != "and" && x != "per" && x != "cent").ToList();
        int d; if (w.Count == 1 && int.TryParse(w[0], out d)) return d;
        int n = 0; bool any = false;
        foreach (var x in w)
        {
            int k = Array.IndexOf(Ones, x), t = Array.IndexOf(Tens, x);
            if (k >= 0) n += k; else if (t >= 2) n += t * 10; else if (x == "hundred") n = (n == 0 ? 1 : n) * 100; else return null;
            any = true;
        }
        return any ? n : (int?)null;
    }
    // The best of the names for what was said ("you tube" is Youtube, "coding" is Kodi), or null
    public static string Best(string said, IEnumerable<string> names)
    {
        string want = Squash(string.Join("", Tokens(said).Select(t => t[1]).Where(x => !Filler.Contains(x)))), best = null; double score = 0.6;   // close enough, or nothing
        if (want.Length == 0) return null;
        foreach (var t in names)
        {
            string n = Squash(t); if (n.Length == 0) continue;
            double sc = Math.Max(Like(want, n), Like(Sound(want), Sound(n)) - 0.2); if (want.Length >= 4 && n.Contains(want)) sc = Math.Max(sc, 0.9);
            if (sc > score) { score = sc; best = t; }
        }
        return best;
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
    // the tile names for a program ("Youtube" for VacuumTube)
    public static IEnumerable<string> For(string exe) { return All().Where(e => Path.GetFileNameWithoutExtension(Environment.ExpandEnvironmentVariables(e["path"] + "")).Equals(exe, StringComparison.OrdinalIgnoreCase)).Select(e => e["name"] + ""); }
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
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
    static INPUT Key(ushort vk, bool up)
    {
        bool ext = vk >= 0x21 && vk <= 0x2E || vk == 0x5B;   // page/arrow keys, Insert, Delete, Windows
        return new INPUT { type = 1, ki = new KEYBDINPUT { vk = vk, scan = (ushort)MapVirtualKey(vk, 0), flags = (ext ? 1u : 0) | (up ? 2u : 0) } };   // with the scan code: browsers read the key from it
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
    // Key names for commands.txt: "Shift+N", "Ctrl+A", "Space", "F5", "playpause"
    static readonly Dictionary<string, ushort> KeyNames = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase) {
        { "space", 0x20 }, { "enter", 0x0D }, { "return", 0x0D }, { "esc", 0x1B }, { "escape", 0x1B }, { "backspace", 0x08 }, { "tab", 0x09 },
        { "left", 0x25 }, { "up", 0x26 }, { "right", 0x27 }, { "down", 0x28 }, { "home", 0x24 }, { "end", 0x23 }, { "pageup", 0x21 }, { "pagedown", 0x22 }, { "delete", 0x2E },
        { "browserback", 0xA6 }, { "comma", 0xBC }, { "period", 0xBE }, { "slash", 0xBF }, { "minus", 0xBD }, { "equals", 0xBB }, { "backquote", 0xC0 },
        { "ctrl", 0x11 }, { "shift", 0x10 }, { "alt", 0x12 }, { "win", 0x5B }, { "playpause", 0xB3 }, { "next", 0xB0 }, { "previous", 0xB1 }, { "stop", 0xB2 } };
    public static ushort Vk(string k)
    {
        ushort v; int f;
        if (KeyNames.TryGetValue(k, out v)) return v;
        if (k.Length == 1 && char.IsLetterOrDigit(k[0]) && k[0] < 128) return char.ToUpperInvariant(k[0]);
        if (k.Length > 1 && char.ToUpperInvariant(k[0]) == 'F' && int.TryParse(k.Substring(1), out f) && f >= 1 && f <= 24) return (ushort)(0x6F + f);
        return 0;
    }
    // "Right /10" presses Right once per 10 of n (at least once); false if a key name is unknown
    public static bool Keys(string spec, int? n, bool send = true)
    {
        var a = spec.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); int times = 1, per;
        if (a.Length == 0) return false;
        if (a.Length > 1 && a[1].StartsWith("/") && int.TryParse(a[1].Substring(1), out per) && per > 0 && n.HasValue) times = Math.Max(1, Math.Min(30, (int)Math.Round(n.Value / (double)per)));
        var keys = a[0].Split('+').Select(Vk).ToArray(); if (keys.Contains((ushort)0)) return false;
        for (int t = 0; send && t < times; t++)
        {
            var list = keys.Select(k => Key(k, false)).Concat(keys.Reverse().Select(k => Key(k, true))).ToArray();
            SendInput((uint)list.Length, list, Size); Thread.Sleep(60);
        }
        return true;
    }
    static void Activate(IntPtr h) { if (IsIconic(h)) ShowWindow(h, 9); Front(h); }
    // what Alt+F4 does, but never to Playnite (the console's home screen)
    static void CloseFront()
    {
        IntPtr w = GetForegroundWindow(); uint pid; GetWindowThreadProcessId(w, out pid);
        try { if (!Process.GetProcessById((int)pid).ProcessName.StartsWith("Playnite")) PostMessage(w, 0x10, IntPtr.Zero, IntPtr.Zero); } catch { }
    }
    public static string FrontApp()
    {
        uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        try { return Process.GetProcessById((int)pid).ProcessName; } catch { return ""; }
    }
    // A patched app (files\codeine) ends its window title with this while one of its text boxes takes typing
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int InternalGetWindowText(IntPtr h, StringBuilder s, int n);
    static bool Typing(IntPtr w) { var s = new StringBuilder(256); InternalGetWindowText(w, s, 256); return s.ToString().EndsWith(" - typing"); }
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
        bool typing = false;   // the app in front says one of its text boxes takes typing
        var toast = new Toast(); toast.CreateControl(); int pads = -1, toastSlot = -1; DateTime toastUntil = DateTime.MinValue, nextDriveSay = DateTime.MinValue, nextSoundAsk = DateTime.MinValue; var lowSaid = new HashSet<int>();
        Action<string, int> say = (text, slot) => { toast.Say(text, null); toastSlot = slot; toastUntil = DateTime.Now.AddSeconds(4); };
        var controls = new Controls(); controls.CreateControl(); DateTime controlsUntil = DateTime.MinValue;
        int mi = Array.IndexOf(args, "--mic"); string mic = mi >= 0 && mi + 1 < args.Length ? args[mi + 1] : "DualSens";   // waveIn cuts names at 31 letters
        var help = new Help(); help.CreateControl(); DateTime helpUntil = DateTime.MinValue; var finder = new Switcher();
        var said = new[] { Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "commands.txt"), @"C:\ProgramData\my-console\commands.txt" };
        Func<DateTime> saidAt = () => said.Select(f => File.GetLastWriteTime(f)).Max(); DateTime saidWas = saidAt();
        bool listen = Array.IndexOf(args, "--listen") >= 0 && Intent.Load(said) > 0;
        if (listen || Array.IndexOf(args, "--voice") >= 0) Listener.Start(mic, listen);
        bool woken = false, dictating = false; Command waiting = null, queued = null; DateTime waitUntil = DateTime.MinValue;
        Action<string, string> tell = (t, d) => { toast.Say(t, d, "\uE720"); toastSlot = -1; toastUntil = DateTime.Now.AddSeconds(5); };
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
                if (listen && frame % 120 == 1 && saidAt() != saidWas) { saidWas = saidAt(); Intent.Load(said); }   // your edits to commands.txt count right away
                // Windows drops a keyboard hook that once answered too slowly (the PC busy), without a word, and PS goes dead
                if (frame % 3600 == 1 && !psHeld) { UnhookWindowsHookEx(hook); hook = SetWindowsHookEx(13, altF4Hook, GetModuleHandle(null), 0); }
                if (kb.Visible && GetForegroundWindow() != kb.Handle)
                {
                    uint fpid; GetWindowThreadProcessId(GetForegroundWindow(), out fpid);
                    // the app took focus back (Nuvio does, just after its text box opens), or one of our own cards did
                    if (GetForegroundWindow() == target || fpid == (uint)Process.GetCurrentProcess().Id) Front(kb.Handle);
                    else kb.Hide();   // another app came to the front
                }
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
                // the TV's sound card stuck until Windows restarts (Audio Lab checks it): ask in Playnite, never over a video,
                // at most hourly; Cross restarts, any other button is "later"
                if (playnite && !kb.Visible && waiting == null && DateTime.Now >= nextSoundAsk)
                {
                    string snd = ""; try { snd = System.IO.File.ReadAllText(@"C:\ProgramData\AudioLab\tv-sound.txt").Trim(); } catch { }
                    if (snd.StartsWith("restart:"))
                    {
                        waiting = new Command { Verb = "restart", Shown = "restart", Heard = "TV sound" }; waitUntil = DateTime.Now.AddSeconds(30); nextSoundAsk = DateTime.Now.AddHours(1);
                        Listener.Confirming = true; Listener.PromptAt = DateTime.Now; Listener.FollowUntil = waitUntil;
                        toast.Say("TV sound is stuck: restart to fix it", Pad.Label("A") + " restart     any other button: later", "\uE7F5"); toastSlot = -1; toastUntil = waitUntil;
                    }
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
            // a command: it's done, and a line at the top right says what was heard and what happened
            var heard = queued ?? Listener.Heard;
            if (heard != null)
            {
                if (queued == null) Listener.Heard = null; queued = null; Listener.Confirming = false;
                if (heard.Miss) { tell("Didn\u2019t catch that", "\u201c" + heard.Heard + "\u201d"); continue; }
                if (heard.Verb == "yes" && waiting != null && waiting.Verb != "sleep") { heard = waiting; heard.Sure = true; }   // the yes to a question
                string done = heard.Verb == "yes" ? "Nothing to confirm" : heard.Shown.Length > 0 ? char.ToUpper(heard.Shown[0]) + heard.Shown.Substring(1) : heard.Verb, a = heard.Args;
                Listener.FollowUntil = DateTime.Now.AddSeconds(8);
                if (heard.Verb != "cancel") waiting = null;
                if (!heard.Sure && (heard.Verb == "shutdown" || heard.Verb == "restart" || heard.Confirm))   // always asked first, whatever commands.txt says
                {
                    waiting = heard; waitUntil = DateTime.Now.AddSeconds(10); Listener.Confirming = true; Listener.PromptAt = DateTime.Now; Listener.FollowUntil = waitUntil;
                    toast.Say(done + "?", Pad.Label("A") + " or say \u201cconsole, yes\u201d to confirm", "\uE7BA"); toastSlot = -1; toastUntil = waitUntil; continue;
                }
                switch (heard.Verb)
                {
                    case "key": case "media": if (!Keys(a, heard.N)) done = "Unknown key: " + a; break;
                    case "volume": { int v = Volume.Do(a, heard.N); done = v < 0 ? "Couldn\u2019t change the volume" : a == "mute" ? "Muted" : "Volume " + v + "%"; break; }
                    case "open": case "switch": case "close":
                    {
                        Switcher.App app = null; var names = new Dictionary<string, Switcher.App>(); finder.List(GetForegroundWindow());
                        foreach (var w in finder.Apps) foreach (var n in new[] { w.Title, w.Name }.Concat(Tiles.For(w.Name))) if (n.Length > 0 && !names.ContainsKey(n)) names[n] = w;
                        string hit = a.Length > 0 ? Intent.Best(a, names.Keys) : null; if (hit != null) app = names[hit];
                        if (heard.Verb == "close" && a.Length == 0) { if (FrontApp().StartsWith("Playnite")) done = "Playnite stays open"; else CloseFront(); }
                        else if (heard.Verb == "switch" && a.Length == 0) { if (finder.Apps.Count > 1) Activate(finder.Apps[1].Window); else done = "No other app is open"; }
                        else if (heard.Verb == "close") { if (app == null) done = a + " isn\u2019t open"; else if (app.Name.StartsWith("Playnite")) done = "Playnite stays open"; else PostMessage(app.Window, 0x10, IntPtr.Zero, IntPtr.Zero); }
                        else if (app != null) Activate(app.Window);
                        else if (heard.Verb == "switch") done = a + " isn\u2019t open";
                        else { string tile = Intent.Best(a, Tiles.Names()); if (tile != null) { Tiles.Open(tile); done = "Opening " + tile; } else done = "I don\u2019t have " + a; }
                        break;
                    }
                    case "home":
                    {
                        var pn = Process.GetProcessesByName("Playnite.FullscreenApp").FirstOrDefault(x => x.MainWindowHandle != IntPtr.Zero);
                        if (pn != null) Activate(pn.MainWindowHandle);
                        else try { Process.Start(Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Playnite\Playnite.FullscreenApp.exe")); } catch { done = "Couldn\u2019t start Playnite"; }
                        break;
                    }
                    case "search": case "type":
                        if (a.Length > 0) { foreach (char ch in a) Type(ch); if (heard.Verb == "search") { Thread.Sleep(60); Press(0x0D); } }
                        else if (Listener.CanDictate) Listener.Dictate(true, true);
                        else if (Voice()) listenUntil = DateTime.Now.AddSeconds(60);
                        break;
                    case "uri": try { Process.Start(new ProcessStartInfo(a) { UseShellExecute = true }); } catch { done = "Couldn\u2019t open " + a; } break;
                    case "say": done = a.Replace("{time}", DateTime.Now.ToString("h:mm tt")); break;
                    case "none": done = a.Length > 0 ? a : "Not set up for this app"; break;
                    case "controls": help.Hide(); controls.For(FrontApp()); controls.Show(); controls.Redraw(); controlsUntil = DateTime.Now.AddSeconds(20); break;
                    case "help": controls.Hide(); help.For(FrontApp()); help.Show(); help.Redraw(); helpUntil = DateTime.Now.AddSeconds(30); break;
                    case "hide": controls.Hide(); help.Hide(); break;
                    case "cancel": if (waiting == null) { controls.Hide(); help.Hide(); } waiting = null; done = "Cancelled"; break;
                    case "battery": done = Batteries.Levels.Count == 0 ? "No controller battery to show" : string.Join(", ", Batteries.Levels.OrderBy(k => k.Key).Select(k => "Controller " + (k.Key + 1) + ": " + Toast.Charge(k.Value).Replace("Battery ", ""))); break;
                    case "sleep": waiting = heard; waitUntil = DateTime.Now.AddSeconds(5); toast.Say("Going to sleep in 5 s", "Any button or \u201ccancel\u201d stops it", "\uE708"); toastSlot = -1; toastUntil = waitUntil; continue;
                    case "shutdown": case "restart": Process.Start(new ProcessStartInfo("shutdown.exe", (heard.Verb == "restart" ? "/r" : "/s") + " /t 0") { CreateNoWindow = true, UseShellExecute = false }); break;
                    case "tv": done = "The TV remote isn\u2019t set up"; heard.Heard = "Pairing it needs someone at the TV"; break;
                    case "yes": break;
                    default: done = "Unknown command: " + heard.Verb; break;
                }
                tell(done, heard.Verb == "tv" ? heard.Heard : "\u201c" + heard.Heard + "\u201d");
            }
            // sleep goes ahead unless stopped; a question waits for Cross (any other button is no)
            if (waiting != null && (down != 0 || DateTime.Now > waitUntil))
            {
                bool sleep = waiting.Verb == "sleep", yes = sleep ? down == 0 : (down & A) != 0 && down == A;
                if (yes && sleep) { toast.Hide(); Application.SetSuspendState(PowerState.Suspend, false, false); }
                else if (yes) { waiting.Sure = true; queued = waiting; }
                else tell(sleep ? "Not going to sleep" : "Cancelled", null);
                waiting = null; Listener.Confirming = false;
            }
            if (controls.Visible && (down != 0 || DateTime.Now > controlsUntil)) controls.Hide();   // any button closes it
            if (help.Visible && (down != 0 || DateTime.Now > helpUntil)) help.Hide();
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
                bool wasTyping = typing; typing = Typing(GetForegroundWindow());
                bool forTyping = typing && !wasTyping;   // a text box just started taking typing (Cross on it)
                if (open || forTyping)
                {
                    target = GetForegroundWindow(); kb.Reset(); kb.Place(TextY(target)); held = 0; pending.Clear();
                    kb.Show(); Front(kb.Handle); spotify = false;   // it stays up until ○ or Options: taking focus ends the box's typing state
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
