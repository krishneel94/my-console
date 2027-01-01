// Runs llama-swap hidden and gives the graphics card to videos and games: while a program listed in yield.txt runs, or
// a game started from Playnite (%LOCALAPPDATA%\my-console\playing.txt, the game's folders), it unloads the model and
// stops llama-swap, so nothing can load it; llama-swap comes back when they close. It also keeps the programs in
// services.txt running (exe|arguments per line, for helpers that don't use the graphics card, e.g. from a private step).
// Logs to local-ai.log in %LOCALAPPDATA%\my-console.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

static class LocalAI
{
    static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
    static readonly string My = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "my-console");
    static readonly string Playing = Path.Combine(My, "playing.txt");

    // what to give way to, or null: a listed program by name, or a game's program by folder (any program in its
    // first two minutes, while it opens)
    public static string Blocker(IEnumerable<string> names, IEnumerable<string> paths, IEnumerable<string> yieldTo, string[] gameDirs, bool gameStarting)
    {
        var y = new HashSet<string>(yieldTo.Select(n => n.Trim()).Where(n => n.Length > 0 && !n.StartsWith("#")), StringComparer.OrdinalIgnoreCase);
        var hit = names.FirstOrDefault(y.Contains);
        if (hit != null) return hit;
        if (gameDirs == null || gameDirs.Length == 0) return null;
        if (gameStarting) return "a game";
        var roots = gameDirs.Select(d => d.TrimEnd('\\') + "\\").ToArray();
        var p = paths.FirstOrDefault(f => f != null && roots.Any(r => f.StartsWith(r, StringComparison.OrdinalIgnoreCase)));
        return p == null ? null : Path.GetFileNameWithoutExtension(p);
    }

    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);

    static string PathOf(int pid)
    {
        var h = OpenProcess(0x1000, false, pid);   // PROCESS_QUERY_LIMITED_INFORMATION
        if (h == IntPtr.Zero) return null;
        try { var sb = new StringBuilder(1024); int n = sb.Capacity; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null; }
        finally { CloseHandle(h); }
    }

    static void Log(string s) { try { File.AppendAllText(Path.Combine(My, "local-ai.log"), DateTime.Now.ToString("s") + " " + s + "\r\n"); } catch { } }

    static void Kill(string name) { foreach (var p in Process.GetProcessesByName(name)) try { p.Kill(); p.WaitForExit(5000); } catch { } }

    static readonly Dictionary<string, Process> Services = new Dictionary<string, Process>();
    static readonly Dictionary<string, DateTime> Started = new Dictionary<string, DateTime>();

    static void KeepServices()
    {
        string[] lines = { };
        try { lines = File.ReadAllLines(Path.Combine(Dir, "services.txt")); } catch { }
        foreach (var line in lines.Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")))
        {
            Process p; DateTime t;
            if (Services.TryGetValue(line, out p) && !p.HasExited) continue;
            if (Started.TryGetValue(line, out t) && (DateTime.Now - t).TotalSeconds < 60) continue;   // crashing: retry each minute
            Started[line] = DateTime.Now;
            var parts = line.Split(new[] { '|' }, 2);
            try
            {
                Services[line] = Process.Start(new ProcessStartInfo(parts[0], parts.Length > 1 ? parts[1] : "") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Dir });
                Log("started " + line);
            }
            catch (Exception e) { Log("can't start " + parts[0] + ": " + e.Message); }
        }
    }

    static int Main()
    {
        bool made;
        using (new Mutex(true, @"Local\my-console-local-ai", out made))
        {
            if (!made) return 0;
            Directory.CreateDirectory(My);
            Process swap = null; string paused = null;
            while (true)
            {
                var procs = Process.GetProcesses();
                string[] game = null; bool starting = false;
                try { if (File.Exists(Playing)) { game = File.ReadAllLines(Playing); starting = (DateTime.Now - File.GetLastWriteTime(Playing)).TotalMinutes < 2; } } catch { }
                string[] yieldTo = { };
                try { yieldTo = File.ReadAllLines(Path.Combine(Dir, "yield.txt")); } catch { }
                var why = Blocker(procs.Select(p => p.ProcessName), game == null ? new string[0] : procs.Select(p => PathOf(p.Id)), yieldTo, game, starting);
                foreach (var p in procs) p.Dispose();
                if (why == null && game != null && !starting) { try { File.Delete(Playing); } catch { } }   // the game closed without Playnite saying so
                if (why != null && paused == null)
                {
                    paused = why;
                    if (Process.GetProcessesByName("llama-server").Length > 0)
                        try { using (var w = new WebClient()) w.DownloadString("http://127.0.0.1:8080/unload"); } catch { }
                    Kill("llama-swap"); Kill("llama-server"); swap = null;
                    Log("paused for " + why);
                }
                else if (why == null && (paused != null || swap == null || swap.HasExited))
                {
                    if (paused != null) Log("resumed after " + paused);
                    paused = null;
                    if (swap == null || swap.HasExited)
                    {
                        Kill("llama-swap");   // one the old sign-in task started
                        try
                        {
                            swap = Process.Start(new ProcessStartInfo(Path.Combine(Dir, @"swap\llama-swap.exe"),
                                "--config \"" + Path.Combine(Dir, "config.yaml") + "\" --listen 0.0.0.0:8080") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Dir });
                        }
                        catch (Exception e) { Log("can't start llama-swap: " + e.Message); Thread.Sleep(60000); }
                    }
                }
                KeepServices();
                Thread.Sleep(3000);
            }
        }
    }
}
