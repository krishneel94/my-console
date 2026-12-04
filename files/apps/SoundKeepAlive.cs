// Keeps the TV / soundbar audio link busy so the soundbar doesn't go to standby while nothing plays.
// Loops a sound too quiet to hear (+-1 bit of noise, about -90 dB) on the default output.
// A playing sound also keeps Windows from sleeping, so it stops once nobody has touched the PC for the given minutes.
using System;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;

public static class SoundKeepAlive
{
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public int cbSize; public uint dwTime; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
    static double IdleMinutes() { var i = new LASTINPUTINFO { cbSize = 8 }; GetLastInputInfo(ref i); return (uint)(Environment.TickCount - i.dwTime) / 60000.0; }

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
        double stopAfter = args.Length > 0 ? double.Parse(args[0]) : double.MaxValue;   // minutes idle; none: never stop
        var player = new SoundPlayer(new MemoryStream(Wav(10)));
        bool playing = false; DateTime restart = DateTime.MinValue;
        while (true)
        {
            bool want = IdleMinutes() < stopAfter;
            // restarted now and then: an app taking the output for itself (passthrough) stops it
            if (want && (!playing || DateTime.Now >= restart)) { try { player.PlayLooping(); } catch { } restart = DateTime.Now.AddMinutes(5); }
            if (!want && playing) player.Stop();
            playing = want;
            Thread.Sleep(TimeSpan.FromSeconds(20));
        }
    }
}
