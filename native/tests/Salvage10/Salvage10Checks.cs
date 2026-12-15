// Installed actual all-Core comparison against freshly executed original JS.
// A puzzle preview never awards salvage; only Node hkr/cg may report outcomes.
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Salvage10Checks
{
    static int checks;
    static void Eq(bool ok, string label)
    {
        checks++;
        if (!ok) throw new InvalidOperationException("Salvage10: " + label);
    }
    static int[] Ints(JToken t) => ((JArray)t).Select(x => (int)x).ToArray();
    static void Compare(int[] actual, JToken expected, string label) => Eq(actual.SequenceEqual(Ints(expected)), label);
    static JArray Events(JArray e) { var list = new JArray(); list.Add(e); return list; }
    static JArray Row(int id, V3 p, int n, string owner, bool cont) =>
        new JArray(id, p.X, p.Y, p.Z, n, owner, cont ? 1 : 0);

    static void OriginalPuzzle(JObject oracle)
    {
        var cases = (JArray)oracle["cases"];
        Eq(cases.Count == 144 && ((string)oracle["source"]).Contains("shared.js"), "original JS source case count");
        foreach (JObject c in cases)
        {
            var p = NativeHackPuzzle.Generate((int)c["seed"], (bool)c["cont"], (int)c["lvl"], (int)c["stacks"]);
            var src = c["pz"];
            string key = c["seed"] + "/" + c["cont"] + "/" + c["lvl"] + "/" + c["stacks"];
            Eq(p != null && p.Width == (int)src["w"] && p.Height == (int)src["h"]
                && p.Source == (int)src["src"] && p.Time == (double)src["time"], "geometry/time " + key);
            Compare(p.Mask, src["m"], "source tree masks " + key);
            Compare(p.Rotation, src["rot"], "source scramble " + key);
            Compare(p.Nodes, src["nodes"], "node placement " + key);
            for (int i = 0; i < (int)c["stacks"]; i++)
                Eq(i % p.Nodes.Length == (int)c["nodeOf"][i], "source stack-to-node " + key);
            foreach (JObject view in (JArray)c["views"])
            {
                int[] clicks = Ints(view["clicks"]);
                Compare(p.Powered(clicks, out var seen), view["powered"], "original powered nodes " + key);
                Eq(seen.SequenceEqual(((JArray)view["seen"]).Select(v => (bool)v)), "original seen tiles " + key);
                for (int i = 0; i < clicks.Length; i++)
                    Eq(NativeHackPuzzle.Rotate(p.Mask[i], p.Rotation[i] + clicks[i])
                        == (int)view["effective"][i], "source rendered rotation " + key + " tile " + i);
            }
        }
        Eq(NativeHackPuzzle.Generate(-1, false, 1, 1) == null
            && NativeHackPuzzle.Generate(1, false, 61, 1) == null
            && NativeHackPuzzle.Generate(1, true, 1, 0) == null, "malformed seeded puzzles withheld");
    }

    static void BrowserTarget(JObject oracle)
    {
        var model = new NativeSalvage();
        model.Begin(3, 4, 5, "mine", new JArray(Row(3, new V3(30, 0, 0), 7, "", false),
            Row(4, new V3(10, 0, 0), 3, "mine", false), Row(5, new V3(65, 0, 0), 1, "", true)));
        foreach (JObject b in (JArray)oracle["browser"])
        {
            double x = (double)b["row"]["x"];
            var target = (bool?)b["row"]["dead"] == true ? null : model.Target(new V3(x, 0, 0), 3, 4, 5);
            JObject expectedTarget = b["target"] as JObject;
            Eq(target?.Id == (int?)expectedTarget?["id"], "executed browser nearest including own vs other at " + x);
            if (target != null)
                Eq(Math.Abs((target.Position - new V3(x, 0, 0)).Length - (double)expectedTarget["d"]) < 1e-9,
                    "browser distance " + x);
            var action = ((JArray)b["action"]).FirstOrDefault();
            if ((int?)b["row"]["offer"] == 22 || (int?)b["row"]["pocket"] == 23)
                Eq((string)action["t"] == ((int?)b["row"]["offer"] == 22 ? "fishTag" : "fishMark")
                    && (string)action["t"] != "hack", "original Peachskip action before hack");
            if (target != null && !target.Own && (target.Position - new V3(x, 0, 0)).Length <= 45)
                Eq((string)action["t"] == "hack" && (int)action["id"] == target.Id,
                    "source hack request for nearest eligible target");
            if (target != null && target.Own && (int?)b["row"]["offer"] == null
                && (int?)b["row"]["pocket"] == null)
                Eq(((string)action["text"]).Contains("own wreck"), "source own wreck never hacked");
        }
        Eq(model.Target(new V3(), 4, 4, 5) == null && model.Target(new V3(), 3, 5, 5) == null
            && model.Target(new V3(), 3, 4, 6) == null, "stale generation/world/MID refused");
        Eq(!model.Event(new JArray("wk", 99, 0, 0, 0, 1, "", 0), 4, 4, 5)
            && !model.Event(new JArray("wr", 3), 3, 5, 5), "stale wreck events refused");
        foreach (JArray wrong in new[] { new JArray("wk", "3", 1, 2, 3, 2, "", 0),
            new JArray("wk", 13, 0, 0, 0, 2, "", 2), new JArray("wk", 13, 0, 0, 0, 2, ""),
            new JArray("wr", "3"), new JArray("wk", 13, double.NaN, 0, 0, 2, "", 0) })
            Eq(!model.Event(wrong, 3, 4, 5), "malformed wreck event withheld " + wrong);
        Eq(model.Event(new JArray("wk", 3, 999, 999, 999, 2, "mine", 1), 3, 4, 5)
            && model.Target(new V3(30, 0, 0), 3, 4, 5)?.Id == 3,
            "source wreckAdd preserves original position on same-id update");
        Eq(model.Event(new JArray("wr", 3), 3, 4, 5), "accepted wreck removal");
        model.Begin(3, 6, 7, "mine", null);
        Eq(model.Target(new V3(), 3, 4, 5) == null && !model.Wrecks.Any(), "new world clears old wrecks");
        model.Begin(3, 8, 9, "mine", new JArray(Row(3, new V3(), 1, "", false)));
        for (int i = 0; i < 1024; i++)
            Eq(model.QueueLoadingEvent(new JArray("wr", 3), 3, 8, 9),
                "bounded world loading queue accepts original event " + i);
        Eq(!model.QueueLoadingEvent(new JArray("wr", 3), 3, 8, 9)
            && !model.HasCurrentScope(3, 8, 9) && !model.Wrecks.Any(),
            "queue overflow fails closed instead of displaying a stale partial wreck set");
    }

    static void ActualGame(string recordedPath, string stationPath)
    {
        var trace = (JArray)JObject.Parse(File.ReadAllText(recordedPath))["trace"];
        JObject Message(string t) => (JObject)trace.First(r => (string)r["direction"] == "server"
            && (string)r["message"]?["t"] == t)["message"].DeepClone();
        var frames = (JArray)JObject.Parse(File.ReadAllText(stationPath))["frames"];
        JObject welcome = (JObject)frames.First(r => (string)r["message"]?["t"] == "welcome")["message"].DeepClone();
        welcome["protocol"] = JObject.Parse("{\"name\":\"qub3-native\",\"major\":1,\"minor\":10,\"features\":[\"hub-flight\",\"account-cookie\",\"world-chunks\",\"ack-replay\",\"hub-docking\",\"hub-services\",\"sector-travel\",\"combat-fire\",\"skill-requests\",\"fishing-intent\",\"mining-intent\",\"sector-social\",\"competitive-match\",\"salvage-intent\"]}");
        welcome["protocol"]["catalogHash"] = VerifiedFitCatalog.Hash;
        welcome["chatDisabled"] = false;
        Eq(Session.SalvageWelcome(welcome), "exact10 welcome authorized");
        foreach (var minor in new[] { 7, 8, 9, 12 })
        {
            var wrong = (JObject)welcome.DeepClone(); wrong["protocol"]["minor"] = minor;
            Eq(!Session.SalvageWelcome(wrong), "non-salvage/downgraded welcome rejects " + minor);
        }
        var denied = (JObject)welcome.DeepClone(); var features = (JArray)denied["protocol"]["features"];
        features.Remove(features.First(x => (string)x == "salvage-intent"));
        Eq(!Session.SalvageWelcome(denied), "missing salvage capability rejects");
        using (var session = new Session("http://127.0.0.1:19202", 10))
        {
            session.Generation = 1; session.Connected = true;
            var game = new Game(session, VerifiedFitCatalog.Hash);
            session.Incoming.Enqueue(new InboundFrame(1, welcome)); game.Pump(1);
            Eq(game.SalvageSupported && game.MiningSupported && !game.SalvageScopeCurrent(),
                "actual Game accepts exact scoped capability but requires match/ACK");
            JObject match = Message("match");
            int you = (int)match["you"];
            match["ships"] = new JArray(((JArray)match["ships"]).First(x => (int)x["id"] == you).DeepClone());
            var own = (JObject)match["ships"][0];
            var origin = new V3((double)own["p"][0], (double)own["p"][1], (double)own["p"][2]);
            match["mid"] = 77; match["mode"] = match["sector"] = "drift";
            match["nativeFlight"]["hub"] = false; match["nativeFlight"]["free"] = 0;
            match["wrecks"] = new JArray(Row(16, origin + new V3(30, 0, 0), 3, "", false),
                Row(17, origin + new V3(10, 0, 0), 2, (string)welcome["pid"], false));
            game.Accept(match, 1.01);
            Eq(!game.SalvageScopeCurrent() && game.Salvage.Wrecks.Count() == 2
                && game.SalvageTarget() == null, "match seeds accepted wrecks without premature target");
            JObject nw = Message("nw");
            nw["mid"] = 77; nw["mode"] = nw["sector"] = "drift";
            nw["clouds"] = new JArray(); nw["gates"] = new JArray();
            nw["bodyCount"] = 1; nw["voxelIntegers"] = 4;
            game.Accept(nw, 1.02);
            game.Accept(new JObject { ["t"] = "e", ["mid"] = 78,
                ["e"] = Events(new JArray("wr", 17)) }, 1.021);
            game.Accept(new JObject { ["t"] = "e", ["mid"] = 77,
                ["e"] = Events(new JArray("wk", 16, origin.X + 30, origin.Y, origin.Z, 5, "", 0)) }, 1.022);
            Eq(game.Salvage.Wrecks.First(w => w.Id == 16).Items == 3,
                "match wreck stays unchanged until complete accepted world witness");
            game.Accept(new JObject { ["t"] = "nw", ["mid"] = 77,
                ["body"] = new JObject { ["id"] = 0, ["kind"] = "voxels", ["p"] = new JArray(0, 0, 0),
                    ["r"] = 2, ["sourceKind"] = "asteroid", ["sourceId"] = 0,
                    ["tint"] = 0, ["voxelIntegers"] = 4 } }, 1.025);
            game.Accept(new JObject { ["t"] = "nw", ["mid"] = 77,
                ["id"] = 0, ["offset"] = 0, ["vox"] = new JArray(0, 0, 0, 0) }, 1.027);
            game.Accept(new JObject { ["t"] = "nw", ["mid"] = 77, ["end"] = true }, 1.03);
            Eq(game.World.DeclaredBodyCount == game.World.Bodies.Count
                && game.World.Edits.FieldCount > 0, "real accepted body count and voxel witness");
            Eq(game.Salvage.Wrecks.First(w => w.Id == 16).Items == 5
                && game.Salvage.Wrecks.Any(w => w.Id == 17),
                "queued original wk publishes after witness; stale MID wr never applies");
            Eq(!game.SalvageScopeCurrent(), "published world alone cannot authorize hacks");
            JObject ack = Message("m"); ack["ack"] = 0; ack["sp"] = game.Predictor.Spawn;
            ack["nativeFlight"]["free"] = 0; ack["nativeFlight"]["hub"] = false;
            game.Accept(ack, 1.04);
            Eq(game.SalvageScopeCurrent() && game.SalvageTarget()?.Id == 17,
                "actual Game ACK/own scope chooses nearest own wreck");
            var currentWorld = game.World;
            var actualBody = currentWorld.Bodies[0];
            bool countMutationDenied = false;
            try { ((System.Collections.Generic.IList<Body>)currentWorld.Bodies).RemoveAt(0); }
            catch (NotSupportedException) { countMutationDenied = true; }
            Eq(countMutationDenied && currentWorld.Bodies.Count == 1,
                "accepted body count cannot be detached via public world alias");
            var originalId = actualBody.Id;
            actualBody.Id = -1;
            Eq(!game.SalvageScopeCurrent() && game.SalvageTarget() == null,
                "changed accepted body identity cannot authorize hack");
            actualBody.Id = originalId;
            game.Predictor.World = new World();
            Eq(!game.SalvageScopeCurrent() && !game.TryHackWreck(),
                "detached prediction world cannot authorize hack");
            game.Predictor.World = currentWorld;
            Eq(game.SalvageScopeCurrent(), "restored accepted world required before requests");
            Eq(!game.TryHackWreck() && game.Salvage.RequestedId == -1,
                "own wreck shows scoop hint but never requests hack");
            var wrongEvent = new JObject { ["t"] = "e", ["mid"] = 78,
                ["e"] = Events(new JArray("wr", 17)) };
            game.Accept(wrongEvent, 1.05);
            Eq(game.SalvageTarget()?.Id == 17, "stale MID wreck removal withheld in actual Game.Accept");
            wrongEvent.Remove("mid"); game.Accept(wrongEvent, 1.06);
            Eq(game.SalvageTarget()?.Id == 17, "unscoped native wreck event withheld");
            wrongEvent["mid"] = 77; game.Accept(wrongEvent, 1.07);
            Eq(game.SalvageTarget()?.Id == 16, "accepted original wr changes nearest target");
            Eq(game.TryHackWreck() && game.Salvage.RequestedId == 16
                && game.Salvage.Active == null, "request alone grants no hack session or cargo");
            int sp = game.Predictor.Spawn;
            var hk = new JObject { ["t"] = "hk", ["mid"] = 77, ["sp"] = sp,
                ["id"] = 16, ["seed"] = 42, ["cont"] = false, ["lvl"] = 1,
                ["stacks"] = Events(new JArray("scrap", 3)), ["time"] = 55.25 };
            var wrongHk = (JObject)hk.DeepClone(); wrongHk["sp"] = sp + 1; game.Accept(wrongHk, 1.08);
            Eq(game.Salvage.Active == null, "stale spawn puzzle withheld");
            Eq(!game.Salvage.Start(wrongHk, game.Generation, game.WorldEpoch, game.MatchMid,
                game.Predictor.Spawn, game.Salvage.RequestedId, 1.08) && game.Salvage.Active == null,
                "stale spawn puzzle withheld in model even without outer Game guard");
            wrongHk = (JObject)hk.DeepClone(); wrongHk["time"] = 55.251; game.Accept(wrongHk, 1.08);
            Eq(game.Salvage.Active == null, "malformed source time withheld");
            game.Accept(hk, 1.09);
            Eq(game.Salvage.Active != null && game.Salvage.Active.Puzzle.Width == 5
                && !game.Salvage.Active.Sent, "accepted seeded hk opens original puzzle");
            Eq(game.SubmitHack() && game.Salvage.Active.Sent && !game.SubmitHack(),
                "one scoped answer sent; duplicate denied; no client outcome");
            var hkr = new JObject { ["t"] = "hkr", ["mid"] = 77, ["sp"] = sp,
                ["ok"] = true, ["got"] = new JObject { ["scrap"] = 2 }, ["xp"] = 9,
                ["nodes"] = 1, ["of"] = 1, ["full"] = false, ["sxp"] = 0, ["lvl"] = 0 };
            var wrongResult = (JObject)hkr.DeepClone(); wrongResult["mid"] = 78;
            game.Accept(wrongResult, 1.10);
            Eq(game.Salvage.Active != null && game.Salvage.Feedback == null,
                "stale MID outcome withheld; never infer receipt from sent clicks");
            Eq(!game.Salvage.Result(wrongResult, game.Generation, game.WorldEpoch,
                game.MatchMid, game.Predictor.Spawn) && game.Salvage.Active != null,
                "stale MID outcome withheld by model even without outer Game guard");
            wrongResult = (JObject)hkr.DeepClone(); wrongResult["got"] = new JObject { ["scrap"] = "2" };
            game.Accept(wrongResult, 1.11);
            Eq(game.Salvage.Active != null && game.Salvage.Feedback == null,
                "malformed result withheld from display");
            JToken cargoBeforeResult = game.Station.Profile?["cargo"]?.DeepClone();
            game.Accept(hkr, 1.12);
            Eq(JToken.DeepEquals(cargoBeforeResult, game.Station.Profile?["cargo"]),
                "accepted hack receipt itself never grants cargo without Node cg");
            Eq(game.Salvage.Active == null && game.Salvage.Feedback.Contains("2 scrap"),
                "only scoped Node hkr reveals success receipt; never mutates Station cargo");
            game.Accept(hkr, 1.13);
            Eq(game.Salvage.Active == null, "duplicate hkr never resurrects result");
            game.Accept(new JObject { ["t"] = "e", ["mid"] = 77,
                ["e"] = Events(new JArray("wk", 16, origin.X + 30, origin.Y, origin.Z, 1, "", 0)) }, 1.14);
            Eq(game.Salvage.Wrecks.First().Items == 1, "accepted wk updates loot count, not local award");
            Eq(game.TryHackWreck(), "same authoritative wk allows another source attempt");
            hk["seed"] = 43; game.Accept(hk, 1.15);
            Eq(game.Salvage.Active != null, "another genuine scoped challenge accepted");
            var fail = new JObject { ["t"] = "hkr", ["mid"] = 77, ["sp"] = sp,
                ["ok"] = false, ["lost"] = new JObject { ["scrap"] = 1 },
                ["late"] = false, ["xp"] = 3, ["lvl"] = 0 };
            game.Accept(fail, 1.16);
            Eq(game.Salvage.Active == null && game.Salvage.Feedback.Contains("burned up")
                && JToken.DeepEquals(cargoBeforeResult, game.Station.Profile?["cargo"]),
                "Node failure reports original burned-up text, no local inventory penalty");
            Eq(game.TryHackWreck(), "scoped retry after source failure");
            hk["seed"] = 44; game.Accept(hk, 1.17);
            game.Accept(new JObject { ["t"] = "hkr", ["mid"] = 77, ["sp"] = sp,
                ["stop"] = "hit" }, 1.18);
            Eq(game.Salvage.Active == null && game.Salvage.Feedback.Contains("nothing lost"),
                "source hit interrupts modal with receipt, no guessed loss");
            Eq(game.TryHackWreck(), "scoped retry after source interruption");
            hk["seed"] = 45; game.Accept(hk, 1.19);
            Eq(game.AbortHack() && game.Salvage.Active == null, "local abort sends only scoped Node hackx");
            game.Accept(new JObject { ["t"] = "hkr", ["mid"] = 77, ["sp"] = sp,
                ["stop"] = "abort" }, 1.20);
            Eq(game.Salvage.Active == null, "late Node abort receipt cannot resurrect local hack state");
            game.Accept(new JObject { ["t"] = "match", ["mode"] = "hub", ["sector"] = "hub", ["mid"] = 78,
                ["you"] = you, ["nativeFlight"] = match["nativeFlight"].DeepClone(),
                ["ships"] = match["ships"].DeepClone(), ["gates"] = new JArray(), ["mined"] = new JArray() }, 1.15);
            Eq(!game.SalvageScopeCurrent() && !game.Salvage.Wrecks.Any()
                && game.Salvage.Feedback == null, "new match invalidates old wrecks/receipts");
        }
    }
    static int Main(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("original oracle, recorded session, recorded Station");
        JObject oracle = JObject.Parse(File.ReadAllText(args[0]));
        OriginalPuzzle(oracle);
        BrowserTarget(oracle);
        ActualGame(args[1], args[2]);
        Console.WriteLine("Salvage10 installed all-Core / executed original JS: " + checks + " assertions PASS");
        return 0;
    }
}
