// Prints live per-channel peak levels of a playback device, to check what an app really sends (e.g. 5.1 vs stereo).
//   ChannelMeter.exe [device match, default "CABLE Input"] [seconds, default 10]
using System;
using System.Runtime.InteropServices;
using System.Threading;

[StructLayout(LayoutKind.Sequential)] public struct PKEY { public Guid f; public int p; }
[StructLayout(LayoutKind.Explicit)] public struct PV { [FieldOffset(0)] public ushort vt; [FieldOffset(8)] public IntPtr p; }
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator { int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection c); }
[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceCollection { int GetCount(out int n); int Item(int i, out IMMDevice d); }
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice { int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); int OpenPropertyStore(int a, out IPropertyStore ps); }
[ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPropertyStore { int GetCount(out int n); int GetAt(int i, out PKEY k); int GetValue(ref PKEY k, out PV v); }
[ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioMeterInformation
{
    int GetPeakValue(out float peak);
    int GetMeteringChannelCount(out int n);
    int GetChannelsPeakValues(int n, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] float[] peaks);
}

public static class ChannelMeter
{
    public static int Main(string[] args)
    {
        string match = args.Length > 0 ? args[0] : "CABLE Input"; int secs = args.Length > 1 ? int.Parse(args[1]) : 10;
        var en = (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
        IMMDeviceCollection c; en.EnumAudioEndpoints(0, 1, out c); int n; c.GetCount(out n);
        var key = new PKEY { f = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), p = 14 };
        for (int i = 0; i < n; i++)
        {
            IMMDevice d; c.Item(i, out d); IPropertyStore ps; d.OpenPropertyStore(0, out ps); PV v; ps.GetValue(ref key, out v);
            string name = Marshal.PtrToStringUni(v.p); if (name.IndexOf(match, StringComparison.OrdinalIgnoreCase) < 0) continue;
            Guid iid = typeof(IAudioMeterInformation).GUID; object o; d.Activate(ref iid, 23, IntPtr.Zero, out o);
            var m = (IAudioMeterInformation)o; int ch; m.GetMeteringChannelCount(out ch);
            string[] labels = ch >= 8 && ch < 16 ? new[] { "FL", "FR", "C", "LFE", "RL", "RR", "SL", "SR" } : ch >= 6 ? new[] { "FL", "FR", "C", "LFE", "RL", "RR" } : new[] { "L", "R" };
            int real = ch; if (ch > 8) ch = 6;   // VB-CABLE reports 16 internal channels; only the first 6 carry the 5.1 mix
            var peak = new float[real]; var max = new float[ch]; var active = new int[ch]; int samples = 0;
            Console.WriteLine(name + ": " + ch + " channels, sampling " + secs + " s");
            for (int t = 0; t < secs * 20; t++)
            {
                m.GetChannelsPeakValues(real, peak); samples++;
                for (int k = 0; k < ch; k++) { if (peak[k] > max[k]) max[k] = peak[k]; if (peak[k] > 0.01f) active[k]++; }
                Thread.Sleep(50);
            }
            for (int k = 0; k < ch; k++)
                Console.WriteLine("  {0,-3} max {1,5:P0}  active {2,3:P0} of the time", k < labels.Length ? labels[k] : "ch" + k, max[k], (double)active[k] / samples);
            return 0;
        }
        Console.WriteLine("device not found: " + match); return 1;
    }
}
