// Album Screensaver: streams a shared Google Photos album as a Windows screensaver.
// Nothing is written to disk except the hide list. Config: C:\ProgramData\AlbumScreensaver\config.ini
//   album=<share link>          the album to show
//   hidealbum=<share link>      optional: photos also in this album are skipped
//   seconds=10                  time per photo
// Hide list: hidden.txt (one "timestamp:width:height" per line). Controller LB+RB while a photo shows adds it.
// Slideshow:  Slideshow.exe (a copy of this .scr) /show "<share link>" [seconds]  an album as an app, not a screensaver, with music
// playing elsewhere: it keeps the screen on, ○/Esc/Alt+F4 close it, ← → change photo, □ play/pause, L1/R1 skip track.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

public class Photo { public string Url; public string Sig; public bool Video; }   // Video: Url + "=m37" (1080p) or "=m22" (720p) streams it

public static class Album
{
    const string UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Safari/537.36";
    static JavaScriptSerializer Js() { var j = new JavaScriptSerializer(); j.MaxJsonLength = int.MaxValue; j.RecursionLimit = 1000; return j; }

    static string Get(string url, out string finalUrl)
    {
        var req = (HttpWebRequest)WebRequest.Create(url);
        req.UserAgent = UA; req.Timeout = 20000; req.AllowAutoRedirect = true;
        using (var r = (HttpWebResponse)req.GetResponse())
        using (var s = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
        { finalUrl = r.ResponseUri.AbsoluteUri; return s.ReadToEnd(); }
    }

    static string Post(string url, string body)
    {
        var req = (HttpWebRequest)WebRequest.Create(url);
        req.UserAgent = UA; req.Timeout = 20000; req.Method = "POST";
        req.ContentType = "application/x-www-form-urlencoded;charset=UTF-8";
        var b = Encoding.UTF8.GetBytes(body);
        using (var s = req.GetRequestStream()) s.Write(b, 0, b.Length);
        using (var r = req.GetResponse())
        using (var s = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) return s.ReadToEnd();
    }

    static void AddItems(List<Photo> list, object[] items, bool videos)
    {
        if (items == null) return;
        foreach (object o in items)
        {
            var it = o as object[]; if (it == null || it.Length < 3) continue;
            var meta = it[it.Length - 1] as IDictionary<string, object>;
            bool video = meta != null && meta.ContainsKey("76647426");
            if (video && !videos) continue;                                      // the screensaver shows photos only
            var img = it[1] as object[]; if (img == null) continue;
            list.Add(new Photo { Url = (string)img[0], Video = video, Sig = Convert.ToString(it[2]) + ":" + Convert.ToString(img[1]) + ":" + Convert.ToString(img[2]) });
        }
    }

    // Calls onPage after each page so the slideshow can start before the whole album is listed.
    public static void Load(string link, Action<List<Photo>> onPage, bool videos = false)
    {
        var js = Js(); string final;
        string html = Get(link, out final);
        var km = Regex.Match(final, @"[?&]key=([\w-]+)");
        var m = Regex.Match(html, @"AF_initDataCallback\(\{key: 'ds:1'.*?data:(.*?), sideChannel: \{\}\}\);</script>", RegexOptions.Singleline);
        if (!m.Success || !km.Success) throw new Exception("album data not found");
        var d = (object[])js.DeserializeObject(m.Groups[1].Value);
        string albumId = (string)((object[])d[3])[0];
        var page = new List<Photo>(); AddItems(page, d[1] as object[], videos); onPage(page);
        string tok = d[2] as string;
        while (!string.IsNullOrEmpty(tok))
        {
            string inner = js.Serialize(new object[] { albumId, tok, null, km.Groups[1].Value });
            string freq = js.Serialize(new object[] { new object[] { new object[] { "snAcKc", inner, null, "generic" } } });
            string t = Post("https://photos.google.com/_/PhotosUi/data/batchexecute?rpcids=snAcKc&source-path=/share/" + albumId,
                            "f.req=" + Uri.EscapeDataString(freq));
            var outer = (object[])js.DeserializeObject(t.Substring(t.IndexOf('\n') + 1));
            object[] p = null;
            foreach (object x in outer) { var a = x as object[]; if (a != null && a.Length > 2 && "wrb.fr".Equals(a[0])) { p = (object[])js.DeserializeObject((string)a[2]); break; } }
            if (p == null) break;
            page = new List<Photo>(); AddItems(page, p[1] as object[], videos); onPage(page);
            tok = p[2] as string;
        }
    }

    public static byte[] Download(string url)
    {
        using (var wc = new WebClient()) { wc.Headers[HttpRequestHeader.UserAgent] = UA; return wc.DownloadData(url); }
    }
}

public class SaverForm : Form
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);
    const ushort LB = 0x0100, RB = 0x0200, LEFT = 0x0004, RIGHT = 0x0008, B = 0x2000, X = 0x4000;
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    // A power request shows in powercfg /requests, which my-console's Idle Sleep checks before sleeping
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct REASON { public uint Version, Flags; public string Text; }
    [DllImport("kernel32.dll")] static extern IntPtr PowerCreateRequest(ref REASON r);
    [DllImport("kernel32.dll")] static extern bool PowerSetRequest(IntPtr h, int type);
    [DllImport("kernel32.dll")] static extern bool PowerClearRequest(IntPtr h, int type);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    IntPtr awake = IntPtr.Zero;

    static readonly string Dir = @"C:\ProgramData\AlbumScreensaver";
    readonly Dictionary<string, string> cfg;
    readonly Random rng = new Random();
    readonly object gate = new object();
    readonly List<Photo> photos = new List<Photo>();
    readonly HashSet<string> hidden = new HashSet<string>();
    readonly HashSet<string> seen = new HashSet<string>();
    readonly Queue<Photo> fresh = new Queue<Photo>();   // added to the album since the slideshow started
    readonly Queue<KeyValuePair<Photo, Bitmap>> ready = new Queue<KeyValuePair<Photo, Bitmap>>();
    Bitmap cur, next; Photo curPhoto; float fade = 1f;
    DateTime shownAt = DateTime.MinValue, toastUntil = DateTime.MinValue, exitAt = DateTime.MaxValue;
    string toast = "";
    Point? mouseStart;
    bool[] padSeen = new bool[4]; XGAMEPAD[] padBase = new XGAMEPAD[4];
    readonly bool show;                               // slideshow: an app, not a screensaver
    readonly List<Photo> history = new List<Photo>(); volatile Photo back; Bitmap backFrame;
    ushort showLast; DateTime bumperAt = DateTime.MaxValue; ushort bumper; DateTime stepAt = DateTime.MinValue;
    DateTime comboWindowUntil = DateTime.MinValue; bool comboFired;
    volatile bool closing, failed;
    // Videos (slideshow only) play muted in this window through the console's mpv, then the slideshow carries on
    static readonly string Mpv = File.Exists(@"C:\ProgramData\mpv\mpv.exe") ? @"C:\ProgramData\mpv\mpv.exe" : null;
    System.Diagnostics.Process player; DateTime playStarted; bool videoTried;
    readonly Panel host = new Panel { Dock = DockStyle.Fill, BackColor = Color.Black, Visible = false };   // mpv draws here, not over the form's own painting
    volatile bool playing; volatile string videoUrl; volatile bool probing; Photo probed;
    int seconds = 10;
    Size screen;

    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.Style |= 0x02000000; return p; } }   // WS_CLIPCHILDREN: painting leaves mpv's window alone
    public SaverForm(Dictionary<string, string> cfg, bool show = false)
    {
        this.cfg = cfg; this.show = show;
        int s; if (cfg.ContainsKey("seconds") && int.TryParse(cfg["seconds"], out s) && s >= 3) seconds = s;
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
        Bounds = Screen.PrimaryScreen.Bounds; screen = Bounds.Size;
        BackColor = Color.Black; TopMost = !show; ShowInTaskbar = show; KeyPreview = true;
        if (show)
        {
            Text = "Slideshow"; Shown += (o, e) => Activate();
            SetThreadExecutionState(0x80000003);   // screen and PC stay on: no screensaver, no sleep
            var r = new REASON { Version = 0, Flags = 1, Text = "Slideshow" }; awake = PowerCreateRequest(ref r);
            if (awake != IntPtr.Zero && awake != new IntPtr(-1)) { PowerSetRequest(awake, 0); PowerSetRequest(awake, 1); }   // display + system
        }   // a normal window the app switcher lists; screen stays on
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        if (show) Controls.Add(host);
        Cursor.Hide();
        try { foreach (var l in File.ReadAllLines(Path.Combine(Dir, "hidden.txt"))) if (l.Trim().Length > 0) hidden.Add(l.Trim()); } catch { }

        if (show) KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape) Quit("esc"); else if (e.KeyCode == Keys.Right) Step(1); else if (e.KeyCode == Keys.Left) Step(-1); };   // Alt+F4 closes it as any window
        else KeyDown += (o, e) => { Log("key " + e.KeyCode); RequestExit(); };
        if (!show) MouseDown += (o, e) => { Log("mouse click"); RequestExit(); };
        if (!show) MouseMove += (o, e) => { if (mouseStart == null) mouseStart = e.Location; else if (Math.Abs(e.X - mouseStart.Value.X) + Math.Abs(e.Y - mouseStart.Value.Y) > 20) { Log("mouse move"); RequestExit(); } };

        var t = new System.Windows.Forms.Timer { Interval = 33 }; t.Tick += Tick; t.Start();
        Log("start, screen " + screen.Width + "x" + screen.Height);
        new Thread(LoadList) { IsBackground = true }.Start();
        new Thread(Prefetch) { IsBackground = true }.Start();
    }

    // Keyboard/mouse input wakes after a short delay, so a controller combo (which JoyXoff may also turn into keys) can cancel it.
    public static void Log(string m) { try { File.AppendAllText(Path.Combine(Dir, "last.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " " + m + Environment.NewLine); } catch { } }
    void Quit(string why) { Log("exit: " + why); closing = true; Close(); }
    void RequestExit() { if (exitAt == DateTime.MaxValue) exitAt = DateTime.Now.AddMilliseconds(350); }

    void LoadList()
    {
        try
        {
            var skip = new HashSet<string>();
            string ha; if (cfg.TryGetValue("hidealbum", out ha) && ha.StartsWith("http"))
                try { Album.Load(ha, pg => { foreach (var p in pg) skip.Add(p.Sig); }); } catch { }
            Album.Load(cfg["album"], pg => { lock (gate) photos.AddRange(pg.Where(p => !skip.Contains(p.Sig))); }, show && Mpv != null);
            lock (gate) Log("album: " + photos.Count + " items, " + photos.Count(x => x.Video) + " videos");
        }
        catch (Exception ex) { Log("load error: " + ex.Message); lock (gate) if (photos.Count == 0) failed = true; }
        // slideshow: photos added to the album while it runs show up within 10 minutes, and go to the front of the queue
        while (show && !closing)
        {
            Thread.Sleep(TimeSpan.FromMinutes(10));
            try
            {
                var found = new List<Photo>();
                Album.Load(cfg["album"], pg => found.AddRange(pg), Mpv != null);
                lock (gate)
                {
                    var known = new HashSet<string>(photos.Select(x => x.Sig));
                    var added = found.Where(x => !known.Contains(x.Sig)).ToList();
                    photos.AddRange(added); foreach (var x in added) fresh.Enqueue(x);
                    if (added.Count > 0) Log("album: " + added.Count + " new");
                }
            }
            catch (Exception ex) { Log("refresh error: " + ex.Message); }
        }
    }

    Photo PickNext()
    {
        lock (gate)
        {
            while (fresh.Count > 0) { var f = fresh.Dequeue(); if (!hidden.Contains(f.Sig)) { seen.Add(f.Sig); return f; } }   // new in the album: next
            var pool = photos.Where(p => !hidden.Contains(p.Sig) && !seen.Contains(p.Sig)).ToList();
            if (pool.Count == 0) { seen.Clear(); pool = photos.Where(p => !hidden.Contains(p.Sig)).ToList(); }
            if (pool.Count == 0) return null;
            var pick = pool[rng.Next(pool.Count)]; seen.Add(pick.Sig); return pick;
        }
    }

    void Prefetch()
    {
        while (!closing)
        {
            var want = back;
            if (want != null)
            {
                back = null;
                try { var bytes = Album.Download(want.Url + "=w" + screen.Width + "-h" + screen.Height); using (var ms = new MemoryStream(bytes)) using (var img = Image.FromStream(ms)) { var f = Compose(img); lock (gate) { if (backFrame != null) backFrame.Dispose(); backFrame = f; } } } catch { }
                continue;
            }
            int n; lock (gate) n = ready.Count;
            Photo p = n < 2 ? PickNext() : null;
            if (p == null) { Thread.Sleep(200); continue; }
            try
            {
                var bytes = Album.Download(p.Url + "=w" + screen.Width + "-h" + screen.Height);
                using (var ms = new MemoryStream(bytes)) using (var img = Image.FromStream(ms))
                {
                    var frame = Compose(img);
                    lock (gate) ready.Enqueue(new KeyValuePair<Photo, Bitmap>(p, frame));
                }
            }
            catch { Thread.Sleep(500); }
        }
    }

    // Photo fitted to the screen over a blurred, darkened fill of itself.
    Bitmap Compose(Image img)
    {
        var bmp = new Bitmap(screen.Width, screen.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Black);
            float cover = Math.Max((float)screen.Width / img.Width, (float)screen.Height / img.Height);
            using (var tiny = new Bitmap(Math.Max(1, img.Width / 24), Math.Max(1, img.Height / 24)))
            {
                using (var tg = Graphics.FromImage(tiny)) { tg.InterpolationMode = InterpolationMode.HighQualityBilinear; tg.DrawImage(img, 0, 0, tiny.Width, tiny.Height); }
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                float w = img.Width * cover, h = img.Height * cover;
                g.DrawImage(tiny, (screen.Width - w) / 2, (screen.Height - h) / 2, w, h);
            }
            using (var dim = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillRectangle(dim, 0, 0, screen.Width, screen.Height);
            float fit = Math.Min((float)screen.Width / img.Width, (float)screen.Height / img.Height);
            float fw = img.Width * fit, fh = img.Height * fit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, (screen.Width - fw) / 2, (screen.Height - fh) / 2, fw, fh);
        }
        return bmp;
    }

    // Slideshow buttons: nothing closes it but ○ (and Esc/Alt+F4); music keys go to whatever plays (Spotify)
    void PollShow()
    {
        ushort b = 0; short lx = 0;
        for (int i = 0; i < 4; i++) { XSTATE s; if (XInputGetState(i, out s) == 0) { b |= s.Pad.Buttons; if (Math.Abs((int)s.Pad.LX) > Math.Abs((int)lx)) lx = s.Pad.LX; } }
        if (lx < -20000) b |= LEFT; if (lx > 20000) b |= RIGHT;
        ushort down = (ushort)(b & ~showLast); showLast = b;
        if ((down & B) != 0) { Quit("circle"); return; }
        if ((down & X) != 0) Media(0xB3, "Play / pause");
        if ((down & RIGHT) != 0) Step(1); if ((down & LEFT) != 0) Step(-1);
        if ((b & LB) != 0 && (b & RB) != 0) { if (bumper != 0) { bumper = 0; HideCurrent(); } bumperAt = DateTime.MaxValue; return; }   // both: hide this photo
        if ((down & (LB | RB)) != 0) { bumper = (ushort)(down & (LB | RB)); bumperAt = DateTime.Now.AddMilliseconds(250); }   // one: wait a moment for the other
        if (bumper != 0 && DateTime.Now >= bumperAt) { Media(bumper == LB ? (byte)0xB1 : (byte)0xB0, bumper == LB ? "Previous track" : "Next track"); bumper = 0; bumperAt = DateTime.MaxValue; }
    }
    void Media(byte vk, string what) { keybd_event(vk, 0, 1, IntPtr.Zero); keybd_event(vk, 0, 3, IntPtr.Zero); toast = what; toastUntil = DateTime.Now.AddSeconds(1.5); }
    // ← back to the photo before, → on to the next one
    void Step(int dir)
    {
        if ((DateTime.Now - stepAt).TotalMilliseconds < 300) return; stepAt = DateTime.Now;
        StopVideo();
        if (dir > 0) { shownAt = DateTime.MinValue; return; }
        lock (gate) if (history.Count >= 2) { history.RemoveAt(history.Count - 1); back = history[history.Count - 1]; }
    }

    void PollPads()
    {
        if (show) { PollShow(); return; }
        for (int i = 0; i < 4; i++)
        {
            XSTATE s; if (XInputGetState(i, out s) != 0) { padSeen[i] = false; continue; }
            if (!padSeen[i]) { padSeen[i] = true; padBase[i] = s.Pad; continue; }
            var b = padBase[i]; var p = s.Pad;
            if ((p.Buttons & LB) != 0 && (p.Buttons & RB) != 0)
            {
                if (!comboFired) { comboFired = true; HideCurrent(); }
                exitAt = DateTime.MaxValue; comboWindowUntil = DateTime.Now.AddMilliseconds(400);
                padBase[i] = p; continue;
            }
            if (p.Buttons == 0) comboFired = false;
            bool pressedOther = (p.Buttons & ~b.Buttons & ~(LB | RB)) != 0;
            bool shoulderOnly = (p.Buttons & ~(LB | RB)) == 0 && (p.Buttons & ~b.Buttons) != 0;
            bool stick = Math.Abs(p.LX - b.LX) > 12000 || Math.Abs(p.LY - b.LY) > 12000 || Math.Abs(p.RX - b.RX) > 12000 || Math.Abs(p.RY - b.RY) > 12000 || p.LT > 100 || p.RT > 100;
            if (pressedOther || stick) { Quit("controller pad " + i + " buttons=" + p.Buttons.ToString("X") + " base=" + b.Buttons.ToString("X") + " LX=" + p.LX + " LY=" + p.LY + " RX=" + p.RX + " RY=" + p.RY + " LT=" + p.LT + " RT=" + p.RT); return; }
            if (shoulderOnly) RequestExit();     // single bumper: wait briefly in case the other one follows
            padBase[i] = p;
        }
    }

    void HideCurrent()
    {
        if (curPhoto == null) return;
        StopVideo(); hidden.Add(curPhoto.Sig);
        try { File.AppendAllText(Path.Combine(Dir, "hidden.txt"), curPhoto.Sig + Environment.NewLine); } catch { }
        toast = "Hidden - won't show again"; toastUntil = DateTime.Now.AddSeconds(2);
        shownAt = DateTime.MinValue;    // move on right away
    }

    void Tick(object sender, EventArgs e)
    {
        if (closing) return;
        PollPads(); if (closing) return;
        if (DateTime.Now >= exitAt && DateTime.Now >= comboWindowUntil) { Quit(show ? "could not load" : "keyboard/mouse"); return; }
        if (failed && show) { if (toast != "Couldn't load the album") { toast = "Couldn't load the album"; toastUntil = DateTime.Now.AddSeconds(5); exitAt = toastUntil; Invalidate(); } return; }
        if (failed) { Log("album load failed, falling back"); Fallback(); Quit("fallback"); return; }
        Bitmap bf = null; lock (gate) if (backFrame != null && next == null) { bf = backFrame; backFrame = null; }
        if (bf != null) { next = bf; lock (gate) curPhoto = history[history.Count - 1]; videoTried = false; fade = 0f; shownAt = DateTime.Now; }
        if (next != null)
        {
            fade = Math.Min(1f, fade + 0.04f);
            if (fade >= 1f) { if (cur != null) cur.Dispose(); cur = next; next = null; }
            Invalidate();
        }
        else if (player != null)   // a video plays: the slideshow waits for it (3 min at most)
        {
            bool done; try { done = player.HasExited; } catch { done = true; }
            if (done || (DateTime.Now - playStarted).TotalMinutes >= 3) { StopVideo(); shownAt = DateTime.MinValue; }
            else if (!playing && (DateTime.Now - playStarted).TotalSeconds >= 10) { Log("video never started"); StopVideo(); shownAt = DateTime.MinValue; }   // stuck: never a black screen
            else if (playing && !host.Visible) host.Visible = true;
        }
        else if (probing) { }   // finding a stream that answers
        else if (videoUrl != null) { var u = videoUrl; videoUrl = null; if (probed == curPhoto) PlayVideo(u); }   // not if ← → moved on meanwhile
        else if (curPhoto != null && curPhoto.Video && Mpv != null && shownAt > DateTime.MinValue && !videoTried) { videoTried = true; FindStream(curPhoto); }
        else if ((DateTime.Now - shownAt).TotalSeconds >= seconds || cur == null)
        {
            KeyValuePair<Photo, Bitmap> kv = default(KeyValuePair<Photo, Bitmap>); bool got = false;
            lock (gate) if (ready.Count > 0) { kv = ready.Dequeue(); got = true; }
            if (got) { next = kv.Value; curPhoto = kv.Key; videoTried = false; fade = 0f; shownAt = DateTime.Now; lock (gate) { history.Add(kv.Key); if (history.Count > 200) history.RemoveAt(0); } }
        }
        if (DateTime.Now < toastUntil.AddMilliseconds(100)) Invalidate();
    }

    // Google's video servers allow seeking for "=m37" (1080p), "=m22" (720p) and "=m18" (360p); not every video has all of them,
    // and "=dv" (the original file) can't be seeked, so mpv can't read it. The first that answers a range request is used.
    static readonly string[] VideoUrls = { "=m37", "=m22", "=m18" };
    void FindStream(Photo p)
    {
        probing = true; probed = p;
        new Thread(() =>
        {
            string found = null;
            foreach (var suf in VideoUrls)
            {
                try
                {
                    var r = (HttpWebRequest)WebRequest.Create(p.Url + suf); r.AddRange(0, 1023); r.UserAgent = "Mozilla/5.0"; r.Timeout = 10000;
                    using (var resp = (HttpWebResponse)r.GetResponse()) if ((int)resp.StatusCode == 206) { found = p.Url + suf; break; }
                }
                catch { }
            }
            if (found == null) { Log("video: no stream"); shownAt = DateTime.MinValue; }
            videoUrl = found; probing = false;
        }) { IsBackground = true }.Start();
    }
    void PlayVideo(string url)
    {
        // muted (no audio stream at all, so the music and the sound setup are untouched), mpv's own config, keys and pad off;
        // --idle=no and --force-window=no make a stream that fails end mpv instead of leaving an empty black window;
        // the status line is off but messages stay on: --term-playing-msg is how the slideshow knows the video started
        string a = "--no-config --no-audio --no-osc --no-input-default-bindings --input-vo-keyboard=no --no-input-gamepad --term-status-msg=" +
                   " --idle=no --force-window=no --keep-open=no --hwdec=auto --length=180 --term-playing-msg=PLAYING --wid=" + host.Handle.ToInt64() + " \"" + url + "\"";
        try
        {
            playing = false;
            var psi = new System.Diagnostics.ProcessStartInfo(Mpv, a) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            player = System.Diagnostics.Process.Start(psi); playStarted = DateTime.Now; Log("video");
            player.OutputDataReceived += (o, e) => { if (e.Data != null && e.Data.Contains("PLAYING")) playing = true; };
            player.BeginOutputReadLine();
        }
        catch (Exception ex) { Log("video failed: " + ex.Message); player = null; shownAt = DateTime.MinValue; }
    }
    void StopVideo() { var pl = player; player = null; playing = false; host.Visible = false; if (pl == null) return; try { if (!pl.HasExited) pl.Kill(); } catch { } pl.Dispose(); Invalidate(); }

    static void Fallback()
    {
        try { System.Diagnostics.Process.Start(Path.Combine(Environment.SystemDirectory, "PhotoScreensaver.scr"), "/s"); } catch { }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Color.Black);
        if (cur != null) g.DrawImageUnscaled(cur, 0, 0);
        if (next != null)
        {
            var cm = new ColorMatrix { Matrix33 = fade };
            using (var ia = new ImageAttributes()) { ia.SetColorMatrix(cm); g.DrawImage(next, new Rectangle(0, 0, screen.Width, screen.Height), 0, 0, screen.Width, screen.Height, GraphicsUnit.Pixel, ia); }
        }
        if (DateTime.Now < toastUntil)
        {
            using (var f = new Font("Segoe UI", 20f)) using (var bg = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
            {
                var sz = g.MeasureString(toast, f); float x = (screen.Width - sz.Width) / 2, y = screen.Height - sz.Height - 60;
                g.FillRectangle(bg, x - 20, y - 10, sz.Width + 40, sz.Height + 20); g.DrawString(toast, f, Brushes.White, x, y);
            }
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { closing = true; StopVideo(); Cursor.Show(); if (show) { SetThreadExecutionState(0x80000000); if (awake != IntPtr.Zero && awake != new IntPtr(-1)) { PowerClearRequest(awake, 0); PowerClearRequest(awake, 1); CloseHandle(awake); } } base.OnFormClosed(e); }
}

public static class Program
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    public static void Main(string[] args)
    {
        string a = args.Length > 0 ? args[0].ToLowerInvariant().Trim() : "/c";
        if (a.StartsWith("/p")) return;                                   // no mini preview
        if ((a == "/show" || a == "--show") && args.Length > 1 && args[1].StartsWith("http"))
        {
            bool one;
            using (new Mutex(true, "Local\\AlbumSlideshow", out one))
            {
                if (!one) return;
                SetProcessDPIAware(); ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                var sc = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "album", args[1] } };
                int secs; if (args.Length > 2 && int.TryParse(args[2], out secs)) sc["seconds"] = secs.ToString();
                Application.EnableVisualStyles(); Application.Run(new SaverForm(sc, true));
            }
            return;
        }
        string dir = @"C:\ProgramData\AlbumScreensaver";
        if (a.StartsWith("/c"))
        {
            MessageBox.Show("Settings are in " + dir + "\\config.ini\nHidden photos are listed in hidden.txt\n\nWhile it runs: LB+RB hides the current photo.", "Album Screensaver");
            return;
        }
        bool created;
        using (new Mutex(true, "Local\\AlbumScreensaver", out created))
        {
            if (!created) return;
            SetProcessDPIAware();
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var cfg = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try { foreach (var l in File.ReadAllLines(Path.Combine(dir, "config.ini"))) { int i = l.IndexOf('='); if (i > 0) cfg[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim(); } } catch { }
            if (!cfg.ContainsKey("album")) { System.Diagnostics.Process.Start(Path.Combine(Environment.SystemDirectory, "PhotoScreensaver.scr"), "/s"); return; }
            Application.EnableVisualStyles();
            Application.Run(new SaverForm(cfg));
        }
    }
}
