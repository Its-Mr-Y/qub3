using System;
using Qub3.Native;

static class P
{
    static int fails;
    static void Eq(object a, object b, string n) { if (!Equals(a, b)) { fails++; Console.WriteLine("FAIL " + n + ": " + a + " != " + b); } }
    static int Main()
    {
        Eq(SectorNotices.Presence("rim"), "Exploring Black Rim", "presence");
        Eq(SectorNotices.LeaveLabel("rim"), "Leave Black Rim (your cargo is kept)", "leave rim");
        Eq(SectorNotices.LeaveLabel("quarry"), "Leave Haven (your cargo is kept)", "leave haven");
        Eq(SectorNotices.LeaveLabel("haven"), "Leave Solara Belt (your cargo is kept)", "leave solara");
        Eq(SectorNotices.HudTag("rim"), "LV 50–60 · PVE · CARGO KEPT", "rim PvE cargo rules");
        Eq(SectorNotices.IsSafe("rim"), false, "rim has hostile NPCs");
        Eq(SectorNotices.IsPvp("rim"), false, "rim is PvE");
        Eq(SectorNotices.IsPvp("drift"), false, "drift is PvE");
        Eq(SectorNotices.IsPvp("crucible"), true, "crucible is PvP");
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
