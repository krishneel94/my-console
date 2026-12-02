// NuvioDeck starts this in place of Windows' touch keyboard when a search box gets focus (patch.ps1 points it here).
// It opens my-console's on-screen keyboard, or the touch keyboard when that isn't running.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

static class OpenKeyboard
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);

    static void Main()
    {
        IntPtr kb = FindWindow(null, "Console keyboard");
        if (kb != IntPtr.Zero && PostMessage(kb, 0x8001, IntPtr.Zero, IntPtr.Zero)) return;   // WM_APP + 1: open
        Process.Start(@"C:\Program Files\Common Files\microsoft shared\ink\TabTip.exe");
    }
}
