using System;
using Qub3.Native;

static class P
{
    static int fails;
    static void Eq(object a, object b, string n) { if (!Equals(a, b)) { fails++; Console.WriteLine("FAIL " + n + ": " + a + " != " + b); } }
    static int Main()
    {
        Eq(SectorNotices.Presence("rim"), "Risking it all in Black Rim", "presence");
        Eq(SectorNotices.LeaveLabel("rim"), "Log off in Black Rim (your ship stays in space for 60 s)", "leave rim");
        Eq(SectorNotices.LeaveLabel("haven"), "Leave Haven (your cargo is kept)", "leave haven");
        Eq(SectorNotices.IsPvp("rim") && !SectorNotices.IsPvp("drift"), true, "pvp");
        var t = new SectorNotices.UnderFireTracker();
        Eq(t.Observe("drift", true, true, 200), false, "first");
        Eq(t.Observe("drift", true, true, 199.5), false, "within 1");
        Eq(t.Observe("drift", true, true, 150), true, "drop");
        Eq(t.Observe("drift", false, true, 100), false, "not tool");
        Eq(t.Observe("haven", true, true, 10), false, "haven");
        Console.WriteLine(fails == 0 ? "RimParityChecks OK" : "RimParityChecks FAILED");
        return fails;
    }
}
