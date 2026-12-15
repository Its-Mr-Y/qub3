using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.Proposed.MiningAdapter;

static class MiningChecks
{
    static int checks;
    static void Check(bool ok, string why) { checks++; if (!ok) throw new Exception(why); }
    static JObject Inventory(string type, JToken skills = null) => new JObject {
        ["t"] = type, ["cargo"] = new JObject(), ["vault"] = new JObject(),
        ["credits"] = 0, ["tradeSeq"] = 0, ["skills"] = skills
    };
    static int Main()
    {
        using (var session = new Session("http://127.0.0.1:18720"))
        {
            var g = new Game(session);
            Check(!g.TryMiningXP(out _), "missing is unknown");
            var initial = Inventory("welcome", new JObject { ["mining"] = 0 });
            g.Station.Accept(new JObject { ["t"] = "welcome", ["prof"] = initial });
            Check(g.TryMiningXP(out var xp) && xp == 0, "accepted zero is known zero");
            g.Station.Accept(Inventory("cg", new JObject { ["mining"] = 1.5 }));
            Check(g.TryMiningXP(out xp) && xp == 1.5, "source ferrite fractional XP preserved");
            var delta = Inventory("cg", new JObject { ["mining"] = 273742 });
            int rev = g.Station.Revision;
            g.Station.Accept(delta);
            Check(g.Station.Revision > rev && g.TryMiningXP(out xp) && xp == 273742,
                "server cg changes level metadata and invalidates adapter capture");
            g.Station.Accept(Inventory("cg", new JObject()));
            Check(!g.TryMiningXP(out _), "missing mining key is not inferred zero");
            g.Station.Accept(Inventory("cg", new JValue("invalid")));
            Check(!g.TryMiningXP(out _), "malformed skills object is unavailable");
            g.Station.Accept(Inventory("cg", new JObject { ["mining"] = double.NaN }));
            Check(!g.TryMiningXP(out _), "nonfinite XP unavailable");
            g.Station.Accept(Inventory("cg", new JObject { ["mining"] = -1 }));
            Check(!g.TryMiningXP(out _), "negative XP unavailable");
            g.Station.Accept(Inventory("cg", new JObject { ["mining"] = 9007199254740992L }));
            Check(!g.TryMiningXP(out _), "unsafe integer unavailable");
            g.Station.Reset();
            Check(!g.TryMiningXP(out _), "generation reset clears XP");
        }
        using (var session = new Session("http://127.0.0.1:18720", 7))
            Check(session.RequestedMinor == 7, "explicit mining7");
        foreach (int version in new[] { 8, 9, 10, 11, 12 })
            using (var joined = new Session("http://127.0.0.1:18720", version))
                Check(joined.RequestedMinor == version, "composed host retains mining7 for later versions");
        foreach (int invalid in new[] { -1, 0, 1, 13, 99 })
        {
            bool refused = false;
            try { using (var session = new Session("http://127.0.0.1:18720", invalid)) { } }
            catch (ArgumentOutOfRangeException) { refused = true; }
            Check(refused, "unsupported minor cannot be requested");
        }
        var miningWelcome = JObject.Parse(@"{""protocol"":{""name"":""qub3-native"",""major"":1,""minor"":7,""features"":[""sector-travel"",""combat-fire"",""skill-requests"",""fishing-intent"",""mining-intent""]}}");
        Check(Session.MiningWelcome(miningWelcome), "strict 1.7 capabilities");
        foreach (string feature in new[] { "sector-travel", "combat-fire", "skill-requests", "fishing-intent", "mining-intent" })
        {
            var downgraded = (JObject)miningWelcome.DeepClone();
            var features = (JArray)downgraded["protocol"]["features"];
            for (int i = features.Count - 1; i >= 0; i--)
                if ((string)features[i] == feature) features.RemoveAt(i);
            Check(!Session.MiningWelcome(downgraded), "missing " + feature + " rejects 7");
        }
        foreach (int wrong in new[] { 5, 6, 8 })
        {
            var mismatched = (JObject)miningWelcome.DeepClone();
            mismatched["protocol"]["minor"] = wrong;
            Check(!Session.MiningWelcome(mismatched), "minor " + wrong + " cannot impersonate 7");
        }
        var malformed = (JObject)miningWelcome.DeepClone();
        malformed["protocol"]["features"] = new JArray(32, 1, 7);
        Check(!Session.MiningWelcome(malformed), "integer features not accepted");
        var w = new World { StrictSector = true };
        w.BeginSectorEpoch(1, 77);
        w.Read(new JObject { ["begin"] = true, ["mid"] = 77, ["mode"] = "haven",
            ["sector"] = "haven", ["bodyCount"] = 1, ["voxelIntegers"] = 4,
            ["bound"] = 3300, ["voxelSize"] = 1.5, ["clouds"] = new JArray(),
            ["gates"] = new JArray(), ["torus"] = new JObject { ["R"] = 81, ["r"] = 13 } });
        w.Read(new JObject { ["mid"] = 77, ["body"] = new JObject { ["id"] = 0,
            ["kind"] = "voxels", ["sourceKind"] = "asteroid", ["sourceId"] = 0,
            ["tint"] = 0, ["p"] = new JArray(0, 0, -15), ["r"] = 1.5,
            ["voxelIntegers"] = 4 } });
        w.Read(new JObject { ["mid"] = 77, ["id"] = 0, ["offset"] = 0,
            ["vox"] = new JArray(0, 0, 0, 0) });
        w.Read(new JObject { ["mid"] = 77, ["end"] = true });
        Check(ProposedMiningWorldBridge.TryCapture(w, out var cap, out var reason), "published world: " + reason);
        Check(cap.TryLiveBounds(0, out var bounds, out reason) && bounds.LiveCellCount == 1,
            "known voxel bounds: " + reason);
        double streamed = w.Bodies[0].Radius;
        Check(w.Mine(0, 0, true), "accepted authoritative voxel removal");
        Check(!cap.IsCurrent, "world capture retires on accepted edit witness");
        Check(w.Bodies[0].Radius == streamed, "mining never mutates collision radius");
        Check(ProposedMiningWorldBridge.TryCapture(w, out var newCapture, out reason),
            "new edit scope recaptured: " + reason);
        Check(newCapture.TryLiveBounds(0, out bounds, out reason) && bounds.LiveCellCount == 0 && bounds.CurrentCenteredRadius == 0,
            "fully removed is known empty: " + reason);
        Check(w.Mine(0, 0, false), "accepted authoritative regrowth");
        Check(!newCapture.IsCurrent && cap != newCapture, "regrowth does not resurrect previous scope");
        Check(w.Bodies[0].Radius == streamed, "regrowth does not change streamed collision radius");
        Console.WriteLine("MiningChecks assertions=" + checks + " actual all-Core; no Unity player acceptance");
        return 0;
    }
}
