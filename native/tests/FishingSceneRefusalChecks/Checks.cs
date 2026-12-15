using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

internal static class FishingSceneRefusalChecks
{
    static int assertions;
    static void Check(bool ok, string why)
    {
        assertions++;
        if (!ok) throw new InvalidOperationException(why);
    }
    static JObject Row(JArray trace, string type) => (JObject)trace.First(x =>
        (string)x["direction"] == "server" && (string)x["message"]?["t"] == type)["message"].DeepClone();
    static int Main(string[] args)
    {
        var drift = JObject.Parse(File.ReadAllText(args[0]));
        var session = JObject.Parse(File.ReadAllText(args[1]));
        var profile = JObject.Parse(File.ReadAllText(args[2]));
        Check((int)drift["counts"]["bodies"] == 113 && (int)drift["counts"]["fields"] == 110
            && (bool)session["synthetic"] && (bool)profile["synthetic"], "source Drift/fixture provenance");
        var trace = (JArray)session["trace"];
        var welcome = (JObject)((JArray)profile["frames"]).First(x => (string)x["message"]?["t"] == "welcome")["message"].DeepClone();
        welcome["protocol"] = JObject.Parse("{\"name\":\"qub3-native\",\"major\":1,\"minor\":6,\"features\":[\"hub-flight\",\"account-cookie\",\"world-chunks\",\"ack-replay\",\"hub-docking\",\"hub-services\",\"sector-travel\",\"combat-fire\",\"skill-requests\",\"fishing-intent\"]}");
        welcome["protocol"]["catalogHash"] = VerifiedFitCatalog.Hash;
        welcome["prof"]["fit"]["tool"] = "rig1";
        using (var transport = new Session("http://127.0.0.1:18080", 6))
        {
            transport.Generation = 1; transport.Connected = true;
            var game = new Game(transport, VerifiedFitCatalog.Hash);
            transport.Incoming.Enqueue(new InboundFrame(1, welcome)); game.Pump(1);
            var match = Row(trace, "match");
            // Preserve ALL eight recorded match ships. Changing the synthetic MID/mode is
            // needed only to replay the source-generated 113-body Drift world fixture.
            Check(((JArray)match["ships"]).Count == 8, "full original match roster");
            int remoteId = (int)((JArray)match["ships"]).First(x => (int)x["id"] != (int)match["you"])["id"];
            match["mid"] = 77; match["mode"] = match["sector"] = "drift";
            match["nativeFlight"]["hub"] = false; match["nativeFlight"]["free"] = 0;
            game.Accept(match, 1.01);
            foreach (JObject frame in (JArray)drift["frames"]) game.Accept(frame, 1.02);
            var ack = Row(trace, "m"); ack["ack"] = 0; ack["sp"] = game.Predictor.Spawn;
            ack["nativeFlight"]["hub"] = false; ack["nativeFlight"]["free"] = 0;
            game.Accept(ack, 1.04);
            Check(game.FishingScopeCurrent() && game.World.Ready && game.World.Bodies.Count == 113,
                "accepted current Game world scope");
            var cache = new NativeFishingSceneCache();
            bool first = cache.TryFrame(game, 1.1, out _, out _, out _);
            Check(!first && cache.LastRefusal == FishingSceneRefusal.ShipsUnknown
                && cache.LastShipFailure == FishingShipCaptureRefusal.MissingRemoteSnapshot
                && cache.LastFailedShipId == remoteId && cache.LastWorldFailure == 0,
                "unknown remote snapshot refuses, not invented clear space");
            var snapshot = Row(trace, "s"); snapshot["mid"] = 77; game.Accept(snapshot, 1.05);
            Check(cache.TryFrame(game, 1.1, out _, out var rocks, out var ships)
                && rocks.Count == 113 && ships.Count == 8
                && cache.LastRefusal == FishingSceneRefusal.None
                && cache.LastShipFailure == FishingShipCaptureRefusal.None,
                "accepted source snapshot allows all eight actual-Core ships");
            var remote = game.Ships[remoteId]; remote.Hidden = true;
            Check(!cache.TryFrame(game, 1.11, out _, out _, out _)
                && cache.LastShipFailure == FishingShipCaptureRefusal.HiddenRemoteActor
                && cache.LastFailedShipId == remoteId,
                "cloaked unknown remote must not be omitted from collision");
            remote.Hidden = false;
            Check(cache.TryFrame(game, 1.12, out _, out _, out _), "known remote resumes without bypass");
            remote.ScopeSpawn = -1;
            Check(!cache.TryFrame(game, 1.13, out _, out _, out _)
                && cache.LastShipFailure == FishingShipCaptureRefusal.MissingOrOutOfScopeActor
                && cache.LastFailedShipId == remoteId, "stale remote actor refused");
        }
        Console.WriteLine("PASS fishing scene full-roster Core refusal checks=" + assertions);
        return 0;
    }
}
