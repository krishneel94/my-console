// Audio Lab: a controller-friendly full-screen sound panel for the TV PC. Works without any agent.
//   AudioLab.exe            open the panel (D-pad/arrows move, Left/Right change, A/Enter run, B/Esc close)
//   AudioLab.exe --apply    make the TV the default output again (run at sign-in by the "Sound Output" task)
// What it does (sound goes: apps -> Equalizer APO stereo upmix -> Dolby Atmos for Home Theater -> TV -> soundbar):
//   * Speaker test: noise bursts on one speaker at a time, in the device's own channel layout.
//   * Live per-app levels: which apps play, with how many channels (stereo or 5.1/7.1), and how loud.
//   * Stereo upmix (Equalizer APO): presets, centre / surround / sub levels, surround delay, sub crossover.
//   * Equalizer page (LB/RB): tone presets and a 10-band EQ for everything that isn't passthrough.
//   All of it is written to Equalizer APO's config.txt live, plus an Include of C:\ProgramData\AudioLab\custom.txt
//   (admins only) for anything else Equalizer APO can do.
//   * Compare upmix: a stereo test sound that switches the upmix off and on every few seconds.
//   * Check upmix: plays stereo with the upmix on, then off, and checks which speakers got sound.
//   * Lip-sync clip (synctest.mp4 next to the exe) and a "fix sound" button.
//   AudioLab.exe --write-config     rewrite the Equalizer APO config from upmix.ini (setup runs this after an update)
//   AudioLab.exe --selftest [file]  runs the checks without the panel and writes them to selftest.txt (exit code 1 = a check failed).
// The TV output's name comes from C:\ProgramData\AudioLab\output.txt (written by the playbook), e.g. "SAMSUNG".
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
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
interface IMMDeviceEnumerator { int EnumAudioEndpoints(int f, int m, out IntPtr c); int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d); }
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice { int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); int OpenPropertyStore(int a, out IPropertyStore ps); }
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
    public class Stream { public string Name; public int Pid, Channels; public float[] Peaks; }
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
    // Plays a 2-channel test sound (so Equalizer APO treats it like YouTube or Spotify): 0 = voices (same on L and R),
    // 1 = wide ambience (different on L and R), 2 = bass (40 Hz). tick(seconds) is called while it plays.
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
                    if (signal == 2) l = r = Math.Sin(2 * Math.PI * 40 * t) * 0.4;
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
    public const string Dir = @"C:\ProgramData\AudioLab";
    const string Keeper = @"C:\ProgramData\SurroundKeeper";
    const string EapoConfig = @"C:\Program Files\EqualizerAPO\config\config.txt";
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
    // ---- stereo upmix (Equalizer APO)
    public static bool EapoInstalled() { return File.Exists(EapoConfig); }
    public static bool EapoAttached() { using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\EqualizerAPO\Child APOs")) return k != null && k.GetSubKeyNames().Length > 0; }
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
        var d = new Dictionary<string, double> { { "on", 1 }, { "center", 0 }, { "surround", 0 }, { "sub", 0 }, { "delay", 12 }, { "crossover", 100 } };
        for (int j = 0; j < 10; j++) d["eq" + j] = 0;
        try { foreach (var l in File.ReadAllLines(Path.Combine(Dir, "upmix.ini"))) { var kv = l.Split('='); if (kv.Length == 2) d[kv[0].Trim()] = double.Parse(kv[1], CultureInfo.InvariantCulture); } } catch { }
        return d;
    }
    public static string SaveUpmix(Dictionary<string, double> u)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllLines(Path.Combine(Dir, "upmix.ini"), u.Select(kv => kv.Key + "=" + kv.Value.ToString(CultureInfo.InvariantCulture)));
            Func<string, double> g = k => Math.Pow(10, u[k] / 20.0);
            Func<double, string> f = x => x.ToString("0.###", CultureInfo.InvariantCulture);
            double c = 0.42 * g("center"), s = 0.42 * g("surround"), sx = 0.30 * g("surround"), r = 0.30 * g("surround"), rx = 0.22 * g("surround"), b = 0.22 * g("sub");
            // Windows hands every stream over already in the output's 7.1 layout, so the upmix can't single out stereo:
            // it adds to whatever the stream has. Movies sent as passthrough (Kodi, NuvioDeck) skip it entirely.
            // Equalizer APO needs negative factors written as "+-0.3*R"; "-0.3*R" is misread and clips.
            var lines = new List<string> {
                "# Written by Audio Lab (C:\\ProgramData\\AudioLab\\upmix.ini). Spreads front left/right to the other speakers.",
                "Stage: pre-mix" };
            if (u["on"] > 0)
                lines.AddRange(new[] {
                "Copy: C=C+" + f(c) + "*L+" + f(c) + "*R SL=SL+" + f(s) + "*L+-" + f(sx) + "*R SR=SR+" + f(s) + "*R+-" + f(sx) + "*L RL=RL+" + f(r) + "*L+-" + f(rx) + "*R RR=RR+" + f(r) + "*R+-" + f(rx) + "*L SUB=SUB+" + f(b) + "*L+" + f(b) + "*R",
                "Channel: SL SR RL RR", "Delay: " + f(u["delay"]) + " ms", "Channel: SUB", "Filter: ON LP Fc " + f(u["crossover"]) + " Hz", "Channel: L R", "Preamp: -2 dB", "Channel: all" });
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

class Lab : Form
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);

    class Row { public string Label; public Func<string> Value; public Action<int> Change; public Action Activate; public string Hint; }
    readonly List<Row>[] pages = { new List<Row>(), new List<Row>() };
    static readonly string[] PageNames = { "Speakers and upmix", "Equalizer" };
    List<Row> rows { get { return pages[page]; } }
    int sel, page; string status = ""; List<Audio.Stream> streams = new List<Audio.Stream>();
    int speaker, signal; Dictionary<string, double> upmix = Setup.LoadUpmix();
    static readonly string[] SignalNames = { "Voices", "Wide ambience", "Bass" };
    ushort lastButtons; DateTime repeatAt = DateTime.MaxValue; int heldDir;
    static readonly string[] SpeakerNames = { "Front left", "Centre", "Front right", "Surround left", "Surround right", "Sub", "All in turn" };
    static readonly uint[][] SpeakerBits = { new[] { 0x1u }, new[] { 0x4u }, new[] { 0x2u }, new[] { 0x200u, 0x10u }, new[] { 0x400u, 0x20u }, new[] { 0x8u } };
    readonly Color bg = Color.FromArgb(14, 16, 20), ink = Color.FromArgb(238, 241, 244), mute = Color.FromArgb(140, 150, 160), accent = Color.FromArgb(229, 50, 45), panel = Color.FromArgb(28, 32, 38);
    volatile bool busy; readonly Dictionary<string, DateTime> surroundSeen = new Dictionary<string, DateTime>();
    string Describe(Audio.Stream s)
    {
        if (s.Channels <= 2) return "stereo";
        DateTime t; if (surroundSeen.TryGetValue(s.Name, out t) && (DateTime.Now - t).TotalSeconds < 6) return "surround channels in use";
        return s.Peaks.Take(2).Any(p => p > 0.003f) ? "front left/right only (stereo)" : "quiet";
    }

    public Lab()
    {
        Text = "Audio Lab"; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; BackColor = bg; DoubleBuffered = true; KeyPreview = true; TopMost = true;
        rows.Add(new Row { Label = "Speaker test", Value = () => SpeakerNames[speaker], Change = d => speaker = (speaker + d + SpeakerNames.Length) % SpeakerNames.Length, Activate = TestSpeaker, Hint = "Left/Right to pick a speaker, A to play" });
        rows.Add(new Row { Label = "Stereo upmix", Value = () => { if (!Setup.EapoInstalled()) return "Equalizer APO not installed"; int i = Setup.PresetIndex(upmix); return i < 0 ? "Custom" : Setup.PresetNames[i]; }, Change = d => { int i = Math.Max(0, Setup.PresetIndex(upmix)), n = Setup.PresetNames.Length; Setup.UsePreset(upmix, (i + d + n) % n); SaveUpmix(); }, Activate = () => { upmix["on"] = upmix["on"] > 0 ? 0 : 1; SaveUpmix(); }, Hint = "Spreads stereo (YouTube, Spotify) to all speakers. Left/Right: preset, A: on/off" });
        foreach (var k in new[] { "center", "surround", "sub" })
        {
            var key = k;
            rows.Add(new Row { Label = "  " + char.ToUpper(k[0]) + k.Substring(1) + (k == "center" ? " (voices)" : k == "sub" ? " (bass)" : " (ambience)"), Value = () => Db(upmix[key]), Change = d => { upmix[key] = Math.Max(-20, Math.Min(6, upmix[key] + d)); SaveUpmix(); }, Activate = () => { upmix[key] = 0; SaveUpmix(); }, Hint = "Left/Right 1 dB, A resets to 0 dB" });
        }
        rows.Add(new Row { Label = "  Surround delay", Value = () => upmix["delay"] + " ms", Change = d => { upmix["delay"] = Math.Max(0, Math.Min(30, upmix["delay"] + d)); SaveUpmix(); }, Activate = () => { upmix["delay"] = 12; SaveUpmix(); }, Hint = "Delaying the surrounds keeps voices anchored to the front. Left/Right 1 ms, A resets to 12 ms" });
        rows.Add(new Row { Label = "  Sub crossover", Value = () => upmix["crossover"] + " Hz", Change = d => { upmix["crossover"] = Math.Max(40, Math.Min(200, upmix["crossover"] + 10 * d)); SaveUpmix(); }, Activate = () => { upmix["crossover"] = 100; SaveUpmix(); }, Hint = "Highest pitch the upmix sends to the sub. Left/Right 10 Hz, A resets to 100 Hz" });
        rows.Add(new Row { Label = "Compare upmix", Value = () => SignalNames[signal], Change = d => signal = (signal + d + SignalNames.Length) % SignalNames.Length, Activate = Compare, Hint = "Plays a stereo test sound, switching the upmix off and on every 4 s" });
        rows.Add(new Row { Label = "Check upmix", Value = () => "automatic, 6 s", Activate = () => Busy("Checking the upmix...", () => { var r = new List<string>(); Setup.CheckUpmix(upmix, r); return string.Join("\n", r); }), Hint = "Plays stereo with and without the upmix and checks which speakers got sound" });
        rows.Add(new Row { Label = "Lip-sync clip", Value = () => "flash + beep every second", Activate = PlayClip, Hint = "Plays full screen; the beep should land on the flash" });
        rows.Add(new Row { Label = "Fix sound", Value = () => "TV as the sound output", Activate = () => Busy("Fixing...", Setup.Apply), Hint = "Puts the TV back as the sound output (use if a player goes silent)" });
        rows.Add(new Row { Label = "Close", Value = () => "", Activate = Close });
        page = 1;
        rows.Add(new Row { Label = "Tone", Value = () => { int i = Setup.ToneIndex(upmix); return i < 0 ? "Custom" : Setup.ToneNames[i]; }, Change = d => { int i = Math.Max(0, Setup.ToneIndex(upmix)), n = Setup.ToneNames.Length; Setup.UseTone(upmix, (i + d + n) % n); SaveUpmix(); }, Activate = () => { Setup.UseTone(upmix, 0); SaveUpmix(); }, Hint = "Shapes everything except movies sent as passthrough. Left/Right: preset, A: flat" });
        for (int j = 0; j < 10; j++)
        {
            var key = "eq" + j; int hz = Setup.Bands[j];
            rows.Add(new Row { Label = "  " + (hz < 1000 ? hz + " Hz" : hz / 1000 + " kHz") + (j == 0 ? " (rumble)" : j == 2 ? " (bass)" : j == 5 ? " (body)" : j == 7 ? " (voices)" : j == 9 ? " (air)" : ""), Value = () => Db(upmix[key]), Change = d => { upmix[key] = Math.Max(-12, Math.Min(12, upmix[key] + d)); SaveUpmix(); }, Activate = () => { upmix[key] = 0; SaveUpmix(); }, Hint = "Left/Right 1 dB, A resets to 0 dB. Boosts lower the overall level to avoid clipping." });
        }
        rows.Add(new Row { Label = "Close", Value = () => "", Activate = Close });
        page = 0;
        var t = new System.Windows.Forms.Timer { Interval = 33 }; t.Tick += (s, e) => { Poll(); }; t.Start();
        var m = new System.Windows.Forms.Timer { Interval = 150 }; m.Tick += (s, e) =>
        {
            streams = Audio.Sessions();
            // Windows reports every stream in the output's own layout (7.1 with Atmos), so judge by what carries sound
            foreach (var st in streams) if (st.Peaks.Skip(2).Any(p => p > 0.003f)) surroundSeen[st.Name] = DateTime.Now;
            Invalidate();
        }; m.Start();
        KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Up) MoveSel(-1); else if (e.KeyCode == Keys.Down) MoveSel(1);
            else if (e.KeyCode == Keys.Left) ChangeSel(-1); else if (e.KeyCode == Keys.Right) ChangeSel(1);
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) Act(); else if (e.KeyCode == Keys.Escape) Close(); else if (e.KeyCode == Keys.Tab) FlipPage();
        };
    }
    static string Db(double v) { return (v > 0 ? "+" : "") + v.ToString("0") + " dB"; }
    void SaveUpmix() { var err = Setup.SaveUpmix(upmix); status = err ?? "Updated (takes effect immediately)"; Invalidate(); }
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
    void PlayClip()
    {
        var clip = Path.Combine(Setup.Dir, "synctest.mp4"); if (!File.Exists(clip)) { status = "No clip at " + clip; Invalidate(); return; }
        var mpc = new[] { @"C:\Program Files (x86)\K-Lite Codec Pack\MPC-HC64\mpc-hc64.exe", @"C:\Program Files\MPC-HC\mpc-hc64.exe" }.FirstOrDefault(File.Exists);
        try { if (mpc != null) Process.Start(mpc, "\"" + clip + "\" /fullscreen /play /close"); else Process.Start(new ProcessStartInfo(clip) { UseShellExecute = true }); TopMost = false; status = "Clip playing"; }
        catch (Exception e) { status = e.Message; }
        Invalidate();
    }
    void FlipPage() { page = 1 - page; sel = 0; status = ""; Invalidate(); }
    void MoveSel(int d) { sel = (sel + d + rows.Count) % rows.Count; Invalidate(); }
    void ChangeSel(int d) { if (rows[sel].Change != null && !busy) { rows[sel].Change(d); Invalidate(); } }
    void Act() { if (rows[sel].Activate != null) rows[sel].Activate(); Invalidate(); }
    void Poll()
    {
        XSTATE s; ushort b = 0; for (int i = 0; i < 4; i++) if (XInputGetState(i, out s) == 0) { b |= s.Pad.Buttons; if (s.Pad.LY > 16000) b |= 1; if (s.Pad.LY < -16000) b |= 2; if (s.Pad.LX < -16000) b |= 4; if (s.Pad.LX > 16000) b |= 8; }
        ushort pressed = (ushort)(b & ~lastButtons); lastButtons = b;
        int dir = (b & 1) != 0 ? 1 : (b & 2) != 0 ? 2 : (b & 4) != 0 ? 3 : (b & 8) != 0 ? 4 : 0;
        if (dir != heldDir) { heldDir = dir; repeatAt = DateTime.Now.AddMilliseconds(450); }
        else if (dir != 0 && DateTime.Now >= repeatAt) { repeatAt = DateTime.Now.AddMilliseconds(120); pressed |= (ushort)(dir == 1 ? 1 : dir == 2 ? 2 : dir == 3 ? 4 : 8); }
        if ((pressed & 1) != 0) MoveSel(-1); if ((pressed & 2) != 0) MoveSel(1); if ((pressed & 4) != 0) ChangeSel(-1); if ((pressed & 8) != 0) ChangeSel(1);
        if ((pressed & 0x1000) != 0) Act(); if ((pressed & 0x2000) != 0) Close(); if ((pressed & 0x300) != 0) FlipPage();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float W = ClientSize.Width, H = ClientSize.Height, u = H / 1080f, x0 = 80 * u, y = 70 * u;
        using (var title = new Font("Segoe UI Semibold", 44 * u)) g.DrawString("Audio Lab", title, new SolidBrush(ink), x0, y);
        using (var small = new Font("Segoe UI", 18 * u)) g.DrawString(PageNames[page] + "  (LB/RB: " + PageNames[1 - page] + ")    Output: " + Audio.DefaultName(), small, new SolidBrush(mute), x0 + 4 * u, y + 82 * u);
        y += 150 * u;
        float colW = W * 0.52f, rowH = 52 * u;
        using (var f = new Font("Segoe UI", 22 * u)) using (var fv = new Font("Segoe UI Semibold", 22 * u))
            for (int i = 0; i < rows.Count; i++)
            {
                var r = new RectangleF(x0, y + i * rowH, colW, rowH - 8 * u);
                if (i == sel) { using (var p = new SolidBrush(panel)) g.FillRectangle(p, r); g.FillRectangle(new SolidBrush(accent), r.X, r.Y, 6 * u, r.Height); }
                g.DrawString(rows[i].Label, f, new SolidBrush(ink), r.X + 24 * u, r.Y + 6 * u);
                var v = rows[i].Value(); var sz = g.MeasureString(v, fv);
                g.DrawString(v, fv, new SolidBrush(i == sel ? ink : mute), r.Right - sz.Width - 20 * u, r.Y + 6 * u);
            }
        float hy = y + rows.Count * rowH + 16 * u;
        using (var f = new Font("Segoe UI", 17 * u)) { g.DrawString(rows[sel].Hint ?? "", f, new SolidBrush(mute), x0, hy); g.DrawString(status, f, new SolidBrush(ink), x0, hy + 40 * u); g.DrawString("A select    B close    D-pad move / change    LB/RB page", f, new SolidBrush(mute), x0, H - 70 * u); }
        // live per-app streams
        float px = x0 + colW + 60 * u, py = y, pw = W - px - 80 * u;
        using (var h = new Font("Segoe UI Semibold", 22 * u)) g.DrawString("Playing now", h, new SolidBrush(ink), px, py - 56 * u);
        using (var f = new Font("Segoe UI", 18 * u))
        {
            if (streams.Count == 0) g.DrawString("Nothing is playing.", f, new SolidBrush(mute), px, py);
            string[] names6 = { "FL", "FR", "C", "LFE", "RL", "RR", "SL", "SR" };
            foreach (var s in streams.Take(6))
            {
                g.DrawString(s.Name + "  -  " + Describe(s), f, new SolidBrush(ink), px, py);
                py += 36 * u; int n = Math.Min(s.Channels, 8); float bw = Math.Min(pw / n, 90 * u);
                for (int c = 0; c < n; c++)
                {
                    float bh = 70 * u, lv = Math.Min(1f, s.Peaks[c]);
                    g.FillRectangle(new SolidBrush(panel), px + c * bw, py, bw - 8 * u, bh);
                    g.FillRectangle(new SolidBrush(lv > 0.9f ? accent : ink), px + c * bw, py + bh * (1 - lv), bw - 8 * u, bh * lv);
                    g.DrawString(s.Channels == 2 ? (c == 0 ? "L" : "R") : names6[c], f, new SolidBrush(mute), px + c * bw, py + bh + 2 * u);
                }
                py += 130 * u;
            }
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--apply") { Setup.Apply(); return 0; }
        if (args.Length > 0 && args[0] == "--write-config") { Setup.SaveUpmix(Setup.LoadUpmix()); return 0; }
        if (args.Length > 1 && args[0] == "--measure") { File.WriteAllText(args[1], string.Join(" ", Setup.Measure().Select(x => x.ToString("0.000", CultureInfo.InvariantCulture)))); return 0; }
        if (args.Length > 0 && args[0] == "--selftest")
        {
            var r = new List<string> { DateTime.Now.ToString("s") }; bool ok = Setup.CheckUpmix(Setup.LoadUpmix(), r);
            File.WriteAllLines(args.Length > 1 ? args[1] : Path.Combine(Setup.Dir, "selftest.txt"), r); return ok ? 0 : 1;
        }
        Application.EnableVisualStyles(); Application.Run(new Lab()); return 0;
    }
}
