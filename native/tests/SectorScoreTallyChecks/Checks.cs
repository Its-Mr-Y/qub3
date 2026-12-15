using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static int count;
    static void Check(bool ok, string name) { count++; if (!ok) throw new Exception(name); }

    static void Main()
    {
        // Full live-shaped row (server.js sendSnap): kills 16, assists 17, deaths 18, caps 20, carry 21.
        var full = JArray.Parse("[7,1,2,3,0,0,0,1,0,0,0,100,50,1,0,0,4,2,3,0,1,0]");
        var t = SectorScoreTally.Read(full);
        Check(t.Kills == 4 && t.Assists == 2 && t.Deaths == 3 && t.Captures == 1, "full row indices");

        // Short rows (before index 16) must not throw and read zero.
        var short12 = JArray.Parse("[7,1,2,3,0,0,0,1,0,0,0,100]");
        var s = SectorScoreTally.Read(short12);
        Check(s.Kills == 0 && s.Assists == 0 && s.Deaths == 0 && s.Captures == 0, "short row zero");
        Check(SectorScoreTally.Read(new JArray()).Kills == 0, "empty row zero");
        Check(SectorScoreTally.Read(null).Deaths == 0, "null row zero");

        // Row with kills but no caps slot (length 19): caps reads zero, kills still parsed.
        var mid = JArray.Parse("[7,1,2,3,0,0,0,1,0,0,0,100,50,1,0,0,5,1,2,9]");
        var m = SectorScoreTally.Read(mid);
        Check(m.Kills == 5 && m.Assists == 1 && m.Deaths == 2 && m.Captures == 0, "partial row");

        // Non-numeric, null, negative and fractional values.
        var bad = JArray.Parse("[7,1,2,3,0,0,0,1,0,0,0,100,50,1,0,0,\"x\",null,-3,0,2.9]");
        var b = SectorScoreTally.Read(bad);
        Check(b.Kills == 0 && b.Assists == 0 && b.Deaths == 0 && b.Captures == 2, "tolerant values");

        Console.WriteLine("PASS " + count + " sector score tally checks");
    }
}
