// Audio Lab: a controller-friendly full-screen sound panel for the TV PC. Works without any agent.
//   AudioLab.exe            open the panel (D-pad/arrows move, Left/Right change, A/Enter run, B/Esc close)
//   AudioLab.exe --apply    make the TV the default output again (run at sign-in by the "Sound Output" task)
// What it does (sound goes: apps -> Equalizer APO stereo upmix -> Dolby Atmos for Home Theater -> TV -> soundbar):
//   * Speaker test: noise bursts on one speaker at a time, in the device's own channel layout.
//   * Live per-app levels: which apps play, with how many channels (stereo or 5.1/7.1), and how loud.
//   * Stereo upmix (Equalizer APO): on/off and centre / surround / sub levels, written to config.txt live.
//   * Lip-sync clip (synctest.mp4 next to the exe) and a "fix sound" button.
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
    public class Stream { public string Name; public int Channels; public float[] Peaks; }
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
                list.Add(new Stream { Name = name, Channels = ch, Peaks = pk });
            }
        }
        catch { }
        return list;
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
    public static Dictionary<string, double> LoadUpmix()
    {
        var d = new Dictionary<string, double> { { "on", 1 }, { "center", 0 }, { "surround", 0 }, { "sub", 0 } };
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
            var lines = new List<string> {
                "# Written by Audio Lab (C:\\ProgramData\\AudioLab\\upmix.ini). Stereo-only upmix; real 5.1/7.1 streams are left alone.",
                "Stage: pre-mix" };
            if (u["on"] > 0)
                lines.AddRange(new[] {
                "If: inputChannelCount == 2",
                "  Copy: C=" + f(c) + "*L+" + f(c) + "*R SL=" + f(s) + "*L-" + f(sx) + "*R SR=" + f(s) + "*R-" + f(sx) + "*L RL=" + f(r) + "*L-" + f(rx) + "*R RR=" + f(r) + "*R-" + f(rx) + "*L SUB=" + f(b) + "*L+" + f(b) + "*R",
                "  Channel: SL SR RL RR", "  Delay: 12 ms", "  Channel: SUB", "  Filter: ON LP Fc 100 Hz", "  Channel: L R", "  Preamp: -2 dB", "  Channel: all",
                "EndIf:" });
            File.WriteAllLines(EapoConfig, lines);
            return null;
        }
        catch (Exception e) { return "could not write the upmix config: " + e.Message; }
    }
}

class Lab : Form
{
    [StructLayout(LayoutKind.Sequential)] struct XGAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] struct XSTATE { public uint Packet; public XGAMEPAD Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XInputGetState(int i, out XSTATE s);

    class Row { public string Label; public Func<string> Value; public Action<int> Change; public Action Activate; public string Hint; }
    readonly List<Row> rows = new List<Row>();
    int sel; string status = ""; List<Audio.Stream> streams = new List<Audio.Stream>();
    int speaker; Dictionary<string, double> upmix = Setup.LoadUpmix();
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
        rows.Add(new Row { Label = "Stereo upmix", Value = () => !Setup.EapoInstalled() ? "Equalizer APO not installed" : upmix["on"] > 0 ? "On" : "Off", Change = d => { upmix["on"] = upmix["on"] > 0 ? 0 : 1; SaveUpmix(); }, Activate = () => { upmix["on"] = upmix["on"] > 0 ? 0 : 1; SaveUpmix(); }, Hint = "Spreads stereo (YouTube, Prime web, Spotify) to all speakers" });
        foreach (var k in new[] { "center", "surround", "sub" })
        {
            var key = k;
            rows.Add(new Row { Label = "  " + char.ToUpper(k[0]) + k.Substring(1) + (k == "center" ? " (voices)" : k == "sub" ? " (bass)" : " (ambience)"), Value = () => (upmix[key] > 0 ? "+" : "") + upmix[key].ToString("0") + " dB", Change = d => { upmix[key] = Math.Max(-20, Math.Min(6, upmix[key] + d)); SaveUpmix(); }, Activate = () => { upmix[key] = 0; SaveUpmix(); }, Hint = "Left/Right 1 dB, A resets to 0 dB" });
        }
        rows.Add(new Row { Label = "Lip-sync clip", Value = () => "flash + beep every second", Activate = PlayClip, Hint = "Plays full screen; the beep should land on the flash" });
        rows.Add(new Row { Label = "Fix sound", Value = () => "TV as the sound output", Activate = () => Busy("Fixing...", Setup.Apply), Hint = "Puts the TV back as the sound output (use if a player goes silent)" });
        rows.Add(new Row { Label = "Close", Value = () => "", Activate = Close });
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
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) Act(); else if (e.KeyCode == Keys.Escape) Close();
        };
    }
    void SaveUpmix() { var err = Setup.SaveUpmix(upmix); status = err ?? "Upmix updated (takes effect immediately)"; Invalidate(); }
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
    void PlayClip()
    {
        var clip = Path.Combine(Setup.Dir, "synctest.mp4"); if (!File.Exists(clip)) { status = "No clip at " + clip; Invalidate(); return; }
        var mpc = new[] { @"C:\Program Files (x86)\K-Lite Codec Pack\MPC-HC64\mpc-hc64.exe", @"C:\Program Files\MPC-HC\mpc-hc64.exe" }.FirstOrDefault(File.Exists);
        try { if (mpc != null) Process.Start(mpc, "\"" + clip + "\" /fullscreen /play /close"); else Process.Start(new ProcessStartInfo(clip) { UseShellExecute = true }); TopMost = false; status = "Clip playing"; }
        catch (Exception e) { status = e.Message; }
        Invalidate();
    }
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
        if ((pressed & 0x1000) != 0) Act(); if ((pressed & 0x2000) != 0) Close();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float W = ClientSize.Width, H = ClientSize.Height, u = H / 1080f, x0 = 80 * u, y = 70 * u;
        using (var title = new Font("Segoe UI Semibold", 44 * u)) g.DrawString("Audio Lab", title, new SolidBrush(ink), x0, y);
        using (var small = new Font("Segoe UI", 18 * u)) g.DrawString("Output: " + Audio.DefaultName(), small, new SolidBrush(mute), x0 + 4 * u, y + 82 * u);
        y += 150 * u;
        float colW = W * 0.52f, rowH = 64 * u;
        using (var f = new Font("Segoe UI", 22 * u)) using (var fv = new Font("Segoe UI Semibold", 22 * u))
            for (int i = 0; i < rows.Count; i++)
            {
                var r = new RectangleF(x0, y + i * rowH, colW, rowH - 8 * u);
                if (i == sel) { using (var p = new SolidBrush(panel)) g.FillRectangle(p, r); g.FillRectangle(new SolidBrush(accent), r.X, r.Y, 6 * u, r.Height); }
                g.DrawString(rows[i].Label, f, new SolidBrush(ink), r.X + 24 * u, r.Y + 12 * u);
                var v = rows[i].Value(); var sz = g.MeasureString(v, fv);
                g.DrawString(v, fv, new SolidBrush(i == sel ? ink : mute), r.Right - sz.Width - 20 * u, r.Y + 12 * u);
            }
        float hy = y + rows.Count * rowH + 16 * u;
        using (var f = new Font("Segoe UI", 17 * u)) { g.DrawString(rows[sel].Hint ?? "", f, new SolidBrush(mute), x0, hy); g.DrawString(status, f, new SolidBrush(ink), x0, hy + 40 * u); g.DrawString("A select    B close    D-pad move / change", f, new SolidBrush(mute), x0, H - 70 * u); }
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
        Application.EnableVisualStyles(); Application.Run(new Lab()); return 0;
    }
}
