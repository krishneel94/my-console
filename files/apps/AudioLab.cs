// Audio Lab: a controller-friendly full-screen sound panel for the TV PC. Works without any agent.
//   AudioLab.exe            open the panel (LB/RB tabs, D-pad/arrows move, Left/Right change, A/Enter run, B/Esc close)
//   AudioLab.exe --apply    make the TV the default output again
//   AudioLab.exe --watch    --apply, then keep the upmix to stereo sources (the "Sound Output" task runs this at sign-in)
// What it does (sound goes: apps -> Equalizer APO stereo upmix -> Dolby Atmos for Home Theater -> TV -> soundbar):
//   * Speaker test: noise bursts on one speaker at a time, in the device's own channel layout.
//   * Live per-app levels: which apps play, with how many channels (stereo or 5.1/7.1), and how loud.
//   * Stereo upmix (Equalizer APO): presets, centre / surround / sub levels, surround delay, sub crossover.
//   * Equalizer tab: tone presets and a 10-band EQ for everything that isn't passthrough.
//   All of it is written to Equalizer APO's config.txt live, plus an Include of C:\ProgramData\AudioLab\custom.txt
//   (admins only) for anything else Equalizer APO can do.
//   * Compare upmix: a stereo test sound that switches the upmix off and on every few seconds.
//   * Check upmix: plays stereo with the upmix on, then off, and checks which speakers got sound.
//   * Lip-sync clip (synctest.mp4 next to the exe) and a "fix sound" button.
//   * Room check: with any mic at the seat, plays a sweep and measures what reaches it (deep bass to treble), then tries a
//     few centre delays and keeps the evenest (a soundbar's centre can run ahead of left/right and cancel the upmix
//     around 250 Hz). Results go to C:\ProgramData\AudioLab\room-<time>.csv.
//   AudioLab.exe --write-config     rewrite the Equalizer APO config from upmix.ini (setup runs this after an update)
//   AudioLab.exe --selftest [file]  runs the checks without the panel and writes them to selftest.txt (exit code 1 = a check failed).
//   AudioLab.exe --room [mic]       runs the room check without the panel (mic: part of its name; default: Windows' default mic)
// The TV output's name comes from C:\ProgramData\AudioLab\output.txt (written by the playbook), e.g. "SAMSUNG".
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct WFX { public ushort wFormatTag, nChannels; public uint nSamplesPerSec, nAvgBytesPerSec; public ushort nBlockAlign, wBitsPerSample, cbSize; public ushort wValidBitsPerSample; public uint dwChannelMask; public Guid SubFormat; }
[StructLayout(LayoutKind.Sequential)] public struct PKEY { public Guid f; public int p; }
[StructLayout(LayoutKind.Explicit)] public struct PV { [FieldOffset(0)] public ushort vt; [FieldOffset(8)] public IntPtr p; }
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator { int EnumAudioEndpoints(int f, int m, out IMMDeviceCollection c); int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d); }
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice { int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); int OpenPropertyStore(int a, out IPropertyStore ps); }
[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceCollection { int GetCount(out int n); int Item(int i, out IMMDevice d); }
[ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPropertyStore { int GetCount(out int n); int GetAt(int i, out PKEY k); int GetValue(ref PKEY k, out PV v); }
[ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioClient
{
    [PreserveSig] int Initialize(int mode, int flags, long dur, long per, IntPtr fmt, IntPtr session);
    [PreserveSig] int GetBufferSize(out uint n); [PreserveSig] int GetStreamLatency(out long l); [PreserveSig] int GetCurrentPadding(out uint n);
    [PreserveSig] int IsFormatSupported(int mode, IntPtr fmt, out IntPtr closest); [PreserveSig] int GetMixFormat(out IntPtr f);
    [PreserveSig] int GetDevicePeriod(out long a, out long b); [PreserveSig] int Start(); [PreserveSig] int Stop(); [PreserveSig] int Reset();
    [PreserveSig] int SetEventHandle(IntPtr h); [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
}
[ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioRenderClient { [PreserveSig] int GetBuffer(uint n, out IntPtr d); [PreserveSig] int ReleaseBuffer(uint n, uint f); }
[ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioCaptureClient { [PreserveSig] int GetBuffer(out IntPtr d, out uint n, out uint flags, out ulong pos, out ulong qpc); [PreserveSig] int ReleaseBuffer(uint n); [PreserveSig] int GetNextPacketSize(out uint n); }
[ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioMeterInformation { int GetPeakValue(out float p); int GetMeteringChannelCount(out int n); int GetChannelsPeakValues(int n, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] float[] p); }
[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioSessionManager2 { int GetAudioSessionControl(IntPtr g, int f, out IntPtr c); int GetSimpleAudioVolume(IntPtr g, int f, out IntPtr v); int GetSessionEnumerator(out IAudioSessionEnumerator e); }
[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioSessionEnumerator { int GetCount(out int n); int GetSession(int i, out IAudioSessionControl2 s); }
[ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioSessionControl2
{
    int GetState(out int s); int GetDisplayName(out IntPtr n); int SetDisplayName(string n, IntPtr g); int GetIconPath(out IntPtr p); int SetIconPath(string p, IntPtr g);
    int GetGroupingParam(out Guid g); int SetGroupingParam(ref Guid g, IntPtr c); int RegisterAudioSessionNotification(IntPtr n); int UnregisterAudioSessionNotification(IntPtr n);
    int GetSessionIdentifier(out IntPtr s); int GetSessionInstanceIdentifier(out IntPtr s); int GetProcessId(out uint pid); int IsSystemSoundsSession(); int SetDuckingPreference(bool o);
}

static class Audio
{
    static IMMDeviceEnumerator En() { return (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))); }
    public static string DefaultName()
    {
        try
        {
            IMMDevice d; En().GetDefaultAudioEndpoint(0, 1, out d); IPropertyStore ps; d.OpenPropertyStore(0, out ps);
            var key = new PKEY { f = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), p = 14 }; PV v; ps.GetValue(ref key, out v);
            return Marshal.PtrToStringUni(v.p);
        }
        catch { return "?"; }
    }
    // Whether the output's speaker setup has side speakers (7.1); a 5.1 setup drops anything sent to them. Windows keeps
    // the setup in the registry (the property store leaves it out), next to the output's name.
    public static bool HasSides()
    {
        try
        {
            string name = DefaultName();
            using (var render = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render"))
                foreach (var id in render.GetSubKeyNames())
                    using (var dev = render.OpenSubKey(id))
                    using (var props = render.OpenSubKey(id + @"\Properties"))
                    {
                        var label = props == null ? null : props.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") as string;   // "1 - SAMSUNG"
                        if (label == null || !(dev.GetValue("DeviceState") is int) || (int)dev.GetValue("DeviceState") != 1 || !name.StartsWith(label + " (")) continue;
                        var mask = props.GetValue("{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},3");
                        if (mask is int) return ((int)mask & 0x600) != 0;   // SIDE_LEFT | SIDE_RIGHT
                    }
        }
        catch { }
        return true;
    }
    public class Stream { public string Name; public int Pid, Channels; public float[] Peaks; }
    // An app sending its own surround mix (a film's 5.1 decoded by NuvioDeck, say): sound on the centre, sub or
    // surrounds before the upmix. Audio Lab's own speaker test and the keep-alive don't count.
    public static bool SurroundPlaying()
    {
        // RustDesk's session mirrors the speakers, upmix included: counting it switched the upmix off and on every 30 s
        return Sessions().Any(s => s.Name != "AudioLab" && s.Name != "SoundKeepAlive" && s.Name != "rustdesk" && s.Peaks.Skip(2).Any(p => p > 0.003f));
    }
    // Per-app sessions on the default output: these still report levels when Dolby Atmos bypasses the device meter.
    public static List<Stream> Sessions()
    {
        var list = new List<Stream>();
        try
        {
            IMMDevice d; En().GetDefaultAudioEndpoint(0, 1, out d);
            Guid iid = typeof(IAudioSessionManager2).GUID; object o; d.Activate(ref iid, 23, IntPtr.Zero, out o);
            IAudioSessionEnumerator e; ((IAudioSessionManager2)o).GetSessionEnumerator(out e); int n; e.GetCount(out n);
            for (int i = 0; i < n; i++)
            {
                IAudioSessionControl2 s; e.GetSession(i, out s); int st; s.GetState(out st); if (st != 1) continue; // active only
                var m = (IAudioMeterInformation)s; int ch; m.GetMeteringChannelCount(out ch); if (ch <= 0) continue;
                var pk = new float[ch]; m.GetChannelsPeakValues(ch, pk);
                uint pid; s.GetProcessId(out pid); string name = "System sounds";
                if (pid != 0) { try { name = Process.GetProcessById((int)pid).ProcessName; } catch { name = "pid " + pid; } }
                list.Add(new Stream { Name = name, Pid = (int)pid, Channels = ch, Peaks = pk });
            }
        }
        catch { }
        return list;
    }
    // Records what the output is sending (after Equalizer APO and the mix) and keeps the loudest level per channel.
    public class Loopback
    {
        IAudioClient ac; IAudioCaptureClient cc; int ch; public float[] Max;
        public Loopback()
        {
            IMMDevice d; En().GetDefaultAudioEndpoint(0, 1, out d);
            Guid iid = typeof(IAudioClient).GUID; object o; d.Activate(ref iid, 23, IntPtr.Zero, out o); ac = (IAudioClient)o;
            IntPtr mixp; ac.GetMixFormat(out mixp); var mix = (WFX)Marshal.PtrToStructure(mixp, typeof(WFX)); ch = mix.nChannels;
            if (mix.wBitsPerSample != 32) throw new Exception("device mix is not 32-bit float");
            int hr = ac.Initialize(0, 0x20000, 2000000, 0, mixp, IntPtr.Zero); if (hr != 0) throw new Exception("loopback init failed 0x" + hr.ToString("X"));
            Guid cid = typeof(IAudioCaptureClient).GUID; object co; ac.GetService(ref cid, out co); cc = (IAudioCaptureClient)co;
            Max = new float[ch]; ac.Start();
        }
        public void Read(bool keep)
        {
            uint n; var buf = new float[0];
            while (cc.GetNextPacketSize(out n) == 0 && n > 0)
            {
                IntPtr p; uint frames, flags; ulong a, b; cc.GetBuffer(out p, out frames, out flags, out a, out b);
                if (keep && (flags & 2) == 0) { if (buf.Length < frames * ch) buf = new float[frames * ch]; Marshal.Copy(p, buf, 0, (int)frames * ch); for (int i = 0; i < frames * ch; i++) Max[i % ch] = Math.Max(Max[i % ch], Math.Abs(buf[i])); }
                cc.ReleaseBuffer(frames);
            }
        }
        public void Stop() { ac.Stop(); }
    }
    static string Name(IMMDevice d)
    {
        IPropertyStore ps; d.OpenPropertyStore(0, out ps);
        var key = new PKEY { f = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), p = 14 }; PV v; ps.GetValue(ref key, out v);
        return Marshal.PtrToStringUni(v.p);
    }
    // Recording devices that are plugged in, Windows' default first
    public static List<string> Mics()
    {
        var list = new List<string>();
        try
        {
            IMMDevice def; if (En().GetDefaultAudioEndpoint(1, 0, out def) == 0) list.Add(Name(def));
            IMMDeviceCollection c; En().EnumAudioEndpoints(1, 1, out c); int n; c.GetCount(out n);
            for (int i = 0; i < n; i++) { IMMDevice d; c.Item(i, out d); var name = Name(d); if (!list.Contains(name)) list.Add(name); }
        }
        catch { }
        return list;
    }
    // Records the first channel of a mic (shared mode, its own rate) until Stop.
    public class Recorder
    {
        IAudioClient ac; IAudioCaptureClient cc; int ch; public int Rate; public List<float> Samples = new List<float>();
        public Recorder(string mic)
        {
            IMMDeviceCollection c; En().EnumAudioEndpoints(1, 1, out c); int n; c.GetCount(out n); IMMDevice dev = null;
            for (int i = 0; i < n && dev == null; i++) { IMMDevice d; c.Item(i, out d); if (Name(d) == mic) dev = d; }
            if (dev == null) throw new Exception("mic not found: " + mic);
            Guid iid = typeof(IAudioClient).GUID; object o; dev.Activate(ref iid, 23, IntPtr.Zero, out o); ac = (IAudioClient)o;
            IntPtr mixp; ac.GetMixFormat(out mixp); var mix = (WFX)Marshal.PtrToStructure(mixp, typeof(WFX)); ch = mix.nChannels; Rate = (int)mix.nSamplesPerSec;
            if (mix.wBitsPerSample != 32) throw new Exception("the mic's format is not 32-bit float");
            int hr = ac.Initialize(0, 0, 20000000, 0, mixp, IntPtr.Zero); if (hr != 0) throw new Exception("mic init failed 0x" + hr.ToString("X"));
            Guid cid = typeof(IAudioCaptureClient).GUID; object co; ac.GetService(ref cid, out co); cc = (IAudioCaptureClient)co; ac.Start();
        }
        public void Read()
        {
            uint n; var buf = new float[0];
            while (cc.GetNextPacketSize(out n) == 0 && n > 0)
            {
                IntPtr p; uint frames, flags; ulong a, b; cc.GetBuffer(out p, out frames, out flags, out a, out b);
                if (buf.Length < frames * ch) buf = new float[frames * ch];
                if ((flags & 2) == 0) Marshal.Copy(p, buf, 0, (int)frames * ch); else Array.Clear(buf, 0, (int)frames * ch);
                for (int i = 0; i < frames; i++) Samples.Add(buf[i * ch]);
                cc.ReleaseBuffer(frames);
            }
        }
        public void Stop() { Read(); ac.Stop(); }
    }
    // The room check's test sound: half a second of quiet, then an 8 s sweep from 20 Hz to 20 kHz, quiet (-22 dB)
    public const double SweepStart = 0.5, SweepLength = 8;
    public static double Sweep(double t)
    {
        t -= SweepStart; if (t < 0 || t > SweepLength) return 0;
        double k = SweepLength / Math.Log(1000), fade = Math.Min(1, Math.Min(t, SweepLength - t) / 0.05);
        return Math.Sin(2 * Math.PI * 20 * k * (Math.Exp(t / k) - 1)) * 0.08 * fade;
    }
    // Plays a 2-channel test sound (so Equalizer APO treats it like YouTube or Spotify): 0 = voices (same on L and R),
    // 1 = wide ambience (different on L and R), 2 = bass (40 Hz), 3 = the room check's sweep. tick(seconds) is called while it plays.
    public static string PlayStereo(int signal, double seconds, Action<double> tick)
    {
        try
        {
            IMMDevice d; En().GetDefaultAudioEndpoint(0, 1, out d);
            Guid iid = typeof(IAudioClient).GUID; object o; d.Activate(ref iid, 23, IntPtr.Zero, out o); var ac = (IAudioClient)o;
            const int rate = 48000;
            var fmt = new WFX { wFormatTag = 0xFFFE, nChannels = 2, nSamplesPerSec = rate, nAvgBytesPerSec = rate * 8, nBlockAlign = 8, wBitsPerSample = 32, cbSize = 22, wValidBitsPerSample = 32, dwChannelMask = 3, SubFormat = new Guid("00000003-0000-0010-8000-00aa00389b71") };
            IntPtr fp = Marshal.AllocHGlobal(Marshal.SizeOf(fmt)); Marshal.StructureToPtr(fmt, fp, false);
            int hr = ac.Initialize(0, unchecked((int)0x88000000), 2000000, 0, fp, IntPtr.Zero);   // auto-convert to the device format
            Marshal.FreeHGlobal(fp); if (hr != 0) return "audio init failed 0x" + hr.ToString("X");
            uint size; ac.GetBufferSize(out size);
            Guid rid = typeof(IAudioRenderClient).GUID; object ro; ac.GetService(ref rid, out ro); var rc = (IAudioRenderClient)ro;
            var rnd = new Random(7); var pink = new double[2, 3]; int frames = (int)(rate * seconds), pos = 0; var buf = new float[size * 2]; bool started = false;
            Func<int, double> noise = c => { double w = rnd.NextDouble() * 2 - 1; pink[c, 0] = 0.99765 * pink[c, 0] + w * 0.0990460; pink[c, 1] = 0.96300 * pink[c, 1] + w * 0.2965164; pink[c, 2] = 0.57000 * pink[c, 2] + w * 1.0526913; return (pink[c, 0] + pink[c, 1] + pink[c, 2] + w * 0.1848) * 0.12; };
            while (pos < frames)
            {
                uint pad; ac.GetCurrentPadding(out pad); int take = (int)Math.Min(size - pad, frames - pos);
                for (int i = 0; i < take; i++)
                {
                    double t = (double)(pos + i) / rate, l, r;
                    if (signal == 3) l = r = Sweep(t);
                    else if (signal == 2) l = r = Math.Sin(2 * Math.PI * 40 * t) * 0.4;
                    else if (signal == 1) { l = noise(0); r = noise(1); }
                    else l = r = noise(0);
                    buf[i * 2] = (float)l; buf[i * 2 + 1] = (float)r;
                }
                if (take > 0) { IntPtr p; rc.GetBuffer((uint)take, out p); Marshal.Copy(buf, 0, p, take * 2); rc.ReleaseBuffer((uint)take, 0); pos += take; }
                if (!started) { ac.Start(); started = true; }
                if (tick != null) tick((double)pos / rate);
                Thread.Sleep(15);
            }
            Thread.Sleep(300); ac.Stop();
            return null;
        }
        catch (Exception e) { return e.Message; }
    }
    // Plays pink-ish noise bursts on the given speaker bits (WAVEFORMATEXTENSIBLE mask), in the device's mix format.
    public static string PlayBurst(uint[] speakerBits, double seconds)
    {
        try
        {
            IMMDevice d; En().GetDefaultAudioEndpoint(0, 1, out d);
            Guid iid = typeof(IAudioClient).GUID; object o; d.Activate(ref iid, 23, IntPtr.Zero, out o); var ac = (IAudioClient)o;
            IntPtr mixp; ac.GetMixFormat(out mixp); var mix = (WFX)Marshal.PtrToStructure(mixp, typeof(WFX));
            if (mix.wBitsPerSample != 32) return "device mix is not 32-bit float";
            int ch = mix.nChannels; uint mask = mix.dwChannelMask; int rate = (int)mix.nSamplesPerSec;
            var slots = new List<int>();
            foreach (uint bit in speakerBits) { int slot = -1, idx = 0; for (int b = 0; b < 32; b++) if ((mask & (1u << b)) != 0) { if ((1u << b) == bit) { slot = idx; break; } idx++; } if (slot >= 0 && slot < ch) slots.Add(slot); }
            if (slots.Count == 0) return "this output has no such speaker";
            int hr = ac.Initialize(0, 0, 2000000, 0, mixp, IntPtr.Zero); if (hr != 0) return "audio init failed 0x" + hr.ToString("X");
            uint size; ac.GetBufferSize(out size);
            Guid rid = typeof(IAudioRenderClient).GUID; object ro; ac.GetService(ref rid, out ro); var rc = (IAudioRenderClient)ro;
            int frames = (int)(rate * seconds), pos = 0; var rnd = new Random(7); double b0 = 0, b1 = 0, b2 = 0; bool lfe = speakerBits.Contains(0x8u);
            var buf = new float[size * ch]; bool started = false;
            while (pos < frames)
            {
                uint pad; ac.GetCurrentPadding(out pad); int take = (int)Math.Min(size - pad, frames - pos);
                if (take > 0)
                {
                    Array.Clear(buf, 0, take * ch);
                    for (int i = 0; i < take; i++)
                    {
                        double t = (double)(pos + i) / rate; bool on = (t % 1.0) < 0.5; double v;
                        if (lfe) v = Math.Sin(2 * Math.PI * 45 * t) * 0.5;
                        else { double w = rnd.NextDouble() * 2 - 1; b0 = 0.99765 * b0 + w * 0.0990460; b1 = 0.96300 * b1 + w * 0.2965164; b2 = 0.57000 * b2 + w * 1.0526913; v = (b0 + b1 + b2 + w * 0.1848) * 0.12; }
                        if (!on) v = 0;
                        foreach (int s in slots) buf[i * ch + s] = (float)v;
                    }
                    IntPtr p; rc.GetBuffer((uint)take, out p); Marshal.Copy(buf, 0, p, take * ch); rc.ReleaseBuffer((uint)take, 0); pos += take;
                }
                if (!started) { ac.Start(); started = true; }
                Thread.Sleep(15);
            }
            Thread.Sleep(300); ac.Stop();
            return null;
        }
        catch (Exception e) { return e.Message; }
    }
}

static class Setup
{
    public static string Dir = @"C:\ProgramData\AudioLab";
    const string Keeper = @"C:\ProgramData\SurroundKeeper";
    public static string EapoConfig = @"C:\Program Files\EqualizerAPO\config\config.txt";   // tests point these two elsewhere
    public static string TvMatch() { try { var t = File.ReadAllText(Path.Combine(Dir, "output.txt")).Trim(); return t.Length > 0 ? t : "SAMSUNG"; } catch { return "SAMSUNG"; } }
    public static string Apply()
    {
        try
        {
            var p = Process.Start(new ProcessStartInfo(Path.Combine(Keeper, "Surround.exe"), "default \"" + TvMatch() + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
            var o = p.StandardOutput.ReadToEnd(); p.WaitForExit(15000);
            return o.Trim().Length > 0 ? o.Trim() : "Default output: " + TvMatch();
        }
        catch (Exception e) { return "could not set the output: " + e.Message; }
    }
    // Puts back the TV output's spatial sound, layout, format and default role when Windows has re-created it (Surround.exe
    // keep). The stored spatial value alone doesn't start the Dolby encoder; picking it in Settings does. spatial-sound.ps1
    // makes that pick, but it opens Settings on screen and hasn't been tested end to end, so it only runs when
    // C:\ProgramData\AudioLab\spatial-auto.txt exists. True when something was put back.
    public static bool KeepTv()
    {
        var p = Process.Start(new ProcessStartInfo(Path.Combine(Keeper, "Surround.exe"), "keep \"" + TvMatch() + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
        var o = p.StandardOutput.ReadToEnd(); p.WaitForExit(15000);
        if (o.IndexOf("put back", StringComparison.Ordinal) < 0) return false;
        int at = o.IndexOf("spatial: ", StringComparison.Ordinal);
        if (at >= 0 && File.Exists(Path.Combine(Dir, "spatial-auto.txt"))) Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(Dir, "spatial-sound.ps1") + "\" \"" + o.Substring(at + 9).Trim() + "\"") { UseShellExecute = false, CreateNoWindow = true }).WaitForExit(60000);
        return true;
    }
    // A controller's or a virtual device's speaker taking over as the default (DS4Windows/VIIPER create a new DualSense
    // speaker when they restart, and Windows may make it the default): the TV goes back. A headset or speaker someone
    // picked (Bluetooth, USB) is left alone.
    public static bool NotAnOutput(string name)
    {
        return System.Text.RegularExpressions.Regex.IsMatch(name ?? "", @"DualSense|Wireless Controller|VIIPER|DS4|Xbox|Steam Streaming|CABLE|Virtual", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
    static readonly List<DateTime> backs = new List<DateTime>();
    public static void TvBackAsDefault()
    {
        string now = Audio.DefaultName();
        if (!NotAnOutput(now) || now.IndexOf(TvMatch(), StringComparison.OrdinalIgnoreCase) >= 0) return;
        backs.RemoveAll(t => (DateTime.Now - t).TotalMinutes > 30);
        if (backs.Count >= 5) return;   // something keeps taking it back: stop fighting for a while
        backs.Add(DateTime.Now);
        string o = Apply();
        try { var log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "my-console", "default-output.log"); Directory.CreateDirectory(Path.GetDirectoryName(log)); File.AppendAllText(log, DateTime.Now.ToString("s") + " default was \"" + now + "\": " + o + Environment.NewLine); } catch { }
    }
    // ---- stereo upmix (Equalizer APO)
    public static bool EapoInstalled() { return File.Exists(EapoConfig); }
    public static bool EapoAttached() { return EapoOnTv() != 0; }
    // ---- the TV output's sound card (the HDMI audio function, as Device Manager sees it)
    // "" when it's fine; "restart: ..." when only a restart of Windows clears it (a driver left half-reset plays into
    // nothing: the TV stays silent though Windows shows sound going out); "failed: ..." for other problems.
    // A device restart (pnputil) is what leaves it that way, so nothing here restarts the device itself.
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint dn, string id, int flags);
    [DllImport("cfgmgr32.dll")] static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint dn, int flags);
    public static Func<string, uint[]> Probe = id => { uint dn, st, pr; return CM_Locate_DevNodeW(out dn, id, 0) == 0 && CM_Get_DevNode_Status(out st, out pr, dn, 0) == 0 ? new[] { st, pr } : null; };
    // "{2}.\\?\hdaudio#func_01&ven_1002&...#7&1bac925c&0&0001#{6994ad04-...}\..." -> HDAUDIO\FUNC_01&VEN_1002&...\7&1BAC925C&0&0001
    public static string CardId(string path)
    {
        int at = path == null ? -1 : path.IndexOf(@"\\?\"); if (at < 0) return null;
        string rest = path.Substring(at + 4); int end = rest.IndexOf("#{"); if (end < 0) return null;
        return rest.Substring(0, end).Replace('#', '\\').ToUpperInvariant();
    }
    public static string Describe(uint[] s)
    {
        if (s == null) return "";
        if ((s[0] & 0x100) != 0 || s[1] == 14) return "restart: the TV's sound card needs Windows to restart before it plays again";   // DN_NEED_RESTART, CM_PROB_NEED_RESTART
        if ((s[0] & 0x400) != 0) return "failed: the TV's sound card has a problem (Device Manager code " + s[1] + ")";   // DN_HAS_PROBLEM
        return "";
    }
    public static string TvSound()
    {
        try { return File.ReadAllText(Path.Combine(Dir, "tv-sound-test.txt")).Trim(); } catch { }   // tests: pretend a state
        string match; try { match = File.ReadAllText(Path.Combine(Dir, "output.txt")).Trim(); } catch { return ""; }
        using (var r = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render"))
            foreach (var id in r.GetSubKeyNames())
                using (var k = r.OpenSubKey(id))
                using (var p = k.OpenSubKey("Properties"))
                {
                    var name = p == null ? null : p.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") as string;
                    if (!(k.GetValue("DeviceState") is int) || (int)k.GetValue("DeviceState") != 1 || name == null || match == "" || name.IndexOf(match, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var card = CardId(p.GetValue("{233164c8-1b2c-4c7d-bc68-b671687a2567},1") as string);
                    if (card != null) return Describe(Probe(card));
                }
        return "";
    }
    // 1: Equalizer APO is on the TV output, 0: the output is there without it (Windows re-created it), -1: no TV output
    public static int EapoOnTv()
    {
        string match; try { match = File.ReadAllText(Path.Combine(Dir, "output.txt")).Trim(); } catch { return -1; }
        int found = -1;
        using (var r = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render"))
            foreach (var id in r.GetSubKeyNames())
                using (var k = r.OpenSubKey(id))
                using (var p = k.OpenSubKey("Properties"))
                using (var f = k.OpenSubKey("FxProperties"))
                {
                    var name = p == null ? null : p.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") as string;
                    if (!(k.GetValue("DeviceState") is int) || (int)k.GetValue("DeviceState") != 1 || f == null || name == null || match == "" || name.IndexOf(match, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!string.Equals(f.GetValue("{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},5") as string, "{EACD2258-FCAC-4FF4-B36D-419E924A6D79}", StringComparison.OrdinalIgnoreCase)) return 0;
                    found = 1;
                }
        return found;
    }
    public static readonly string[] PresetNames = { "Off", "Balanced", "Clear voices", "Wide" };
    static readonly double[][] Presets = { null, new[] { 0.0, 0, 0 }, new[] { 3.0, -3, -2 }, new[] { -2.0, 3, 0 } };   // centre, surround, sub (dB)
    static readonly string[] Levels = { "center", "surround", "sub" };
    public static readonly int[] Bands = { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
    public static readonly string[] ToneNames = { "Flat", "Dialogue", "Bass boost", "Night", "Soft treble" };
    static readonly double[][] Tones = {
        new double[10],
        new double[] { 0, 0, -1, -1, 0, 1, 3, 3, 1, 0 },
        new double[] { 5, 4, 3, 1, 0, 0, 0, 0, 0, 0 },
        new double[] { -4, -3, -2, 0, 0, 1, 2, 2, 0, -1 },
        new double[] { 0, 0, 0, 0, 0, 0, 0, -1, -3, -4 } };
    public static int ToneIndex(Dictionary<string, double> u)
    {
        for (int i = 0; i < Tones.Length; i++) if (Enumerable.Range(0, 10).All(j => u["eq" + j] == Tones[i][j])) return i;
        return -1;   // custom EQ
    }
    public static void UseTone(Dictionary<string, double> u, int i) { for (int j = 0; j < 10; j++) u["eq" + j] = Tones[i][j]; }
    public static int PresetIndex(Dictionary<string, double> u)
    {
        if (u["on"] <= 0) return 0;
        for (int i = 1; i < Presets.Length; i++) if (Enumerable.Range(0, 3).All(j => u[Levels[j]] == Presets[i][j])) return i;
        return -1;   // custom levels
    }
    public static void UsePreset(Dictionary<string, double> u, int i)
    {
        u["on"] = i == 0 ? 0 : 1;
        if (i > 0) for (int j = 0; j < 3; j++) u[Levels[j]] = Presets[i][j];
    }
    public static Dictionary<string, double> LoadUpmix()
    {
        // Out of the box it favours dialogue (Clear voices, Dialogue tone, films' dialogue +3 dB); Balanced + Flat is "normal"
        var d = new Dictionary<string, double> { { "on", 1 }, { "center", 3 }, { "surround", -3 }, { "sub", -2 }, { "delay", 12 }, { "crossover", 100 }, { "cdelay", 0 } };
        for (int j = 0; j < 10; j++) d["eq" + j] = Tones[1][j];
        try { foreach (var l in File.ReadAllLines(Path.Combine(Dir, "upmix.ini"))) { var kv = l.Split('='); if (kv.Length == 2) d[kv[0].Trim()] = double.Parse(kv[1], CultureInfo.InvariantCulture); } } catch { }
        return d;
    }
    // The watcher (--watch) keeps this up to date: while an app plays its own surround mix the upmix steps aside,
    // because copying the front pair into the centre would lay music and effects over the dialogue.
    public static bool SurroundMode;
    public static Func<bool> Sides = Audio.HasSides;
    public static string SaveUpmix(Dictionary<string, double> u)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllLines(Path.Combine(Dir, "upmix.ini"), u.Select(kv => kv.Key + "=" + kv.Value.ToString(CultureInfo.InvariantCulture)));
            Func<string, double> g = k => Math.Pow(10, u[k] / 20.0);
            Func<double, string> f = x => x.ToString("0.###", CultureInfo.InvariantCulture);
            double c = 0.42 * g("center"), s = 0.42 * g("surround"), sx = 0.30 * g("surround"), r = 0.30 * g("surround"), rx = 0.22 * g("surround"), b = 0.22 * g("sub");
            bool sides = Sides();
            if (!sides) { r = Math.Sqrt(r * r + s * s); rx = Math.Sqrt(rx * rx + sx * sx); }   // 5.1: the surround pair takes the side share too (same power)
            // Windows hands every stream over already in the output's 7.1 layout, so the upmix can't single out stereo:
            // it adds to whatever the stream has. Movies sent as passthrough (Kodi, NuvioDeck) skip it entirely.
            // Equalizer APO needs negative factors written as "+-0.3*R"; "-0.3*R" is misread and clips.
            var lines = new List<string> {
                "# Written by Audio Lab (C:\\ProgramData\\AudioLab\\upmix.ini). Spreads front left/right to the other speakers.",
                "Stage: pre-mix" };
            // 5.1 speakers: Windows hands streams over in the 7.1 layout, and a film's 5.1 surrounds arrive on the side
            // channels, which no speaker plays. Fold them into the rear pair (the stereo upmix below adds to that).
            if (!sides) lines.Add("Copy: RL=RL+SL RR=RR+SR SL=0*SL SR=0*SR");
            // A film's centre channel carries the dialogue and the front pair the music it competes with: lifting voices turns
            // the front pair down (so nothing clips), lowering them turns the centre down; surrounds and sub stay as mixed.
            if (SurroundMode && u["center"] != 0)
                lines.AddRange(new[] { u["center"] > 0 ? "Channel: L R" : "Channel: C", "Preamp: " + f(-Math.Abs(u["center"])) + " dB", "Channel: all" });
            if (u["on"] > 0 && !SurroundMode)
                lines.AddRange(new[] {
                "Copy: C=C+" + f(c) + "*L+" + f(c) + "*R " + (sides ? "SL=SL+" + f(s) + "*L+-" + f(sx) + "*R SR=SR+" + f(s) + "*R+-" + f(sx) + "*L " : "") + "RL=RL+" + f(r) + "*L+-" + f(rx) + "*R RR=RR+" + f(r) + "*R+-" + f(rx) + "*L SUB=SUB+" + f(b) + "*L+" + f(b) + "*R",
                "Channel: SL SR RL RR", "Delay: " + f(u["delay"]) + " ms", "Channel: SUB", "Filter: ON LP Fc " + f(u["crossover"]) + " Hz", "Channel: L R", "Preamp: -2 dB", "Channel: all" });
            if (u["on"] > 0 && !SurroundMode && u["cdelay"] > 0) lines.AddRange(new[] { "Channel: C", "Delay: " + f(u["cdelay"]) + " ms", "Channel: all" });
            double boost = Enumerable.Range(0, 10).Max(j => u["eq" + j]);
            if (ToneIndex(u) != 0)   // the preamp takes back the biggest boost so loud parts don't clip
                lines.AddRange(new[] { "GraphicEQ: " + string.Join("; ", Enumerable.Range(0, 10).Select(j => Bands[j] + " " + f(u["eq" + j]))), "Preamp: -" + f(Math.Max(0, boost)) + " dB" });
            if (File.Exists(Path.Combine(Dir, "custom.txt"))) lines.Add("Include: " + Path.Combine(Dir, "custom.txt"));
            File.WriteAllLines(EapoConfig, lines);
            return null;
        }
        catch (Exception e) { return "could not write the upmix config: " + e.Message; }
    }
    // Plays the wide stereo test sound and returns the loudest level the output sent on each channel.
    public static float[] Measure()
    {
        var loop = new Audio.Loopback();
        var err = Audio.PlayStereo(1, 2.5, t => loop.Read(t > 0.8)); loop.Stop();
        if (err != null) throw new Exception(err);
        return loop.Max;
    }
    // Plays stereo with the upmix on, then off, and reads what Windows reports for Audio Lab's own stream.
    // On: centre, surrounds and sub should get sound. Off: only front left/right.
    public static bool CheckUpmix(Dictionary<string, double> u, List<string> report)
    {
        report.Add("Output: " + Audio.DefaultName());
        if (!EapoInstalled()) { report.Add("FAIL Equalizer APO is not installed"); return false; }
        if (!EapoAttached()) { report.Add("FAIL Equalizer APO is not attached to the output (run DeviceSelector.exe once)"); return false; }
        var saved = new Dictionary<string, double>(u);
        Func<bool, float[]> measure = on => { u["on"] = on ? 1 : 0; SaveUpmix(u); Thread.Sleep(400); return Measure(); };
        float[] a, b;
        try { if (saved["on"] <= 0) UsePreset(u, 1); a = measure(true); b = measure(false); }
        catch (Exception e) { report.Add("FAIL " + e.Message); return false; }
        finally { foreach (var kv in saved) u[kv.Key] = kv.Value; SaveUpmix(u); }
        if (a.Length < 6) { report.Add("SKIP the output mixes to " + a.Length + " channels, so the speakers can't be told apart"); return true; }
        Func<float[], string> raw = p => string.Join(" ", p.Select(x => x.ToString("0.000", CultureInfo.InvariantCulture)));
        report.Add("Levels per channel (FL FR C LFE BL BR SL SR) with upmix: " + raw(a) + ", without: " + raw(b));
        Func<float[], int[], float> peak = (p, idx) => idx.Where(i => i < p.Length).Select(i => p[i]).DefaultIfEmpty(0).Max();
        Func<float, string> db = x => x < 0.0001f ? "silent" : (20 * Math.Log10(x)).ToString("0") + " dB";
        bool ok = true;
        foreach (var g in new[] { Tuple.Create("centre", new[] { 2 }), Tuple.Create("surrounds", new[] { 4, 5, 6, 7 }), Tuple.Create("sub", new[] { 3 }) })
        {
            float on = peak(a, g.Item2), off = peak(b, g.Item2); bool pass = on > 0.005f && off < on * 0.25f; ok &= pass;
            report.Add((pass ? "PASS " : "FAIL ") + g.Item1 + ": " + db(on) + " with upmix, " + db(off) + " without");
        }
        if (a.Max() > 1f) { ok = false; report.Add("FAIL clipping: a channel goes over full scale (" + db(a.Max()) + ") with the upmix"); }
        return ok;
    }
}

// Room check: plays the sweep, records it at the seat, and works out what the room and speakers do to it.
static class Room
{
    static void Fft(double[] re, double[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++) { int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; } }
        for (int len = 2; len <= n; len <<= 1)
        {
            double a = -2 * Math.PI / len, wr = Math.Cos(a), wi = Math.Sin(a);
            for (int i = 0; i < n; i += len)
            {
                double cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int p = i + k, q = p + len / 2; double tr = re[q] * cr - im[q] * ci, ti = re[q] * ci + im[q] * cr;
                    re[q] = re[p] - tr; im[q] = im[p] - ti; re[p] += tr; im[p] += ti; double nr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = nr;
                }
            }
        }
    }
    public static readonly double[] Centers = Enumerable.Range(0, 59).Select(k => 20 * Math.Pow(2, k / 6.0)).ToArray();   // 1/6 octave, 20 Hz-16 kHz
    // One measurement: dB per band against the 500 Hz-2 kHz average, so mics and volume settings compare.
    public static double[] Measure(string mic)
    {
        var rec = new Audio.Recorder(mic); Thread.Sleep(300);
        var err = Audio.PlayStereo(3, Audio.SweepStart + Audio.SweepLength + 1, t => rec.Read()); Thread.Sleep(500); rec.Stop();
        if (err != null) throw new Exception(err);
        int fs = rec.Rate, n = 1; float[] x = rec.Samples.ToArray(); int m = (int)((Audio.SweepStart + Audio.SweepLength + 0.1) * fs);
        float noise = x.Take(fs / 4).Select(v => Math.Abs(v)).DefaultIfEmpty(0).Max();   // the room before the sweep starts
        if (x.Max(v => Math.Abs(v)) < Math.Max(noise * 4, 1e-5f)) throw new Exception("the mic didn't hear the sweep: are the TV and speakers on, and is it the right mic?");
        while (n < x.Length + m) n <<= 1;
        double[] xr = new double[n], xi = new double[n], sr = new double[n], si = new double[n];
        for (int i = 0; i < x.Length; i++) xr[i] = x[i];
        for (int i = 0; i < m; i++) sr[i] = Audio.Sweep((double)i / fs);
        Fft(xr, xi); Fft(sr, si);
        double max = 0; for (int i = 0; i < n; i++) max = Math.Max(max, sr[i] * sr[i] + si[i] * si[i]);
        for (int i = 0; i < n; i++)   // recording / sweep, kept stable where the sweep has no energy; conjugated so a forward FFT inverts it
        {
            double d = sr[i] * sr[i] + si[i] * si[i] + max * 1e-4, r = (xr[i] * sr[i] + xi[i] * si[i]) / d, im = (xi[i] * sr[i] - xr[i] * si[i]) / d;
            xr[i] = r; xi[i] = -im;
        }
        Fft(xr, xi);   // xr is now the impulse response (scaled by n, which the relative levels don't mind)
        int peak = 0; for (int i = 1; i < n; i++) if (Math.Abs(xr[i]) > Math.Abs(xr[peak])) peak = i;
        int w = 1; while (w < fs / 2) w <<= 1;   // 0.5 s+ after the direct sound: the room's bass is in it
        double[] hr = new double[w], hi = new double[w]; int start = peak - fs / 200;
        for (int i = 0; i < w; i++) { int j = (start + i + n) % n; double fade = i > w * 3 / 4 ? 0.5 + 0.5 * Math.Cos(Math.PI * (i - w * 3 / 4) / (w / 4.0)) : 1; hr[i] = xr[j] * fade; }
        Fft(hr, hi);
        Func<double, double, double> band = (lo, hi2) =>
        {
            int a = Math.Max(1, (int)(lo * w / fs)), b = Math.Max(a + 1, (int)(hi2 * w / fs)); double sum = 0;
            for (int i = a; i < b; i++) sum += hr[i] * hr[i] + hi[i] * hi[i];
            return 10 * Math.Log10(sum / (b - a) + 1e-30);
        };
        double refDb = band(500, 2000);
        return Centers.Select(c => band(c * Math.Pow(2, -1 / 12.0), c * Math.Pow(2, 1 / 12.0)) - refDb).ToArray();
    }
    // How uneven 100-500 Hz is (dB): where the centre and the front pair cancel
    static double Rough(double[] db)
    {
        var v = Centers.Select((c, i) => new { c, d = db[i] }).Where(p => p.c >= 100 && p.c <= 500).Select(p => p.d).ToArray();
        double avg = v.Average(); return Math.Sqrt(v.Select(d => (d - avg) * (d - avg)).Average());
    }
    // Measures as things are, then with the centre 0-3 ms later, keeps the evenest, and writes a csv of every run.
    public static string Check(string mic, Dictionary<string, double> u, Action<string> say)
    {
        var runs = new List<Tuple<string, double[]>>(); double was = u["cdelay"], best = was;
        say("Measuring the sound at the mic: keep the room quiet"); var now = Measure(mic); runs.Add(Tuple.Create("as set", now));
        if (u["on"] > 0)   // the centre only gets the front pair's sound with the upmix on
        {
            double bestRough = Rough(now);
            foreach (var d in new double[] { 0, 1, 2, 3 })
            {
                if (d == was) continue;
                say("Trying the centre " + d + " ms later"); u["cdelay"] = d; Setup.SaveUpmix(u); Thread.Sleep(400);
                var r = Measure(mic); runs.Add(Tuple.Create("centre +" + d + " ms", r));
                if (Rough(r) < bestRough - 0.5) { bestRough = Rough(r); best = d; }   // only switch for a clear gain
            }
            u["cdelay"] = best; Setup.SaveUpmix(u);
        }
        var file = Path.Combine(Setup.Dir, "room-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".csv");
        File.WriteAllLines(file, new[] { "Hz," + string.Join(",", runs.Select(r => r.Item1)) }.Concat(Centers.Select((c, i) =>
            c.ToString("0", CultureInfo.InvariantCulture) + "," + string.Join(",", runs.Select(r => r.Item2[i].ToString("0.0", CultureInfo.InvariantCulture))))));
        var final = runs.First(r => r.Item1 == (best == was ? "as set" : "centre +" + best + " ms")).Item2;
        Func<double, double, double> avg = (lo, hi) => Centers.Select((c, i) => new { c, d = final[i] }).Where(p => p.c >= lo && p.c <= hi).Average(p => p.d);
        var dips = Centers.Select((c, i) => new { c, d = final[i] }).Where(p => p.c >= 60 && p.c <= 5000 && p.d < -8).Select(p => p.c.ToString("0") + " Hz").ToList();
        return string.Format("Bass (40-100 Hz) {0:+0;-0} dB, lower mids (100-500 Hz) {1:+0;-0} dB, treble (5-10 kHz) {2:+0;-0} dB against the mids. ", avg(40, 100), avg(100, 500), avg(5000, 10000)) +
            (dips.Count > 0 ? "Dips: " + string.Join(", ", dips.Take(5)) + ". " : "No deep dips. ") +
            (best != was ? "Centre delay set to " + best + " ms (it evened out 100-500 Hz). " : "Centre delay left at " + was + " ms. ") + "Saved " + file;
    }
}

class Lab : Form
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    const ushort UP = 1, DOWN = 2, LEFT = 4, RIGHT = 8, LB = 0x100, RB = 0x200, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;

    // A setting card: Num/Lo/Hi draw a slider, Options/Index draw preset pills.
    class Row { public string Label, Caption, Hint; public Func<string> Value; public Action<int> Change; public Action Activate; public Func<double> Num; public double Lo, Hi; public string[] Options; public Func<int> Index; public Func<int[]> Speakers; }
    static readonly string[] Tabs = { "Sound", "Equalizer", "Tests" };
    // Button names as printed on the pad: setup writes "xbox" or "playstation" to controller.txt
    static readonly bool Xbox = File.Exists(Path.Combine(Setup.Dir, "controller.txt")) && File.ReadAllText(Path.Combine(Setup.Dir, "controller.txt")).Trim() == "xbox";
    static readonly string KA = Xbox ? "A" : "✕", KB = Xbox ? "B" : "○", KX = Xbox ? "X" : "□", KY = Xbox ? "Y" : "△", KL = Xbox ? "LB" : "L1", KR = Xbox ? "RB" : "R1";
    readonly List<Row>[] tabRows = { new List<Row>(), null, new List<Row>() };
    int tab, sel, band; string status = ""; List<Audio.Stream> streams = new List<Audio.Stream>();
    int speaker, signal, mic; List<string> mics = Audio.Mics(); Dictionary<string, double> upmix = Setup.LoadUpmix();
    static readonly string[] SignalNames = { "Voices", "Wide ambience", "Bass" };
    ushort lastButtons; DateTime repeatAt = DateTime.MaxValue; int heldDir;
    static readonly string[] SpeakerNames = { "Front left", "Centre", "Front right", "Surround left", "Surround right", "Sub", "All in turn" };
    static readonly int[][] SpeakerMap = { new[] { 0 }, new[] { 2 }, new[] { 1 }, new[] { 6, 4 }, new[] { 7, 5 }, new[] { 3 } };   // speaker test -> map positions
    static readonly uint[][] SpeakerBits = { new[] { 0x1u }, new[] { 0x4u }, new[] { 0x2u }, new[] { 0x200u, 0x10u }, new[] { 0x400u, 0x20u }, new[] { 0x8u } };
    static readonly Color bgTop = Color.FromArgb(16, 20, 30), bgBottom = Color.FromArgb(6, 7, 11), ink = Color.FromArgb(244, 246, 250),
        mute = Color.FromArgb(150, 160, 176), faint = Color.FromArgb(84, 94, 112), accent = Color.FromArgb(96, 165, 255), accent2 = Color.FromArgb(150, 120, 255),
        hot = Color.FromArgb(255, 110, 90), card = Color.FromArgb(22, 27, 37), cardSel = Color.FromArgb(32, 40, 56), track = Color.FromArgb(46, 54, 70);
    volatile bool busy;
    List<Row> rows { get { return tabRows[tab]; } }
    RectangleF mapArea; bool wasPlaying; Bitmap backdrop;   // the background is drawn once per window size: gradients are slow at 4K

    Row Level(string label, string caption, string key, double lo, double hi, double step, double reset, string unit, string hint, int[] speakers)
    {
        return new Row { Label = label, Caption = caption, Hint = hint, Num = () => upmix[key], Lo = lo, Hi = hi, Speakers = () => speakers,
            Value = () => unit == " dB" ? Db(upmix[key]) : upmix[key] + unit,
            Change = d => { upmix[key] = Math.Max(lo, Math.Min(hi, upmix[key] + d * step)); SaveUpmix(); },
            Activate = () => { upmix[key] = reset; SaveUpmix(); } };
    }

    public Lab()
    {
        Text = "Audio Lab"; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; BackColor = bgBottom; DoubleBuffered = true; KeyPreview = true; TopMost = true;
        var sound = tabRows[0];
        sound.Add(new Row { Label = "Stereo upmix", Caption = "spreads stereo to every speaker", Speakers = () => new[] { 2, 3, 4, 5, 6, 7 }, Options = Setup.PresetNames, Index = () => Setup.PresetIndex(upmix), Hint = "YouTube, Spotify and games are stereo; this fills the centre, surrounds and sub. Left/Right: preset, A: on/off",
            Change = d => { int i = Math.Max(0, Setup.PresetIndex(upmix)), n = Setup.PresetNames.Length; Setup.UsePreset(upmix, (i + d + n) % n); SaveUpmix(); },
            Activate = () => { upmix["on"] = upmix["on"] > 0 ? 0 : 1; SaveUpmix(); } });
        int[] surrounds = { 4, 5, 6, 7 }, centre = { 2 }, subw = { 3 };
        sound.Add(Level("Centre", "voices", "center", -20, 6, 1, 0, " dB", "Louder voices: for stereo, how much goes to the centre speaker; for films through the PC, the dialogue against everything else. A resets", centre));
        sound.Add(Level("Surrounds", "ambience", "surround", -20, 6, 1, 0, " dB", "How much goes to the side and rear speakers. A resets", surrounds));
        sound.Add(Level("Sub", "bass", "sub", -20, 6, 1, 0, " dB", "How much bass goes to the sub. A resets", subw));
        sound.Add(Level("Surround delay", "keeps voices up front", "delay", 0, 30, 1, 12, " ms", "Delaying the surrounds keeps voices anchored to the front. A resets to 12 ms", surrounds));
        sound.Add(Level("Centre delay", "lines the centre up with left/right", "cdelay", 0, 5, 1, 0, " ms", "A soundbar's centre can run ahead of left/right; the room check finds the best value. A resets", centre));
        sound.Add(Level("Sub crossover", "where the sub takes over", "crossover", 40, 200, 10, 100, " Hz", "Highest pitch the upmix sends to the sub. A resets to 100 Hz", subw));
        var tests = tabRows[2];
        tests.Add(new Row { Label = "Speaker test", Caption = "a burst of noise on one speaker", Speakers = () => speaker < 6 ? SpeakerMap[speaker] : new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, Value = () => SpeakerNames[speaker], Change = d => speaker = (speaker + d + SpeakerNames.Length) % SpeakerNames.Length, Activate = TestSpeaker, Hint = "Left/Right picks a speaker, A plays it" });
        tests.Add(new Row { Label = "Compare upmix", Caption = "upmix off and on every 4 s", Value = () => SignalNames[signal], Change = d => signal = (signal + d + SignalNames.Length) % SignalNames.Length, Activate = Compare, Hint = "Plays a stereo test sound, switching the upmix off and on every 4 s" });
        tests.Add(new Row { Label = "Check upmix", Caption = "measures which speakers get sound", Value = () => "6 s, automatic", Activate = () => Busy("Checking the upmix...", () => { var r = new List<string>(); Setup.CheckUpmix(upmix, r); return string.Join("\n", r); }), Hint = "Plays stereo with and without the upmix and checks which speakers got sound" });
        tests.Add(new Row { Label = "Room check", Caption = "a mic at your seat measures the sound", Value = () => mics.Count == 0 ? "no mic found" : mics[mic % mics.Count],
            Change = d => { mics = Audio.Mics(); if (mics.Count > 0) mic = (mic + d + mics.Count) % mics.Count; }, Activate = RoomCheck,
            Hint = "Put a mic where your head is, Left/Right picks it, A runs: about a minute of sweeps, then the best centre delay is kept" });
        tests.Add(new Row { Label = "Lip-sync clip", Caption = "the beep should land on the flash", Value = () => "flash + beep", Activate = PlayClip, Hint = "Plays full screen; the beep should land on the flash" });
        tests.Add(new Row { Label = "Fix sound", Caption = "if a player goes silent", Value = () => "TV as output", Activate = () => Busy("Fixing...", Setup.Apply), Hint = "Puts the TV back as the sound output (use if a player goes silent)" });
        var t = new System.Windows.Forms.Timer { Interval = 33 }; t.Tick += (s, e) => Poll(); t.Start();
        // live levels only repaint the speaker map, and only while something plays or just stopped
        var m = new System.Windows.Forms.Timer { Interval = 100 }; m.Tick += (s, e) =>
        {
            streams = Audio.Sessions(); bool playing = streams.Any(st => st.Peaks.Any(p => p > 0.003f));
            if ((playing || wasPlaying) && !mapArea.IsEmpty) Invalidate(Rectangle.Inflate(Rectangle.Round(mapArea), 80, 80));
            wasPlaying = playing;
        }; m.Start();
        KeyDown += (s, e) =>
        {
            var k = e.KeyCode; ushort b = k == Keys.Up ? UP : k == Keys.Down ? DOWN : k == Keys.Left ? LEFT : k == Keys.Right ? RIGHT : k == Keys.Enter || k == Keys.Space ? A : k == Keys.Escape ? B :
                k == Keys.Q || k == Keys.PageUp ? LB : k == Keys.E || k == Keys.Tab || k == Keys.PageDown ? RB : k == Keys.X ? X : k == Keys.Y ? Y : (ushort)0;
            if (b != 0) Press(b);
        };
    }
    static string Db(double v) { return (v > 0 ? "+" : "") + v.ToString("0") + " dB"; }
    void SaveUpmix() { var err = Setup.SaveUpmix(upmix); status = err ?? ""; Invalidate(); }
    void Busy(string msg, Func<string> work)
    {
        if (busy) return; busy = true; status = msg; Invalidate();
        new Thread(() => { string r; try { r = work(); } catch (Exception e) { r = e.Message; } status = r ?? "Done"; busy = false; BeginInvoke((Action)Invalidate); }) { IsBackground = true }.Start();
    }
    void TestSpeaker()
    {
        int which = speaker;
        Busy("Playing " + SpeakerNames[which] + "...", () =>
        {
            if (which < 6) return Audio.PlayBurst(SpeakerBits[which], 3) ?? (SpeakerNames[which] + " played. Did it come from the right speaker?");
            for (int i = 0; i < 6; i++) { status = "Now: " + SpeakerNames[i]; BeginInvoke((Action)Invalidate); var e = Audio.PlayBurst(SpeakerBits[i], 2); if (e != null) return SpeakerNames[i] + ": " + e; Thread.Sleep(400); }
            return "Order was: front left, centre, front right, surround left, surround right, sub";
        });
    }
    void Compare()
    {
        int sig = signal; double was = upmix["on"]; bool shown = false, on = false;
        Busy("Upmix OFF", () =>
        {
            if (was <= 0 && Setup.PresetIndex(upmix) == 0) Setup.UsePreset(upmix, 1);
            try
            {
                return Audio.PlayStereo(sig, 16, t =>
                {
                    bool now = ((int)(t / 4)) % 2 == 1; if (shown && now == on) return;
                    shown = true; on = now; upmix["on"] = on ? 1 : 0; Setup.SaveUpmix(upmix);
                    status = on ? "Upmix ON  (centre, surrounds and sub join in)" : "Upmix OFF  (front left/right only)"; BeginInvoke((Action)Invalidate);
                }) ?? "Done. The upmix is back to " + (was > 0 ? "on" : "off") + ".";
            }
            finally { upmix["on"] = was; Setup.SaveUpmix(upmix); }
        });
    }
    void RoomCheck()
    {
        mics = Audio.Mics(); if (mics.Count == 0) { status = "No mic found. Plug one in and try again."; Invalidate(); return; }
        string name = mics[mic % mics.Count];
        Busy("Room check with " + name, () => Room.Check(name, upmix, m => { status = m; BeginInvoke((Action)Invalidate); }));
    }
    void PlayClip()
    {
        var clip = Path.Combine(Setup.Dir, "synctest.mp4"); if (!File.Exists(clip)) { status = "No clip at " + clip; Invalidate(); return; }
        var mpc = new[] { @"C:\Program Files (x86)\K-Lite Codec Pack\MPC-HC64\mpc-hc64.exe", @"C:\Program Files\MPC-HC\mpc-hc64.exe" }.FirstOrDefault(File.Exists);
        try { if (mpc != null) Process.Start(mpc, "\"" + clip + "\" /fullscreen /play /close"); else Process.Start(new ProcessStartInfo(clip) { UseShellExecute = true }); TopMost = false; status = "Clip playing"; }
        catch (Exception e) { status = e.Message; }
        Invalidate();
    }
    void Tone(int d) { int i = Math.Max(0, Setup.ToneIndex(upmix)), n = Setup.ToneNames.Length; Setup.UseTone(upmix, (i + d + n) % n); SaveUpmix(); }

    void Press(ushort b)
    {
        if ((b & B) != 0) { if (busy) status = "Wait for the test to finish"; else Close(); Invalidate(); return; }
        if ((b & (LB | RB)) != 0) { tab = (tab + ((b & RB) != 0 ? 1 : Tabs.Length - 1)) % Tabs.Length; sel = 0; status = ""; Invalidate(); return; }
        if (busy) return;
        if (rows == null)   // equalizer: D-pad picks a band and sets it
        {
            string key = "eq" + band;
            if ((b & LEFT) != 0) band = (band + 9) % 10; if ((b & RIGHT) != 0) band = (band + 1) % 10;
            if ((b & (UP | DOWN)) != 0) { upmix[key] = Math.Max(-12, Math.Min(12, upmix[key] + ((b & UP) != 0 ? 1 : -1))); SaveUpmix(); }
            if ((b & A) != 0) { upmix[key] = 0; SaveUpmix(); }
            if ((b & X) != 0) Tone(-1); if ((b & Y) != 0) Tone(1);
            Invalidate(); return;
        }
        if ((b & UP) != 0) sel = (sel + rows.Count - 1) % rows.Count; if ((b & DOWN) != 0) sel = (sel + 1) % rows.Count;
        if ((b & (LEFT | RIGHT)) != 0 && rows[sel].Change != null) rows[sel].Change((b & LEFT) != 0 ? -1 : 1);
        if ((b & A) != 0 && rows[sel].Activate != null) rows[sel].Activate();
        Invalidate();
    }
    void Poll()
    {
        XSTATE s; ushort b = 0; for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0) { b |= s.Pad.Buttons; if (s.Pad.LY > 16000) b |= UP; if (s.Pad.LY < -16000) b |= DOWN; if (s.Pad.LX < -16000) b |= LEFT; if (s.Pad.LX > 16000) b |= RIGHT; }
        ushort pressed = (ushort)(b & ~lastButtons); lastButtons = b;
        int dir = b & 0xF;
        if (dir != heldDir) { heldDir = dir; repeatAt = DateTime.Now.AddMilliseconds(450); }
        else if (dir != 0 && DateTime.Now >= repeatAt) { repeatAt = DateTime.Now.AddMilliseconds(110); pressed |= (ushort)dir; }
        if (pressed != 0) Press(pressed);
    }

    // ---- drawing
    static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
        return p;
    }
    static void Fill(Graphics g, Color c, RectangleF r, float rad) { using (var p = Round(r, rad)) using (var br = new SolidBrush(c)) g.FillPath(br, p); }
    static void Draw(Graphics g, string s, Font f, Color c, float x, float y) { using (var br = new SolidBrush(c)) g.DrawString(s, f, br, x, y); }
    static void TextRight(Graphics g, string s, Font f, Color c, float right, float y) { Draw(g, s, f, c, right - g.MeasureString(s, f).Width, y); }

    static void Pill(Graphics g, string s, Font f, Color fill, Color ink, float x, float y, float padX, float padY, out float width)
    {
        var sz = g.MeasureString(s, f); width = sz.Width + padX * 2;
        Fill(g, fill, new RectangleF(x, y, width, sz.Height + padY * 2), (sz.Height + padY * 2) / 2);
        Draw(g, s, f, ink, x + padX, y + padY);
    }
    // a key cap such as "LB" or "A", then its meaning
    static float Key(Graphics g, string key, string what, Font f, float x, float y, float u)
    {
        float w; Pill(g, key, f, track, ink, x, y, 12 * u, 3 * u, out w);
        Draw(g, what, f, mute, x + w + 10 * u, y + 3 * u);
        return x + w + 10 * u + g.MeasureString(what, f).Width + 34 * u;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float W = ClientSize.Width, H = ClientSize.Height, u = Math.Min(H / 1080f, W / 1920f), x0 = 120 * u, y = 76 * u;
        if (backdrop == null || backdrop.Width != (int)W || backdrop.Height != (int)H)
        {
            if (backdrop != null) backdrop.Dispose();
            backdrop = new Bitmap(Math.Max(1, (int)W), Math.Max(1, (int)H), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var bg = Graphics.FromImage(backdrop))
            {
                using (var br = new LinearGradientBrush(new PointF(0, 0), new PointF(0, H), bgTop, bgBottom)) bg.FillRectangle(br, 0, 0, W, H);
                Glow(bg, accent, W * 0.78f, H * 0.5f, H * 0.75f, 34);
                Glow(bg, accent2, W * 0.1f, -H * 0.1f, H * 0.6f, 22);
            }
        }
        g.DrawImageUnscaled(backdrop, 0, 0);
        using (var eyebrow = new Font("Segoe UI Semibold", 15 * u * 4 / 3f, GraphicsUnit.Pixel)) using (var title = new Font("Segoe UI Light", 54 * u * 4 / 3f, GraphicsUnit.Pixel))
        using (var tabF = new Font("Segoe UI Semibold", 21 * u * 4 / 3f, GraphicsUnit.Pixel)) using (var f = new Font("Segoe UI Semibold", 24 * u * 4 / 3f, GraphicsUnit.Pixel))
        using (var cap = new Font("Segoe UI", 16 * u * 4 / 3f, GraphicsUnit.Pixel)) using (var fv = new Font("Segoe UI Semibold", 24 * u * 4 / 3f, GraphicsUnit.Pixel))
        using (var small = new Font("Segoe UI", 16 * u * 4 / 3f, GraphicsUnit.Pixel))
        {
            Draw(g, "AUDIO LAB  ·  " + System.Text.RegularExpressions.Regex.Replace(Audio.DefaultName().Split('(')[0], @"^\s*\d+\s*-\s*", "").Trim().ToUpper(), eyebrow, accent, x0, y);
            Draw(g, Tabs[tab], title, ink, x0 - 6 * u, y + 26 * u);

            // tabs: text with an underline, L1 / R1 caps either side
            float tx = W - x0, ty = y + 50 * u; var widths = Tabs.Select(t => g.MeasureString(t, tabF).Width).ToArray();
            tx -= widths.Sum() + 44 * u * (Tabs.Length - 1) + 140 * u;
            float kw; Pill(g, KL, small, track, mute, tx, ty + 4 * u, 12 * u, 3 * u, out kw); tx += kw + 30 * u;
            for (int i = 0; i < Tabs.Length; i++)
            {
                Draw(g, Tabs[i], tabF, i == tab ? ink : faint, tx, ty);
                if (i == tab) Fill(g, accent, new RectangleF(tx + 2 * u, ty + 48 * u, widths[i] - 4 * u, 4 * u), 2 * u);
                tx += widths[i] + 44 * u;
            }
            Pill(g, KR, small, track, mute, tx - 14 * u, ty + 4 * u, 12 * u, 3 * u, out kw);

            float top = y + 190 * u, bottom = H - 150 * u;
            string hint; int[] lit = null;
            if (rows == null) mapArea = RectangleF.Empty;
            if (rows == null) hint = DrawEq(g, new RectangleF(x0, top, W - 2 * x0, bottom - top), u, small, fv);
            else
            {
                float colW = (W - 2 * x0) * 0.52f, rowH = Math.Min(104 * u, (bottom - top) / rows.Count);
                for (int i = 0; i < rows.Count; i++)
                {
                    var row = rows[i]; bool on = i == sel; var r = new RectangleF(x0 - 30 * u, top + i * rowH, colW + 30 * u, rowH - 8 * u);
                    float mid = r.Y + r.Height / 2, lx = x0, right = r.Right - 30 * u;
                    if (on)
                    {
                        using (var br = new LinearGradientBrush(r, Color.FromArgb(70, accent), Color.FromArgb(14, accent2), 0f)) using (var p = Round(r, 22 * u)) g.FillPath(br, p);
                        using (var pen = new Pen(Color.FromArgb(90, accent), 1.5f * u)) using (var p = Round(r, 22 * u)) g.DrawPath(pen, p);
                    }
                    else if (i > 0 && i != sel + 1) Fill(g, Color.FromArgb(18, 255, 255, 255), new RectangleF(lx, r.Y - 4 * u, colW - 30 * u, 1.2f * u), 0.6f * u);
                    Draw(g, row.Label, f, on ? ink : Color.FromArgb(200, 208, 220), lx, mid - (row.Caption != null ? 34 * u : 17 * u));
                    if (row.Caption != null) Draw(g, row.Caption, cap, on ? Color.FromArgb(185, 200, 225) : faint, lx + 1 * u, mid + 4 * u);
                    if (row.Options != null)
                    {
                        int cur = row.Index();
                        if (!on) TextRight(g, cur < 0 ? "Custom" : row.Options[cur], fv, mute, right, mid - 17 * u);
                        else
                        {
                            float px = right;
                            for (int k = row.Options.Length - 1; k >= 0; k--)
                            {
                                float pw = g.MeasureString(row.Options[k], small).Width + 32 * u; px -= pw;
                                Fill(g, k == cur ? ink : Color.FromArgb(40, 255, 255, 255), new RectangleF(px, mid - 21 * u, pw, 42 * u), 21 * u);
                                Draw(g, row.Options[k], small, k == cur ? bgBottom : ink, px + 16 * u, mid - 12 * u);
                                px -= 8 * u;
                            }
                            if (cur < 0) { float cw2 = g.MeasureString("Custom", small).Width + 32 * u; px -= cw2; Fill(g, ink, new RectangleF(px, mid - 21 * u, cw2, 42 * u), 21 * u); Draw(g, "Custom", small, bgBottom, px + 16 * u, mid - 12 * u); }
                        }
                    }
                    else if (row.Num != null)
                    {
                        float sw = colW * 0.3f, sx = right - sw, frac = (float)((row.Num() - row.Lo) / (row.Hi - row.Lo));
                        if (on)
                        {
                            Fill(g, Color.FromArgb(50, 255, 255, 255), new RectangleF(sx, mid - 3 * u, sw, 6 * u), 3 * u);
                            Fill(g, ink, new RectangleF(sx, mid - 3 * u, sw * frac, 6 * u), 3 * u);
                            Fill(g, ink, new RectangleF(sx + sw * frac - 11 * u, mid - 11 * u, 22 * u, 22 * u), 11 * u);
                            TextRight(g, row.Value(), fv, ink, sx - 26 * u, mid - 17 * u);
                        }
                        else TextRight(g, row.Value(), fv, mute, right, mid - 17 * u);
                    }
                    else TextRight(g, row.Value(), fv, on ? ink : mute, right, mid - 17 * u);
                }
                hint = rows[sel].Hint; if (rows[sel].Speakers != null) lit = rows[sel].Speakers();
                float mx = x0 + colW + 60 * u;
                mapArea = new RectangleF(mx, top - 20 * u, W - x0 - mx, bottom - top + 20 * u);
                DrawSpeakers(g, mapArea, u, small, lit);
            }
            Draw(g, System.Text.RegularExpressions.Regex.Replace(hint ?? "", @"\bA\b", KA), small, mute, x0, bottom + 22 * u);
            if (status.Length > 0) Draw(g, status, small, status.StartsWith("FAIL") || status.Contains("could not") ? hot : ink, x0, bottom + 54 * u);
            // button hints, bottom right
            var keys = rows == null
                ? new[] { "◀ ▶", "band", "▲ ▼", "level", KA, "reset band", KX + "  " + KY, "tone", KB, "close" }
                : new[] { "▲ ▼", "choose", "◀ ▶", "change", KA, "select / reset", KB, "close" };
            float total = 0; for (int k = 0; k < keys.Length; k += 2) total += g.MeasureString(keys[k], small).Width + 24 * u + 10 * u + g.MeasureString(keys[k + 1], small).Width + 34 * u;
            float kx = W - x0 - total + 34 * u, ky = H - 76 * u;
            for (int k = 0; k < keys.Length; k += 2) kx = Key(g, keys[k], keys[k + 1], small, kx, ky, u);
        }
    }

    static void Glow(Graphics g, Color c, float cx, float cy, float r, int alpha)
    {
        using (var p = new GraphicsPath()) { p.AddEllipse(cx - r, cy - r, r * 2, r * 2); using (var br = new PathGradientBrush(p) { CenterColor = Color.FromArgb(alpha, c), SurroundColors = new[] { Color.FromArgb(0, c) } }) g.FillPath(br, p); }
    }

    string DrawEq(Graphics g, RectangleF area, float u, Font small, Font fv)
    {
        int ti = Setup.ToneIndex(upmix);
        float px = area.X, py = area.Y;
        Draw(g, "Tone", fv, ink, px, py); px += g.MeasureString("Tone", fv).Width + 28 * u;
        for (int k = 0; k < Setup.ToneNames.Length; k++)
        {
            float w; Pill(g, Setup.ToneNames[k], small, k == ti ? ink : Color.FromArgb(34, 255, 255, 255), k == ti ? bgBottom : ink, px, py + 2 * u, 20 * u, 8 * u, out w); px += w + 10 * u;
        }
        if (ti < 0) Draw(g, "Custom", small, mute, px + 8 * u, py + 10 * u);
        TextRight(g, KX + "  " + KY + "  to change", small, faint, area.Right, py + 10 * u);
        float gx = area.X + 60 * u, gw = area.Width - 60 * u, gy = area.Y + 150 * u, gh = area.Height - 240 * u, cw = gw / 10, mid = gy + gh / 2;
        using (var pen = new Pen(Color.FromArgb(40, 255, 255, 255), 1.2f * u)) { g.DrawLine(pen, gx, mid, gx + gw, mid); pen.DashStyle = DashStyle.Dot; g.DrawLine(pen, gx, gy, gx + gw, gy); g.DrawLine(pen, gx, gy + gh, gx + gw, gy + gh); }
        TextRight(g, "+12", small, faint, gx - 12 * u, gy - 12 * u); TextRight(g, "0", small, faint, gx - 12 * u, mid - 12 * u); TextRight(g, "-12", small, faint, gx - 12 * u, gy + gh - 12 * u);
        var pts = new PointF[10];
        for (int j = 0; j < 10; j++) pts[j] = new PointF(gx + cw * j + cw / 2, mid - (float)(upmix["eq" + j] / 12) * gh / 2);
        float sx = pts[band].X;
        using (var br = new LinearGradientBrush(new RectangleF(sx - cw / 2, gy - 60 * u, cw, gh + 130 * u), Color.FromArgb(0, accent), Color.FromArgb(50, accent), 90f))
            g.FillRectangle(br, sx - cw / 2 + 8 * u, gy - 60 * u, cw - 16 * u, gh + 130 * u);
        using (var path = new GraphicsPath())
        {
            path.AddCurve(pts, 0.4f); path.AddLine(pts[9], new PointF(pts[9].X, gy + gh)); path.AddLine(new PointF(pts[9].X, gy + gh), new PointF(pts[0].X, gy + gh)); path.CloseFigure();
            using (var br = new LinearGradientBrush(new RectangleF(gx, gy, gw, gh), Color.FromArgb(70, accent), Color.FromArgb(0, accent2), 90f)) g.FillPath(br, path);
        }
        using (var pen = new Pen(accent, 3.5f * u)) g.DrawCurve(pen, pts, 0.4f);
        for (int j = 0; j < 10; j++)
        {
            bool on = j == band; float cx = pts[j].X, vy = pts[j].Y;
            if (on) Fill(g, Color.FromArgb(80, accent), new RectangleF(cx - 24 * u, vy - 24 * u, 48 * u, 48 * u), 24 * u);
            Fill(g, on ? ink : Color.FromArgb(170, 185, 205), new RectangleF(cx - (on ? 13 : 8) * u, vy - (on ? 13 : 8) * u, (on ? 26 : 16) * u, (on ? 26 : 16) * u), (on ? 13 : 8) * u);
            int hz = Setup.Bands[j]; string lab = hz < 1000 ? hz.ToString() : hz / 1000 + "k";
            var lsz = g.MeasureString(lab, small); Draw(g, lab, small, on ? ink : faint, cx - lsz.Width / 2, gy + gh + 26 * u);
            if (on) { string val = Db(upmix["eq" + j]); var vsz = g.MeasureString(val, fv); Draw(g, val, fv, ink, cx - vsz.Width / 2, gy - 62 * u); }
        }
        int b = Setup.Bands[band];
        return (b < 1000 ? b + " Hz" : b / 1000 + " kHz") + ": " + new[] { "rumble you feel", "deep bass", "bass punch", "warmth", "body", "presence", "voices", "clarity", "detail", "air and sparkle" }[band] + ". Shapes everything except movies sent as passthrough; boosts lower the overall level so nothing clips.";
    }

    // The room from above: speakers glow with what apps are playing; the ones the selected setting changes get a ring.
    void DrawSpeakers(Graphics g, RectangleF area, float u, Font small, int[] lit)
    {
        var lv = new float[8];   // FL FR C LFE RL RR SL SR
        foreach (var s in streams) for (int c = 0; c < Math.Min(8, s.Channels); c++) lv[c] = Math.Max(lv[c], s.Peaks[c]);
        var apps = streams.Where(s => s.Name != "SoundKeepAlive" && s.Peaks.Any(p => p > 0.003f)).Select(s => s.Name).Distinct().ToList();
        float side = Math.Min(area.Width, area.Height - 60 * u), rx = area.X + (area.Width - side) / 2, ry = area.Y, rw = side, rh = side;
        using (var pen = new Pen(Color.FromArgb(30, 255, 255, 255), 1.5f * u)) { g.DrawEllipse(pen, rx + rw * 0.12f, ry + rh * 0.12f, rw * 0.76f, rh * 0.76f); g.DrawEllipse(pen, rx + rw * 0.3f, ry + rh * 0.3f, rw * 0.4f, rh * 0.4f); }
        Fill(g, Color.FromArgb(60, 255, 255, 255), new RectangleF(rx + rw / 2 - 10 * u, ry + rh / 2 - 10 * u, 20 * u, 20 * u), 10 * u);   // you
        var spk = new[] { Tuple.Create("FL", 0, 0.2f, 0.16f), Tuple.Create("C", 2, 0.5f, 0.06f), Tuple.Create("FR", 1, 0.8f, 0.16f), Tuple.Create("SUB", 3, 0.7f, 0.3f),
            Tuple.Create("SL", 6, 0.06f, 0.52f), Tuple.Create("SR", 7, 0.94f, 0.52f), Tuple.Create("RL", 4, 0.24f, 0.88f), Tuple.Create("RR", 5, 0.76f, 0.88f) };
        foreach (var t in spk)
        {
            float l = Math.Min(1f, lv[t.Item2]), cx = rx + rw * t.Item3, cy = ry + rh * t.Item4, rad = (t.Item1 == "SUB" ? 30 : 38) * u;
            bool sel = lit != null && lit.Contains(t.Item2);
            if (l > 0.003f) Glow(g, l > 0.9f ? hot : accent, cx, cy, rad + 50 * u * (float)Math.Sqrt(l), (int)(90 + 120 * l));
            Fill(g, sel ? Color.FromArgb(56, 72, 104) : card, new RectangleF(cx - rad, cy - rad, rad * 2, rad * 2), t.Item1 == "SUB" ? 12 * u : rad);
            using (var pen = new Pen(sel ? accent : Color.FromArgb(40, 255, 255, 255), (sel ? 3 : 1.5f) * u)) using (var p = Round(new RectangleF(cx - rad, cy - rad, rad * 2, rad * 2), t.Item1 == "SUB" ? 12 * u : rad)) g.DrawPath(pen, p);
            var sz = g.MeasureString(t.Item1, small); Draw(g, t.Item1, small, sel || l > 0.003f ? ink : mute, cx - sz.Width / 2, cy - sz.Height / 2);
        }
        string what = apps.Count == 0 ? "Nothing playing" : string.Join(", ", apps.Take(3)) + "  ·  as sent, before the upmix";
        var wsz = g.MeasureString(what, small); Draw(g, what, small, faint, rx + (rw - wsz.Width) / 2, ry + rh + 16 * u);
    }

    // Runs from sign-in: switches the upmix off while an app plays surround and back on 30 s after it stops (so a quiet
    // scene doesn't flip it), and puts the right config back if Audio Lab rewrote it meanwhile.
    static void Watch()
    {
        var cfg = new FileInfo(@"C:\Program Files\EqualizerAPO\config\config.txt"); DateTime lastSurround = DateTime.MinValue, written = DateTime.MinValue, checkedEapo = DateTime.MinValue, attached = DateTime.MinValue; string tvSound = null;
        while (true)
        {
            try   // the TV's HDMI output comes and goes (TV off at boot, sleep): keep watching through it
            {
                // a new TV output ID loses its spatial sound, layout and format (Surround.exe keep puts them back) and
                // Equalizer APO (the SYSTEM task puts it back, at most every 10 minutes)
                if ((DateTime.Now - checkedEapo).TotalSeconds > 60)
                {
                    checkedEapo = DateTime.Now;
                    try { if (Setup.KeepTv()) written = DateTime.MinValue; } catch { }   // rewrite the config so Equalizer APO loads it for the new layout
                    try { Setup.TvBackAsDefault(); } catch { }
                    try { string snd = Setup.TvSound(); if (snd != tvSound) { File.WriteAllText(Path.Combine(Setup.Dir, "tv-sound.txt"), snd); tvSound = snd; } } catch { }   // ConsolePad asks to restart; Status shows it
                    if (File.Exists(@"C:\Program Files\EqualizerAPO\EqualizerAPO.dll"))
                    if (Setup.EapoOnTv() == 0 && (DateTime.Now - attached).TotalMinutes > 10)
                    {
                        attached = DateTime.Now;
                        Process.Start(new ProcessStartInfo("schtasks.exe", "/run /tn \"Equalizer APO attach\"") { CreateNoWindow = true, UseShellExecute = false });
                    }
                }
                if (Audio.SurroundPlaying()) lastSurround = DateTime.Now;
                bool surround = (DateTime.Now - lastSurround).TotalSeconds < 30;
                cfg.Refresh();
                if (surround != Setup.SurroundMode || written == DateTime.MinValue || surround && cfg.LastWriteTimeUtc != written)   // first pass: the config may be from another mode
                {
                    Setup.SurroundMode = surround; Setup.SaveUpmix(Setup.LoadUpmix());
                    cfg.Refresh(); written = cfg.LastWriteTimeUtc;
                }
            }
            catch { }
            Thread.Sleep(1000);
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--apply") { Setup.Apply(); return 0; }
        if (args.Length > 0 && args[0] == "--watch") { try { Setup.Apply(); } catch { } Watch(); return 0; }
        if (args.Length > 0 && args[0] == "--write-config") { Setup.SaveUpmix(Setup.LoadUpmix()); return 0; }
        if (args.Length > 1 && args[0] == "--measure") { File.WriteAllText(args[1], string.Join(" ", Setup.Measure().Select(x => x.ToString("0.000", CultureInfo.InvariantCulture)))); return 0; }
        if (args.Length > 0 && args[0] == "--room")
        {
            var mics = Audio.Mics(); var name = args.Length > 1 ? mics.FirstOrDefault(m => m.IndexOf(args[1], StringComparison.OrdinalIgnoreCase) >= 0) : mics.FirstOrDefault();
            string r; try { r = name == null ? "no mic found" : Room.Check(name, Setup.LoadUpmix(), m => Console.WriteLine(m)); } catch (Exception e) { r = "failed: " + e.Message; }
            File.WriteAllText(Path.Combine(Setup.Dir, "room.txt"), r); Console.WriteLine(r); return 0;
        }
        if (args.Length > 0 && args[0] == "--selftest")
        {
            var r = new List<string> { DateTime.Now.ToString("s") }; bool ok = Setup.CheckUpmix(Setup.LoadUpmix(), r);
            File.WriteAllLines(args.Length > 1 ? args[1] : Path.Combine(Setup.Dir, "selftest.txt"), r); return ok ? 0 : 1;
        }
        SetProcessDPIAware();   // draw at the TV's real resolution instead of being stretched by Windows scaling
        Application.EnableVisualStyles(); Application.Run(new Lab()); return 0;
    }
}
