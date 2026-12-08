// ConsolePad's on-screen keyboard logic. Built together with files\apps\ConsolePad.cs (csc /main:KeyboardTests).
using System;
using System.Collections.Generic;
using System.Threading;

static class KeyboardTests
{
    static int failed, passed;
    static void Eq<T>(T want, T got, string what)
    {
        if (EqualityComparer<T>.Default.Equals(want, got)) { passed++; return; }
        failed++; Console.WriteLine("FAIL " + what + ": want [" + want + "], got [" + got + "]");
    }

    [STAThread]
    static int Main()
    {
        var kb = new Keyboard();
        kb.Reset();
        Eq("q", kb.Current, "starts on q");
        kb.Step(0, -1); Eq("p", kb.Current, "left from the first key wraps to the row's end");
        kb.Step(0, 1); Eq("q", kb.Current, "right from the row's end wraps back");
        kb.Step(-1, 0); Eq("1", kb.Current, "up to the number row");
        kb.Step(-1, 0); Eq("shift", kb.Current, "up from the top wraps to the bottom row");
        kb.Step(0, 4); Eq("space", kb.Current, "bottom row: space");
        kb.Step(-1, 0); Eq("b", kb.Current, "up from space lands above its middle");
        kb.Step(1, 0); Eq("space", kb.Current, "and back down");
        kb.Step(1, 0); Eq("5", kb.Current, "down from space wraps to the top row");

        foreach (var mode in new[] { "letters", "caps", "symbols" })
        {
            kb.Reset();
            if (mode == "caps") { kb.ToggleShift(); kb.ToggleShift(); }
            if (mode == "symbols") kb.ToggleSymbols();
            for (int r = 0; r < 4; r++)
            {
                kb.Row = r;
                Eq(10, kb.Cols(r), mode + " row " + r + " width");
                for (int c = 0; c < kb.Cols(r); c++)
                {
                    kb.Col = c;
                    Eq(1, kb.Current.Length, mode + " key " + r + "," + c);
                    if (mode == "caps" && r == 1) Eq(kb.Current.ToUpperInvariant(), kb.Current, "caps lock shows capitals");
                }
            }
        }

        kb.Reset();
        kb.ToggleShift(); Eq(1, kb.Shift, "shift tap");
        Eq("Q", kb.Current, "shift shows capitals");
        kb.Typed(); Eq(0, kb.Shift, "shift lasts one letter");
        kb.ToggleShift(); kb.ToggleShift(); Eq(2, kb.Shift, "quick second tap locks caps");
        kb.Typed(); kb.Typed(); Eq(2, kb.Shift, "caps lock stays on while typing");
        kb.ToggleShift(); Eq(0, kb.Shift, "third tap turns caps off");
        kb.ToggleShift(); Thread.Sleep(450); kb.ToggleShift(); Eq(0, kb.Shift, "slow second tap turns shift off");

        kb.Reset(); kb.ToggleShift(); kb.ToggleSymbols();
        Eq(true, kb.Sym, "symbols on"); Eq(0, kb.Shift, "symbols drop shift");
        Eq("@", kb.Current, "symbol layout under the cursor");
        kb.ToggleShift(); Eq(false, kb.Sym, "shift leaves symbols"); Eq(1, kb.Shift, "and shifts");
        kb.Reset(); Eq(false, kb.Sym, "reset clears symbols"); Eq(0, kb.Shift, "reset clears shift");
        Eq("Console keyboard", kb.Text, "window title the JoyXoff profile and NuvioDeck look for");

        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
