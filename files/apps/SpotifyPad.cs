using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Media.Control;

// Controller support for the Spotify desktop app, which has none: while Spotify is the app in front, the pad drives
// Spotify's own shortcuts and the mouse pointer. Does nothing in other apps, or while JoyXoff is running (its profiles
// act on the pad in every app, so both would act on every press).
//   Left stick pointer · A click · B back · X play/pause · Y search + touch keyboard · LB/RB previous/next track
//   LT/RT volume · D-pad arrows · right stick scroll · Start Enter · View Escape
public static class SpotifyPad
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public MOUSEINPUT mi; [FieldOffset(8)] public KEYBDINPUT ki; }

    [ComImport, Guid("37c994e7-432b-4834-a2f7-dce1f13b834b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITipInvocation { void Toggle(IntPtr hwnd); }
    [ComImport, Guid("5752238B-24F0-495A-82F1-2FD593056796"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFrameworkInputPane { void Advise(IntPtr a, out int c); void AdviseWithHWND(IntPtr h, IntPtr a, out int c); void Unadvise(int c); void Location(out RECT r); }

    const ushort UP = 0x1, DOWN = 0x2, LEFT = 0x4, RIGHT = 0x8, START = 0x10, BACK = 0x20, LB = 0x100, RB = 0x200, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;
    const ushort VK_CTRL = 0x11, VK_ALT = 0x12;
    static readonly int Size = Marshal.SizeOf(typeof(INPUT));

    static void Mouse(uint flags, int dx = 0, int dy = 0, int data = 0)
    {
        SendInput(1, new[] { new INPUT { type = 0, mi = new MOUSEINPUT { dx = dx, dy = dy, data = (uint)data, flags = flags } } }, Size);
    }
    static INPUT Key(ushort vk, bool up)
    {
        bool ext = vk >= 0x21 && vk <= 0x28;   // page/arrow keys
        return new INPUT { type = 1, ki = new KEYBDINPUT { vk = vk, flags = (ext ? 1u : 0) | (up ? 2u : 0) } };
    }
    static void Press(ushort vk, ushort mod = 0)
    {
        var list = new System.Collections.Generic.List<INPUT>();
        if (mod != 0) list.Add(Key(mod, false));
        list.Add(Key(vk, false)); list.Add(Key(vk, true));
        if (mod != 0) list.Add(Key(mod, true));
        SendInput((uint)list.Count, list.ToArray(), Size);
    }
    // Play/pause and track changes go through Windows' media controls, aimed at Spotify's session: its Space shortcut
    // is swallowed whenever a button has keyboard focus.
    static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op)
    {
        for (int i = 0; i < 200 && op.Status == Windows.Foundation.AsyncStatus.Started; i++) Thread.Sleep(10);
        return op.Status == Windows.Foundation.AsyncStatus.Completed ? op.GetResults() : default(T);
    }
    static void Media(Func<GlobalSystemMediaTransportControlsSession, Windows.Foundation.IAsyncOperation<bool>> act)
    {
        try
        {
            var mgr = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            if (mgr != null) foreach (var s in mgr.GetSessions())
                if (s.SourceAppUserModelId.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0) { Wait(act(s)); return; }
        }
        catch { }
    }
    // Spotify's search box sits at the top centre of its window; its keyboard shortcut changes between versions
    static void ClickSearch()
    {
        IntPtr w = GetForegroundWindow(); RECT r; if (!GetWindowRect(w, out r)) return;
        SetCursorPos((r.Left + r.Right) / 2, r.Top + (int)(32 * GetDpiForWindow(w) / 96.0));
        Mouse(0x2); Mouse(0x4); Thread.Sleep(150);
    }
    static void TouchKeyboard()
    {
        try
        {
            if (Process.GetProcessesByName("TabTip").Length == 0)
            {
                var tabtip = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), @"microsoft shared\ink\TabTip.exe");
                Process.Start(new ProcessStartInfo(tabtip) { UseShellExecute = true }); Thread.Sleep(400);
            }
            var tip = (ITipInvocation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("4ce576fa-83dc-4F88-951c-9d0782b4e376")));
            tip.Toggle(GetForegroundWindow());
        }
        catch { }
    }
    // The touch keyboard has its own controller support, so the pad is left to it while it shows
    static IFrameworkInputPane pane;
    static bool KeyboardShowing()
    {
        try
        {
            if (pane == null) pane = (IFrameworkInputPane)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("D5120AA3-46BA-44C5-822D-CA8092C1FC72")));
            RECT r; pane.Location(out r); return r.Right > r.Left;
        }
        catch { return false; }
    }
    static bool SpotifyInFront()
    {
        uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        try { return Process.GetProcessById((int)pid).ProcessName.Equals("Spotify", StringComparison.OrdinalIgnoreCase); } catch { return false; }
    }
    static double Axis(short v) { double a = Math.Abs((double)v) / 32767; if (a < 0.24) return 0; a = (a - 0.24) / 0.76; return Math.Sign(v) * a * a; }

    [STAThread]
    public static void Main()
    {
        SetProcessDPIAware();
        ushort last = 0; bool keyboard = false; DateTime repeat = DateTime.MaxValue; ushort held = 0; double sx = 0, sy = 0, scroll = 0;
        int frame = 0; bool active = false;
        while (true)
        {
            Thread.Sleep(16);
            if (frame++ % 30 == 0) active = SpotifyInFront() && Process.GetProcessesByName("Joyxoff").Length == 0;
            XSTATE s; ushort b = 0; XGAMEPAD p = new XGAMEPAD(); bool any = false;
            for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0)
            {
                any = true; b |= s.Pad.Buttons; p.LT = Math.Max(p.LT, s.Pad.LT); p.RT = Math.Max(p.RT, s.Pad.RT);   // any connected pad
                if (Math.Abs((int)s.Pad.LX) > Math.Abs((int)p.LX)) p.LX = s.Pad.LX; if (Math.Abs((int)s.Pad.LY) > Math.Abs((int)p.LY)) p.LY = s.Pad.LY;
                if (Math.Abs((int)s.Pad.RY) > Math.Abs((int)p.RY)) p.RY = s.Pad.RY;
            }
            ushort down = (ushort)(b & ~last), up = (ushort)(~b & last); last = b;
            if (active && frame % 6 == 0) keyboard = KeyboardShowing();
            if (!active || !any || keyboard) { if ((up & A) != 0) Mouse(0x4); continue; }   // never leave the button held

            // pointer and scroll
            sx += Axis(p.LX) * 22; sy -= Axis(p.LY) * 22;
            if ((int)sx != 0 || (int)sy != 0) { Mouse(0x1, (int)sx, (int)sy); sx -= (int)sx; sy -= (int)sy; }
            scroll += Axis(p.RY) * 40; if (Math.Abs(scroll) >= 40) { Mouse(0x800, data: (int)scroll); scroll = 0; }

            if ((down & A) != 0) Mouse(0x2); if ((up & A) != 0) Mouse(0x4);   // left button follows A
            if ((down & B) != 0) Press(0x25, VK_ALT);                          // back
            if ((down & X) != 0) Media(m => m.TryTogglePlayPauseAsync());      // play / pause
            if ((down & Y) != 0) { ClickSearch(); TouchKeyboard(); }           // search
            if ((down & LB) != 0) Media(m => m.TrySkipPreviousAsync());        // previous track
            if ((down & RB) != 0) Media(m => m.TrySkipNextAsync());            // next track
            if ((down & START) != 0) Press(0x0D);
            if ((down & BACK) != 0) Press(0x1B);

            // D-pad and triggers repeat while held
            ushort dir = (ushort)(b & (UP | DOWN | LEFT | RIGHT)); bool nlt = p.LT > 120, nrt = p.RT > 120;
            ushort state = (ushort)(dir | (nlt ? 0x40 : 0) | (nrt ? 0x80 : 0));
            bool fire = false;
            if (state != held) { held = state; repeat = DateTime.Now.AddMilliseconds(400); fire = state != 0; }
            else if (state != 0 && DateTime.Now >= repeat) { repeat = DateTime.Now.AddMilliseconds(110); fire = true; }
            if (fire)
            {
                if ((dir & UP) != 0) Press(0x26); if ((dir & DOWN) != 0) Press(0x28);
                if ((dir & LEFT) != 0) Press(0x25); if ((dir & RIGHT) != 0) Press(0x27);
                if (nlt) Press(0x28, VK_CTRL); if (nrt) Press(0x26, VK_CTRL);   // volume down / up
            }
        }
    }
}
