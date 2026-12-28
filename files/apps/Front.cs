// Front: starts an app for a Playnite tile and brings its window to the front, maximized, then waits until it closes.
//   Front.exe <exe> [args]
// For apps that hand their window to another process (Task Manager restarts itself with admin rights, PowerShell opens
// in Windows Terminal): Playnite loses track of them, so the window could open behind Playnite and the tile looked
// closed after 2 seconds.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

static class Front
{
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

    static List<IntPtr> Windows()   // visible top-level app windows with a title
    {
        var list = new List<IntPtr>();
        EnumWindows((h, l) => { if (IsWindowVisible(h) && GetWindow(h, 4) == IntPtr.Zero && GetWindowTextLength(h) > 0) list.Add(h); return true; }, IntPtr.Zero);
        return list;
    }
    static string Owner(IntPtr h)
    {
        uint pid; GetWindowThreadProcessId(h, out pid);
        try { return Process.GetProcessById((int)pid).ProcessName; } catch { return ""; }
    }

    static int Main(string[] args)
    {
        if (args.Length == 0) return 1;
        var before = new HashSet<IntPtr>(Windows());
        string name = Path.GetFileNameWithoutExtension(args[0]);
        var rest = string.Join(" ", args.Skip(1).Select(a => a.Contains(" ") ? "\"" + a + "\"" : a));
        try { Process.Start(new ProcessStartInfo(Environment.ExpandEnvironmentVariables(args[0]), rest) { UseShellExecute = true }); }
        catch { return 1; }
        // its new window, or the one it already had (Task Manager opens once)
        IntPtr w = IntPtr.Zero;
        for (int i = 0; i < 100 && w == IntPtr.Zero; i++)
        {
            Thread.Sleep(100);
            var now = Windows();
            w = now.FirstOrDefault(h => !before.Contains(h));
            if (w == IntPtr.Zero && i >= 20) w = now.FirstOrDefault(h => Owner(h).Equals(name, StringComparison.OrdinalIgnoreCase));
            if (w != IntPtr.Zero) { Thread.Sleep(800); if (!IsWindow(w) || !IsWindowVisible(w)) w = IntPtr.Zero; }   // a console that hands over to Terminal closes again
        }
        if (w == IntPtr.Zero) return 0;
        ShowWindow(w, 3);   // maximized: readable from the couch
        uint pid, them = GetWindowThreadProcessId(GetForegroundWindow(), out pid), me = GetCurrentThreadId();
        keybd_event(0x12, 0, 0, IntPtr.Zero); keybd_event(0x12, 0, 2, IntPtr.Zero);   // an Alt tap lets this process hand over focus
        AttachThreadInput(me, them, true); SetForegroundWindow(w); AttachThreadInput(me, them, false);
        while (IsWindow(w)) Thread.Sleep(500);   // the tile stays "running" until the window closes
        return 0;
    }
}
