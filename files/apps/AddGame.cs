// Add game: a full-screen controller list of games found on this PC that aren't in Playnite yet (Playnite > Utilities).
// It looks in a Games folder on every drive and in Downloads and the Desktop, one entry per game folder: the biggest
// program at its top (a Launcher.exe first, as repacks of emulated games start that way), else the biggest deeper down, skipping
// installers and helpers. Folders without a sizeable program, and games Playnite already has, are left out. A adds it to C:\ProgramData\my-console\added\games.json, with art from Steam when
// the name matches a Steam game; Playnite's ConsoleMedia adds it to the Games row as soon as this screen closes.
// Up/Down pick, Left/Right switch to another program in the same folder, Y renames (L3+Start opens the keyboard), B closes.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

class Found { public string Name, Folder; public List<string> Exes; public int Pick; public bool Added; }

class AddGame : Form
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    const string Data = @"C:\ProgramData\my-console", Added = Data + @"\added", List = Added + @"\games.json";   // setup lets the console account write to "added"
    static readonly bool Xbox = File.Exists(@"C:\ProgramData\AudioLab\controller.txt") && File.ReadAllText(@"C:\ProgramData\AudioLab\controller.txt").Trim() == "xbox";
    static readonly string KA = Xbox ? "A" : "✕", KB = Xbox ? "B" : "○", KY = Xbox ? "Y" : "△";
    static readonly Color bg = Color.FromArgb(18, 19, 21), row = Color.FromArgb(34, 37, 42), rowOn = Color.FromArgb(58, 62, 70), ink = Color.FromArgb(242, 243, 245),
        mute = Color.FromArgb(140, 146, 156), green = Color.FromArgb(110, 220, 140);
    static readonly Regex Skip = new Regex(@"unins|setup|install|redist|vc_?redist|dxsetup|directx|dotnet|crash|helper|report|update|patch|prereq|cleanup|launcherhelper|ue4prereq|easyanticheat|be_service|cef|7z|unrar|winrar|quicksfv", RegexOptions.IgnoreCase);

    List<Found> found = new List<Found>(); int sel, top; string note = "Looking for games…"; ushort last; DateTime repeatAt = DateTime.MaxValue; int held;
    TextBox rename; volatile bool scanning = true;

    AddGame()
    {
        Text = "Add game"; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; BackColor = bg; DoubleBuffered = true; KeyPreview = true; TopMost = true;
        var t = new System.Windows.Forms.Timer { Interval = 33 }; t.Tick += (s, e) => Poll(); t.Start();
        KeyDown += (s, e) =>
        {
            if (rename != null) { if (e.KeyCode == Keys.Enter) EndRename(true); else if (e.KeyCode == Keys.Escape) EndRename(false); return; }
            Press(e.KeyCode == Keys.Up ? 1 : e.KeyCode == Keys.Down ? 2 : e.KeyCode == Keys.Left ? 4 : e.KeyCode == Keys.Right ? 8 : e.KeyCode == Keys.Enter ? 0x1000 : e.KeyCode == Keys.Escape ? 0x2000 : e.KeyCode == Keys.Y ? 0x8000 : 0);
        };
        new Thread(() => { var f = Scan(); BeginInvoke((Action)(() => { found = f; scanning = false; note = f.Count == 0 ? "No new games found in the Games folders, Downloads or the Desktop" : ""; Invalidate(); })); }) { IsBackground = true }.Start();
    }

    // ---- finding games
    // Game folders, with the size a folder's biggest program needs to count as a game there (Downloads is full of tools)
    static IEnumerable<Tuple<string, long>> Roots()
    {
        foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            foreach (var name in new[] { "Games", "Games\\Installed" }) { var p = Path.Combine(d.RootDirectory.FullName, name); if (Directory.Exists(p)) yield return Tuple.Create(p, 5L << 20); }
        foreach (var p in new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) })
            if (Directory.Exists(p)) yield return Tuple.Create(p, 30L << 20);
    }
    static List<string> Exes(string dir, int depth)
    {
        var list = new List<string>();
        try
        {
            list.AddRange(Directory.GetFiles(dir, "*.exe").Where(f => !Skip.IsMatch(Path.GetFileName(f))));
            if (depth > 0) foreach (var sub in Directory.GetDirectories(dir)) list.AddRange(Exes(sub, depth - 1));
        }
        catch { }
        return list;
    }
    static List<Found> Scan()
    {
        var known = new HashSet<string>(Known().Select(e => e.Item2), StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(Known().Select(e => e.Item1), StringComparer.OrdinalIgnoreCase);
        try { foreach (var l in File.ReadAllLines(Added + @"\library.txt")) { known.Add(l); names.Add(l); } } catch { }   // Playnite's games, from ConsoleMedia
        var list = new List<Found>();
        foreach (var root in Roots())
            foreach (var dir in SafeDirs(root.Item1))
            {
                var exes = Exes(dir, 3).OrderBy(f => Path.GetDirectoryName(f).Length > dir.Length).ThenByDescending(f => Path.GetFileName(f).StartsWith("launcher", StringComparison.OrdinalIgnoreCase))
                    .ThenByDescending(f => new FileInfo(f).Length).ToList();
                if (exes.Count == 0 || exes.Max(f => new FileInfo(f).Length) < root.Item2 || exes.Any(known.Contains)) continue;
                string name = Clean(Path.GetFileName(dir)); if (Regex.IsMatch(name, @"^new folder\b", RegexOptions.IgnoreCase)) name = Clean(Path.GetFileNameWithoutExtension(exes[0]));
                var f2 = new Found { Name = name, Folder = dir, Exes = exes };
                if (!names.Contains(f2.Name)) list.Add(f2);
            }
        return list.OrderBy(f => f.Name).ToList();
    }
    static string[] SafeDirs(string root) { try { return Directory.GetDirectories(root); } catch { return new string[0]; } }
    // "Super_Mario.Wonder [v1.0] (EU)" -> "Super Mario Wonder"
    static string Clean(string s)
    {
        s = Regex.Replace(s, @"[\[\(\{].*?[\]\)\}]", " "); s = Regex.Replace(s, @"[._]+", " ");
        s = Regex.Replace(s, @"\b(v?\d+(\.\d+)+|repack|portable|x64|win64|setup)\b", " ", RegexOptions.IgnoreCase);
        return Regex.Replace(s, @"\s+", " ").Trim();
    }

    // ---- the list Playnite reads: [{ name, path, row }]
    static List<Tuple<string, string>> Known()
    {
        var list = new List<Tuple<string, string>>();
        foreach (var f in new[] { List, Data + @"\media.json" })
            try { foreach (Dictionary<string, object> e in new JavaScriptSerializer().Deserialize<object[]>(File.ReadAllText(f))) list.Add(Tuple.Create((string)e["name"], Environment.ExpandEnvironmentVariables((string)e["path"]))); }
            catch { }
        return list;
    }
    string Add(Found f)
    {
        var js = new JavaScriptSerializer(); List<object> all;
        try { all = js.Deserialize<object[]>(File.ReadAllText(List)).ToList(); } catch { all = new List<object>(); }
        if (Known().Any(k => k.Item1.Equals(f.Name, StringComparison.OrdinalIgnoreCase))) return "There's already a tile called " + f.Name + ": rename it with " + KY;
        all.Add(new Dictionary<string, object> { { "name", f.Name }, { "path", f.Exes[f.Pick] }, { "row", "Games" } });
        Directory.CreateDirectory(Added); File.WriteAllText(List, js.Serialize(all));
        return Art(f.Name) ? "Added with art. It shows in Games when you close this screen." : "Added. It shows in Games when you close this screen.";
    }
    // Cover, background and logo from Steam's store when the name matches a Steam game (ConsoleMedia applies them)
    static bool Art(string name)
    {
        try
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            using (var web = new WebClient())
            {
                web.Headers["User-Agent"] = "my-console";
                var r = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(web.DownloadString("https://store.steampowered.com/api/storesearch/?cc=us&l=en&term=" + Uri.EscapeDataString(name)));
                var items = (object[])r["items"]; if (items.Length == 0) return false;
                var first = (Dictionary<string, object>)items[0];
                Func<string, string> key = n => Regex.Replace(n.ToLowerInvariant(), "[^a-z0-9]", "");
                if (key((string)first["name"]) != key(name)) return false;   // only a clear match ("Game™: Edition" isn't "Game")
                var dir = Path.Combine(Added, "art", Regex.Replace(name, "[^A-Za-z0-9._-]", "_")); Directory.CreateDirectory(dir);
                string cdn = "https://cdn.cloudflare.steamstatic.com/steam/apps/" + first["id"] + "/";
                web.DownloadFile(cdn + "library_600x900_2x.jpg", Path.Combine(dir, "cover.png"));
                try { web.DownloadFile(cdn + "library_hero.jpg", Path.Combine(dir, "background.png")); } catch { }
                try { web.DownloadFile(cdn + "logo.png", Path.Combine(dir, "Logo.png")); } catch { }
                return true;
            }
        }
        catch { return false; }
    }

    // ---- controls
    void Press(int b)
    {
        if ((b & 0x2000) != 0) { Close(); return; }
        if (scanning || found.Count == 0) return;
        var f = found[sel];
        if ((b & 1) != 0 && sel > 0) sel--;
        if ((b & 2) != 0 && sel < found.Count - 1) sel++;
        if ((b & 12) != 0 && f.Exes.Count > 1) f.Pick = (f.Pick + ((b & 8) != 0 ? 1 : f.Exes.Count - 1)) % f.Exes.Count;
        if ((b & 0x8000) != 0 && !f.Added) StartRename();
        if ((b & 0x1000) != 0 && !f.Added) { note = "Adding " + f.Name + "…"; Invalidate(); Update(); note = Add(f); f.Added = note.StartsWith("Added"); }
        if ((b & 3) != 0) note = "";
        Invalidate();
    }
    void StartRename()
    {
        float u = Math.Min(ClientSize.Height / 1080f, ClientSize.Width / 1920f);
        rename = new TextBox { Text = found[sel].Name, Font = new Font("Segoe UI", 34 * u, GraphicsUnit.Pixel), BackColor = rowOn, ForeColor = ink, BorderStyle = BorderStyle.None,
            Width = (int)(1100 * u), Left = (int)((ClientSize.Width - 1100 * u) / 2), Top = (int)(ClientSize.Height * 0.84f) };
        Controls.Add(rename); rename.Focus(); rename.SelectAll(); note = "Type the name (L3+Start opens the keyboard), Start or Enter saves";
    }
    void EndRename(bool keep)
    {
        if (keep && rename.Text.Trim().Length > 0) found[sel].Name = rename.Text.Trim();
        Controls.Remove(rename); rename.Dispose(); rename = null; note = ""; Focus(); Invalidate();
    }
    void Poll()
    {
        XSTATE s; int b = 0; for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0) { b |= s.Pad.Buttons; if (s.Pad.LX < -16000) b |= 4; if (s.Pad.LX > 16000) b |= 8; if (s.Pad.LY > 16000) b |= 1; if (s.Pad.LY < -16000) b |= 2; }
        int pressed = b & ~last; last = (ushort)b;
        if (rename != null) { if ((pressed & 0x10) != 0) EndRename(true); else if ((pressed & 0x2000) != 0) EndRename(false); return; }   // Start saves, B cancels
        int dir = b & 15;
        if (dir != held) { held = dir; repeatAt = DateTime.Now.AddMilliseconds(450); }
        else if (dir != 0 && DateTime.Now >= repeatAt) { repeatAt = DateTime.Now.AddMilliseconds(120); pressed |= dir; }
        if (pressed != 0) Press(pressed);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float W = ClientSize.Width, H = ClientSize.Height, u = Math.Min(H / 1080f, W / 1920f), x = (W - 1300 * u) / 2, rh = 96 * u;
        using (var title = new Font("Segoe UI Semibold", 44 * u, GraphicsUnit.Pixel)) using (var label = new Font("Segoe UI Semibold", 30 * u, GraphicsUnit.Pixel))
        using (var small = new Font("Segoe UI", 22 * u, GraphicsUnit.Pixel)) using (var inkB = new SolidBrush(ink)) using (var muteB = new SolidBrush(mute)) using (var greenB = new SolidBrush(green))
        {
            g.DrawString("Add game", title, inkB, x, 70 * u);
            int rows = (int)((H * 0.62f) / (rh + 12 * u)); if (sel < top) top = sel; if (sel >= top + rows) top = sel - rows + 1;
            for (int i = top; i < Math.Min(found.Count, top + rows); i++)
            {
                var f = found[i]; float y = 170 * u + (i - top) * (rh + 12 * u); bool on = i == sel;
                using (var br = new SolidBrush(on ? rowOn : row)) g.FillRectangle(br, x, y, 1300 * u, rh);
                g.DrawString(f.Name, label, on ? inkB : muteB, x + 30 * u, y + 12 * u);
                string exe = f.Exes[f.Pick].Substring(f.Folder.Length).TrimStart('\\') + (f.Exes.Count > 1 ? "   ◀ " + (f.Pick + 1) + " of " + f.Exes.Count + " ▶" : "");
                g.DrawString(exe, small, muteB, x + 30 * u, y + 54 * u);
                if (f.Added) { var a = g.MeasureString("Added", label); g.DrawString("Added", label, greenB, x + 1270 * u - a.Width, y + 26 * u); }
            }
            string hint = note.Length > 0 ? note : scanning ? "Looking for games…" : KA + "  add        " + KY + "  rename        ◀ ▶  other program        " + KB + "  done";
            var hs = g.MeasureString(hint, small); g.DrawString(hint, small, note.Length > 0 ? inkB : muteB, (W - hs.Width) / 2, H * 0.92f);
        }
    }

    [STAThread]
    static void Main() { SetProcessDPIAware(); Application.EnableVisualStyles(); Application.Run(new AddGame()); }
}
