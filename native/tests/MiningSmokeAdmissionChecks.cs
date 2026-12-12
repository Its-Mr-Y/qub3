using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class MiningSmokeAdmissionChecks
{
    static int checks;
    static void Check(bool yes, string reason) { checks++; if (!yes) throw new Exception("Mining smoke: " + reason); }
    static JObject Clone(JObject o) => (JObject)o.DeepClone();
    static JObject Message(JArray trace, string kind) => Clone((JObject)trace.OfType<JObject>()
        .First(row => (string)row["direction"] == "server" && (string)row["message"]?["t"] == kind)["message"]);
    static void Scope(Game g, bool admitted, string reason)
    {
        bool taken = MiningSmokeAdmission.TryTake(g, out var scope);
        Check(taken == admitted && (scope == null || scope.IsCurrent), reason);
    }
    static void NewMatch(Game g, JObject original, JObject originalBegin, JObject originalOwn,
        string sector, int mid, bool hasField, double now)
    {
        var m = Clone(original); m["mid"] = mid; m["mode"] = m["sector"] = sector;
        m["ships"] = new JArray(((JArray)m["ships"]).First(s => (int)s["id"] == (int)m["you"]).DeepClone());
        m["nativeFlight"]["free"] = 0; m["nativeFlight"]["hub"] = sector == "hub";
        g.Accept(m, now);
        var begin = Clone(originalBegin); begin["mid"] = mid;
        begin["mode"] = begin["sector"] = sector; begin["clouds"] = new JArray();
        begin["gates"] = new JArray(); begin["bodyCount"] = hasField ? 1 : 0;
        begin["voxelIntegers"] = hasField ? 4 : 0;
        g.Accept(begin, now + .01);
        if (hasField)
        {
            // Only the published world fixture is synthetic; no ore/XP/grant is injected.
            g.Accept(new JObject { ["t"] = "nw", ["mid"] = mid, ["body"] = new JObject {
                ["id"] = 0, ["kind"] = "voxels", ["sourceKind"] = "asteroid", ["sourceId"] = 4,
                ["voxelIntegers"] = 4, ["tint"] = 0, ["p"] = new JArray(100, 0, 0), ["r"] = 2 } }, now+.02);
            g.Accept(new JObject { ["t"] = "nw", ["mid"] = mid, ["id"] = 0, ["offset"] = 0,
                ["vox"] = new JArray(0,0,0,0) }, now+.03);
        }
        g.Accept(new JObject { ["t"] = "nw", ["mid"] = mid, ["end"] = true }, now + .04);
        Scope(g, false, sector + " world ready but owner ACK not received");
        var own = Clone(originalOwn); own["ack"] = 0; own["sp"] = g.Predictor.Spawn;
        own["nativeFlight"]["free"] = 0; own["nativeFlight"]["hub"] = sector == "hub";
        g.Accept(own, now + .05);
    }
    static int Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("Recorded synthetic original match + Station welcome");
        var recorded = JObject.Parse(File.ReadAllText(args[0]));
        var station = JObject.Parse(File.ReadAllText(args[1]));
        Check((bool?)recorded["synthetic"] == true && (bool?)station["synthetic"] == true, "disposable source fixtures only");
        var trace = (JArray)recorded["trace"];
        var match = Message(trace,"match"); var begin = Message(trace,"nw"); var own = Message(trace,"m");
        var welcome = Clone((JObject)((JArray)station["frames"]).First(row => (string)row["message"]?["t"] == "welcome")["message"]);
        welcome["protocol"] = JObject.Parse("{\"name\":\"qub3-native\",\"major\":1,\"minor\":7,\"features\":[\"hub-flight\",\"account-cookie\",\"world-chunks\",\"ack-replay\",\"hub-docking\",\"hub-services\",\"sector-travel\",\"combat-fire\",\"skill-requests\",\"fishing-intent\",\"mining-intent\"]}");
        welcome["protocol"]["catalogHash"] = VerifiedFitCatalog.Hash;
        welcome["prof"]["fit"]["tool"] = JValue.CreateNull();
        using (var session = new Session("http://127.0.0.1:18080", 7))
        {
            session.Generation = 1; session.Connected = true;
            var game = new Game(session, VerifiedFitCatalog.Hash);
            session.Incoming.Enqueue(new InboundFrame(1,welcome)); game.Pump(1);
            Check(game.MiningSupported && game.Fitted.HasAcceptedProfile, "actual negotiated7 and known-empty fit");
            Scope(game,false,"no match/world/owner not admitted");
            NewMatch(game,match,begin,own,"hub",77,false,2);
            Scope(game,true,"actual Hub accepts known-empty standard laser without fishing scope");
            Check(!game.FishingScopeCurrent(),"real Hub never fishing scope");
            Check(MiningSmokeAdmission.TryTake(game,out var hub),"Hub admitted captured");
            game.Step(new Command { MiningTool = true, FirePrimary = true, FireAimPrimary = new V3(0,0,-1) });
            Check(game.Predictor.Pending.Count == 1 && (game.Predictor.Pending[0].Flags & 33) == 33,
                "actual Hub Step accepts 1.7 standard mining tool, not ore grant");
            var world = game.World;
            game.World = new World(); Scope(game,false,"detached old world denied");
            Check(!hub.IsCurrent,"captured Hub scope retired by detached world");
            game.World = world;
            Check(!hub.IsCurrent, "old detached-world observation never resurrects");
            var originalFit = Clone((JObject)welcome["prof"]);
            var missingFit = Clone(originalFit); ((JObject)missingFit["fit"]).Remove("tool");
            game.Accept(new JObject { ["t"] = "prof", ["prof"] = missingFit },2.06);
            Scope(game,false,"missing accepted tool slot is unknown, not standard laser");
            game.Step(new Command { MiningTool = true, FirePrimary = true, FireSecondary = true });
            Check(game.Predictor.Pending.Count == 2 && (game.Predictor.Pending[1].Flags & 35) == 0,
                "actual Step missing fit withholds both primary and secondary gun fallback");
            var wrongFit = Clone(originalFit); wrongFit["fit"]["tool"] = "rig1";
            game.Accept(new JObject { ["t"] = "prof", ["prof"] = wrongFit },2.07);
            Scope(game,false,"source fishing rig cannot mine in Hub");
            game.Accept(new JObject { ["t"] = "prof", ["prof"] = originalFit },2.08);
            Scope(game,true,"accepted known-empty original laser restored");
            game.Sector = "haven"; Scope(game,false,"unmatched old world sector denied"); game.Sector="hub";
            Check(MiningSmokeAdmission.TryTake(game,out var previous),"before new match capture");
            NewMatch(game,match,begin,own,"haven",88,true,3);
            bool havenTaken = MiningSmokeAdmission.TryTake(game,out var haven);
            Check(!previous.IsCurrent && havenTaken && haven.IsCurrent,
                "old MID retired, accepted Haven voxel field admitted");
            Check(game.World.Edits.FieldCount == 1 && game.World.Bodies[0].Field.Packed[3] == 0,
                "source ferrite ordinal 0 published, not Body.Radius as edit bound");
            int priorFitRevision = game.Fitted.AcceptedFitRevision;
            var variant = Clone(originalFit); variant["fit"]["tool"] = "mlaser2";
            game.Accept(new JObject { ["t"] = "prof", ["prof"] = variant },3.08);
            Check(game.Fitted.AcceptedFitRevision > priorFitRevision,
                "accepted mining tool refit rotates developer planning lease");
            int upgradedFitRevision = game.Fitted.AcceptedFitRevision;
            bool upgradedTaken = MiningSmokeAdmission.TryTake(game,out var upgraded);
            Check(!haven.IsCurrent && upgradedTaken,
                "old refit retired, accepted source mining laser admitted");
            game.Accept(new JObject { ["t"] = "prof", ["prof"] = Clone(variant) },3.081);
            Check(game.Fitted.AcceptedFitRevision > upgradedFitRevision && game.MiningInputAllowed,
                "same-tool accepted refit retires planning lease even when mining is permitted");
            game.Step(new Command { MiningTool = true, FirePrimary = true });
            Check(game.Predictor.Pending.Count == 1 && (game.Predictor.Pending[0].Flags & 33) == 33,
                "actual Haven Step tool32");
            game.Accept(new JObject { ["t"] = "e", ["e"] = new JArray { new JArray("k",99,game.You) } },3.09);
            Check(!game.LocalAlive && !upgraded.IsCurrent && !game.MiningInputAllowed,
                "accepted own death withdraws mining without externally setting life");
            Scope(game,false,"dead cannot observe");
            session.Generation++; game.Pump(3.1);
            Scope(game,false,"generation changed rejects stale/current mining observation");
        }
        Console.WriteLine("PASS actual all-Core mining smoke admission=" + checks + " Hub/Haven/refit/world/death/MID/generation");
        return 0;
    }
}
