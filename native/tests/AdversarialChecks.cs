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
        Respawn(true);
        Console.WriteLine(
            "PASS total "
                + tests
                + " source-derived adversarial assertions; no Unity/hardware claim"
        );
    }
}
