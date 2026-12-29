// "hey console" commands: what files\apps\commands.txt makes of what people (and the TV) say. Built together with
// files\apps\ConsolePad.cs (csc /main:VoiceTests); the argument is commands.txt.
using System;
using System.Collections.Generic;
using System.Linq;

static class VoiceTests
{
    static int failed, passed;
    static string Show(Command c) { return c == null ? "null" : c.Miss ? "miss" + (c.Loud ? "!" : "") : (c.Verb + " " + c.Args).Trim() + (c.N.HasValue ? " n=" + c.N : ""); }
    // want: "verb args" (n=.. for a number), "null" (nothing at all), "miss!" (a "didn't catch that"), "quiet" (null or a silent miss)
    static void Is(string want, string said, string app = "Playnite.FullscreenApp", bool follow = false, bool confirming = false)
    {
        var c = Intent.Parse(said, app, false, follow, confirming); string got = Show(c);
        bool ok = want == "quiet" ? c == null || c.Miss && !c.Loud : got == want;
        if (ok) { passed++; return; }
        failed++; Console.WriteLine("FAIL [" + app + "] \"" + said + "\": want " + want + ", got " + got + (c != null ? " (" + c.Score.ToString("0.00") + ")" : ""));
    }

    static int Main(string[] args)
    {
        if (Intent.Load(args.Length > 0 ? args[0] : @"files\apps\commands.txt") == 0) { Console.WriteLine("FAIL no commands"); return 1; }
        foreach (var r in Intent.Rules.Where(r => r.Verb.Length > 0 && !new[] { "key", "media", "volume", "open", "switch", "close", "home", "search", "type", "uri", "say", "none", "controls", "help", "hide", "battery", "sleep", "shutdown", "restart", "cancel", "tv" }.Contains(r.Verb)))
            { failed++; Console.WriteLine("FAIL unknown verb " + r.Verb + " in [" + string.Join(",", r.Apps) + "] " + r.Name); }
        foreach (var r in Intent.Rules.Where(r => r.Verb == "key" || r.Verb == "media"))
            if (!ConsolePad.Keys(r.Args, 10, false)) { failed++; Console.WriteLine("FAIL unknown key " + r.Args); }
        foreach (var r in Intent.Rules.Where(r => r.Verb.Length == 0)) { failed++; Console.WriteLine("FAIL " + r.Name + " in [" + string.Join(",", r.Apps) + "] has words but nothing to do"); }

        // the wake word and its usual mishearings
        Is("media playpause", "Hey console, pause.");
        Is("media playpause", "hey council pause");
        Is("media playpause", "Okay console, pause it please.");
        Is("media playpause", "console play");
        Is("media playpause", "hey consul, could you pause the video");
        Is("media playpause", "Hey console, can you please pause?");
        Is("media next", "hey console next song");
        Is("media previous", "hey console, previous track");
        Is("null", "pause");
        Is("null", "next song please");

        // per app keys
        Is("key Enter", "hey console pause", "mpv");
        Is("key Space", "hey console pause", "NuvioDeck");
        Is("key Space", "hey console, resume", "NuvioCodeineXO");
        Is("key X", "hey console stop", "kodi");
        Is("key X", "hey console stop the video", "kodi");
        Is("key Right", "hey console skip forward", "mpv");
        Is("key Right /10 n=30", "hey console, skip forward 30 seconds", "mpv");
        Is("key Left /10 n=30", "hey console go back thirty seconds", "NuvioDeck");
        Is("key J /10 n=20", "Hey console, rewind 20 seconds.", "NuvioCodeineXO");
        Is("key Left", "hey console go back a bit", "NuvioDeck");
        Is("key Shift+N", "hey console next episode", "NuvioDeck");
        Is("key N", "hey console, next episode", "mpv");
        Is("key S", "hey console turn on subtitles", "NuvioDeck");
        Is("key C", "hey console subtitles", "VacuumTube");
        Is("key T", "hey console, captions", "kodi");
        Is("key Ctrl+A", "hey console change the audio track", "kodi");
        Is("key A", "hey console audio track", "mpv");
        Is("key Esc", "hey console go back", "NuvioCodeineXO");
        Is("key BrowserBack", "hey console go back", "firefox");
        Is("none Subtitles by voice aren't set up for this app", "hey console subtitles", "Spotify");
        Is("none Next episode isn't set up for this app", "hey console next episode", "VacuumTube");
        Is("key L", "hey console episode list", "mpv");

        // volume
        Is("volume up", "hey console turn it up");
        Is("volume up", "hey console, louder!");
        Is("volume up 20", "hey console turn it up a lot");
        Is("volume down", "hey console, it's too loud", "NuvioDeck");
        Is("volume down", "hey console turn the volume down");
        Is("volume set 30 n=30", "hey console set volume to 30");
        Is("volume set 35 n=35", "hey console, volume thirty five");
        Is("volume set 40 n=40", "Hey console, volume 40%.");
        Is("volume up 5 n=5", "hey console turn it up by five");
        Is("volume mute", "hey console mute");
        Is("volume unmute", "hey console unmute");
        Is("volume down", "hey console awaaz kam karo");

        // apps
        Is("open YouTube", "Hey console, open YouTube.");
        Is("open you tube", "hey console open you tube");
        Is("open kodi", "hey console, launch kodi");
        Is("open Spotify", "hey console, can you put on Spotify");
        Is("open youtube", "hey console youtube kholo");
        Is("switch Spotify", "hey console switch to Spotify");
        Is("switch", "hey console switch back");
        Is("close", "hey console close this");
        Is("close", "Hey console, close.");
        Is("close", "hey console quit");
        Is("close YouTube", "Hey console, close YouTube.");
        Is("close youtube", "hey console youtube band karo");
        Is("close", "hey console band karo");
        Is("home", "hey console go home");
        Is("home", "hey console take me home");
        Is("hide", "hey console close that");
        Is("hide", "hey console hide the controls");

        // text
        Is("search The Office", "Hey console, search for The Office.");
        Is("uri spotify:search:daft%20punk", "hey console search for daft punk", "Spotify");
        Is("type Hello there, how are you?", "Hey console, type Hello there, how are you?");
        Is("type", "hey console start typing");
        Is("type", "hey console, dictate");
        Is("type", "hey console search");

        // help and the rest
        Is("controls", "hey console show me the controls");
        Is("controls", "hey console what do the buttons do");
        Is("help", "hey console what can I say");
        Is("help", "Hey console, help.");
        Is("say It's {time}", "hey console what time is it");
        Is("battery", "hey console how's my battery");
        Is("sleep", "hey console go to sleep");
        Is("shutdown", "hey console shut down");
        Is("shutdown", "hey console turn off the pc");
        Is("restart", "hey console restart");
        Is("cancel", "hey console never mind");
        Is("cancel", "hey console cancel");
        Is("tv off", "hey console turn off the tv");

        // sloppy transcripts
        Is("media playpause", "Hey, console. Uh, pause.");
        Is("media playpause", "hey console um pause the movie");
        Is("media next", "hey console nex song");
        Is("media next", "hey console skip this song please");
        Is("volume down 20", "hey console could you turn it down a lot");
        Is("volume up", "Hey console. Volume up.");
        Is("key Right /10 n=10", "hey consoles skip ahead 10 seconds", "mpv");
        Is("open nuvio deck", "hey console open nuvio deck");
        Is("open the office on netflix", "hey console i want to watch the office on netflix");
        Is("key Space", "hey console paus", "NuvioDeck");
        Is("home", "hey console, go to home screen");
        Is("help", "hey console, what can you do?");
        Is("quiet", "the console said play the next one");
        Is("null", "okay so the council will meet");

        // after a command: no wake word, a closer match
        Is("media playpause", "pause", "Playnite.FullscreenApp", true);
        Is("volume up", "louder", "Spotify", true);
        Is("quiet", "we need to go back to the house", "NuvioDeck", true);
        Is("quiet", "I can't believe you did that", "NuvioDeck", true);
        Is("quiet", "she said she wants to open a restaurant", "NuvioDeck", true);
        // the yes to a question
        Is("yes", "Hey console, yes.", "Playnite.FullscreenApp", false, true);
        Is("yes", "console, yes", "Playnite.FullscreenApp", true, true);
        Is("yes", "hey console yeah do it", "Playnite.FullscreenApp", true, true);
        Is("quiet", "yes", "Playnite.FullscreenApp", true, true);   // a bare yes, maybe the TV's, never confirms
        Is("quiet", "Yes!", "Playnite.FullscreenApp", true, true);
        Is("quiet", "yeah", "Playnite.FullscreenApp", true, true);
        Is("quiet", "yes I think so", "Playnite.FullscreenApp", true, true);
        Is("quiet", "yes", "Playnite.FullscreenApp", true, false);

        // the TV talking: nothing, or at most a silent miss
        Is("quiet", "I left my console in the car and then we went home");
        Is("quiet", "The console is broken, close the door.");
        Is("quiet", "so the council voted to close the park");
        Is("quiet", "a console war started in the nineties");
        Is("quiet", "the council will open the new library next week");
        Is("null", "Turn it up, I love this song!");
        Is("null", "We should go home now.");
        Is("null", "Shut down the reactor before it blows!");
        Is("null", "My new console is great, you should get one");
        Is("null", "You can't just play the console all day");
        Is("miss!", "Hey console, what's the weather like?");
        Is("miss!", "hey console");

        // your own file wins: a new line, a changed one, one turned off
        string mine = System.IO.Path.GetTempFileName();
        System.IO.File.WriteAllLines(mine, new[] { "[*]", "pause: | key Space", "hello: hello there | say Hi", "tvoff: | none Off", "[mpv]", "pause: hold it | key P" });
        Intent.Load(args.Length > 0 ? args[0] : @"files\apps\commands.txt", mine); System.IO.File.Delete(mine);
        Is("key Space", "hey console pause");
        Is("say Hi", "hey console hello there");
        Is("none Off", "hey console turn off the tv");
        Is("key P", "hey console hold it", "mpv");
        Is("key P", "hey console pause", "mpv");
        Is("media next", "hey console next");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) Intent.Parse("hey console i want to watch the office season two episode three on netflix tonight", "NuvioDeck");
        long ms = sw.ElapsedMilliseconds / 20; Console.WriteLine("a long phrase takes " + ms + " ms");
        if (ms > 150) { failed++; Console.WriteLine("FAIL too slow"); }
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
