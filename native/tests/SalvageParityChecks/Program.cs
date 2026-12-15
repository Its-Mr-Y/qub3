using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class P
{
    static int fails;
    static void Eq(bool ok, string name) { Console.WriteLine((ok ? "ok   " : "FAIL ") + name); if (!ok) fails++; }
    static NativeSalvage Setup(out NativeHackPuzzle pz)
    {
        var s = new NativeSalvage();
        s.Begin(1, 1, 5, "me", JArray.Parse("[[7,0,0,0,3,\"other\",0]]"));
        pz = NativeHackPuzzle.Generate(1234, false, 1, 2);
        s.RequestedHack(7);
        bool ok = s.Start(JObject.Parse("{\"mid\":5,\"sp\":0,\"id\":7,\"seed\":1234,\"cont\":false,\"lvl\":1,\"time\":" + pz.Time.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"stacks\":[[\"scrap\",2],[\"ore\",1]]}"), 1, 1, 5, 0, 7, 0);
        Eq(ok && s.OpenedRevision == 1, "start opens + OpenedRevision");
        return s;
    }
    static int Main()
    {
        NativeSalvage.NameOf = k => k == "scrap" ? "Scrap Metal" : null;
        var s = Setup(out _);
        Eq(s.Result(JObject.Parse("{\"mid\":5,\"sp\":0,\"ok\":true,\"got\":{\"scrap\":2,\"ore\":1},\"nodes\":2,\"of\":2,\"full\":true,\"xp\":12,\"sxp\":1,\"lvl\":3}"), 1, 1, 5, 0), "accept ok");
        Eq(s.LastResult == NativeSalvage.ResultKind.Complete && s.ResultTitle == "Hack complete", "complete title");
        Eq(s.ResultDetail == "Extracted 2 Scrap Metal, 1 ore · cargo hold full · +12 Hacking XP · Hacking level 3!", "complete detail uses names: " + s.ResultDetail);
        Eq(s.ResultCargoFull && s.ResultRevision == 1, "cargo full flag + revision");
        s = Setup(out _);
        s.Result(JObject.Parse("{\"mid\":5,\"sp\":0,\"ok\":false,\"late\":true,\"lost\":{\"scrap\":2},\"xp\":1,\"lvl\":0}"), 1, 1, 5, 0);
        Eq(s.LastResult == NativeSalvage.ResultKind.Failed && s.ResultDetail == "Out of time. 2 Scrap Metal burned up · +1 Hacking XP", "failed detail: " + s.ResultDetail);
        s = Setup(out _);
        s.Result(JObject.Parse("{\"mid\":5,\"sp\":0,\"stop\":\"hit\"}"), 1, 1, 5, 0);
        Eq(s.LastResult == NativeSalvage.ResultKind.Interrupted && s.ResultDetail == "You took a hit. Nothing was lost.", "hit stop");
        s = Setup(out _);
        long r = s.ResultRevision;
        s.Result(JObject.Parse("{\"mid\":5,\"sp\":0,\"stop\":\"abort\"}"), 1, 1, 5, 0);
        Eq(s.ResultRevision == r, "abort shows nothing");
        s = Setup(out _);
        s.Result(JObject.Parse("{\"mid\":5,\"sp\":0,\"stop\":\"moved\"}"), 1, 1, 5, 0);
        Eq(s.ResultTitle == "Hack dropped" && s.ResultDetail == "You drifted out of range.", "moved stop");
        Console.WriteLine(fails == 0 ? "PASS" : "FAILED " + fails);
        return fails;
    }
}
