using System;
using Qub3.Native;
static class Checks
{
    static int fails;
    static void Eq(string n, double a, double b) { if (Math.Abs(a - b) > 1e-9) { fails++; Console.WriteLine("FAIL " + n + " " + a + " != " + b); } }
    static int Main()
    {
        Eq("idle", NpcCapitalGlowRules.Scale(0, false, .5), 190 * .5);
        Eq("full", NpcCapitalGlowRules.Scale(1, false, .5), 190);
        Eq("boost", NpcCapitalGlowRules.Scale(1, true, 1), 190 * 1.9 * 1.1);
        Eq("fallback", NpcCapitalGlowRules.Scale(null, false, .5), 190 * .75);
        if (NpcCapitalGlowRules.ColorHex("dreadnought") != "#ff493b" || NpcCapitalGlowRules.ColorHex("guardian") != "#70ffe7") fails++;
        Console.WriteLine(fails == 0 ? "NpcParityChecks OK" : "FAILED " + fails);
        return fails;
    }
}
