using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static int fails;
    static void Eq(object a, object b, string n) { if (!Equals(a, b)) { fails++; Console.WriteLine("FAIL " + n + ": " + a + " != " + b); } }
    static int Main()
    {
        Eq(HudWorldMarks.WreckVisible(599.9), true, "wreck in range");
        Eq(HudWorldMarks.WreckVisible(600), false, "wreck at 600");
        Eq(HudWorldMarks.WreckLabel(1, 123.4), "Wreck · 1 item · 123 m", "label singular");
        Eq(HudWorldMarks.WreckLabel(3, 50), "Wreck · 3 items · 50 m", "label plural");
        Eq(HudWorldMarks.OverhangVisible(true, 6, 6, true, false, false, 121), true, "overhang shown");
        Eq(HudWorldMarks.OverhangVisible(true, 5, 6, true, false, false, 500), false, "level gate");
        Eq(HudWorldMarks.OverhangVisible(true, 6, 6, true, false, false, 120), false, "within 120");
        Eq(HudWorldMarks.OverhangVisible(false, 6, 6, true, false, false, 500), false, "no rig");
        Eq(HudWorldMarks.OverhangVisible(true, 6, 6, true, true, false, 500), false, "fishing");
        var match = JObject.Parse("{\"ships\":[],\"peachSites\":[{\"rock\":4,\"support\":9,\"puff\":[1,2,3],\"aim\":[0,0,0]},{\"rock\":-1}]}");
        var f = new NativeFishingState();
        f.Begin(match, new Dictionary<int, RemoteShip>());
        Eq(f.PeachSites.Count, 1, "sites parsed (bad row skipped)");
        Eq(f.PeachSites[0].Rock, 4, "rock"); Eq(f.PeachSites[0].Puff.Y, 2.0, "puff");
        f.Reset(); Eq(f.PeachSites.Count, 0, "reset clears");
        Console.WriteLine(fails == 0 ? "PASS" : "FAILED " + fails);
        return fails;
    }
}
