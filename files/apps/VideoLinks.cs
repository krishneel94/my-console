// VideoLinks: Edge's native messaging host for the "my-console video links" extension. It gets one video link,
// resolves One Pace's /go/ redirect and Pixeldrain pages to the file itself, and starts mpv full screen on it.
// Only https video files; anything else answers ok=false and the extension opens the link in the browser.
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

static class VideoLinks
{
    const string Mpv = @"C:\ProgramData\mpv\mpv.exe";

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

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
        for (int i = 0; i < 5 && u.Host == "onepace.net"; i++)   // an episode link redirects to its file
        {
            var q = (HttpWebRequest)WebRequest.Create(u); q.AllowAutoRedirect = false; q.UserAgent = "my-console"; q.Timeout = 10000;
            using (var r = (HttpWebResponse)q.GetResponse())
            {
                var loc = r.Headers["Location"]; if (loc == null) break;
                u = new Uri(u, loc);
            }
        }
        if (u.Scheme != "https") return false;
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
        else if (!Regex.IsMatch(u.AbsolutePath, @"\.(mkv|mp4|webm|m4v|mov|avi)$", RegexOptions.IgnoreCase)) return false;
        AllowSetForegroundWindow(-1);   // mpv comes to the front over Edge
        var args = (title != null ? "--force-media-title=\"" + title + "\" " : "") + "-- \"" + u.AbsoluteUri + "\"";
        Process.Start(new ProcessStartInfo(Mpv, args) { UseShellExecute = false });
        return true;
    }
}
