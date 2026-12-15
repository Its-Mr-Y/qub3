using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class CoreParityChecks
{
    static int checks;

    static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception("FAIL " + message);
    }

    static string CatalogHash(string root)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(root, "shared.js"))))
            .Replace("-", "").ToLowerInvariant();
    }

    static JObject CargoBase(params (string Key, long Count)[] extra)
    {
        var cargo = new JObject();
        foreach (string key in new[] { "ferrite", "lumen", "pyrene", "qubite", "scrap", "circuitry", "core", "prism", "hcore" })
            cargo[key] = 0;
        foreach (var pair in extra) cargo[pair.Key] = pair.Count;
        return cargo;
    }

    static JObject MakeWelcome(int minor, string hash)
    {
        var features = new JArray(
            "hub-flight", "account-cookie", "world-chunks", "ack-replay",
            "hub-docking", "hub-services", "account-naming", "sector-travel",
            "combat-fire", "skill-requests", "fishing-intent", "mining-intent",
            "sector-social", "competitive-match", "salvage-intent", "race-intent", "tutorial-intent"
        );
        return new JObject
        {
            ["t"] = "welcome",
            ["pid"] = "p1",
            ["chatDisabled"] = false,
            ["protocol"] = new JObject { ["name"] = "qub3-native", ["major"] = 1, ["minor"] = minor, ["catalogHash"] = hash, ["features"] = features },
            ["prof"] = new JObject
            {
                ["callsign"] = "P1",
                ["credits"] = 100,
                ["tradeSeq"] = 1,
                ["cargo"] = CargoBase(),
                ["vault"] = CargoBase(),
                ["lo"] = new JObject { ["hull"] = "fighter", ["wep"] = "laser", ["wep2"] = "laser", ["shd"] = "adaptive", ["paint"] = 0, ["trim"] = 0, ["gearPaint"] = 0, ["eng"] = 0, ["skin"] = "", ["trail"] = "" }
            }
        };
    }

    static JObject MakeMatch(int mid, string mode, string winchSide)
    {
        var lo = new JObject { ["hull"] = "fighter", ["wep"] = "laser", ["wep2"] = "laser", ["shd"] = "adaptive", ["paint"] = 0, ["trim"] = 0, ["gearPaint"] = 0, ["eng"] = 0, ["skin"] = "", ["trail"] = "" };
        var ownShip = new JObject
        {
            ["id"] = 7, ["team"] = 0, ["name"] = "P1", ["human"] = true, ["sp"] = 1, ["lo"] = lo.DeepClone(),
            ["p"] = new JArray(0, 0, 0), ["v"] = new JArray(0, 0, 0), ["q"] = new JArray(0, 0, 0, 1), ["alive"] = true, ["thr"] = 0,
            ["mount"] = new JObject { ["hold"] = "center", ["winch"] = winchSide }
        };
        var decoyShip = new JObject
        {
            ["id"] = 8, ["team"] = 1, ["name"] = "Mirage", ["human"] = false, ["sp"] = 1, ["lo"] = lo.DeepClone(),
            ["p"] = new JArray(50, 0, 0), ["v"] = new JArray(0, 0, 0), ["q"] = new JArray(0, 0, 0, 1), ["alive"] = true, ["thr"] = 0
        };
        return new JObject
        {
            ["t"] = "match",
            ["mid"] = mid,
            ["mode"] = mode,
            ["sector"] = mode == "tdm" ? null : mode,
            ["you"] = 7,
            ["seed"] = 1,
            ["sc"] = new JArray(0, 0),
            ["time"] = 0,
            ["cd"] = 0,
            ["goal"] = mode == "tdm" ? 15 : 0,
            ["ships"] = new JArray(ownShip, decoyShip),
            ["nativeFlight"] = new JObject
            {
                ["speed"] = 76, ["turn"] = 2.35, ["radius"] = 3.8,
                ["handling"] = new JObject { ["brake"] = 1, ["turn"] = 1 },
                ["hub"] = false, ["free"] = 0, ["boosting"] = false, ["landingHeight"] = 3.8
            }
        };
    }

    static void CheckWinchPhysicsAndGame(string root)
    {
        // FlightState fields remain unchanged for OwnSkillFeedback41 compatibility.
        Check(typeof(FlightState).GetField("WinchLoad") == null && typeof(FlightState).GetField("WinchArm") == null,
            "FlightState has no winch instance fields");

        var sNoWinch = new FlightState { Speed = 76, Turn = 2.35, Hub = false, HandlingTurn = 1, HandlingBrake = 1, Velocity = new V3(0, 0, -5) };
        Flight.Advance(sNoWinch, new Command { Stop = true }, null, null, 0);
        Check(sNoWinch.Velocity.Length < 1, "neutral throttleStop zeroes forward drift when no winchLoad");

        var pull = new V3(0.4, 0.2, 0.8);
        var sWinch = new FlightState { Speed = 76, Turn = 2.35, Hub = false, HandlingTurn = .8, HandlingBrake = .75, Velocity = new V3(0, 0, -5), Rotation = Q4.Identity };
        Flight.Advance(sWinch, new Command { Stop = true }, null, pull, -.58);
        // Velocity pulled before accel lerp and throttleStop suppressed under winch load.
        V3 expectedVelAfterPull = new V3(0, 0, -5) + pull * (Flight.Step * 4 * .75);
        expectedVelAfterPull += (new V3() - expectedVelAfterPull) * (1 - Math.Exp(-Flight.Step * 3.2));
        Check((sWinch.Velocity - expectedVelAfterPull).Length < 1e-12, "winch pull velocity + throttleStop suppression");
        Q4 expectedRot = Q4.EulerXYZ(new V3(0, -(-.58) * pull.Z * Flight.Step * .85 * .8, (-.58) * pull.Y * Flight.Step * .85 * .8)).Normalized;
        Check(Math.Abs(sWinch.Rotation.X - expectedRot.X) < 1e-12 && Math.Abs(sWinch.Rotation.Y - expectedRot.Y) < 1e-12
            && Math.Abs(sWinch.Rotation.Z - expectedRot.Z) < 1e-12 && Math.Abs(sWinch.Rotation.W - expectedRot.W) < 1e-12,
            "port winch off-center yaw/roll torque matches shared.js");

        string hash = CatalogHash(root);
        using var session = new Session("http://127.0.0.1:1", 12) { Generation = 1, Connected = true };
        var game = new Game(session, hash);
        void Deliver(JObject packet, double now) { session.Incoming.Enqueue(new InboundFrame(session.Generation, packet)); game.Pump(now); }
        Deliver(MakeWelcome(12, hash), 1);
        Check(!game.Fatal, "welcome ok: " + game.ProtocolFault);
        Deliver(MakeMatch(10, "haven", "port"), 2);
        Check(!game.Fatal, "match ok: " + game.ProtocolFault);
        game.World.Ready = true;
        Check(Math.Abs(game.Predictor.WinchArm - (-.58)) < 1e-12, "match mount initializes port WinchArm (fault=" + game.ProtocolFault + ")");

        var mWinch = new JObject
        {
            ["t"] = "m", ["ack"] = 0, ["sp"] = 1,
            ["p"] = new JArray(0, 0, 0), ["v"] = new JArray(0, 0, 0), ["av"] = new JArray(0, 0, 0), ["q"] = new JArray(0, 0, 0, 1),
            ["be"] = 1, ["bcd"] = 0, ["thr"] = 0, ["eo"] = false, ["gd"] = false, ["park"] = 0,
            ["winchLoad"] = new JArray(0.3, 0.1, -0.5),
            ["lk"] = new JArray(8), ["my"] = 8,
            ["nativeFlight"] = new JObject { ["speed"] = 76, ["turn"] = 2.35, ["radius"] = 3.8, ["handling"] = new JObject { ["brake"] = 1, ["turn"] = 1 }, ["hub"] = false, ["free"] = 0, ["boosting"] = false, ["landingHeight"] = 3.8 }
        };
        Deliver(mWinch, 2.5);
        Check(game.Predictor.WinchLoad.HasValue && Math.Abs(game.Predictor.WinchLoad.Value.X - 0.3) < 1e-12,
            "reconcile stores authoritative winchLoad");
        Check(game.Threat.LockCount == 1 && game.Threat.OwnLock == 8, "locks populated before respawn check");

        // Respawn (e:sp) preserves WinchArm, clears WinchLoad, and resets Threat locks.
        Deliver(new JObject
        {
            ["t"] = "e", ["mid"] = 10,
            ["e"] = new JArray { new JArray("sp", 7, 10, 20, 30, 0, 0, 0, 1, 2) }
        }, 3.0);
        Check(Math.Abs(game.Predictor.WinchArm - (-.58)) < 1e-12 && !game.Predictor.WinchLoad.HasValue,
            "respawn clears stale winchLoad while keeping WinchArm");
        Check(game.Threat.LockCount == 0 && game.Threat.OwnLock == 0, "respawn clears Threat locks");

        // Reconcile without winchLoad clears it, and e:lo updates WinchArm to starboard.
        Deliver(new JObject
        {
            ["t"] = "e", ["mid"] = 10,
            ["e"] = new JArray { new JArray("lo", 7, game.Ships[7].Loadout, new JArray(), new JObject { ["hold"] = "center", ["winch"] = "starboard" }) }
        }, 3.1);
        Check(Math.Abs(game.Predictor.WinchArm - .58) < 1e-12, "e:lo updates WinchArm");

        Deliver(new JObject { ["t"] = "left" }, 3.2);
        Check(game.Predictor.WinchArm == 0 && !game.Predictor.WinchLoad.HasValue, "left clears winch state");
    }

    static void CheckDecoysAndCargo(string root)
    {
        string hash = CatalogHash(root);
        using var session = new Session("http://127.0.0.1:1", 12) { Generation = 1, Connected = true };
        var game = new Game(session, hash);
        void Deliver(JObject packet, double now) { session.Incoming.Enqueue(new InboundFrame(session.Generation, packet)); game.Pump(now); }
        Deliver(MakeWelcome(12, hash), 1);
        Check(!game.Fatal, "welcome2 ok: " + game.ProtocolFault);
        Deliver(MakeMatch(5, "drift", "center"), 2);
        Check(!game.Fatal, "match2 ok: " + game.ProtocolFault);
        game.World.Ready = true;

        // Revealed decoy added then removed on e:rem.
        Deliver(new JObject { ["t"] = "e", ["mid"] = 5, ["e"] = new JArray { new JArray("dc", new JArray(8)) } }, 2.1);
        Check(game.RevealedDecoy(8), "dc reveals decoy");
        Deliver(new JObject { ["t"] = "e", ["mid"] = 5, ["e"] = new JArray { new JArray("rem", 8) } }, 2.2);
        Check(!game.RevealedDecoy(8), "e:rem removes decoy id");

        // Match boundary clears prior decoy ids and threat.
        Deliver(new JObject { ["t"] = "e", ["mid"] = 5, ["e"] = new JArray { new JArray("dc", new JArray(99)) } }, 2.3);
        Check(game.RevealedDecoy(99), "dc tracked");
        Deliver(MakeMatch(6, "haven", "center"), 2.4);
        Check(!game.RevealedDecoy(99), "new match clears revealedDecoys");

        // Cargo text with empty, missing raw key, refined/fish/cosmetic/salvage keys in VAULT_KEYS order.
        Check(game.TryMiningCargoText(out string emptyText) && emptyText == null, "empty cargo returns true with null");
        Deliver(new JObject
        {
            ["t"] = "cg", ["tradeSeq"] = 2, ["credits"] = 100,
            ["cargo"] = CargoBase(("wreckLead", 1), ("mineralPigment", 4), ("mineralCase", 1), ("haven_peachskip", 2), ("pearlCase3", 1), ("plate", 3)),
            ["vault"] = CargoBase(),
            ["used"] = 12, ["cap"] = 100
        }, 2.5);
        Check(game.TryMiningCargoText(out string fullText)
            && fullText == "Ferrite plate 3 · Haven Pearl 1 · Peachskip 2 · Unidentified paint · Mineral 1 · Mineral pigment 4 · Drift wreck coordinates 1",
            "TryMiningCargoText formats all S.VAULT_KEYS in browser order: " + fullText);

        // Missing raw key still fails closed.
        var broken = CargoBase();
        broken.Remove("ferrite");
        Deliver(new JObject { ["t"] = "cg", ["tradeSeq"] = 3, ["credits"] = 100, ["cargo"] = broken, ["vault"] = CargoBase(), ["used"] = 0, ["cap"] = 100 }, 2.6);
        Check(!game.TryMiningCargoText(out _), "missing raw cargo key still refused");
    }

    static int Main(string[] args)
    {
        string root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
        CheckWinchPhysicsAndGame(root);
        CheckDecoysAndCargo(root);
        Console.WriteLine("CoreParityChecks OK " + checks);
        return 0;
    }
}
