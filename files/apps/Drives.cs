// Drives: how each drive is doing, from the daily "Drive Health" check (C:\ProgramData\Drives\drives.json).
// A checks again now, B closes. The keyboard works too (Enter, Esc).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;

class Drives : Form
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    const string Dir = @"C:\ProgramData\Drives";
    static readonly bool Xbox = File.Exists(@"C:\ProgramData\AudioLab\controller.txt") && File.ReadAllText(@"C:\ProgramData\AudioLab\controller.txt").Trim() == "xbox";
    static readonly string KA = Xbox ? "A" : "✕", KB = Xbox ? "B" : "○";
    static readonly Color bg = Color.FromArgb(18, 19, 21), card = Color.FromArgb(34, 37, 42), ink = Color.FromArgb(242, 243, 245),
        mute = Color.FromArgb(140, 146, 156), good = Color.FromArgb(30, 215, 96), warn = Color.FromArgb(255, 176, 32), bad = Color.FromArgb(255, 92, 80);

    List<Dictionary<string, object>> drives = new List<Dictionary<string, object>>();
    string checkedAt = "", alert = "", note = ""; ushort last; DateTime reloadAt = DateTime.MaxValue;

    Drives()
    {
        Text = "Drives"; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; BackColor = bg; DoubleBuffered = true; KeyPreview = true; TopMost = true;
        Reload(); var t = new Timer { Interval = 33 }; t.Tick += (s, e) => Poll(); t.Start();
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); else if (e.KeyCode == Keys.Enter) Check(); };
    }

    void Reload()
    {
        try
        {
            var j = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(Dir + @"\drives.json"));
            drives.Clear(); foreach (var d in (ArrayList)j["drives"]) drives.Add((Dictionary<string, object>)d);
            DateTime t; checkedAt = DateTime.TryParse(j["checked"] as string, out t) ? "Checked " + t.ToString("ddd d MMM, HH:mm") : "";
            alert = File.Exists(Dir + @"\alert.txt") ? File.ReadAllText(Dir + @"\alert.txt").Trim() : "";
        }
        catch { note = "No check has run yet. Press " + KA + " to check now."; }
        Invalidate();
    }

    void Check()
    {
        Process.Start(new ProcessStartInfo("schtasks.exe", "/run /tn \"Drive Health\"") { CreateNoWindow = true, UseShellExecute = false });
        note = "Checking…"; reloadAt = DateTime.Now.AddSeconds(8); Invalidate();
    }

    void Poll()
    {
        if (DateTime.Now >= reloadAt) { reloadAt = DateTime.MaxValue; note = ""; Reload(); }
        XSTATE s; ushort b = 0; for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0) b |= s.Pad.Buttons;
        ushort down = (ushort)(b & ~last); last = b;
        if ((down & 0x2000) != 0) Close(); else if ((down & 0x1000) != 0) Check();
    }

    static string S(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : ""; }
    static double N(Dictionary<string, object> d, string k) { double v; return double.TryParse(S(d, k), out v) ? v : -1; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float W = ClientSize.Width, H = ClientSize.Height, u = Math.Min(H / 1080f, W / 1920f), x = 200 * u, y = 130 * u;
        using (var title = new Font("Segoe UI Semibold", 56 * u, GraphicsUnit.Pixel)) using (var big = new Font("Segoe UI Semibold", 36 * u, GraphicsUnit.Pixel))
        using (var text = new Font("Segoe UI", 28 * u, GraphicsUnit.Pixel)) using (var small = new Font("Segoe UI", 24 * u, GraphicsUnit.Pixel))
        using (var inkB = new SolidBrush(ink)) using (var muteB = new SolidBrush(mute))
        {
            g.DrawString("Drives", title, inkB, x - 4 * u, y);
            g.DrawString(checkedAt, small, muteB, x, y + 80 * u);
            float cy = y + 150 * u;
            if (alert.Length > 0) { using (var br = new SolidBrush(bad)) g.DrawString(alert, text, br, x, cy); cy += 70 * u; }
            float cw = W - 2 * x, ch = 190 * u;
            foreach (var d in drives)
            {
                double life = N(d, "life"), temp = N(d, "temp"), hours = N(d, "hours"), pending = N(d, "pending"), unc = N(d, "uncorrectable"), realloc = N(d, "reallocated");
                bool failing = S(d, "failing") == "True" || S(d, "health") == "Unhealthy", worry = pending > 0 || unc > 0 || S(d, "health") == "Warning" || (life >= 0 && life <= 10);
                Color c = failing ? bad : worry ? warn : good;
                using (var br = new SolidBrush(card)) g.FillRectangle(br, x - 30 * u, cy, cw + 60 * u, ch);
                using (var br = new SolidBrush(c)) g.FillRectangle(br, x - 30 * u, cy, 8 * u, ch);
                var letters = d.ContainsKey("letters") && d["letters"] is ArrayList ? string.Join(" ", ((ArrayList)d["letters"]).ToArray()) : "";
                g.DrawString((letters.Length > 0 ? letters + "  " : "") + S(d, "name").Replace('_', ' '), big, inkB, x, cy + 22 * u);
                string state = failing ? "Failing: copy what you want to keep" : pending > 0 || unc > 0 ? "Has unreadable sectors" : worry ? "Needs attention" : "Healthy";
                using (var br = new SolidBrush(c)) { var sz = g.MeasureString(state, big); g.DrawString(state, big, br, x + cw - sz.Width, cy + 22 * u); }
                var parts = new List<string> { S(d, "media") + " · " + S(d, "bus") };
                if (life >= 0) parts.Add(life + "% life left");
                if (temp > 0) parts.Add(temp + " °C");
                if (hours > 0) parts.Add(hours >= 8760 ? (hours / 8760).ToString("0.#") + " years powered on" : hours + " hours powered on");
                parts.Add(realloc > 0 ? realloc + " sectors replaced" : "no bad sectors");
                g.DrawString(string.Join("    ", parts), text, muteB, x, cy + 82 * u);
                if (d.ContainsKey("free") && d["free"] is ArrayList)
                {
                    var fs = new List<string>();
                    foreach (Dictionary<string, object> f in (ArrayList)d["free"]) fs.Add(S(f, "letter") + " " + S(f, "freeGB") + " GB free of " + S(f, "sizeGB"));
                    g.DrawString(string.Join("    ", fs), text, muteB, x, cy + 128 * u);
                }
                cy += ch + 30 * u;
            }
            string hint = note.Length > 0 ? note : KA + "  check now        " + KB + "  back";
            var hs = g.MeasureString(hint, small);
            g.DrawString(hint, small, note.Length > 0 ? inkB : muteB, (W - hs.Width) / 2, H - 110 * u);
        }
    }

    [STAThread]
    static void Main() { SetProcessDPIAware(); Application.EnableVisualStyles(); Application.Run(new Drives()); }
}
