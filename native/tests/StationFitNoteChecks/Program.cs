using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

// Focused check for V3 fit/livery confirmation Notes. Build and run with the WSL dotnet 8 host.
internal static class Program
{
    static int failures;

    static void Check(bool ok, string name)
    {
        if (ok) Console.WriteLine("PASS " + name);
        else { failures++; Console.WriteLine("FAIL " + name); }
    }

    static JObject Prof(long seq, string fitJson)
    {
        var o = JObject.Parse("{cargo:{},vault:{},credits:10,tradeSeq:" + seq + ",skills:{},mounts:{},project:{},lo:{hull:'fighter'}}");
        if (fitJson != null) o["fit"] = JObject.Parse(fitJson);
        return o;
    }

    static Station Signed()
    {
        var s = new Station();
        s.Accept(new JObject { ["t"] = "welcome", ["prof"] = Prof(0, null), ["acct"] = new JObject(), ["liveryCatalog"] = new JArray() });
        return s;
    }

    static void Prof(Station s, long seq, string fitJson) =>
        s.Accept(new JObject { ["t"] = "prof", ["prof"] = Prof(seq, fitJson) });

    static void Main()
    {
        var s = Signed();
        Prof(s, 1, "{tool:'mlaser2'}");
        Check(s.Note == "", "first profile after sign-in shows no note");

        Prof(s, 2, "{tool:'rig1'}");
        Check(s.Note == "Equipped Fishing Rig Mk I. Previous equipment returned to your vault.", "swap shows equipped line with return line");

        Prof(s, 3, "{tool:'unknown-id'}");
        Check(s.Note == "Equipped new item. Previous equipment returned to your vault.", "unknown catalog id falls back without throwing");

        Prof(s, 4, "{}");
        Check(s.Note == "Equipment returned to your vault.", "emptied slot shows returned line");

        Prof(s, 5, "{}");
        Check(s.Note == "Equipment returned to your vault.", "unchanged fit keeps previous note");

        var t = Signed();
        Prof(t, 1, "{gun1:42}");
        Prof(t, 2, "{gun1:null}");
        Check(t.Note == "", "non-string ids are ignored without throwing");

        var l = Signed();
        l.Accept(new JObject { ["t"] = "liveryEquipped", ["id"] = "hull-red" });
        Check(l.Note == "Livery equipped across your fleet.", "livery equip line");
        l.Accept(new JObject { ["t"] = "liveryEquipped", ["id"] = null });
        Check(l.Note == "Saved hull finish restored.", "livery restore line");

        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILURE(S)");
        Environment.Exit(failures == 0 ? 0 : 1);
    }
}
