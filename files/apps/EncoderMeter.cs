// Reads the encoder's own post-upmix per-speaker levels (virtual-ac3-encoder fork, shared memory
// "Local\VirtualAc3EncoderMeters") for N seconds and prints how active each speaker was.
//   EncoderMeter.exe [seconds=15] [output file]
using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;

public static class EncoderMeter
{
    public static int Main(string[] args)
    {
        int secs = args.Length > 0 ? int.Parse(args[0]) : 15;
        TextWriter o = args.Length > 1 ? (TextWriter)new StreamWriter(args[1]) : Console.Out;
        string[] names = { "FL", "FR", "C", "LFE", "RL", "RR" };
        try
        {
            using (var mm = MemoryMappedFile.OpenExisting(@"Local\VirtualAc3EncoderMeters", MemoryMappedFileRights.Read))
            using (var v = mm.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
            {
                if (v.ReadUInt32(0) != 0x56414333) { o.WriteLine("meter block has unexpected format"); return 1; }
                var max = new float[6]; var sum = new double[6]; var act = new int[6]; int n = 0;
                ulong f0 = v.ReadUInt64(80);
                for (int t = 0; t < secs * 20; t++)
                {
                    for (int c = 0; c < 6; c++)
                    {
                        float peak = v.ReadSingle(32 + c * 4), rms = v.ReadSingle(56 + c * 4);
                        if (peak > max[c]) max[c] = peak; sum[c] += rms; if (peak > 0.01f) act[c]++;
                    }
                    n++; Thread.Sleep(50);
                }
                o.WriteLine("encoder output (after upmix), {0} s, frames advanced: {1}, active flag: {2}", secs, v.ReadUInt64(80) - f0, v.ReadUInt32(8));
                for (int c = 0; c < 6; c++)
                    o.WriteLine("  {0,-3} peak {1,5:P0}  avg rms {2,6:P1}  active {3,3:P0} of the time", names[c], max[c], sum[c] / n, (double)act[c] / n);
            }
        }
        catch (Exception e) { o.WriteLine("could not read encoder meters: " + e.Message); return 1; }
        finally { if (o != Console.Out) o.Dispose(); }
        return 0;
    }
}
