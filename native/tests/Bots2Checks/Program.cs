using System;
using Qub3.Native;

static class P
{
    static int Main()
    {
        int fail = 0;
        void Eq(int a, int b, string n) { if (a != b) { Console.WriteLine("FAIL " + n + " " + a + "!=" + b); fail++; } }
        NpcDamageCuts.NewRange(50, 0, 1, out var f, out var t); Eq(f, 0, "f01"); Eq(t, 5, "t01");
        NpcDamageCuts.NewRange(50, 1, 3, out f, out t); Eq(f, 5, "f13"); Eq(t, 15, "t13");
        NpcDamageCuts.NewRange(7, 0, 3, out f, out t); Eq(f, 0, "f7"); Eq(t, 2, "t7"); // floor(2.1)
        NpcDamageCuts.NewRange(7, 3, 1, out f, out t); Eq(t - f, 0, "down");
        Console.WriteLine(fail == 0 ? "Bots2Checks OK" : "Bots2Checks FAILED");
        return fail;
    }
}
