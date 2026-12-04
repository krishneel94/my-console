// Keeps the TV / soundbar audio link busy so the soundbar doesn't go to standby while nothing plays.
// Loops a sound too quiet to hear (+-1 bit of noise, about -90 dB) on the default output.
using System;
using System.IO;
using System.Media;
using System.Threading;

public static class SoundKeepAlive
{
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

    public static void Main()
    {
        var player = new SoundPlayer(new MemoryStream(Wav(10)));
        while (true)
        {
            // restarted now and then: an app taking the output for itself (passthrough) stops it
            try { player.PlayLooping(); } catch { }
            Thread.Sleep(TimeSpan.FromMinutes(5));
        }
    }
}
