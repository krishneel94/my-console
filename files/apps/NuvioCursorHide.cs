using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

// Hides the mouse pointer while an app driven by the controller (NuvioDeck, Playnite) is in front and the mouse has been
// still for a few seconds.
// Any mouse movement, or switching to another app, brings it back.
public static class NuvioCursorHide
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern IntPtr CreateCursor(IntPtr inst, int x, int y, int w, int h, byte[] andMask, byte[] xorMask);
    [DllImport("user32.dll")] static extern bool SetSystemCursor(IntPtr cur, uint id);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, IntPtr pv, uint winIni);
    struct POINT { public int X, Y; }

    const uint SPI_SETCURSORS = 0x57;
    static readonly uint[] Ids = { 32512, 32513, 32514, 32515, 32516, 32642, 32643, 32644, 32645, 32646, 32648, 32649, 32650, 32651 };
    static bool hidden;
    static readonly string[] Apps = { "Nuvio", "NuvioDeck", "Playnite.FullscreenApp" };
    static uint lastPid; static bool lastInApp;

    static void Hide()
    {
        if (hidden) return;
        byte[] and = new byte[128], xor = new byte[128];
        for (int i = 0; i < and.Length; i++) and[i] = 0xFF;   // fully transparent 32x32
        foreach (uint id in Ids) SetSystemCursor(CreateCursor(IntPtr.Zero, 0, 0, 32, 32, and, xor), id);
        hidden = true;
    }

    static void Show()
    {
        if (!hidden) return;
        SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0);   // reload the normal pointers
        hidden = false;
    }

    static bool AppInFront()
    {
        uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        if (pid == lastPid) return lastInApp;
        lastPid = pid;
        try { string n = Process.GetProcessById((int)pid).ProcessName; lastInApp = Apps.Any(a => a.Equals(n, StringComparison.OrdinalIgnoreCase)); }
        catch { lastInApp = false; }
        return lastInApp;
    }

    public static void Main(string[] args)
    {
        int idleMs = 3000;
        if (args.Length > 0) int.TryParse(args[0], out idleMs);
        bool created;
        using (new Mutex(true, "Local\\NuvioCursorHide", out created))
        {
            if (!created) return;
            AppDomain.CurrentDomain.ProcessExit += delegate { Show(); };
            POINT last; GetCursorPos(out last);
            int stillFor = 0;
            while (true)
            {
                Thread.Sleep(150);
                POINT p; GetCursorPos(out p);
                bool moved = p.X != last.X || p.Y != last.Y;
                last = p;
                stillFor = moved ? 0 : stillFor + 150;
                if (moved || !AppInFront()) Show();
                else if (stillFor >= idleMs) Hide();
            }
        }
    }
}
