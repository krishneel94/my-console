// Audio Lab's Equalizer APO config, in every mode it writes, uses only lines Equalizer APO reads. Built together with
// files\apps\AudioLab.cs (csc /main:AudioLabTests); the arguments are other config files to check (setup's starter one).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

static class AudioLabTests
{
    const string Ch = "(L|R|C|SUB|RL|RR|SL|SR)";
    const string Num = @"-?\d+(\.\d+)?";
    const string Term = "(" + Num + @"\*)?" + Ch;   // a negative factor after the first term must be "+-0.3*R"
    const string Copy = Ch + "=" + Term + @"(\+" + Term + ")*";
    static readonly Regex[] Forms = {
        new Regex("^(#.*)?$"),
        new Regex("^Stage: (pre-mix|post-mix|capture)$"),
        new Regex("^Channel: (all|" + Ch + "( " + Ch + ")*)$"),
        new Regex("^Preamp: " + Num + " dB$"),
        new Regex("^Delay: " + Num + " ms$"),
        new Regex("^Filter: ON (LP|HP|PK|LS|HS) Fc " + Num + " Hz( Gain " + Num + " dB)?( Q " + Num + ")?$"),
        new Regex("^GraphicEQ: " + Num + " " + Num + "(; " + Num + " " + Num + ")*$"),
        new Regex("^Copy: " + Copy + "( " + Copy + ")*$"),
        new Regex(@"^Include: \S.*$") };
    static int failed, passed;

    static void Check(bool ok, string what) { if (ok) passed++; else { failed++; Console.WriteLine("FAIL " + what); } }

    static void Validate(string[] lines, string what)
    {
        string channel = "all";
        foreach (var l in lines)
        {
            Check(Forms.Any(f => f.IsMatch(l)), what + ": Equalizer APO can't read [" + l + "]");
            if (l.StartsWith("Channel: ")) channel = l.Substring(9);
            if (l.StartsWith("GraphicEQ:") || l.StartsWith("Include:")) Check(channel == "all", what + ": [" + l + "] only reaches " + channel);
        }
    }

    static int Main(string[] args)
    {
        foreach (var a in args) Validate(File.ReadAllLines(a), Path.GetFileName(a));
        Setup.Dir = Path.Combine(Path.GetTempPath(), "audiolab-test");
        Setup.EapoConfig = Path.Combine(Setup.Dir, "config.txt");
        Directory.CreateDirectory(Setup.Dir);
        var custom = Path.Combine(Setup.Dir, "custom.txt");
        var cases = new Dictionary<string, Action<Dictionary<string, double>>> {
            { "defaults", u => { } },
            { "balanced flat", u => { Setup.UsePreset(u, 1); Setup.UseTone(u, 0); } },
            { "off", u => Setup.UsePreset(u, 0) },
            { "voices down", u => { u["center"] = -4; u["surround"] = -20; u["sub"] = 6; u["delay"] = 0; u["crossover"] = 250; u["cdelay"] = 3.5; } },
            { "custom eq", u => { for (int j = 0; j < 10; j++) u["eq" + j] = j - 4.5; File.WriteAllText(custom, "Preamp: 0 dB"); } } };
        foreach (var c in cases)
            foreach (var sides in new[] { true, false })
                foreach (var surround in new[] { false, true })
                {
                    File.Delete(Path.Combine(Setup.Dir, "upmix.ini")); File.Delete(custom);
                    var u = Setup.LoadUpmix(); c.Value(u);
                    Setup.Sides = () => sides; Setup.SurroundMode = surround;
                    var what = c.Key + (sides ? ", 7.1" : ", 5.1") + (surround ? ", surround source" : ", stereo source");
                    var err = Setup.SaveUpmix(u); Check(err == null, what + ": " + err);
                    var lines = File.ReadAllLines(Setup.EapoConfig);
                    Validate(lines, what);
                    var copy = lines.FirstOrDefault(l => l.StartsWith("Copy: C="));   // the upmix (the side fold is its own Copy line)
                    Check(lines.Contains("Copy: RL=RL+SL RR=RR+SR SL=0*SL SR=0*SR") == !sides, what + ": sides folded into the rears on 5.1");
                    Check((copy != null) == (u["on"] > 0 && !surround), what + ": upmix " + (copy != null ? "on" : "off"));
                    Check(copy == null || sides == copy.Contains("SL="), what + ": side speakers in the upmix");
                    Check(!surround || u["center"] == 0 || lines.Contains("Preamp: -" + Math.Abs(u["center"]).ToString(System.Globalization.CultureInfo.InvariantCulture) + " dB"), what + ": dialogue level");
                    Check(lines.Any(l => l.StartsWith("Include:")) == File.Exists(custom), what + ": custom.txt include");
                }
        Directory.Delete(Setup.Dir, true);
        // the TV output's sound card: where it is, and what its Device Manager state means
        Check(Setup.CardId(@"{2}.\\?\hdaudio#func_01&ven_1002&dev_aa01&subsys_00aa0100&rev_1008#7&1bac925c&0&0001#{6994ad04-93ef-11d0-a3cc-00a0c9223196}\elpcmhdmi") == @"HDAUDIO\FUNC_01&VEN_1002&DEV_AA01&SUBSYS_00AA0100&REV_1008\7&1BAC925C&0&0001", "sound card id from the endpoint's filter path");
        Check(Setup.CardId("") == null && Setup.CardId(null) == null, "no sound card id from nothing");
        Check(Setup.Describe(new uint[] { 0x0180200A, 0 }) == "", "a started card is fine");
        Check(Setup.Describe(new uint[] { 0x0180210A, 0 }).StartsWith("restart:"), "DN_NEED_RESTART asks for a restart");
        Check(Setup.Describe(new uint[] { 0x01802400, 14 }).StartsWith("restart:"), "problem 14 asks for a restart");
        Check(Setup.Describe(new uint[] { 0x01802400, 10 }).StartsWith("failed:"), "other problems are failures");
        Check(Setup.Describe(null) == "", "no card: nothing to say");
        foreach (var n in new[] { "Speakers (2- DualSense Wireless Controller)", "Headset Earphone (Xbox Wireless Headset)", "Speakers (Steam Streaming Speakers)", "CABLE Input (VB-Audio Virtual Cable)" })
            Check(Setup.NotAnOutput(n), "\"" + n + "\" gives the TV back");
        foreach (var n in new[] { "1 - SAMSUNG (AMD High Definition Audio Device)", "Headphones (WH-1000XM4)", "Speakers (USB Audio Device)", "Headset (JBL Tune 760NC)" })
            Check(!Setup.NotAnOutput(n), "\"" + n + "\" is left alone");
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
