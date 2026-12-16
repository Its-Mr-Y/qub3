using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Qub3.Native;

class Program
{
    static void Check(bool ok, string message)
    {
        if (!ok)
            throw new Exception(message);
    }

    static double Difference(V3 a, JToken b) => (a - FlightState.Vector(b)).Length;

    static double QuaternionError(Q4 a, JToken b)
    {
        var q = FlightState.Quaternion(b);
        double dot = Math.Abs(a.X * q.X + a.Y * q.Y + a.Z * q.Z + a.W * q.W);
        return Math.Abs(1 - dot);
    }

    static int Parity(string file)
    {
        var f = JObject.Parse(File.ReadAllText(file));
        var world = new World();
        foreach (JObject m in (JArray)f["world"])
            world.Read(m);
        double maxP = 0,
            maxV = 0,
            maxQ = 0,
            maxA = 0;
        int steps = 0,
            checks = 0;
        foreach (JObject scenario in (JArray)f["cases"])
        {
            var s = new FlightState();
            s.Authoritative((JObject)scenario["initial"]);
            int i = 0,
                next = 0;
            foreach (JArray command in (JArray)scenario["commands"])
            {
                Flight.Advance(s, Command.From(command));
                world.Collide(s);
                i++;
                steps++;
                var expected = (JArray)scenario["expected"];
                if (next >= expected.Count || i != (int)expected[next]["step"])
                    continue;
                var e = expected[next++];
                maxP = Math.Max(maxP, Difference(s.Position, e["p"]));
                maxV = Math.Max(maxV, Difference(s.Velocity, e["v"]));
                maxA = Math.Max(maxA, Difference(s.Angular, e["av"]));
                maxQ = Math.Max(maxQ, QuaternionError(s.Rotation, e["q"]));
                checks++;
                if (e["park"] != null)
                {
                    Check(
                        s.Parked == ((int)e["park"] > 0),
                        (string)scenario["name"] + " park parity at " + i
                    );
                    Check(s.GearDown == (bool)e["gd"], "gear state parity");
                    Check(s.EngineOff == (bool)e["eo"], "engine state parity");
                    Check(
                        Math.Abs(s.Throttle - (double)e["thr"]) < 1e-12,
                        "docked throttle parity"
                    );
                }
                Check(
                    Difference(s.Position, e["p"]) < 1e-7,
                    (string)scenario["name"]
                        + " position parity at "
                        + i
                        + ": "
                        + Difference(s.Position, e["p"])
                );
                Check(Difference(s.Velocity, e["v"]) < 1e-7, "velocity parity");
                Check(QuaternionError(s.Rotation, e["q"]) < 1e-12, "quaternion parity");
                Check(Math.Abs(s.Energy - (double)e["be"]) < 1e-10, "energy parity");
            }
            Console.WriteLine(
                "PASS browser movement parity: " + scenario["name"] + " / " + i + " steps"
            );
        }
        var first = (JObject)f["cases"][0];
        var pred = new Predictor { World = world };
        pred.State.Authoritative((JObject)first["initial"]);
        pred.Reset(1);
        var cmds = (JArray)first["commands"];
        for (int i = 0; i < 120; i++)
            pred.Predict(Command.From((JArray)cmds[i]));
        var auth = (JObject)first["expected"][1].DeepClone();
        auth["sp"] = 1;
        auth["ack"] = 60;
        pred.Reconcile(auth);
        Check(pred.Pending.Count == 60 && pred.LastAck == 60, "ack pruning");
        Check(
            Difference(pred.State.Position, first["expected"][3]["p"]) < 1e-7,
            "rewind and replay parity"
        );
        var before = pred.State.Position;
        auth["ack"] = 9999;
        pred.Reconcile(auth);
        Check((pred.State.Position - before).Length == 0, "future ack ignored");
        auth["ack"] = 59;
        pred.Reconcile(auth);
        Check((pred.State.Position - before).Length == 0, "stale ack ignored");
        bool refused = false;
        try
        {
            for (int i = 0; i < 61; i++)
                pred.Predict(Command.From((JArray)cmds[0]));
        }
        catch (InvalidOperationException)
        {
            refused = true;
        }
        Check(refused, "unacknowledged input queue bounded");
        pred.Reset(2);
        Check(pred.Pending.Count == 0 && pred.Sequence == 0, "spawn reset");
        auth["sp"] = 1;
        auth["ack"] = 0;
        pred.Reconcile(auth);
        Check(pred.Spawn == 2, "stale spawn ignored");
        var halfway = Q4.Slerp(Q4.Identity, Q4.EulerXYZ(new V3(0, Math.PI, 0)), .5);
        Check(
            Math.Abs(halfway.Rotate(new V3(0, 0, -1)).X + 1) < 1e-12,
            "remote quaternion interpolation"
        );
        using (var preview = new Session("http://127.0.0.1:18080"))
        {
            var game = new Game(preview);
            game.Accept(
                new JObject
                {
                    ["t"] = "welcome",
                    ["protocol"] = new JObject
                    {
                        ["name"] = "qub3-native",
                        ["major"] = 2,
                        ["minor"] = 0,
                    },
                },
                0
            );
            Check(game.Fatal, "incompatible welcome rejected");
        }
        using (var preview = new Session("http://127.0.0.1:18080"))
        {
            var game = new Game(preview);
            var welcome = new JObject
            {
                ["t"] = "welcome",
                ["pid"] = "fixture-a",
                ["protocol"] = new JObject
                {
                    ["name"] = "qub3-native",
                    ["major"] = 1,
                    ["minor"] = 0,
                },
                ["prof"] = new JObject { ["callsign"] = "Synthetic" },
            };
            game.Accept(welcome, 0);
            welcome["pid"] = "fixture-b";
            game.Accept(welcome, 1);
            Check(game.Fatal, "different pilot on reconnect rejected");
        }

        using (var preview = new Session("http://127.0.0.1:18080"))
        {
            var game = new Game(preview);
            game.Accept(
                new JObject
                {
                    ["t"] = "welcome",
                    ["pid"] = "synthetic-docking",
                    ["prof"] = new JObject { ["callsign"] = "Synthetic" },
                    ["protocol"] = new JObject
                    {
                        ["name"] = "qub3-native",
                        ["major"] = 1,
                        ["minor"] = 1,
                        ["features"] = new JArray("hub-docking"),
                    },
                },
                0
            );
            Check(
                game.DockingSupported && !game.ConfirmedDock,
                "docking capability, no inferred confirmation"
            );
            foreach (JObject message in (JArray)f["world"])
                game.World.Read(message);
            game.Predictor.Reset(1);
            game.Predictor.State.Parked = true;
            Check(
                !game.ConfirmedDock && !game.Docked,
                "prediction alone cannot authorize docking UI"
            );
            var state = (JObject)first["initial"].DeepClone();
            state["t"] = "m";
            state["sp"] = 1;
            state["ack"] = 0;
            state["park"] = 1;
            state["gd"] = true;
            game.Accept(state, 1);
            Check(
                game.ConfirmedDock && game.Predictor.State.Parked,
                "authoritative docking accepted"
            );
            Check(!game.Docked, "disconnected session cannot use dock UI");
            state["ack"] = 9999;
            state["park"] = 0;
            game.Accept(state, 2);
            Check(game.ConfirmedDock, "invalid ack cannot change dock confirmation");
            state["ack"] = 0;
            game.Accept(state, 3);
            Check(!game.ConfirmedDock, "server releases dock confirmation");
            game.Reconnect();
            Check(!game.ConfirmedDock && !game.Docked, "reconnect clears dock confirmation");
            Console.WriteLine(
                "PASS native docking confirmation is server-only, ack-guarded and cleared on reconnect"
            );
        }

        using (var preview = new Session("http://127.0.0.1:18080"))
        {
            var game = new Game(preview);
            var welcome = new JObject
            {
                ["t"] = "welcome",
                ["pid"] = "generation-fixture",
                ["prof"] = new JObject { ["callsign"] = "Synthetic" },
                ["protocol"] = new JObject
                {
                    ["name"] = "qub3-native",
                    ["major"] = 1,
                    ["minor"] = 1,
                    ["features"] = new JArray("hub-docking"),
                },
            };
            preview.Incoming.Enqueue(new InboundFrame(99, welcome));
            game.Pump(0);
            Check(!game.Welcomed && !game.Fatal, "future/old connection envelope ignored");
            preview.Incoming.Enqueue(new InboundFrame(0, welcome));
            game.Pump(1);
            Check(game.Welcomed && game.DockingSupported, "current connection envelope decoded");
            preview.Generation = 1;
            preview.Incoming.Enqueue(new InboundFrame(0, welcome));
            game.Pump(2);
            Check(
                !game.Welcomed && !game.ConfirmedDock && !game.DockingSupported,
                "connection reset discards stale welcome and docking capability"
            );
            Console.WriteLine(
                "PASS transport generation envelopes reject stale connection messages"
            );
        }

        refused = false;
        try
        {
            new Session("http://example.com:18080");
        }
        catch (ArgumentException)
        {
            refused = true;
        }
        Check(refused, "live endpoint rejected");
        var receipt = new JObject
        {
            ["kind"] = "C# core parity (NOT a Unity build or frame profile)",
            ["steps"] = steps,
            ["checkpoints"] = checks,
            ["maxPositionErrorMeters"] = maxP,
            ["maxVelocityError"] = maxV,
            ["maxAngularError"] = maxA,
            ["maxQuaternionDotError"] = maxQ,
            ["ackReplay"] = true,
            ["sourceCommit"] = f["sourceCommit"],
            ["browserApplySha256"] = f["browserApplySha256"],
        };
        Console.WriteLine(receipt);
        return 0;
    }

    static int Recorded(string file)
    {
        var trace = JObject.Parse(File.ReadAllText(file));
        Check((bool)trace["synthetic"], "synthetic trace required");
        using (var session = new Session("http://127.0.0.1:18080"))
        {
            var game = new Game(session);
            int decoded = 0,
                commands = 0;
            double now = 0;
            foreach (JObject entry in (JArray)trace["trace"])
            {
                var m = (JObject)entry["message"];
                now += .001;
                if ((string)entry["direction"] == "server")
                {
                    game.Accept(m, now);
                    decoded++;
                }
                else if ((string)m["t"] == "in" && game.World.Ready)
                {
                    if ((int)m["sp"] != game.Predictor.Spawn)
                        continue;
                    foreach (JArray a in (JArray)m["c"])
                    {
                        var cmd = Command.From(a);
                        if (cmd.Seq <= game.Predictor.Sequence)
                            continue;
                        game.Predictor.Predict(cmd);
                        commands++;
                    }
                }
            }
            Check(
                game.Welcomed && game.World.Ready && game.Playing,
                "recorded welcome/world/state decoded"
            );
            Check(commands >= 60, "recorded inputs decoded");
            Check(game.Predictor.LastAck >= 50, "recorded acknowledgements decoded");
            Check(game.World.Bodies.Count == 37, "recorded actual Hub geometry");
            Console.WriteLine(
                "PASS recorded protocol replay: "
                    + decoded
                    + " server frames / "
                    + commands
                    + " inputs / ack "
                    + game.Predictor.LastAck
            );
            return 0;
        }
    }

    sealed class UnpumpedContext : SynchronizationContext
    {
        public int Posts;

        public override void Post(SendOrPostCallback callback, object state)
        {
            Interlocked.Increment(ref Posts);
        }
    }

    static async Task<int> Live(string address)
    {
        using (var session = new Session(address))
        {
            await session.SignIn("nativefixture", "fixture-native-password");
            var game = new Game(session);
            var previousContext = SynchronizationContext.Current;
            var unpumped = new UnpumpedContext();
            Task task;
            try
            {
                SynchronizationContext.SetSynchronizationContext(unpumped);
                task = session.Run();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previousContext);
            }
            long begin = Clock.Milliseconds;
            bool reconnect = false,
                done = false;
            string pilot = null;
            int firstGeneration = 0,
                steps = 0;
            V3 start = new V3();
            double distance = 0;
            while (Clock.Milliseconds - begin < 30000)
            {
                double now = Clock.Milliseconds / 1000.0;
                game.Pump(now);
                if (game.Fatal)
                    throw new Exception(game.Note);
                if (game.Playing)
                {
                    if (pilot == null)
                    {
                        pilot = game.PilotId;
                        start = game.Predictor.State.Position;
                        firstGeneration = session.Generation;
                        Console.WriteLine(
                            "PASS C# native transport entered Hub with "
                                + game.Ships.Count
                                + " ships / "
                                + game.World.Bodies.Count
                                + " bodies"
                        );
                    }
                    if (!reconnect && steps >= 240)
                    {
                        distance = (game.Predictor.State.Position - start).Length;
                        Check(distance > 10, "C# native flight moved");
                        game.Reconnect();
                        reconnect = true;
                        Console.WriteLine("PASS C# native flight; forcing transport disconnect");
                    }
                    else if (reconnect && session.Generation > firstGeneration)
                    {
                        Check(game.PilotId == pilot, "same pilot after reconnect");
                        done = true;
                        break;
                    }
                    else
                    {
                        game.Step(
                            new Command
                            {
                                Throttle = .6,
                                Yaw = .1,
                                Pitch = .04,
                                Stop = true,
                            }
                        );
                        steps++;
                    }
                }
                await Task.Delay(17);
            }
            session.Dispose();
            await task;
            Check(
                unpumped.Posts == 0,
                "transport must never depend on caller/render SynchronizationContext"
            );
            Check(done, "C# native reconnect timed out: " + session.Status + " / " + game.Note);
            Console.WriteLine(
                new JObject
                {
                    ["kind"] = "C# desktop transport smoke (NOT Unity rendering)",
                    ["samePilot"] = true,
                    ["transportSynchronizationContextPosts"] = unpumped.Posts,
                    ["flightSteps"] = steps,
                    ["distanceMeters"] = distance,
                    ["bytesReceived"] = session.BytesReceived,
                    ["bytesSent"] = session.BytesSent,
                    ["elapsedMs"] = Clock.Milliseconds - begin,
                }
            );
            return 0;
        }
    }

    static async Task<int> Main(string[] args)
    {
        try
        {
            if (args.Length == 2 && args[0] == "--cockpit-readouts")
                return ReadoutChecks.Run(new[] { args[1] });
            if (args.Length == 1 && args[0] == "--hud")
                return HudChecks.Run(Array.Empty<string>());
            if (args.Length == 1 && args[0] == "--hud-snapshot")
                return HudChecks.Run(new[] { "--snapshot" });
            if (args.Length == 2 && args[0] == "--station-recorded")
            {
                StationChecks.Recorded(args[1]);
                return 0;
            }
            if (args.Length == 2 && (args[0] == "--flight-input" || args[0] == "--current-flight-input"))
            {
                FlightInputChecks.Run(
                    new[] { Path.Combine(Path.GetDirectoryName(args[1]), "throttle.tsv"), args[1] },
                    strictCurrent: args[0] == "--current-flight-input"
                );
                return 0;
            }
            if (args.Length == 2 && args[0] == "--wheel-bursts")
                return WheelBurstChecks.Run(args[1]);
            if (args.Length == 2 && args[0] == "--wheel-input")
            {
                WheelChecks.Run(args[1]);
                return 0;
            }
            if (args.Length == 2 && args[0] == "--input")
                return InputChecks.Run(args[1]);
            if (args.Length == 1 && args[0] == "--station")
            {
                StationChecks.Run();
                return 0;
            }
            if (args.Length == 1 && args[0] == "--adversarial")
            {
                AdversarialChecks.Run();
                return 0;
            }
            if (args.Length == 2 && args[0] == "--current-parity")
                return CurrentParityChecks.Run(args[1]);
            if (args.Length == 2 && args[0] == "--parity")
                return Parity(args[1]);
            if (args.Length == 2 && args[0] == "--recorded")
                return Recorded(args[1]);
            if (args.Length == 2 && args[0] == "--live")
                return await Live(args[1]);
            Console.WriteLine(
                "QUB3 native core checker, not the Unity game. --parity <movement.json> | --recorded <recorded-session.json> | --live http://127.0.0.1:18080"
            );
            return 2;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
