// VideoLinks: Firefox's native messaging host for the "my-console video links" extension. It gets one video link and
// starts mpv full screen on it. Pixeldrain pages resolve to the file, a Pixeldrain list opens as a playlist at the
// first video not yet watched, and One Pace's /go/ links resolve to the Pixeldrain file or list they point at.
// Only https links that answer as video without the browser's cookies; anything else answers ok=false and the
// extension opens the link in the browser as usual.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

static class VideoLinks
{
    const string Mpv = @"C:\ProgramData\mpv\mpv.exe";
    const string Watched = @"C:\ProgramData\mpv\watch_later\watched.txt";   // written by portable_config\scripts\watched.lua

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcess(string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string dir, ref StartupInfo si, out ProcessInfo pi);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo { public int cb; public string reserved, desktop, title; public int x, y, w, h, xChars, yChars, fill, flags; public short show, reserved2; public IntPtr reserved3, stdIn, stdOut, stdErr; }
    struct ProcessInfo { public IntPtr process, thread; public int pid, tid; }

    static int Main()
    {
        var input = Console.OpenStandardInput(); var output = Console.OpenStandardOutput();
        var len = new byte[4]; if (Read(input, len) < 4) return 1;
        int n = BitConverter.ToInt32(len, 0); if (n <= 0 || n > 65536) return 1;
        var msg = new byte[n]; if (Read(input, msg) < n) return 1;
        var m = Regex.Match(Encoding.UTF8.GetString(msg), "\"url\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
        bool ok = false;
        try { if (m.Success) ok = Play(Regex.Unescape(m.Groups[1].Value)); } catch { }
        var reply = Encoding.UTF8.GetBytes(ok ? "{\"ok\":true}" : "{\"ok\":false}");
        output.Write(BitConverter.GetBytes(reply.Length), 0, 4); output.Write(reply, 0, reply.Length); output.Flush();
        return 0;
    }

    static int Read(Stream s, byte[] b)
    {
        int got = 0, r;
        while (got < b.Length && (r = s.Read(b, got, b.Length - got)) > 0) got += r;
        return got;
    }

    static bool Play(string link)
    {
        Uri u;
        if (!Uri.TryCreate(link, UriKind.Absolute, out u) || u.Scheme != "https" || !File.Exists(Mpv)) return false;
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        // One Pace episode link (/go/wano-19?lang=..): play its arc's list from that episode, so the next ones follow
        var ep = Regex.Match(u.AbsolutePath, @"^/go/([a-z-]+?)-\d+(?:\.\d+)?$");
        if (u.Host == "onepace.net" && ep.Success && u.Query.Contains("res="))
        {
            var file = Resolve(u); var arc = Resolve(new Uri(u, "/go/" + ep.Groups[1].Value + u.Query));
            var f = Regex.Match(file.Host + file.AbsolutePath, @"^pixeldrain\.(?:net|com)/(?:u|api/file)/(\w+)");
            var l = Regex.Match(arc.Host + arc.AbsolutePath, @"^pixeldrain\.(?:net|com)/l/(\w+)");
            if (f.Success && l.Success && PlayList(l.Groups[1].Value, f.Groups[1].Value)) return true;
        }
        u = Resolve(u);
        if (u.Scheme != "https") return false;
        var list = Regex.Match(u.Host + u.AbsolutePath, @"^pixeldrain\.(?:net|com)/l/(\w+)");
        if (list.Success) return PlayList(list.Groups[1].Value, null);
        string title = null;
        var px = Regex.Match(u.Host + u.AbsolutePath, @"^pixeldrain\.(?:net|com)/(?:u|api/file)/(\w+)");
        if (px.Success)
        {
            u = new Uri("https://pixeldrain.net/api/file/" + px.Groups[1].Value);
            try
            {
                using (var w = new WebClient())
                {
                    w.Headers[HttpRequestHeader.UserAgent] = "my-console"; w.Encoding = Encoding.UTF8;
                    var t = Regex.Match(w.DownloadString(u.AbsoluteUri + "/info"), "\"name\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                    if (t.Success) title = Regex.Replace(Regex.Unescape(t.Groups[1].Value), @"\.\w+$|[""\\]", "");
                }
            }
            catch { }
        }
        else if (!Regex.IsMatch(u.AbsolutePath, @"\.(mkv|mp4|webm|m4v|mov|avi)$", RegexOptions.IgnoreCase) || !Playable(u)) return false;
        return Start((title != null ? "--force-media-title=\"" + title + "\" " : "") + "-- \"" + u.AbsoluteUri + "\"");
    }

    // follows One Pace's /go/ redirect to the file or list it points at
    static Uri Resolve(Uri u)
    {
        for (int i = 0; i < 5 && u.Host == "onepace.net"; i++)
        {
            var q = (HttpWebRequest)WebRequest.Create(u); q.AllowAutoRedirect = false; q.UserAgent = "my-console"; q.Timeout = 10000;
            using (var r = (HttpWebResponse)q.GetResponse())
            {
                var loc = r.Headers["Location"]; if (loc == null) break;
                u = new Uri(u, loc);
            }
        }
        return u;
    }

    // the link answers as a video file without cookies (a sign-in page or an error stays in the browser)
    static bool Playable(Uri u)
    {
        try
        {
            var q = (HttpWebRequest)WebRequest.Create(u); q.UserAgent = "my-console"; q.Timeout = 10000; q.AddRange(0, 0);
            using (var r = (HttpWebResponse)q.GetResponse())
            {
                var t = (r.ContentType ?? "").ToLowerInvariant();
                return r.ResponseUri.Scheme == "https" && (t.StartsWith("video/") || t.StartsWith("application/octet-stream") || t.Contains("matroska"));
            }
        }
        catch { return false; }
    }

    // Firefox ends everything in the helper's job when it answers, so mpv breaks away from that job
    static bool Start(string args)
    {
        AllowSetForegroundWindow(-1);   // mpv comes to the front over the browser
        var si = new StartupInfo { cb = Marshal.SizeOf(typeof(StartupInfo)) }; ProcessInfo pi;
        if (!CreateProcess(Mpv, new StringBuilder("\"" + Mpv + "\" " + args), IntPtr.Zero, IntPtr.Zero, false, 0x01000000, IntPtr.Zero, null, ref si, out pi)
            && !CreateProcess(Mpv, new StringBuilder("\"" + Mpv + "\" " + args), IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, null, ref si, out pi))   // a job that allows no breakaway
            return false;
        CloseHandle(pi.process); CloseHandle(pi.thread);
        return true;
    }

    // The list as an .m3u with episode names, starting at the given file or after the furthest one watched.lua marked
    // (a skipped or half-watched episode earlier on doesn't pull you back to it)
    static bool PlayList(string id, string from)
    {
        string json;
        using (var w = new WebClient()) { w.Headers[HttpRequestHeader.UserAgent] = "my-console"; w.Encoding = Encoding.UTF8; json = w.DownloadString("https://pixeldrain.net/api/list/" + id); }
        var files = ((IDictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json))["files"] as object[];
        if (files == null || files.Length == 0) return false;
        var seen = new HashSet<string>(File.Exists(Watched) ? File.ReadAllLines(Watched) : new string[0]);
        var m3u = new StringBuilder("#EXTM3U\n"); int start = -1;
        for (int i = 0; i < files.Length; i++)
        {
            var f = (IDictionary<string, object>)files[i];
            var url = "https://pixeldrain.net/api/file/" + Regex.Replace(f["id"] + "", @"\W", "");
            m3u.Append("#EXTINF:-1," + Regex.Replace(f["name"] + "", @"\.\w+$|[\r\n]", "") + "\n" + url + "\n");
            if (from != null ? f["id"] + "" == from : seen.Contains(url)) start = from != null ? i : i + 1;
        }
        if (from == null && start >= files.Length) start = 0;   // the whole list watched: from the top
        if (from != null && start < 0) return false;
        var path = Path.Combine(Path.GetTempPath(), "my-console-" + id + ".m3u");
        File.WriteAllText(path, m3u.ToString(), new UTF8Encoding(false));
        return Start("--playlist-start=" + Math.Max(start, 0) + " -- \"" + path + "\"");
    }
}
