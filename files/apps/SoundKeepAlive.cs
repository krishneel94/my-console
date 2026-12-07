// Keeps the TV / soundbar audio link busy so the soundbar doesn't go to standby while nothing plays.
// Loops a sound too quiet to hear (+-1 bit of noise, about -90 dB) on the default output.
// Windows won't sleep by itself here: any open audio stream to the TV (this one, Playnite's music) counts as busy.
// So after 5 idle minutes this asks the SYSTEM task "Idle Sleep" every 5 minutes, which sleeps the PC once both the last
// input and the last film or download are Windows' own sleep time ago (Settings or the Power tile; Never: stays on).
// The sound stops a minute before the sleep time, counted from the last input or film (idle-sleep.ps1's last-busy.txt),
// so the soundbar stays on after a long film watched without touching the pad. --no-sound does only the sleeping.
using System;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;

public static class SoundKeepAlive
{
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public int cbSize; public uint dwTime; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, IntPtr scheme, ref Guid sub, ref Guid setting, out uint value);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
    static double SleepMinutes()   // 0: never
    {
        IntPtr s; if (PowerGetActiveScheme(IntPtr.Zero, out s) != 0) return 0;
        Guid sub = new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20"), idle = new Guid("29f6c1db-86da-48c5-9fdb-f2b67b1f44da"); uint v;
        uint r = PowerReadACValueIndex(IntPtr.Zero, s, ref sub, ref idle, out v); LocalFree(s);
        return r == 0 ? v / 60.0 : 0;
    }
    static double IdleMinutes() { var i = new LASTINPUTINFO { cbSize = 8 }; GetLastInputInfo(ref i); return (uint)(Environment.TickCount - i.dwTime) / 60000.0; }
    static double SincePlayback()
    {
        try { return (DateTime.Now - DateTime.Parse(File.ReadAllText(@"C:\ProgramData\SoundKeepAlive\last-busy.txt").Trim(), null, System.Globalization.DateTimeStyles.RoundtripKind)).TotalMinutes; }
        catch { return double.MaxValue; }
    }

    static byte[] Wav(int seconds)
    {
        const int rate = 48000, channels = 2;
        int samples = rate * seconds * channels;
        var ms = new MemoryStream(); var w = new BinaryWriter(ms);
        w.Write("RIFF".ToCharArray()); w.Write(36 + samples * 2); w.Write("WAVEfmt ".ToCharArray());
        w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate); w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
        w.Write("data".ToCharArray()); w.Write(samples * 2);
        var rnd = new Random(1);
        for (int i = 0; i < samples; i++) w.Write((short)rnd.Next(-1, 2));   // digital zero can read as "no signal"
        return ms.ToArray();
    }

    public static void Main(string[] args)
    {
        bool sound = Array.IndexOf(args, "--no-sound") < 0;
        var player = new SoundPlayer(new MemoryStream(Wav(10)));
        bool playing = false; DateTime restart = DateTime.MinValue, asked = DateTime.MinValue, awake = DateTime.Now, tick = DateTime.Now;
        while (true)
        {
            // waking counts as use: a pad press that wakes the PC isn't input to Windows, and the last input is from before it slept
            if ((DateTime.Now - tick).TotalMinutes > 1) awake = DateTime.Now;
            tick = DateTime.Now;
            double idle = Math.Min(IdleMinutes(), (DateTime.Now - awake).TotalMinutes), sleep = SleepMinutes();
            bool want = sound && (sleep == 0 || Math.Min(idle, SincePlayback()) < sleep - 1);
            // restarted now and then: an app taking the output for itself (passthrough) stops it
            if (want && (!playing || DateTime.Now >= restart)) { try { player.PlayLooping(); } catch { } restart = DateTime.Now.AddMinutes(5); }
            if (!want && playing) player.Stop();
            playing = want;
            if (sleep > 0 && idle >= 5 && DateTime.Now >= asked)
            {
                asked = DateTime.Now.AddMinutes(5);
                try { File.WriteAllText(@"C:\ProgramData\SoundKeepAlive\idle.txt", idle.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)); } catch { }
                try { Process.Start(new ProcessStartInfo("schtasks.exe", "/run /tn \"Idle Sleep\"") { CreateNoWindow = true, UseShellExecute = false }); } catch { }
            }
            Thread.Sleep(TimeSpan.FromSeconds(20));
        }
    }
}
