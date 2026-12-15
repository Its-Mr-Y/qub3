using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
static class OriginalWorldChecks
{
    static int count;
    static void Check(bool condition, string reason)
    { if (!condition) throw new Exception("FAIL " + reason); Console.WriteLine("PASS " + reason); count++; }
    static void Throws(Action action, string reason)
    {
        try { action(); }
        catch (InvalidOperationException) { Check(true, reason); return; }
        throw new Exception("FAIL " + reason);
    }
    static World Parse(JArray frames, bool tutorial = false, int limit = int.MaxValue, int? expectedMid = null)
    {
        var world = new World { StrictSector = true, AllowTutorial = tutorial };
        world.BeginSectorEpoch(7, expectedMid ?? (int)frames[0]["mid"]);
        for (int i = 0; i < frames.Count && i < limit; i++) world.Read((JObject)frames[i]);
        return world;
    }
    static void Main(string[] args)
    {
        var original = JObject.Parse(File.ReadAllText(args[0]));
        var hub = (JArray)original["hub"]; var lesson = (JArray)original["tut"];
        var actual = Parse(hub);
        Check(actual.Ready && actual.StrictSector && !actual.AllowTutorial && actual.Sector == "hub", "original-node-hub-strict-published");
        Check(actual.Mid == 41 && actual.Edits.MatchId == 41 && actual.Edits.WorldEpoch == 7
            && actual.Edits.Ready && actual.Edits.IsValid, "original-node-hub-current-edits-epoch-mid");
        Check(actual.Bodies.Count == 37 && actual.DeclaredBodyCount == actual.Bodies.Count
            && actual.DownloadVoxelIntegersExpected == actual.DownloadVoxelIntegersReceived,
            "original-node-hub-declared-bodies-and-voxels-fully-received");
        Check(actual.Edits.FieldCount == 0, "original-node-hub-has-zero-asteroid-fields-even-with-hulks");
        Check(actual.Bodies.Count > 0 && actual.Bodies.Any(b => b.SourceKind == "hulk"),
            "original-node-hub-two-real-hulks-not-empty-fixture");
        var partial = Parse(hub, limit: hub.Count - 1);
        Check(!partial.Ready && !partial.Edits.Ready, "partial-original-hub-never-publishes");
        var tut = Parse(lesson, tutorial: true);
        Check(tut.Ready && tut.StrictSector && tut.AllowTutorial && tut.Bodies.Count == 0
            && tut.DeclaredBodyCount == 0 && tut.Edits.FieldCount == 0 && tut.Edits.Ready,
            "original-node-tutorial-strict-empty-arena-publishes-with-zero-fields");
        var wrongMid = (JArray)hub.DeepClone(); wrongMid[0]["mid"] = 999;
        Throws(() => Parse(wrongMid, expectedMid:41), "wrong-mid-world-begin-refused");
        var wrongCount = (JArray)hub.DeepClone(); wrongCount[0]["bodyCount"] = 38;
        Throws(() => Parse(wrongCount), "wrong-declared-body-count-refused");
        var wrongSector = (JArray)lesson.DeepClone(); wrongSector[0]["sector"] = "hub";
        Throws(() => Parse(wrongSector, tutorial: true), "lesson-with-fake-hub-sector-refused");
        Console.WriteLine("original strict Hub/tutorial world " + count + " PASS");
    }
}
