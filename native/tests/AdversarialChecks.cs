// Reviewed peer contribution: support session 20261211-230836-7ca44c; adapted to lead transport-generation API.
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

internal static class AdversarialChecks
{
    static int tests;

    static void Assert(bool good, string name)
    {
        tests++;
        if (!good)
            throw new Exception("FAIL " + name);
        Console.WriteLine("PASS " + name);
    }

    static JObject State(int sp, long ack, double x = 0) =>
        new JObject
        {
            ["t"] = "m",
            ["sp"] = sp,
            ["ack"] = ack,
            ["p"] = new JArray(x, 0, 0),
            ["v"] = new JArray(0, 0, 0),
            ["av"] = new JArray(0, 0, 0),
            ["q"] = new JArray(0, 0, 0, 1),
            ["be"] = 1,
            ["bcd"] = 0,
            ["thr"] = 0,
            ["eo"] = false,
            ["gd"] = false,
            ["park"] = 0,
            ["nativeFlight"] = new JObject
            {
                ["speed"] = 80,
                ["turn"] = 2,
                ["radius"] = 3.8,
                ["hub"] = true,
                ["boosting"] = false,
                ["handling"] = new JObject { ["brake"] = 1, ["turn"] = 1 },
            },
        };

    static JObject Begin(int mid) =>
        new JObject
        {
            ["t"] = "nw",
            ["begin"] = true,
            ["mid"] = mid,
            ["bound"] = 3300,
            ["voxelSize"] = 1.5,
            ["torus"] = new JObject { ["R"] = 81, ["r"] = 13 },
            ["gates"] = new JArray(),
        };

    static void Replays()
    {
        var random = new Random(0x314159);
        for (int iteration = 0; iteration < 128; iteration++)
        {
            var w = new World();
            var p = new Predictor { World = w };
            p.Reset(1);
            p.State.Authoritative(State(1, 0));
            int n = random.Next(1, 100),
                ack = random.Next(n + 1);
            var cmds = new Command[n];
            for (int j = 0; j < n; j++)
            {
                cmds[j] = new Command
                {
                    Yaw = (random.NextDouble() - .5) * 1.8,
                    Pitch = (random.NextDouble() - .5) * 1.8,
                    Throttle = random.NextDouble(),
                    Strafe = random.NextDouble() - .5,
                    Brake = random.Next(8) == 0,
                };
                p.Predict(cmds[j]);
            }
            var expected = new FlightState();
            expected.Authoritative(State(1, ack, iteration));
            for (int j = ack; j < n; j++)
                Flight.Advance(expected, cmds[j]);
            Assert(
                p.Reconcile(State(1, ack, iteration))
                    && p.Pending.Count == n - ack
                    && p.LastAck == ack
                    && (p.State.Position - expected.Position).Length < 1e-9
                    && p.Sequence == n,
                "deterministic replay/ack property seed 0x314159 case " + iteration
            );
            var prior = p.State.Position;
            Assert(
                !p.Reconcile(State(1, n + 1, 9000)) && (p.State.Position - prior).Length == 0,
                "future ack leaves prediction unchanged case " + iteration
            );
        }
    }

    static void InvalidEpochAck()
    {
        var p = new Predictor();
        p.Reset(3);
        p.State.Authoritative(State(3, 0));
        for (int n = 0; n < 8; n++)
            p.Predict(new Command { Throttle = 0.25 });
        var before = p.State.Position;
        var count = p.Pending.Count;
        var accepted = p.Reconcile(State(4, -1, 999));
        Assert(
            !accepted
                && p.Spawn == 3
                && p.Sequence == 8
                && p.LastAck == 0
                && p.Pending.Count == count
                && (p.State.Position - before).Length == 0,
            "rejected negative ack in future spawn cannot erase pending replay"
        );
    }

    static void MalformedWorld()
    {
        var w = new World();
        // An isolated end has matching default mid=0 but MUST NOT certify an incomplete world.
        bool rejected = false;
        try
        {
            w.Read(
                new JObject
                {
                    ["t"] = "nw",
                    ["mid"] = 0,
                    ["end"] = true,
                }
            );
        }
        catch (Exception)
        {
            rejected = true;
        }
        Assert(rejected && !w.Ready, "orphan world end cannot enable prediction");
        w.Read(Begin(7));
        var body = new JObject
        {
            ["t"] = "nw",
            ["mid"] = 7,
            ["body"] = new JObject
            {
                ["id"] = 4,
                ["kind"] = "voxels",
                ["p"] = new JArray(0, 0, 0),
                ["r"] = 12,
            },
        };
        w.Read(body);
        w.Read(
            new JObject
            {
                ["t"] = "nw",
                ["mid"] = 7,
                ["id"] = 4,
                ["offset"] = 0,
                ["vox"] = new JArray(0, 0, 0, 1),
            }
        );
        rejected = false;
        try
        {
            w.Read(
                new JObject
                {
                    ["t"] = "nw",
                    ["mid"] = 7,
                    ["id"] = 4,
                    ["offset"] = 0,
                    ["vox"] = new JArray(5, 0, 0, 1),
                }
            );
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }
        Assert(
            rejected && w.Bodies.Single().Solid.Count == 1,
            "duplicate voxel offset rejected atomically"
        );
        rejected = false;
        try
        {
            w.Read(
                new JObject
                {
                    ["t"] = "nw",
                    ["mid"] = 8,
                    ["end"] = true,
                }
            );
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }
        Assert(rejected && !w.Ready, "wrong match cannot finish world");
        w.Read(
            new JObject
            {
                ["t"] = "nw",
                ["mid"] = 7,
                ["end"] = true,
            }
        );
        Assert(w.Ready && w.Bodies.Single().Solid.Count == 1, "valid complete world accepted");
        rejected = false;
        try
        {
            w.Read(body);
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }
        Assert(rejected && w.Bodies.Count == 1, "post-end body cannot corrupt complete world");
    }

    static void MalformedPump()
    {
        using (var session = new Session("http://127.0.0.1:18080"))
        {
            var game = new Game(session);
            game.Pump(0); // Establish generation without any network connection.
            game.World.Read(Begin(3));
            game.World.Read(new JObject { ["mid"] = 3, ["end"] = true });
            session.Incoming.Enqueue(
                new InboundFrame(
                    session.Generation,
                    new JObject
                    {
                        ["t"] = "e",
                        ["e"] = new JArray { new JArray("sp", 0) },
                    }
                )
            );
            game.Pump(1);
            Assert(
                game.Fatal && !game.Playing && !game.ConfirmedDock && !game.World.Ready,
                "truncated spawn event fails closed instead of escaping Unity update"
            );
        }
    }

    static void MalformedKindDiagnostic()
    {
        foreach (JToken kind in new JToken[] { new JObject(), new JArray() })
            using (var session = new Session("http://127.0.0.1:1"))
            {
                session.Connected = true;
                var game = new Game(session);
                game.Pump(0);
                game.Playing = game.ConfirmedDock = true;
                session.Incoming.Enqueue(
                    new InboundFrame(session.Generation, new JObject { ["t"] = kind })
                );
                game.Pump(1);
                Assert(
                    game.Fatal && !game.Playing && !game.ConfirmedDock,
                    "malformed type cannot throw from diagnostics or retain flight authority"
                );
                Assert(
                    game.ProtocolFault.StartsWith("? · "),
                    "non-string type is never coerced in error handler"
                );
            }
    }

    static void CompactBioSnapshots()
    {
        using var session = new Session("http://127.0.0.1:1");
        session.Connected = true;
        var game = new Game(session);
        game.Pump(0);
        game.Welcomed = game.Playing = true;
        game.Sector = "greenhouse";

        void Deliver(JObject packet, double now)
        {
            session.Incoming.Enqueue(new InboundFrame(session.Generation, packet));
            game.Pump(now);
        }

        JObject Snapshot(int revision, bool docked, bool catalog)
        {
            var packet = new JObject
            {
                ["t"] = "bio_state",
                ["greenhouseDocked"] = docked,
                ["revision"] = revision,
                ["holdStock"] = new JObject { ["gas_h2o"] = 3 },
                ["stock"] = new JObject { ["gas_h2o"] = 3 },
                ["cds"] = new JObject(),
                ["plots"] = new JArray(new JObject { ["seedId"] = "seed_glowkelp", ["ready"] = true }),
            };
            if (catalog)
            {
                packet["species"] = new JArray(new JObject { ["id"] = "seed_glowkelp" });
                packet["galley"] = new JArray(new JObject { ["id"] = "food_solara_skewer" });
                packet["ingredients"] = new JObject { ["gas_h2o"] = "H2O" };
            }
            return packet;
        }

        // The server publishes the full console when we dock, then a catalog-free
        // care update when the berth has a planted pod (also the skimming shape).
        var full = Snapshot(4, true, true);
        Deliver(full, 1);
        Assert(game.GardenDocked, "full bio snapshot opens the Greenhouse berth");
        for (int revision = 5; revision <= 6; revision++)
        {
            var oldState = game.BioState;
            var oldCopy = oldState.DeepClone();
            Deliver(Snapshot(revision, true, false), revision);
            Assert(
                !game.Fatal && game.ProtocolFault == null && session.Connected && game.Playing,
                "compact bio snapshot keeps the session alive: " + game.ProtocolFault
            );
            Assert(
                game.GardenDocked && (int)game.BioState["revision"] == revision
                    && (int)game.BioState["holdStock"]["gas_h2o"] == 3
                    && (bool)game.BioState["plots"][0]["ready"],
                "compact bio snapshot applies newer berth, hold and crop state"
            );
            Assert(
                JToken.DeepEquals(oldState, oldCopy)
                    && JToken.DeepEquals(game.BioState["species"], full["species"])
                    && JToken.DeepEquals(game.BioState["galley"], full["galley"])
                    && JToken.DeepEquals(game.BioState["ingredients"], full["ingredients"]),
                "compact bio snapshot carries catalogs forward without changing the prior snapshot"
            );
        }
        game.Sector = "haven";
        var beforeSkim = Snapshot(7, false, true);
        Deliver(beforeSkim, 7);
        var skim = Snapshot(7, false, false);
        skim["ok"] = true;
        skim["skimmed"] = new JObject { ["qty"] = 2, ["gasName"] = "H2O", ["used"] = 7, ["cap"] = 100 };
        skim["holdStock"]["gas_h2o"] = 5;
        skim["stock"]["gas_h2o"] = 5;
        Deliver(skim, 8);
        Assert(
            !game.Fatal && session.Connected && !game.GardenDocked
                && game.LastSkimmedText == "+2 H2O" && game.ScoopHoldText == "Hold 7/100 · 93 free"
                && (int)game.BioState["holdStock"]["gas_h2o"] == 5
                && JToken.DeepEquals(game.BioState["species"], beforeSkim["species"]),
            "first compact skimming snapshot keeps the session alive and shows authoritative cargo"
        );
    }

    static void CompactScoopBioSnapshots()
    {
        // Real receiver and transport generation; no socket or account is needed for replay.
        using var session = new Session("http://127.0.0.1:18080") { Connected = true, Generation = 1 };
        var game = new Game(session);
        void Enqueue(JObject frame) => session.Incoming.Enqueue(new InboundFrame(session.Generation, frame));
        Enqueue(JObject.Parse("{t:'welcome',pid:'scoop-test',prof:{callsign:'Scoop Test'},protocol:{name:'qub3-native',major:1,minor:2}}"));
        var initial = JObject.Parse("{t:'bio_state',stock:{gas_h2o:0},cds:{},plots:[],species:[{id:'seed_test'}],galley:[{id:'food_test'}],ingredients:{gas_h2o:0}}");
        Enqueue(initial);
        game.Pump(1);
        Assert(game.Welcomed && !game.Fatal && ReferenceEquals(game.BioState, initial), "scoop receiver admitted the catalog-bearing snapshot");
        var original = initial.DeepClone();

        for (int qty = 1; qty <= 2; qty++)
        {
            var skim = JObject.Parse("{t:'bio_state',ok:true,note:'Skimmed +1 H2O',stock:{},cds:{},plots:[],skimmed:{qty:1,gasId:'gas_h2o',gasName:'H2O',scoopName:'Fuel Scoop Mk I',scoopRarity:'common',used:0,cap:2}}");
            skim["stock"]["gas_h2o"] = qty;
            skim["skimmed"]["used"] = qty;
            var cargo = JObject.Parse("{t:'cg',cargo:{},vault:{},credits:0,tradeSeq:0,fit:{tool:'scoop1'},used:0,cap:2}");
            cargo["cargo"]["gas_h2o"] = qty;
            cargo["used"] = qty;
            Enqueue(skim);
            Enqueue(cargo);
            game.Pump(qty + 1);
            Assert(!game.Fatal && session.Connected, "compact scoop bio_state/cargo pair " + qty + " keeps the session alive: " + game.ProtocolFault);
            Assert(ReferenceEquals(game.BioState, skim) && (int)game.BioState["stock"]["gas_h2o"] == qty
                && (int)game.Station.Profile["cargo"]["gas_h2o"] == qty
                && game.LastSkimmedGas == "H2O" && game.LastSkimmedAt == qty + 1
                && game.ScoopHoldFull == (qty == 2), "scoop applies the authoritative material and hold: " + qty);
            Assert(JToken.DeepEquals(game.BioState["species"], original["species"])
                && JToken.DeepEquals(game.BioState["galley"], original["galley"])
                && JToken.DeepEquals(game.BioState["ingredients"], original["ingredients"])
                && JToken.DeepEquals(initial, original), "compact scoop preserves the guide and recipe catalogs without mutating the prior frame");
        }
        Enqueue(JObject.Parse("{t:'bio_state',ok:false,note:'Cargo hold full!',stock:{gas_h2o:2},cds:{},plots:[]}"));
        game.Pump(4);
        Assert(!game.Fatal && game.BioNotice == "Cargo hold full!" && game.ScoopHoldFull
            && game.LastSkimmedAt == 3 && JToken.DeepEquals(game.BioState["species"], original["species"]),
            "compact full-hold refusal preserves guide and last successful scoop");
    }

    static void Respawn(bool patchedServer)
    {
        using (var session = new Session("http://127.0.0.1:18080"))
        {
            var game = new Game(session);
            game.You = 7;
            game.World.Read(Begin(5));
            game.World.Read(new JObject { ["mid"] = 5, ["end"] = true });
            game.Predictor.World = game.World;
            game.Predictor.Reset(1);
            game.Predictor.State.Authoritative(State(1, 0));
            for (int i = 0; i < 4; i++)
                game.Predictor.Predict(new Command { Throttle = 0.1 });
            game.Accept(State(1, 4), 1);
            Assert(game.Playing && game.Predictor.LastAck == 4, "first-spawn ack accepted");
            game.Accept(
                new JObject
                {
                    ["t"] = "e",
                    ["e"] = new JArray { new JArray("sp", 7, 0, 0, 0, 0, 0, 0, 1, 2, 0) },
                },
                2
            );
            Assert(
                game.Playing && game.Predictor.Sequence == 0 && game.Predictor.Spawn == 2,
                "respawn flushes prediction and hydrates predictor immediately"
            );
            game.Accept(State(2, patchedServer ? 0 : 4), 3);
            Assert(
                game.Playing && game.Predictor.Spawn == 2 && game.Predictor.LastAck == 0,
                "respawn initial state must resume flight; persisted server ack deadlocks"
            );
        }
    }

    public static void Run()
    {
        Replays();
        InvalidEpochAck();
        MalformedWorld();
        MalformedPump();
        MalformedKindDiagnostic();
        CompactBioSnapshots();
        CompactScoopBioSnapshots();
        Respawn(true);
        Console.WriteLine(
            "PASS total "
                + tests
                + " source-derived adversarial assertions; no Unity/hardware claim"
        );
    }
}
