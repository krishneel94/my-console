// Audio Lab: a controller-friendly full-screen sound panel for the TV PC. Works without any agent.
//   AudioLab.exe            open the panel (LB/RB tabs, D-pad/arrows move, Left/Right change, A/Enter run, B/Esc close)
//   AudioLab.exe --apply    make the TV the default output again (run at sign-in by the "Sound Output" task)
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
//   AudioLab.exe --write-config     rewrite the Equalizer APO config from upmix.ini (setup runs this after an update)
//   AudioLab.exe --selftest [file]  runs the checks without the panel and writes them to selftest.txt (exit code 1 = a check failed).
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
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    const ushort UP = 1, DOWN = 2, LEFT = 4, RIGHT = 8, LB = 0x100, RB = 0x200, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;

    // A setting row: Num/Lo/Hi draw a slider for numeric values.
    // A setting card: Num/Lo/Hi draw a slider, Options/Index draw preset pills.
    class Row { public string Label, Caption, Hint; public Func<string> Value; public Action<int> Change; public Action Activate; public Func<double> Num; public double Lo, Hi; public string[] Options; public Func<int> Index; }
    static readonly string[] Tabs = { "Sound", "Equalizer", "Tests" };
    // Button names as printed on the pad: setup writes "xbox" or "playstation" to controller.txt
    static readonly bool Xbox = File.Exists(Path.Combine(Setup.Dir, "controller.txt")) && File.ReadAllText(Path.Combine(Setup.Dir, "controller.txt")).Trim() == "xbox";
    static readonly string KA = Xbox ? "A" : "✕", KB = Xbox ? "B" : "○", KX = Xbox ? "X" : "□", KY = Xbox ? "Y" : "△", KL = Xbox ? "LB" : "L1", KR = Xbox ? "RB" : "R1";
    readonly List<Row>[] tabRows = { new List<Row>(), null, new List<Row>() };
    int tab, sel, band; string status = ""; List<Audio.Stream> streams = new List<Audio.Stream>();
    int speaker, signal; Dictionary<string, double> upmix = Setup.LoadUpmix();
    static readonly string[] SignalNames = { "Voices", "Wide ambience", "Bass" };
    ushort lastButtons; DateTime repeatAt = DateTime.MaxValue; int heldDir;
    static readonly string[] SpeakerNames = { "Front left", "Centre", "Front right", "Surround left", "Surround right", "Sub", "All in turn" };
    static readonly uint[][] SpeakerBits = { new[] { 0x1u }, new[] { 0x4u }, new[] { 0x2u }, new[] { 0x200u, 0x10u }, new[] { 0x400u, 0x20u }, new[] { 0x8u } };
    static readonly Color bgTop = Color.FromArgb(18, 22, 30), bgBottom = Color.FromArgb(8, 10, 14), ink = Color.FromArgb(240, 243, 247),
        mute = Color.FromArgb(138, 149, 165), faint = Color.FromArgb(70, 80, 96), accent = Color.FromArgb(90, 169, 255), hot = Color.FromArgb(255, 110, 90),
        card = Color.FromArgb(24, 29, 38), cardSel = Color.FromArgb(34, 43, 58), track = Color.FromArgb(44, 52, 66);
    volatile bool busy;
    List<Row> rows { get { return tabRows[tab]; } }

    Row Level(string label, string caption, string key, double lo, double hi, double step, double reset, string unit, string hint)
    {
        return new Row { Label = label, Caption = caption, Hint = hint, Num = () => upmix[key], Lo = lo, Hi = hi,
            Value = () => unit == " dB" ? Db(upmix[key]) : upmix[key] + unit,
            Change = d => { upmix[key] = Math.Max(lo, Math.Min(hi, upmix[key] + d * step)); SaveUpmix(); },
            Activate = () => { upmix[key] = reset; SaveUpmix(); } };
    }

    public Lab()
    {
        Shown += (s, e) => Cursor.Hide();   // it's driven by the controller; a parked pointer would only sit on top
        Text = "Audio Lab"; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; BackColor = bgBottom; DoubleBuffered = true; KeyPreview = true; TopMost = true;
        var sound = tabRows[0];
        sound.Add(new Row { Label = "Stereo upmix", Caption = "spreads stereo to every speaker", Options = Setup.PresetNames, Index = () => Setup.PresetIndex(upmix), Hint = "YouTube, Spotify and games are stereo; this fills the centre, surrounds and sub. Left/Right: preset, A: on/off",
            Value = () => { if (!Setup.EapoInstalled()) return "Equalizer APO missing"; int i = Setup.PresetIndex(upmix); return i < 0 ? "Custom" : Setup.PresetNames[i]; },
            Change = d => { int i = Math.Max(0, Setup.PresetIndex(upmix)), n = Setup.PresetNames.Length; Setup.UsePreset(upmix, (i + d + n) % n); SaveUpmix(); },
            Activate = () => { upmix["on"] = upmix["on"] > 0 ? 0 : 1; SaveUpmix(); } });
        sound.Add(Level("Centre", "voices", "center", -20, 6, 1, 0, " dB", "How much of the stereo goes to the centre speaker. A resets"));
        sound.Add(Level("Surrounds", "ambience", "surround", -20, 6, 1, 0, " dB", "How much goes to the side and rear speakers. A resets"));
        sound.Add(Level("Sub", "bass", "sub", -20, 6, 1, 0, " dB", "How much bass goes to the sub. A resets"));
        sound.Add(Level("Surround delay", "keeps voices up front", "delay", 0, 30, 1, 12, " ms", "Delaying the surrounds keeps voices anchored to the front. A resets to 12 ms"));
        sound.Add(Level("Sub crossover", "where the sub takes over", "crossover", 40, 200, 10, 100, " Hz", "Highest pitch the upmix sends to the sub. A resets to 100 Hz"));
        var tests = tabRows[2];
        tests.Add(new Row { Label = "Speaker test", Caption = "a burst of noise on one speaker", Value = () => SpeakerNames[speaker], Change = d => speaker = (speaker + d + SpeakerNames.Length) % SpeakerNames.Length, Activate = TestSpeaker, Hint = "Left/Right picks a speaker, A plays it" });
        tests.Add(new Row { Label = "Compare upmix", Caption = "upmix off and on every 4 s", Value = () => SignalNames[signal], Change = d => signal = (signal + d + SignalNames.Length) % SignalNames.Length, Activate = Compare, Hint = "Plays a stereo test sound, switching the upmix off and on every 4 s" });
        tests.Add(new Row { Label = "Check upmix", Caption = "measures which speakers get sound", Value = () => "6 s, automatic", Activate = () => Busy("Checking the upmix...", () => { var r = new List<string>(); Setup.CheckUpmix(upmix, r); return string.Join("\n", r); }), Hint = "Plays stereo with and without the upmix and checks which speakers got sound" });
        tests.Add(new Row { Label = "Lip-sync clip", Caption = "the beep should land on the flash", Value = () => "flash + beep", Activate = PlayClip, Hint = "Plays full screen; the beep should land on the flash" });
        tests.Add(new Row { Label = "Fix sound", Caption = "if a player goes silent", Value = () => "TV as output", Activate = () => Busy("Fixing...", Setup.Apply), Hint = "Puts the TV back as the sound output (use if a player goes silent)" });
        var t = new System.Windows.Forms.Timer { Interval = 33 }; t.Tick += (s, e) => Poll(); t.Start();
        var m = new System.Windows.Forms.Timer { Interval = 100 }; m.Tick += (s, e) => { streams = Audio.Sessions(); Invalidate(); }; m.Start();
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
        if ((b & B) != 0) { Close(); return; }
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
        float W = ClientSize.Width, H = ClientSize.Height, u = Math.Min(H / 1080f, W / 1920f), x0 = 110 * u, y = 70 * u;
        using (var bg = new LinearGradientBrush(new PointF(0, 0), new PointF(0, H), bgTop, bgBottom)) g.FillRectangle(bg, 0, 0, W, H);
        using (var glow = new GraphicsPath())
        {
            glow.AddEllipse(-W * 0.2f, -H * 0.6f, W * 0.9f, H * 1.1f);
            using (var pg = new PathGradientBrush(glow) { CenterColor = Color.FromArgb(40, accent), SurroundColors = new[] { Color.FromArgb(0, accent) } }) g.FillPath(pg, glow);
        }
        using (var title = new Font("Segoe UI Semibold", 50 * u * 4 / 3f, GraphicsUnit.Pixel)) using (var sub = new Font("Segoe UI", 20 * u * 4 / 3f, GraphicsUnit.Pixel)) using (var tabF = new Font("Segoe UI Semibold", 22 * u * 4 / 3f, GraphicsUnit.Pixel))
        using (var f = new Font("Segoe UI Semibold", 25 * u * 4 / 3f, GraphicsUnit.Pixel)) using (var cap = new Font("Segoe UI", 17 * u * 4 / 3f, GraphicsUnit.Pixel)) using (var fv = new Font("Segoe UI Semibold", 25 * u * 4 / 3f, GraphicsUnit.Pixel)) using (var small = new Font("Segoe UI", 17 * u * 4 / 3f, GraphicsUnit.Pixel))
        {
            Draw(g, "Audio Lab", title, ink, x0 - 6 * u, y);
            Draw(g, "Upmix, equalizer and speaker tests for " + System.Text.RegularExpressions.Regex.Replace(Audio.DefaultName().Split('(')[0], @"^\s*\d+\s*-\s*", "").Trim(), sub, mute, x0, y + 84 * u);

            // tabs, right-aligned with LB / RB caps either side
            float tx = W - x0, ty = y + 22 * u; var widths = Tabs.Select(t => g.MeasureString(t, tabF).Width + 56 * u).ToArray();
            tx -= widths.Sum() + 12 * u * (Tabs.Length - 1) + 120 * u;
            float kw; Pill(g, KL, small, track, mute, tx, ty + 12 * u, 12 * u, 3 * u, out kw); tx += 60 * u;
            Fill(g, card, new RectangleF(tx - 8 * u, ty - 8 * u, widths.Sum() + 12 * u * (Tabs.Length - 1) + 16 * u, 74 * u), 37 * u);
            for (int i = 0; i < Tabs.Length; i++)
            {
                var r = new RectangleF(tx, ty, widths[i], 58 * u);
                if (i == tab) Fill(g, accent, r, 29 * u);
                Draw(g, Tabs[i], tabF, i == tab ? bgBottom : mute, tx + 28 * u, ty + 12 * u); tx += widths[i] + 12 * u;
            }
            Pill(g, KR, small, track, mute, tx + 8 * u, ty + 12 * u, 12 * u, 3 * u, out kw);

            float top = y + 170 * u, bottom = H - 170 * u, colW = (W - 2 * x0) * 0.6f;
            string hint;
            if (rows == null) hint = DrawEq(g, new RectangleF(x0, top, colW, bottom - top), u, cap, fv);
            else
            {
                float gap = 16 * u, rowH = Math.Min(112 * u, (bottom - top - gap * (rows.Count - 1)) / rows.Count);
                for (int i = 0; i < rows.Count; i++)
                {
                    var row = rows[i]; bool on = i == sel; var r = new RectangleF(x0, top + i * (rowH + gap), colW, rowH);
                    Fill(g, on ? cardSel : card, r, 20 * u);
                    if (on) using (var pen = new Pen(Color.FromArgb(150, accent), 2 * u)) using (var path = Round(r, 20 * u)) g.DrawPath(pen, path);
                    float ly = r.Y + rowH / 2 - (row.Caption != null ? 36 * u : 18 * u);
                    Draw(g, row.Label, f, on ? ink : Color.FromArgb(205, 212, 222), r.X + 34 * u, ly);
                    if (row.Caption != null) Draw(g, row.Caption, cap, mute, r.X + 35 * u, ly + 40 * u);
                    float right = r.Right - 34 * u, mid = r.Y + rowH / 2;
                    if (row.Options != null)   // preset pills, the current one filled
                    {
                        int cur = row.Index(); float px = right;
                        for (int k = row.Options.Length - 1; k >= 0; k--)
                        {
                            float pw = g.MeasureString(row.Options[k], small).Width + 36 * u; px -= pw;
                            var pr = new RectangleF(px, mid - 22 * u, pw, 44 * u);
                            Fill(g, k == cur ? (on ? accent : faint) : track, pr, 22 * u);
                            Draw(g, row.Options[k], small, k == cur ? (on ? bgBottom : ink) : mute, px + 18 * u, mid - 13 * u);
                            px -= 10 * u;
                        }
                        if (cur < 0) TextRight(g, "Custom", small, mute, px - 6 * u, mid - 13 * u);
                    }
                    else if (row.Num != null)   // slider with the value beside it
                    {
                        float sw = colW * 0.34f, sx = right - sw, frac = (float)((row.Num() - row.Lo) / (row.Hi - row.Lo));
                        Fill(g, track, new RectangleF(sx, mid - 4 * u, sw, 8 * u), 4 * u);
                        Fill(g, on ? accent : faint, new RectangleF(sx, mid - 4 * u, sw * frac, 8 * u), 4 * u);
                        if (on) Fill(g, Color.FromArgb(60, accent), new RectangleF(sx + sw * frac - 20 * u, mid - 20 * u, 40 * u, 40 * u), 20 * u);
                        Fill(g, on ? ink : mute, new RectangleF(sx + sw * frac - 12 * u, mid - 12 * u, 24 * u, 24 * u), 12 * u);
                        TextRight(g, row.Value(), fv, on ? ink : mute, sx - 30 * u, mid - 18 * u);
                    }
                    else TextRight(g, row.Value(), fv, on ? ink : mute, right, mid - 18 * u);
                }
                hint = rows[sel].Hint;
            }
            Draw(g, System.Text.RegularExpressions.Regex.Replace(hint ?? "", @"\bA\b", KA), small, mute, x0, bottom + 26 * u);
            if (status.Length > 0) Draw(g, status, small, status.StartsWith("FAIL") || status.Contains("could not") ? hot : ink, x0, bottom + 60 * u);
            float kx = x0, ky = H - 74 * u;
            if (rows == null) { kx = Key(g, "◀ ▶", "band", small, kx, ky, u); kx = Key(g, "▲ ▼", "level", small, kx, ky, u); kx = Key(g, KA, "reset band", small, kx, ky, u); kx = Key(g, KX + "  " + KY, "tone preset", small, kx, ky, u); }
            else { kx = Key(g, "▲ ▼", "choose", small, kx, ky, u); kx = Key(g, "◀ ▶", "change", small, kx, ky, u); kx = Key(g, KA, "select or reset", small, kx, ky, u); }
            kx = Key(g, KL + " " + KR, "tabs", small, kx, ky, u); Key(g, KB, "close", small, kx, ky, u);
            DrawSpeakers(g, new RectangleF(x0 + colW + 36 * u, top, W - x0 - (x0 + colW + 36 * u), bottom - top), u, cap, fv);
        }
    }

    string DrawEq(Graphics g, RectangleF area, float u, Font small, Font fv)
    {
        int ti = Setup.ToneIndex(upmix);
        Fill(g, card, area, 20 * u);
        // tone presets as pills along the top
        float px = area.X + 34 * u, py = area.Y + 30 * u;
        Draw(g, "Tone", fv, ink, px, py); px += g.MeasureString("Tone", fv).Width + 24 * u;
        for (int k = 0; k < Setup.ToneNames.Length; k++)
        {
            float w; Pill(g, Setup.ToneNames[k], small, k == ti ? accent : track, k == ti ? bgBottom : mute, px, py + 2 * u, 18 * u, 8 * u, out w); px += w + 10 * u;
        }
        if (ti < 0) Draw(g, "Custom", small, mute, px + 6 * u, py + 10 * u);
        float gx = area.X + 90 * u, gw = area.Width - 140 * u, gy = area.Y + 150 * u, gh = area.Height - 250 * u, cw = gw / 10, mid = gy + gh / 2;
        using (var pen = new Pen(track, 1.5f * u)) { g.DrawLine(pen, gx, mid, gx + gw, mid); pen.DashStyle = DashStyle.Dot; g.DrawLine(pen, gx, gy, gx + gw, gy); g.DrawLine(pen, gx, gy + gh, gx + gw, gy + gh); }
        TextRight(g, "+12", small, faint, gx - 10 * u, gy - 12 * u); TextRight(g, "0", small, faint, gx - 10 * u, mid - 12 * u); TextRight(g, "-12", small, faint, gx - 10 * u, gy + gh - 12 * u);
        var pts = new PointF[10];
        for (int j = 0; j < 10; j++) pts[j] = new PointF(gx + cw * j + cw / 2, mid - (float)(upmix["eq" + j] / 12) * gh / 2);
        // filled curve under the line
        using (var path = new GraphicsPath())
        {
            path.AddCurve(pts, 0.4f); path.AddLine(pts[9], new PointF(pts[9].X, mid)); path.AddLine(new PointF(pts[9].X, mid), new PointF(pts[0].X, mid)); path.CloseFigure();
            using (var br = new SolidBrush(Color.FromArgb(40, accent))) g.FillPath(br, path);
        }
        using (var pen = new Pen(accent, 3 * u)) g.DrawCurve(pen, pts, 0.4f);
        for (int j = 0; j < 10; j++)
        {
            float cx = pts[j].X, vy = pts[j].Y; bool on = j == band;
            if (on) { Fill(g, Color.FromArgb(90, cardSel), new RectangleF(cx - cw / 2 + 6 * u, gy - 50 * u, cw - 12 * u, gh + 120 * u), 16 * u); using (var pen = new Pen(Color.FromArgb(120, accent), 2 * u)) using (var p = Round(new RectangleF(cx - cw / 2 + 6 * u, gy - 50 * u, cw - 12 * u, gh + 120 * u), 16 * u)) g.DrawPath(pen, p); }
            if (on) Fill(g, Color.FromArgb(70, accent), new RectangleF(cx - 22 * u, vy - 22 * u, 44 * u, 44 * u), 22 * u);
            Fill(g, on ? ink : Color.FromArgb(200, 210, 225), new RectangleF(cx - 12 * u, vy - 12 * u, 24 * u, 24 * u), 12 * u);
            int hz = Setup.Bands[j]; string lab = hz < 1000 ? hz.ToString() : hz / 1000 + "k";
            var lsz = g.MeasureString(lab, small); Draw(g, lab, small, on ? ink : mute, cx - lsz.Width / 2, gy + gh + 22 * u);
            if (on) { string val = Db(upmix["eq" + j]); var vsz = g.MeasureString(val, small); Draw(g, val, small, ink, cx - vsz.Width / 2, gy - 42 * u); }
        }
        int b = Setup.Bands[band];
        return (b < 1000 ? b + " Hz" : b / 1000 + " kHz") + ": " + new[] { "rumble you feel", "deep bass", "bass punch", "warmth", "body", "presence", "voices", "clarity", "detail", "air and sparkle" }[band] + ". Shapes everything except movies sent as passthrough; boosts lower the overall level so nothing clips.";
    }

    // The room from above: each speaker glows with what it's playing now (the loudest app on that channel).
    void DrawSpeakers(Graphics g, RectangleF area, float u, Font small, Font fv)
    {
        Fill(g, card, area, 20 * u);
        Draw(g, "Your speakers", fv, ink, area.X + 34 * u, area.Y + 28 * u);
        var apps = streams.Where(s => s.Name != "SoundKeepAlive" && s.Peaks.Any(p => p > 0.003f)).Select(s => s.Name).Distinct().ToList();
        Draw(g, apps.Count == 0 ? "Nothing playing" : string.Join(", ", apps.Take(3)) + "  ·  as sent, before the upmix", small, mute, area.X + 34 * u, area.Y + 72 * u);
        var lv = new float[8];   // FL FR C LFE RL RR SL SR
        foreach (var s in streams) for (int c = 0; c < Math.Min(8, s.Channels); c++) lv[c] = Math.Max(lv[c], s.Peaks[c]);
        float rx = area.X + 40 * u, ry = area.Y + 130 * u, rw = area.Width - 80 * u, rh = area.Height - 170 * u;
        using (var pen = new Pen(track, 2 * u) { DashStyle = DashStyle.Dash }) using (var p = Round(new RectangleF(rx, ry, rw, rh), 24 * u)) g.DrawPath(pen, p);
        Fill(g, faint, new RectangleF(rx + rw / 2 - 14 * u, ry + rh * 0.62f - 14 * u, 28 * u, 28 * u), 14 * u);   // you
        var spk = new[] { Tuple.Create("FL", 0, 0.18f, 0.12f), Tuple.Create("C", 2, 0.5f, 0.08f), Tuple.Create("FR", 1, 0.82f, 0.12f), Tuple.Create("SUB", 3, 0.66f, 0.2f),
            Tuple.Create("SL", 6, 0.08f, 0.58f), Tuple.Create("SR", 7, 0.92f, 0.58f), Tuple.Create("RL", 4, 0.26f, 0.9f), Tuple.Create("RR", 5, 0.74f, 0.9f) };
        foreach (var t in spk)
        {
            float l = Math.Min(1f, lv[t.Item2]), cx = rx + rw * t.Item3, cy = ry + rh * t.Item4, rad = (t.Item1 == "SUB" ? 26 : 32) * u;
            if (l > 0.003f) { float gr = rad + 30 * u * (float)Math.Sqrt(l); Fill(g, Color.FromArgb((int)(40 + 80 * l), l > 0.9f ? hot : accent), new RectangleF(cx - gr, cy - gr, gr * 2, gr * 2), gr); }
            Fill(g, l > 0.003f ? Color.FromArgb(60, 90, 130) : track, new RectangleF(cx - rad, cy - rad, rad * 2, rad * 2), t.Item1 == "SUB" ? 8 * u : rad);
            var sz = g.MeasureString(t.Item1, small); Draw(g, t.Item1, small, l > 0.003f ? ink : mute, cx - sz.Width / 2, cy - sz.Height / 2);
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
        SetProcessDPIAware();   // draw at the TV's real resolution instead of being stretched by Windows scaling
        Application.EnableVisualStyles(); Application.Run(new Lab()); return 0;
    }
}
