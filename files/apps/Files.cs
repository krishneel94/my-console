// Files: a full-screen, read-only controller browser for the console's drives (Playnite > Utilities).
// Drives, then folders and files. Up/Down pick, A opens (a folder, or a file in its own app; videos in mpv), B goes up a
// level (closes at the drive list), LB/RB page, Start jumps back to the drives, Y shows a small menu (Show in Explorer,
// Open with mpv). Nothing is deleted, renamed or moved.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

class Files : Form
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    const int UP = 1, DOWN = 2, START = 0x10, LB = 0x100, RB = 0x200, A = 0x1000, B = 0x2000, Y = 0x8000;
    const string Mpv = @"C:\ProgramData\mpv\mpv.exe", Front = @"C:\ProgramData\Front\Front.exe";
    static readonly Regex Media = new Regex(@"\.(mkv|mp4|m4v|webm|avi|mov|wmv|ts|flac|mp3|m4a|ogg|opus|wav)$", RegexOptions.IgnoreCase);
    static readonly bool Xbox = File.Exists(@"C:\ProgramData\AudioLab\controller.txt") && File.ReadAllText(@"C:\ProgramData\AudioLab\controller.txt").Trim() == "xbox";
    static readonly string KA = Xbox ? "A" : "✕", KB = Xbox ? "B" : "○", KY = Xbox ? "Y" : "△", KS = Xbox ? "Start" : "Options";
    static readonly Color bg = Color.FromArgb(18, 19, 21), row = Color.FromArgb(34, 37, 42), rowOn = Color.FromArgb(58, 62, 70), ink = Color.FromArgb(242, 243, 245),
        mute = Color.FromArgb(140, 146, 156);

    class Entry { public string Path, Name, Info; public bool Dir; }
    string here = ""; List<Entry> entries = new List<Entry>(); int sel, top; string note = "";
    List<string> menu; int msel;   // the Y menu, null when closed
    ushort last; int held; DateTime repeatAt = DateTime.MaxValue;
    static bool Offscreen;

    Files()
    {
        Text = "Files"; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; BackColor = bg; DoubleBuffered = true; KeyPreview = true;
        if (!Offscreen) { var t = new Timer { Interval = 33 }; t.Tick += (s, e) => Poll(); t.Start(); }
        KeyDown += (s, e) => Press(e.KeyCode == Keys.Up ? UP : e.KeyCode == Keys.Down ? DOWN : e.KeyCode == Keys.Enter ? A : e.KeyCode == Keys.Escape || e.KeyCode == Keys.Back ? B :
            e.KeyCode == Keys.PageUp ? LB : e.KeyCode == Keys.PageDown ? RB : e.KeyCode == Keys.Home ? START : e.KeyCode == Keys.Apps ? Y : 0);
        Open("");
    }

    static string Bytes(long b) { return b >= 1L << 30 ? (b / (double)(1L << 30)).ToString("0.0") + " GB" : b >= 1 << 20 ? (b / (double)(1 << 20)).ToString("0.0") + " MB" : (b / 1024.0).ToString("0") + " KB"; }
    static bool NotHidden(FileSystemInfo i) { return (i.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0; }

    static List<Entry> List(string dir)
    {
        var list = new List<Entry>();
        if (dir == "")
        {
            foreach (var d in DriveInfo.GetDrives().Where(d => d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable)))
                list.Add(new Entry { Path = d.RootDirectory.FullName, Dir = true, Name = d.Name.TrimEnd('\\') + (d.VolumeLabel.Length > 0 ? "  " + d.VolumeLabel : ""),
                    Info = Bytes(d.AvailableFreeSpace) + " free of " + Bytes(d.TotalSize) });
            return list;
        }
        var di = new DirectoryInfo(dir);
        try { list.AddRange(di.GetDirectories().Where(NotHidden).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).Select(d => new Entry { Path = d.FullName, Name = d.Name, Dir = true, Info = d.LastWriteTime.ToString("yyyy-MM-dd") })); } catch { }
        try { list.AddRange(di.GetFiles().Where(NotHidden).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).Select(f => new Entry { Path = f.FullName, Name = f.Name, Info = Bytes(f.Length) + "   " + f.LastWriteTime.ToString("yyyy-MM-dd") })); } catch { }
        return list;
    }

    void Open(string dir)
    {
        string from = here; here = dir; entries = List(dir); sel = 0; top = 0; menu = null;
        if (from.StartsWith(dir) && from != dir) sel = Math.Max(0, entries.FindIndex(e => e.Path.TrimEnd('\\').Equals(from.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)));   // back onto the folder you came from
        note = entries.Count == 0 ? (dir == "" ? "No drives" : "Nothing here (or no access)") : "";
    }

    void Run(string file, string args)
    {
        try { Process.Start(new ProcessStartInfo(file, args ?? "") { UseShellExecute = true }); note = ""; }
        catch (Exception ex) { note = "Couldn't open it: " + ex.Message; }
    }
    void Launch(Entry e)
    {
        if (Media.IsMatch(e.Path) && File.Exists(Mpv)) Run(Mpv, "\"" + e.Path + "\"");   // the console's player, full screen
        else Run(e.Path, null);
    }

    void Press(int b)
    {
        if (b == 0) return;
        if (menu != null)
        {
            if ((b & UP) != 0) msel = Math.Max(0, msel - 1);
            if ((b & DOWN) != 0) msel = Math.Min(menu.Count - 1, msel + 1);
            if ((b & (B | Y)) != 0) menu = null;
            else if ((b & A) != 0)
            {
                var e = entries[sel]; string pick = menu[msel]; menu = null;
                if (pick == "Show in Explorer") Run(File.Exists(Front) ? Front : "explorer.exe", File.Exists(Front) ? "explorer.exe /select,\"" + e.Path + "\"" : "/select,\"" + e.Path + "\"");
                else if (pick == "Open with mpv") Run(Mpv, "\"" + e.Path + "\"");
            }
            Invalidate(); return;
        }
        int page = Math.Max(1, Rows() - 1);
        if ((b & UP) != 0) sel = Math.Max(0, sel - 1);
        if ((b & DOWN) != 0) sel = Math.Min(entries.Count - 1, sel + 1);
        if ((b & LB) != 0) sel = Math.Max(0, sel - page);
        if ((b & RB) != 0) sel = Math.Min(entries.Count - 1, sel + page);
        if ((b & START) != 0) Open("");
        if ((b & B) != 0) { if (here == "") { Close(); return; } Open(here.Length <= 3 ? "" : Path.GetDirectoryName(here.TrimEnd('\\')) ?? ""); }
        if ((b & A) != 0 && entries.Count > 0) { var e = entries[sel]; if (e.Dir) Open(e.Path); else Launch(e); }
        if ((b & Y) != 0 && entries.Count > 0 && here != "")
        {
            menu = new List<string> { "Show in Explorer" }; if (!entries[sel].Dir && Media.IsMatch(entries[sel].Path) && File.Exists(Mpv)) menu.Add("Open with mpv"); msel = 0;
        }
        Invalidate();
    }

    void Poll()
    {
        XSTATE s; int b = 0; for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0) { b |= s.Pad.Buttons; if (s.Pad.LY > 16000) b |= UP; if (s.Pad.LY < -16000) b |= DOWN; }
        int pressed = b & ~last; last = (ushort)b;
        int dir = b & (UP | DOWN);
        if (dir != held) { held = dir; repeatAt = DateTime.Now.AddMilliseconds(450); }
        else if (dir != 0 && DateTime.Now >= repeatAt) { repeatAt = DateTime.Now.AddMilliseconds(90); pressed |= dir; }
        if (pressed != 0) Press(pressed);
    }

    int Rows() { float u = Math.Min(ClientSize.Height / 1080f, ClientSize.Width / 1920f); return Math.Max(1, (int)((ClientSize.Height * 0.66f) / (70 * u))); }

    protected override void OnPaint(PaintEventArgs pe)
    {
        var g = pe.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float W = ClientSize.Width, H = ClientSize.Height, u = Math.Min(H / 1080f, W / 1920f), x = (W - 1500 * u) / 2, rh = 60 * u;
        using (var title = new Font("Segoe UI Semibold", 44 * u, GraphicsUnit.Pixel)) using (var label = new Font("Segoe UI Semibold", 30 * u, GraphicsUnit.Pixel))
        using (var small = new Font("Segoe UI", 22 * u, GraphicsUnit.Pixel)) using (var inkB = new SolidBrush(ink)) using (var muteB = new SolidBrush(mute))
        {
            g.DrawString(here == "" ? "Files" : here, title, inkB, x, 70 * u);
            int rows = Rows(); if (sel < top) top = sel; if (sel >= top + rows) top = sel - rows + 1;
            for (int i = top; i < Math.Min(entries.Count, top + rows); i++)
            {
                var e = entries[i]; float y = 170 * u + (i - top) * (rh + 10 * u); bool on = i == sel;
                using (var br = new SolidBrush(on ? rowOn : row)) g.FillRectangle(br, x, y, 1500 * u, rh);
                var infoSize = g.MeasureString(e.Info, small);
                var nameRect = new RectangleF(x + 30 * u, y + 10 * u, 1500 * u - infoSize.Width - 90 * u, rh);
                g.DrawString((e.Dir ? "▸  " : "") + e.Name, label, on ? inkB : muteB, nameRect, new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter });
                g.DrawString(e.Info, small, muteB, x + 1470 * u - infoSize.Width, y + (rh - infoSize.Height) / 2);
            }
            if (entries.Count > rows) { var c = (sel + 1) + " of " + entries.Count; var cs = g.MeasureString(c, small); g.DrawString(c, small, muteB, x + 1500 * u - cs.Width, 110 * u); }
            if (menu != null)
            {
                float mw = 520 * u, mh = menu.Count * (rh + 10 * u) + 30 * u, mx = (W - mw) / 2, my = (H - mh) / 2;
                using (var br = new SolidBrush(Color.FromArgb(245, 26, 28, 32))) g.FillRectangle(br, mx, my, mw, mh);
                for (int i = 0; i < menu.Count; i++)
                {
                    float y = my + 15 * u + i * (rh + 10 * u);
                    using (var br = new SolidBrush(i == msel ? rowOn : row)) g.FillRectangle(br, mx + 15 * u, y, mw - 30 * u, rh);
                    g.DrawString(menu[i], label, i == msel ? inkB : muteB, mx + 40 * u, y + 10 * u);
                }
            }
            string hint = note.Length > 0 ? note : menu != null ? KA + "  choose        " + KB + "  cancel" :
                KA + "  open        " + KB + (here == "" ? "  close" : "  back") + "        L1 R1  page" + (here == "" ? "" : "        " + KY + "  more        " + KS + "  drives");
            var hs = g.MeasureString(hint, small); g.DrawString(hint, small, note.Length > 0 ? inkB : muteB, (W - hs.Width) / 2, H * 0.92f);
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        SetProcessDPIAware(); Application.EnableVisualStyles();
        if (args.Length > 1 && args[0] == "--list") { foreach (var e in List(args[1] == "drives" ? "" : args[1])) Console.WriteLine((e.Dir ? "[dir] " : "      ") + e.Name + "   " + e.Info); return; }
        if (args.Length > 1 && args[0] == "--snapshot")   // draws the screen to a file without showing it: --snapshot out.png [folder]
        {
            Offscreen = true; var f = new Files { WindowState = FormWindowState.Normal, ClientSize = new System.Drawing.Size(1920, 1080) };
            if (args.Length > 2) f.Open(args[2]);
            using (var bmp = new Bitmap(1920, 1080)) { f.DrawToBitmap(bmp, new Rectangle(0, 0, 1920, 1080)); bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png); }
            return;
        }
        Application.Run(new Files());
    }
}
