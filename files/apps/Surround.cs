// Surround keeper: makes the HDMI/eARC output run as 5.1 (or 7.1) whenever the TV says it can take it.
//   Surround.exe probe          list playback devices and which channel layouts each accepts
//   Surround.exe apply [match]  set the matching device (default "SAMSUNG") to the best layout once
//   Surround.exe watch [match]  apply now, then re-check every 20 s (run at logon)
//   Surround.exe keep [match]   remember the output's settings; put them back when Windows re-creates it under a new ID
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct WAVEFORMATEXTENSIBLE
{
    public ushort wFormatTag, nChannels; public uint nSamplesPerSec, nAvgBytesPerSec; public ushort nBlockAlign, wBitsPerSample, cbSize;
    public ushort wValidBitsPerSample; public uint dwChannelMask; public Guid SubFormat;
    public static WAVEFORMATEXTENSIBLE Make(int ch, uint mask, int bits, uint rate)
    {
        var w = new WAVEFORMATEXTENSIBLE();
        w.wFormatTag = 0xFFFE; w.nChannels = (ushort)ch; w.nSamplesPerSec = rate; w.wBitsPerSample = (ushort)bits;
        w.nBlockAlign = (ushort)(ch * bits / 8); w.nAvgBytesPerSec = rate * w.nBlockAlign; w.cbSize = 22;
        w.wValidBitsPerSample = (ushort)bits; w.dwChannelMask = mask; w.SubFormat = new Guid("00000001-0000-0010-8000-00aa00389b71");
        return w;
    }
}
[StructLayout(LayoutKind.Sequential)] public struct PROPERTYKEY { public Guid fmtid; public int pid; public PROPERTYKEY(string g, int p) { fmtid = new Guid(g); pid = p; } }
[StructLayout(LayoutKind.Explicit)] public struct PROPVARIANT
{
    [FieldOffset(0)] public ushort vt; [FieldOffset(8)] public IntPtr p; [FieldOffset(8)] public uint u;
    [FieldOffset(8)] public uint blobSize; [FieldOffset(16)] public IntPtr blobData;   // VT_BLOB: cbSize then pointer (x64)
}

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator
{
    int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection c);
    int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d);
}
[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceCollection { int GetCount(out int n); int Item(int i, out IMMDevice d); }
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice
{
    int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    int OpenPropertyStore(int access, out IPropertyStore ps);
    int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    int GetState(out int state);
}
[ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPropertyStore { int GetCount(out int n); int GetAt(int i, out PROPERTYKEY k); int GetValue(ref PROPERTYKEY k, out PROPVARIANT v); }
[ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioClient
{
    int Initialize(int mode, int flags, long dur, long per, IntPtr fmt, IntPtr session);
    int GetBufferSize(out uint n); int GetStreamLatency(out long l); int GetCurrentPadding(out uint n);
    [PreserveSig] int IsFormatSupported(int mode, ref WAVEFORMATEXTENSIBLE fmt, out IntPtr closest);
    int GetMixFormat(out IntPtr fmt);
}
// Undocumented but long-stable (Win10/11) interface the Sound control panel uses.
[ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPolicyConfig
{
    int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, out IntPtr fmt);
    int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int def, out IntPtr fmt);
    int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
    [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, ref WAVEFORMATEXTENSIBLE endpoint, ref WAVEFORMATEXTENSIBLE mix);
    int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int def, out long a, out long b);
    int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, ref long p);
    int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
    int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
    int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int fxStore, ref PROPERTYKEY k, out PROPVARIANT v);
    [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int fxStore, ref PROPERTYKEY k, ref PROPVARIANT v);
    int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int visible);
}

public static class Surround
{
    static PROPERTYKEY PKEY_Name = new PROPERTYKEY("a45c254e-df1c-4efd-8020-67d146a850e0", 14);       // "1 - SAMSUNG (AMD High Definition Audio Device)"
    static PROPERTYKEY PKEY_Speakers = new PROPERTYKEY("1da5d803-d492-4edd-8c23-e0c0ffee7f0e", 3);   // physical speaker mask
    static PROPERTYKEY PKEY_DeviceFormat = new PROPERTYKEY("f19f064d-082c-4e27-bc73-6882a1bb8e4c", 0);
    static PROPERTYKEY PKEY_Spatial = new PROPERTYKEY("9637b4b9-11ee-4c35-b43c-7b2452c993cc", 1);   // spatial sound (Dolby Atmos for Home Theater, ...)
    static PROPERTYKEY PKEY_MixFormat = new PROPERTYKEY("e4870e26-3cc5-4cd2-ba46-ca0a9a70ed04", 0);
    static PROPERTYKEY PKEY_DisableSysFx = new PROPERTYKEY("1da5d803-d492-4edd-8c23-e0c0ffee7f0e", 5);   // audio enhancements off (FX store)
    static readonly string Saved = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "my-console", "tv-output.txt");
    // Layouts, best first: 5.1, 7.1, stereo (channel masks as Windows' Speaker Setup writes them)
    static readonly int[] Ch = { 6, 8, 2 };
    static readonly uint[] Mask = { 0x3F, 0x63F, 0x3 };
    static readonly string[] Label = { "5.1", "7.1", "stereo" };

    static IMMDeviceEnumerator Enum() { return (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))); }

    static string Name(IMMDevice d)
    {
        IPropertyStore ps; d.OpenPropertyStore(0, out ps); PROPVARIANT v; ps.GetValue(ref PKEY_Name, out v);
        return v.vt == 31 ? Marshal.PtrToStringUni(v.p) : "?";
    }

    static bool Supports(IMMDevice d, int i)
    {
        Guid iid = typeof(IAudioClient).GUID; object o;
        if (d.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return false;
        var ac = (IAudioClient)o;
        foreach (int bits in new[] { 16, 24 })
        {
            var f = WAVEFORMATEXTENSIBLE.Make(Ch[i], Mask[i], bits, 48000); IntPtr c;
            if (ac.IsFormatSupported(1 /* exclusive = what the HDMI sink really accepts */, ref f, out c) == 0) { Marshal.ReleaseComObject(ac); return true; }
        }
        Marshal.ReleaseComObject(ac); return false;
    }

    static string Encoded(IMMDevice d)
    {
        string[] names = { "DolbyDigital", "DD+", "DTS", "TrueHD/Atmos(MAT)" };
        string[] subs = { "00000092-0000-0010-8000-00aa00389b71", "0000000a-0cea-0010-8000-00aa00389b71", "00000008-0000-0010-8000-00aa00389b71", "0000000c-0cea-0010-8000-00aa00389b71" };
        int[] ch = { 2, 2, 2, 8 }; uint[] rate = { 48000, 192000, 48000, 192000 };
        Guid iid = typeof(IAudioClient).GUID; object o; string r = "";
        if (d.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return "";
        var ac = (IAudioClient)o;
        for (int i = 0; i < names.Length; i++)
        {
            var f = WAVEFORMATEXTENSIBLE.Make(ch[i], ch[i] == 8 ? 0x63Fu : 0x3u, 16, rate[i]); f.SubFormat = new Guid(subs[i]); IntPtr c;
            r += " " + names[i] + "=" + (ac.IsFormatSupported(1, ref f, out c) == 0 ? "yes" : "no");
        }
        Marshal.ReleaseComObject(ac); return r;
    }

    static int CurrentChannels(IMMDevice d)
    {
        IPropertyStore ps; d.OpenPropertyStore(0, out ps); PROPVARIANT v; ps.GetValue(ref PKEY_DeviceFormat, out v);
        if (v.vt != 65 || v.blobData == IntPtr.Zero) return 0;
        return Marshal.ReadInt16(v.blobData, 2);
    }

    // a property as text: a string, a number, or a format's bytes in hex
    static string Text(IMMDevice d, PROPERTYKEY k)
    {
        IPropertyStore ps; d.OpenPropertyStore(0, out ps); PROPVARIANT v; ps.GetValue(ref k, out v);
        if (v.vt == 31) return Marshal.PtrToStringUni(v.p);
        if (v.vt == 19) return v.u.ToString();
        if (v.vt != 65 || v.blobData == IntPtr.Zero) return "";
        var b = new byte[v.blobSize]; Marshal.Copy(v.blobData, b, 0, b.Length); return BitConverter.ToString(b).Replace("-", "");
    }
    static WAVEFORMATEXTENSIBLE Wave(string hex)
    {
        var b = Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
        var h = GCHandle.Alloc(b, GCHandleType.Pinned);
        try { return (WAVEFORMATEXTENSIBLE)Marshal.PtrToStructure(h.AddrOfPinnedObject(), typeof(WAVEFORMATEXTENSIBLE)); } finally { h.Free(); }
    }

    // Windows sometimes re-creates the TV's output under a new ID (after a reboot, a driver update or an HDMI change), with
    // spatial sound, speaker layout and format back to their defaults: stereo, and no Dolby Atmos. This puts back what the
    // old output had, and makes it the default again. While the output stays the same, it remembers its settings, so a
    // change made in Windows sticks.
    static string Keep(string match)
    {
        var d = Find(match); if (d == null) return "no TV output";
        string id; d.GetId(out id);
        var pc = (IPolicyConfig)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")));
        string fx = ""; try { PROPVARIANT v; pc.GetPropertyValue(id, 1, ref PKEY_DisableSysFx, out v); if (v.vt == 19) fx = v.u.ToString(); } catch { }
        string[] now = { id, Text(d, PKEY_Spatial), Text(d, PKEY_Speakers), Text(d, PKEY_DeviceFormat), Text(d, PKEY_MixFormat), fx };
        string[] was = File.Exists(Saved) ? File.ReadAllLines(Saved) : new string[0];
        if (was.Length < 5 || was[0] == id)
        {
            if (!now.SequenceEqual(was)) { Directory.CreateDirectory(Path.GetDirectoryName(Saved)); File.WriteAllLines(Saved, now); }
            return "remembered";
        }
        string done = "";
        if (was[1] != "") { var v = new PROPVARIANT { vt = 31, p = Marshal.StringToCoTaskMemUni(was[1]) }; done += " spatial 0x" + pc.SetPropertyValue(id, 0, ref PKEY_Spatial, ref v).ToString("X"); }
        uint spk; if (uint.TryParse(was[2], out spk)) { var v = new PROPVARIANT { vt = 19, u = spk }; done += " speakers 0x" + pc.SetPropertyValue(id, 0, ref PKEY_Speakers, ref v).ToString("X"); }
        if (was[3].Length >= 80 && was[4].Length >= 80) { var f = Wave(was[3]); var m = Wave(was[4]); done += " format 0x" + pc.SetDeviceFormat(id, ref f, ref m).ToString("X"); }
        uint sfx; if (was.Length > 5 && uint.TryParse(was[5], out sfx)) { var v = new PROPVARIANT { vt = 19, u = sfx }; done += " enhancements 0x" + pc.SetPropertyValue(id, 1, ref PKEY_DisableSysFx, ref v).ToString("X"); }
        for (int r = 0; r < 3; r++) pc.SetDefaultEndpoint(id, r);
        File.WriteAllLines(Saved, new[] { id, was[1], was[2], was[3], was[4], was.Length > 5 ? was[5] : fx });
        string line = DateTime.Now.ToString("s") + " new TV output " + id + ", settings put back:" + done;
        try { File.AppendAllText(Path.ChangeExtension(Saved, ".log"), line + "\r\n"); } catch { }
        return line + (was[1] == "{E3C20429-CB82-4213-88C6-F8A2371CA751}" ? "\nspatial: Dolby Atmos for Home Theater" : "");
    }

    static IMMDevice Find(string match)
    {
        IMMDeviceCollection c; Enum().EnumAudioEndpoints(2 /* playback+recording */, 1 /* active */, out c); int n; c.GetCount(out n);
        for (int i = 0; i < n; i++) { IMMDevice d; c.Item(i, out d); if (Name(d).IndexOf(match, StringComparison.OrdinalIgnoreCase) >= 0) return d; }
        return null;
    }

    static string Apply(string match)
    {
        var d = Find(match); if (d == null) return "no active device matching '" + match + "' (TV off?)";
        int best = -1; for (int i = 0; i < Ch.Length; i++) if (Supports(d, i)) { best = i; break; }
        if (best < 0) return "device accepts none of 7.1/5.1/stereo";
        if (Text(d, PKEY_DeviceFormat).Length >= 80 && Text(d, PKEY_DeviceFormat).Substring(56, 4) == "EA0C") return "Dolby Atmos (an encoded format) is on: left as it is";
        int cur = CurrentChannels(d);
        if (cur == Ch[best] && Environment.GetEnvironmentVariable("SURROUND_FORCE") == null) return "already " + Label[best];
        string id; d.GetId(out id);
        var pc = (IPolicyConfig)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")));
        var spk = new PROPVARIANT { vt = 19, u = Mask[best] };
        int hr1 = pc.SetPropertyValue(id, 0, ref PKEY_Speakers, ref spk);
        int hr2 = -1; string tried = "";
        var mix = WAVEFORMATEXTENSIBLE.Make(Ch[best], Mask[best], 32, 48000); mix.SubFormat = new Guid("00000003-0000-0010-8000-00aa00389b71");
        foreach (int bits in new[] { 24, 16 })
        {
            var f = WAVEFORMATEXTENSIBLE.Make(Ch[best], Mask[best], bits, 48000);
            if (bits == 24) { f.wBitsPerSample = 32; f.nBlockAlign = (ushort)(Ch[best] * 4); f.nAvgBytesPerSec = 48000u * f.nBlockAlign; f.wValidBitsPerSample = 24; }
            hr2 = pc.SetDeviceFormat(id, ref f, ref mix); tried += string.Format(" {0}bit:0x{1:X}", bits, hr2);
            if (hr2 == 0) break;
        }
        return string.Format("{0}ch -> {1} (speakers hr=0x{2:X}, format{3})", cur, Label[best], hr1, tried);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        string mode = args.Length > 0 ? args[0] : "probe", match = args.Length > 1 ? args[1] : "SAMSUNG";
        if (mode == "probe")
        {
            IMMDeviceCollection c; Enum().EnumAudioEndpoints(0, 1, out c); int n; c.GetCount(out n);
            for (int i = 0; i < n; i++)
            {
                IMMDevice d; c.Item(i, out d); string s = "";
                for (int k = 0; k < Ch.Length; k++) s += " " + Label[k] + "=" + (Supports(d, k) ? "yes" : "no");
                Console.WriteLine("{0} | now {1}ch |{2} |{3}", Name(d), CurrentChannels(d), s, Encoded(d));
            }
            return 0;
        }
        if (mode == "apply") { Console.WriteLine(Apply(match)); return 0; }
        if (mode == "keep") { Console.WriteLine(Keep(match)); return 0; }

        if (mode == "default")
        {
            var d = Find(match); if (d == null) { Console.WriteLine("not found: " + match); return 1; }
            string id; d.GetId(out id);
            var pc = (IPolicyConfig)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")));
            for (int r = 0; r < 3; r++) pc.SetDefaultEndpoint(id, r);
            Console.WriteLine("default playback -> " + Name(d)); return 0;
        }
        if (mode == "watch")
        {
            bool created;
            using (new Mutex(true, "Local\\SurroundKeeper", out created))
            {
                if (!created) return 0;
                while (true) { try { Apply(match); } catch { } Thread.Sleep(20000); }
            }
        }
        Console.WriteLine("usage: Surround probe | apply [match] | watch [match] | keep [match]"); return 1;
    }
}
