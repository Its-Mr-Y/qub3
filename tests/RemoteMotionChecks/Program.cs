using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;

// Offline checks compile every installed Core source. No socket, Unity or alternate Core copies.
static class RemoteMotionChecks
{
    static int count;

    static void Yes(bool condition, string message)
    {
        count++;
        if (!condition)
            throw new Exception(message);
    }

    static void Near(double actual, double expected, string name) =>
        Yes(
            Math.Abs(actual - expected) <= 1e-8 * Math.Max(1, Math.Abs(expected)),
            $"{name}: {actual:R} != {expected:R}"
        );

    static V3 Vec(JToken a) => new V3((double)a[0], (double)a[1], (double)a[2]);

    static Q4 Rot(JToken a) => new Q4((double)a[0], (double)a[1], (double)a[2], (double)a[3]);

    static void Compare(RemoteSample pose, JToken expected, string name)
    {
        Yes(pose != null && pose.Velocity.HasValue, name + " known result");
        var p = Vec(expected["p"]);
        var v = Vec(expected["v"]);
        var q = Rot(expected["q"]);
        Near(pose.P.X, p.X, name + " P.x");
        Near(pose.P.Y, p.Y, name + " P.y");
        Near(pose.P.Z, p.Z, name + " P.z");
        Near(pose.Velocity.Value.X, v.X, name + " V.x");
        Near(pose.Velocity.Value.Y, v.Y, name + " V.y");
        Near(pose.Velocity.Value.Z, v.Z, name + " V.z");
        Near(pose.Q.X, q.X, name + " Q.x");
        Near(pose.Q.Y, q.Y, name + " Q.y");
        Near(pose.Q.Z, q.Z, name + " Q.z");
        Near(pose.Q.W, q.W, name + " Q.w");
    }

    static RemoteSample Sample(JToken row) =>
        new RemoteSample
        {
            ServerMilliseconds = (double)row["ts"],
            P = Vec(row["p"]),
            Velocity = Vec(row["v"]),
            Q = Rot(row["q"]),
            Alive = true,
        };

    static JObject Fixture(string name) =>
        JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", name)));

    static void OriginalParity()
    {
        var fixture = Fixture("remote-motion-parity.json");
        foreach (var test in (JArray)fixture["cases"])
        {
            var ship = new RemoteShip();
            foreach (var row in (JArray)test["buf"])
                ship.Add(Sample(row));
            string name = (string)test["name"];
            Yes(
                RemoteMotionSampler.TrySample(ship, (double)test["rt"], out var pose),
                name + " sampled"
            );
            Compare(pose, test["expected"], name);
            Near(
                pose.ServerMilliseconds.Value,
                (double)test["rt"],
                name + " unrounded render time"
            );
        }
        var cap = new RemoteShip();
        for (int i = 0; i < 17; i++)
            cap.Add(
                new RemoteSample
                {
                    ServerMilliseconds = i,
                    Velocity = new V3(),
                    Q = Q4.Identity,
                }
            );
        Yes(
            cap.Samples.Count == 16 && cap.Samples[0].ServerMilliseconds == 1,
            "retain native 16 buffer cap"
        );
        var gap = new RemoteShip();
        gap.Add(Sample(((JArray)((JObject)((JArray)fixture["cases"])[0])["buf"])[0]));
        var unknown = new RemoteSample { P = new V3(1000, 0, 0), Q = Q4.Identity };
        gap.Add(unknown);
        Yes(
            !RemoteMotionSampler.TrySample(gap, 200100.37, out _),
            "latest unknown time and V never falls back"
        );
        unknown.ServerMilliseconds = 200100.37;
        Yes(
            !RemoteMotionSampler.TrySample(gap, 200100.37, out _),
            "latest missing V never falls back"
        );
        unknown.Velocity = new V3(3, 0, 0);
        unknown.ServerMilliseconds = null;
        Yes(
            !RemoteMotionSampler.TrySample(gap, 200100.37, out _),
            "latest missing time never falls back"
        );
        // Keep the actual unknown middle entry; the newest known suffix must not bridge it.
        gap.Add(
            new RemoteSample
            {
                ServerMilliseconds = 200200.37,
                Velocity = new V3(4, 0, 0),
                P = new V3(2000, 0, 0),
                Q = Q4.Identity,
            }
        );
        Yes(
            RemoteMotionSampler.TrySample(gap, 200150.37, out var suffix) && suffix.P.X == 2000,
            "known newest suffix resumes without bridging unknown metadata"
        );
        Yes(!RemoteMotionSampler.TrySample(gap, double.NaN, out _), "invalid render time rejected");
        gap.Hidden = true;
        Yes(!RemoteMotionSampler.TrySample(gap, 200100.37, out _), "concealed actor rejected");
    }

    static void Send(Session session, Game game, JObject frame, double seconds)
    {
        session.Incoming.Enqueue(new InboundFrame(session.Generation, frame));
        game.Pump(seconds);
        Yes(!game.Fatal, "Game.Pump accepted " + frame["t"] + ": " + game.ProtocolFault);
    }

    static JObject Snap(double? ts, double x, JToken velocity = null, JToken flags = null)
    {
        var row = new JArray(
            9,
            x,
            0,
            -200,
            0,
            0,
            0,
            1,
            velocity ?? new JValue(20),
            0,
            0,
            100,
            0,
            flags ?? new JValue(1),
            0,
            0
        );
        var frame = new JObject
        {
            ["t"] = "s",
            ["s"] = new JArray { row },
        };
        if (ts.HasValue)
            frame["ts"] = ts.Value;
        return frame;
    }

    static void Composition()
    {
        var clock = new CombatClock();
        Yes(!clock.TryRenderMilliseconds(4, out _), "clock unknown fails closed");
        clock.Observe(200000.37, 4);
        Yes(clock.TryRenderMilliseconds(4.23, out double rt), "observed clock is known");
        Near(rt, 200100.37, "unrounded srvNow minus 130");
        Near(clock.ShotMilliseconds(4.23, 0), 200100, "original rounded Shot unchanged");
        clock.Observe(199990.37, 4.1);
        Near(clock.ShotMilliseconds(4.1, 0), 199968, "downward .02 smoothing retained");
        var frames = Fixture("remote-motion-session.json");
        using var session = new Session("http://127.0.0.1:18092", 4); // never Connect
        session.Connected = true; // offline recorded frames only
        var game = new Game(session);
        Send(session, game, (JObject)frames["welcome"], 1);
        Send(session, game, (JObject)frames["match"], 2);
        game.World.Ready = true;
        game.Playing = true; // no voxel download/reconciliation in fixture
        var ship = game.Ships[9];
        Yes(
            !ship.Samples[0].ServerMilliseconds.HasValue && ship.Samples[0].Velocity.HasValue,
            "info.v has no invented timestamp"
        );
        Yes(!game.TryRemotePose(9, 4, out _), "unknown clock rejects info pose");
        var own = game.Predictor.State.Position;
        Send(session, game, Snap(200000.37, 100), 4);
        Send(session, game, Snap(200200.37, 140, new JValue(40)), 4.2);
        Yes(game.TryRemotePose(9, 4.23, out var pose), "admitted snapshot sampled");
        Near(pose.P.X, 120, "interpolated real position");
        Near(pose.Velocity.Value.X, 30, "interpolated real velocity");
        Near(pose.ServerMilliseconds.Value, 200100.37, "Game uses unrounded render time");
        Yes(!game.TryRemotePose(7, 4.23, out _), "local cannot be a remote");
        Yes(
            game.Predictor.State.Position.X == own.X && game.Predictor.State.Position.Z == own.Z,
            "remote sampling does not mutate local prediction"
        );
        Send(session, game, Snap(200300.37, 160, JValue.CreateNull()), 4.3);
        Yes(!game.TryRemotePose(9, 4.35, out _), "unknown newest V blocks old known suffix");
        Send(session, game, Snap(null, 170), 4.4);
        Yes(!game.TryRemotePose(9, 4.45, out _), "unknown newest time blocks old known suffix");
        Send(session, game, Snap(200500.37, 180), 4.5);
        Yes(game.TryRemotePose(9, 4.55, out _), "new known suffix available");
        Send(session, game, Snap(200600.37, 190, null, new JValue(1.0)), 4.6);
        Yes(
            ship.SnapshotFlags == null && !game.TryRemotePose(9, 4.65, out _),
            "float flags unknown, no stale alive"
        );
        Send(session, game, Snap(200610.37, 192, null, new JValue("1")), 4.61);
        Yes(
            ship.SnapshotFlags == null && !game.TryRemotePose(9, 4.66, out _),
            "string flags unknown, no stale alive"
        );
        Send(session, game, Snap(200620.37, 194, null, new JValue(true)), 4.62);
        Yes(
            ship.SnapshotFlags == null && !game.TryRemotePose(9, 4.67, out _),
            "boolean flags unknown, no stale alive"
        );
        Send(session, game, Snap(200700.37, 200, null, new JValue(129)), 4.7);
        Yes(ship.Hidden && !game.TryRemotePose(9, 4.75, out _), "enemy cloak blocks old pose");
        int oldCount = ship.Samples.Count;
        Send(session, game, Snap(200800.37, 220), 4.8);
        Yes(
            !ship.Hidden && ship.Samples.Count == 1 && oldCount > 1,
            "unhide clears concealed history"
        );
        Send(session, game, Snap(200900.37, 220, null, new JValue(0)), 4.9);
        Yes(!game.TryRemotePose(9, 4.95, out _), "latest dead overrides delayed alive");
        Send(session, game, Snap(201000.37, 230), 5);
        Send(
            session,
            game,
            new JObject
            {
                ["t"] = "e",
                ["e"] = new JArray { new JArray("sp", 9, 0, 0, 0, 0, 0, 0, 0, 2) },
            },
            5.01
        );
        Yes(
            !game.TryRemotePose(9, 5.01, out _) && ship.SnapshotFlags == null,
            "respawn invalidates motion"
        );
        Send(session, game, Snap(201050.37, 240), 5.05);
        Yes(
            game.TryRemotePose(9, 5.08, out _)
                && ship.Samples[ship.Samples.Count - 1].ScopeSpawn == 2,
            "fresh snapshot binds to witnessed spawn, not a per-row wire spawn"
        );
        game.CaptureTetherOwnerFrame(5.08);
        var skill = game.Predictor.State.Skill;
        skill.Accept(new JArray(0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 9));
        Yes(
            game.Predictor.TetherOwnerPose(skill).HasValue,
            "post-Pump frame capture provides scoped owner"
        );
        var captured = game.Predictor.TetherOwnerPose(skill).Value;
        Send(session, game, Snap(201100.37, 260), 5.1);
        Near(
            game.Predictor.TetherOwnerPose(skill).Value.X,
            captured.X,
            "new Pump retains prior-frame pose for replay"
        );
        skill.TetherOwnerId = 9007199254740991L;
        Yes(
            !game.Predictor.TetherOwnerPose(skill).HasValue,
            "oversized owner never aliases by cast"
        );
        skill.TetherOwnerId = 9;
        game.Playing = false;
        Yes(
            !game.TryRemotePose(9, 5.12, out _) && !game.Predictor.TetherOwnerPose(skill).HasValue,
            "playing gate"
        );
        game.Playing = true;
        Send(session, game, (JObject)frames["left"], 5.2);
        Yes(
            !game.TryRemotePose(9, 5.2, out _) && ship.SnapshotFlags == null,
            "left invalidates detached actor"
        );
        var match = (JObject)frames["match"].DeepClone();
        match["mid"] = 271;
        Send(session, game, match, 5.3);
        Yes(
            !ReferenceEquals(game.Ships[9], ship) && !game.TryRemotePose(9, 5.3, out _),
            "new MID/world creates new actor"
        );
        session.Generation++;
        Yes(!game.TryRemotePose(9, 5.31, out _), "generation gate before Pump");
        game.Pump(5.32);
        Yes(game.Ships.Count == 0, "generation reset removes actors");
    }

    static void Equal(V3 actual, JToken expected, string name)
    {
        var v = Vec(expected);
        Near(actual.X, v.X, name + " x");
        Near(actual.Y, v.Y, name + " y");
        Near(actual.Z, v.Z, name + " z");
    }

    static JObject Restore(JObject initial) =>
        new JObject
        {
            ["t"] = "m",
            ["sp"] = 1,
            ["ack"] = 0,
            ["p"] = initial["p"].DeepClone(),
            ["v"] = initial["v"].DeepClone(),
            ["av"] = initial["av"].DeepClone(),
            ["q"] = initial["q"].DeepClone(),
            ["be"] = initial["be"].DeepClone(),
            ["bcd"] = 0,
            ["thr"] = 0,
            ["eo"] = false,
            ["gd"] = false,
            ["park"] = 0,
            ["nativeFlight"] = new JObject
            {
                ["speed"] = initial["speed"].DeepClone(),
                ["turn"] = initial["turn"].DeepClone(),
                ["radius"] = initial["radius"].DeepClone(),
                ["landingHeight"] = initial["landing"].DeepClone(),
                ["hub"] = true,
                ["boosting"] = false,
                ["free"] = 0,
                ["handling"] = new JObject { ["turn"] = 1, ["brake"] = 1 },
            },
            ["sk"] = initial["sk"].DeepClone(),
        };

    static JObject OwnerSnap(double ts, double x, int velocity) =>
        new JObject
        {
            ["t"] = "s",
            ["ts"] = ts,
            ["s"] = new JArray
            {
                new JArray(9, x, 50, -100, 0, 0, 0, 1, velocity, 0, 0, 100, 0, 1, 0, 0),
            },
        };

    static void TetherReplay()
    {
        var tether = (JObject)Fixture("remote-motion-parity.json")["tether"];
        var initial = (JObject)tether["initial"];
        var output = (JArray)tether["outputs"];
        var frames = Fixture("remote-motion-session.json");
        using var session = new Session("http://127.0.0.1:18092", 4); // never Connect
        session.Connected = true;
        var game = new Game(session);
        Send(session, game, (JObject)frames["welcome"], 1);
        Send(session, game, (JObject)frames["match"], 2);
        game.World.Ready = true;
        game.Playing = true;
        var state = game.Predictor.State;
        state.Position = Vec(initial["p"]);
        state.Velocity = Vec(initial["v"]);
        state.Angular = Vec(initial["av"]);
        state.Rotation = Rot(initial["q"]);
        state.Speed = (double)initial["speed"];
        state.Turn = (double)initial["turn"];
        state.Radius = (double)initial["radius"];
        state.LandingHeight = (double)initial["landing"];
        state.Energy = (double)initial["be"];
        state.Skill.Accept(initial["sk"]);
        Send(session, game, OwnerSnap(200000.37, 100, 20), 4);
        Send(session, game, OwnerSnap(200200.37, 140, 40), 4.2);
        // Browser order: Pump -> interpolate/capture once -> all fixed steps.
        game.CaptureTetherOwnerFrame(4.23);
        Equal(
            game.Predictor.TetherOwnerPose(state.Skill).Value,
            tether["firstOwner"],
            "original owner capture"
        );
        var command = new Command { Throttle = .6 };
        for (int i = 0; i < 2; i++)
        {
            game.Step(command);
            Equal(game.Predictor.State.Position, output[i]["p"], "original forward " + i);
            Equal(game.Predictor.State.Velocity, output[i]["v"], "original velocity " + i);
        }
        Yes(game.Predictor.Pending.Count == 2, "two admitted pending commands");
        var bind = game.Predictor.TetherOwnerPose;
        int calls = 0;
        V3 firstReplay = new V3();
        game.Predictor.TetherOwnerPose = skill =>
        {
            if (++calls == 2)
                firstReplay = game.Predictor.State.Position;
            return bind(skill);
        };
        // Pump reconciliation uses the PRIOR captured frame, not a new Pump-time interpolation.
        Send(session, game, Restore(initial), 4.24);
        game.Predictor.TetherOwnerPose = bind;
        Yes(
            calls == 2 && game.Predictor.Pending.Count == 2 && game.Predictor.LastAck == 0,
            "each pending replay rebinds owner before Advance"
        );
        Equal(firstReplay, output[2]["p"], "first original replay");
        Equal(game.Predictor.State.Position, output[3]["p"], "second original replay");
        Send(session, game, OwnerSnap(200400.37, 180, 60), 4.4);
        Equal(
            game.Predictor.TetherOwnerPose(game.Predictor.State.Skill).Value,
            tether["firstOwner"],
            "Pump cannot resample prior capture"
        );
        game.CaptureTetherOwnerFrame(4.43);
        Equal(
            game.Predictor.TetherOwnerPose(game.Predictor.State.Skill).Value,
            tether["movingOwner"],
            "next frame captures moving browser owner"
        );
        game.Step(command);
        Equal(game.Predictor.State.Position, output[4]["p"], "next-frame original step");
    }

    static void Main()
    {
        OriginalParity();
        Composition();
        TetherReplay();
        Console.WriteLine(
            "PASS "
                + count
                + " actual installed Core remote-motion assertions (offline; no Unity/player/socket)"
        );
    }
}
