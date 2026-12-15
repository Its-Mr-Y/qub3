using System;
using Qub3.Native;
static class Checks
{
    static int fails;
    static void Eq(double a, double b, string n) { if (Math.Abs(a - b) > 1e-9) { Console.WriteLine("FAIL " + n + " " + a + " != " + b); fails++; } }
    static int Main()
    {
        var p = new[] { new V3(0, 0, 0), new V3(3, 0, 0), new V3(3, 4, 0) };
        Eq(PeachTrailPath.Length(p), 7, "length");
        Eq(PeachTrailPath.PointAt(p, -1).X, 0, "before start");
        Eq(PeachTrailPath.PointAt(p, 1.5).X, 1.5, "first seg");
        var q = PeachTrailPath.PointAt(p, 5);
        Eq(q.X, 3, "corner x"); Eq(q.Y, 2, "second seg y");
        Eq(PeachTrailPath.PointAt(p, 99).Y, 4, "clamped end");
        Console.WriteLine(fails == 0 ? "OK" : "FAILED"); return fails;
    }
}
