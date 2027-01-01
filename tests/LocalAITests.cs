// When the local AI gives the graphics card away. Built together with files\apps\LocalAI.cs (csc /main:LocalAITests).
using System;

static class LocalAITests
{
    static int failed, passed;
    static void Eq(string want, string got, string what)
    {
        if (want == got) { passed++; return; }
        failed++; Console.WriteLine("FAIL " + what + ": want [" + want + "], got [" + got + "]");
    }

    static int Main()
    {
        string[] yieldTo = { "# players", "mpv", " NuvioDeck ", "", "kodi" };
        string[] none = { };
        Eq(null, LocalAI.Blocker(new[] { "explorer", "Playnite.FullscreenApp" }, none, yieldTo, null, false), "nothing playing");
        Eq("mpv", LocalAI.Blocker(new[] { "explorer", "mpv" }, none, yieldTo, null, false), "a player");
        Eq("Kodi", LocalAI.Blocker(new[] { "Kodi" }, none, yieldTo, null, false), "any case");
        Eq(null, LocalAI.Blocker(new[] { "# players" }, none, yieldTo, null, false), "comments aren't names");
        Eq(null, LocalAI.Blocker(new[] { "mpv" }, none, new string[0], null, false), "empty list yields to nothing");
        var dirs = new[] { @"D:\Games\Boomerang Fu\" };
        Eq("a game", LocalAI.Blocker(new[] { "steam" }, new[] { @"C:\Steam\steam.exe" }, yieldTo, dirs, true), "a game while it opens");
        Eq("BoomerangFu", LocalAI.Blocker(new[] { "BoomerangFu" }, new[] { @"D:\Games\Boomerang Fu\BoomerangFu.exe" }, yieldTo, dirs, false), "a running game");
        Eq(null, LocalAI.Blocker(new[] { "steam" }, new[] { @"C:\Steam\steam.exe", null }, yieldTo, dirs, false), "the game closed");
        Eq(null, LocalAI.Blocker(new[] { "x" }, new[] { @"D:\Games\Boomerang Fu Demo\x.exe" }, yieldTo, new[] { @"D:\Games\Boomerang Fu" }, false), "a folder with a longer name isn't the game's");
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
