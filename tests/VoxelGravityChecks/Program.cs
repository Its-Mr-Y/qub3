using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.ProposedFishingRope;

static class Checks
{
    static int assertions;
    static void Check(bool ok, string label) { assertions++; if (!ok) throw new Exception(label); }
    static void Near(double got, double want, string label)
    {
        Check(!double.IsNaN(got) && !double.IsInfinity(got) && Math.Abs(got - want) <= 2e-9 * Math.Max(1, Math.Abs(want)),
            label + ": got " + got.ToString("R") + " expected " + want.ToString("R"));
    }
    static void Vector(V3 got, JToken want, string label)
    { Near(got.X, (double)want[0], label + ".x"); Near(got.Y, (double)want[1], label + ".y"); Near(got.Z, (double)want[2], label + ".z"); }
    static World ReadWorld(JArray stream, long epoch)
    {
        var w = new World { StrictSector = true, RaceExpected = true };
        w.BeginSectorEpoch(epoch, (int)stream[0]["mid"]);
        foreach (JObject frame in stream) w.Read(frame);
        Check(w.Ready && w.Edits.Ready, "strict world publication");
        return w;
    }
    static void Compare(FlightState state, JObject expected, string label)
    {
        Vector(state.Position, expected["p"], label + " position");
        Vector(state.Velocity, expected["v"], label + " velocity");
        Vector(state.Angular, expected["av"], label + " angular");
        Vector(state.Gravity, expected["gravity"], label + " gravity");
        Check(state.GravityCarry == ((bool?)expected["nativeFlight"]["gravityCarry"] ?? false), label + " flyby state");
        var q = expected["q"];
        Near(state.Rotation.X, (double)q[0], label + " qx"); Near(state.Rotation.Y, (double)q[1], label + " qy");
        Near(state.Rotation.Z, (double)q[2], label + " qz"); Near(state.Rotation.W, (double)q[3], label + " qw");
        Near(state.Energy, (double)expected["be"], label + " energy"); Near(state.Cooldown, (double)expected["bcd"], label + " cooldown");
        Near(state.Throttle, (double)expected["thr"], label + " throttle");
        Check(state.EngineOff == (bool)expected["eo"], label + " engines");
    }
    static void Main(string[] args)
    {
        var fixture = JObject.Parse(File.ReadAllText(args.Length > 0 ? args[0] : ".test-runs/voxel-gravity.json"));
        foreach (var property in ((JObject)fixture["densities"]).Properties())
            Near(VoxelGravity.Density(property.Name), (double)property.Value, "density " + property.Name);
        var constants = fixture["constants"];
        Near(VoxelGravity.G, (double)constants["G"], "G");
        Near(VoxelGravity.Softening, (double)constants["softening"], "softening");
        Near(VoxelGravity.RadiusSoftening, (double)constants["radiusSoftening"], "radius softening");
        Near(VoxelGravity.MaxAccel, (double)constants["maxAccel"], "clamp");
        Near(VoxelGravity.DebrisAccel, (double)constants["debrisAccel"], "debris accel");
        Near(VoxelGravity.DebrisSpeed, (double)constants["debrisSpeed"], "debris speed");
        Near(VoxelGravity.DebrisDamping, (double)constants["debrisDamping"], "debris damping");
        Near(VoxelGravity.DebrisRadius, (double)constants["debrisRadius"], "debris radius");
        foreach (JArray row in (JArray)fixture["materials"])
            Check(VoxelGravity.Material((string)row[0], (int)row[1], (int)row[2], (int)row[3]) == (string)row[4], "ore identity parity");
        var massWorld = ReadWorld((JArray)fixture["stream"], 1);
        Check(massWorld.Sector == "gravlab" && massWorld.GravityEnabled && massWorld.GravityScale > 0,
            "range admitted with gravity");
        Check(massWorld.RaceCourse == null && massWorld.Gates.Count == 1
            && (string)massWorld.Gates[0]["to"] == "hub", "non-race range has a return gate");
        Check(!SectorNotices.IsSafe(massWorld.Sector) && !SectorNotices.IsPvp(massWorld.Sector),
            "range permits practice drones and keeps PvP disabled");
        Check(massWorld.Bodies.Count(b => b.SourceKind == "asteroid") == 40
            && massWorld.Bodies.Single(b => b.SourceKind == "hulk").SourceId == 1000,
            "strict world includes the belt and Meridian");
        Check(ProposedFishingWorldRockBridge.TryCapture(massWorld, massWorld.DeclaredBodyCount,
            () => massWorld.Ready && massWorld.Edits.WorldEpoch == 1, out var captured, out var reason),
            "strict range rock publication " + reason);
        captured.Retire();
        foreach (JObject row in (JArray)fixture["masses"])
        {
            var body = massWorld.Bodies.First(b => b.SourceId == (int)row["id"]);
            var properties = body.GravityMass("gravlab");
            Near(properties.Mass, (double)row["mass"], "body mass");
            Vector(properties.Moment, row["moment"], "body moment"); Vector(properties.Center(body.Position), row["center"], "body CoM");
        }
        var projectile = fixture["projectile"];
        var combat = new CombatPresentation();
        var ships = new System.Collections.Generic.Dictionary<int, RemoteShip> {
            [99] = new RemoteShip { Id = 99, Team = 0, Loadout = JObject.Parse("{wep:'rocket',wep2:'rocket'}") }
        };
        combat.Accept(new JArray("f", 99, projectile["p"].DeepClone(), new JArray(projectile["v"].DeepClone()), 0, 0), 0, ships, 99, Q4.Identity);
        Check(combat.BoltCount == 1, "real projectile presentation birth");
        int projectileFrames = 0;
        foreach (JObject row in (JArray)projectile["frames"])
        {
            combat.Tick(++projectileFrames / 60.0, ships, 99, default(V3), true, null, null, massWorld);
            Check(combat.BoltCount == 1, "projectile alive");
            Vector(combat.GetBolt(0).Position, row["p"], "projectile position");
            Vector(combat.GetBolt(0).Velocity, row["v"], "projectile velocity");
        }
        int frames = 0;
        foreach (JObject scenario in (JArray)fixture["cases"])
        {
            var world = ReadWorld((JArray)fixture["stream"], 1);
            var initial = (JObject)scenario["initial"];
            var predictor = new Predictor { World = world };
            predictor.State.Authoritative(initial);
            // Authoritative() replaces Skill's hull-independent state, while loadout
            // metadata is separately admitted in Game. No skills are used in this oracle.
            int frameIndex = 0;
            foreach (JObject frame in (JArray)scenario["frames"])
            {
                foreach (JArray edit in (JArray)frame["edits"])
                    world.Mine((int)edit[0], (int)edit[1], (bool)edit[2]);
                var command = Command.From((JArray)frame["command"]);
                predictor.Predict(command);
                // Mimic an accepted no-correction ack, so Pending does not hit its
                // safety limit during the long source trajectory.
                predictor.Pending.Clear();
                Compare(predictor.State, (JObject)frame["expected"], (string)scenario["name"] + " frame " + frameIndex);
                frameIndex++; frames++;
            }
            // Restore midway through the powered portion of a flyby.
            if ((string)scenario["name"] == "planetoid-restart")
            {
                var restart = new Predictor { World = world, Sequence = 256, LastAck = 256 };
                restart.State.Authoritative((JObject)scenario["frames"][255]["expected"]);
                for (int i = 256; i <= 300; i++)
                    restart.Predict(Command.From((JArray)scenario["frames"][i]["command"]));
                var mid = (JObject)scenario["frames"][278]["expected"].DeepClone();
                mid["sp"] = 0; mid["ack"] = 279;
                Check(restart.Reconcile(mid), "restart ack accepted");
                Compare(restart.State, (JObject)scenario["frames"][300]["expected"], "powered flyby replay");
                Near(restart.Correction, 0, "matching restart ack");
            }
            // Every pending input is replayed using the same gravity path as live
            // prediction; an unchanged authoritative state must cause no correction.
            var sample = (JObject)((JArray)scenario["frames"])[20];
            world = ReadWorld((JArray)fixture["stream"], 2);
            predictor = new Predictor { World = world };
            predictor.State.Authoritative(initial);
            for (int i = 0; i < 25; i++) predictor.Predict(Command.From((JArray)scenario["frames"][i]["command"]));
            var ack = (JObject)((JObject)sample["expected"]).DeepClone(); ack["sp"] = 0; ack["ack"] = 21;
            Check(predictor.Reconcile(ack), "ack accepted");
            Compare(predictor.State, (JObject)scenario["frames"][24]["expected"], "pending replay");
            Near(predictor.Correction, 0, "no gravity correction for matching ack");
            world = ReadWorld((JArray)fixture["stream"], 5);
            for (int i = 0; i <= 130; i++) foreach (JArray edit in (JArray)scenario["frames"][i]["edits"])
                world.Mine((int)edit[0], (int)edit[1], (bool)edit[2]);
            predictor = new Predictor { World = world, Sequence = 101, LastAck = 101 };
            predictor.State.Authoritative((JObject)scenario["frames"][100]["expected"]);
            for (int i = 101; i <= 130; i++) predictor.Predict(Command.From((JArray)scenario["frames"][i]["command"]));
            ack = (JObject)scenario["frames"][110]["expected"].DeepClone(); ack["sp"] = 0; ack["ack"] = 111;
            Check(predictor.Reconcile(ack), "live mass loss ack accepted");
            Compare(predictor.State, (JObject)scenario["frames"][130]["expected"], "mined pending replay");
            Near(predictor.Correction, 0, "no correction during mined pending replay");
        }
        // Validate actual incremental Field mass: initial mined snapshots, late
        // duplicate removal, restoration, empty body, and exact integer moments.
        var testWorld = ReadWorld((JArray)fixture["stream"], 3);
        var first = testWorld.Bodies.First(b => b.SourceKind == "asteroid");
        var mass = first.GravityMass(testWorld.Sector); double original = mass.Mass; V3 moment = mass.Moment;
        for (int i = 0; i < first.Voxels.Count / 4; i++) { testWorld.Mine(first.SourceId, i, true); testWorld.Mine(first.SourceId, i, true); }
        Near(mass.Mass, 0, "fully mined mass"); Vector(mass.Moment, new JArray(0, 0, 0), "fully mined moments");
        for (int i = 0; i < first.Voxels.Count / 4; i++) testWorld.Mine(first.SourceId, i, false);
        Check(mass.Mass == original && mass.Moment.X == moment.X && mass.Moment.Y == moment.Y && mass.Moment.Z == moment.Z,
            "exact reversible integer mass and moments");
        var queued = new World { StrictSector = true };
        queued.BeginSectorEpoch(1, (int)fixture["stream"][0]["mid"]);
        foreach (JObject row in (JArray)fixture["stream"])
        {
            if ((bool?)row["end"] == true) queued.Mine(first.SourceId, 0, true);
            queued.Read(row);
        }
        var queuedBody = queued.Bodies.First(b => b.SourceId == first.SourceId);
        Check(queuedBody.IsMined(0) && queuedBody.GravityMass("gravlab").Mass < original,
            "initial snapshot mass removal is atomic with occupancy publication");
        var salvage = new NativeSalvage();
        salvage.Begin(1, 1, 41, "pilot", new JArray { new JArray(1, 0, 0, 750, 2, "", 0) });
        var wreck = salvage.Wrecks.First();
        Check(salvage.Event(new JArray("wk", 1, 10, 0, 700, 2, "", 0), 1, 1, 41), "moving salvage accepted");
        Check(ReferenceEquals(wreck, salvage.Wrecks.First()), "stable wreck interaction identity");
        Vector(wreck.Position, new JArray(10, 0, 700), "moving wreck position");
        Check(!salvage.Event(new JArray("wk", 1, 99, 0, 700, 2, "", 0), 2, 1, 41), "stale wreck scope rejected");
        var disabled = (JArray)fixture["stream"].DeepClone();
        disabled[0]["gravity"] = false; disabled[0]["gravityScale"] = 0;
        var off = ReadWorld(disabled, 4);
        Check(VoxelGravity.At(new V3(0, 0, 750), off).Length == 0, "gravity is a sector flag, not a hardcoded name");
        Console.WriteLine("PASS: " + frames + " JS/browser vs current Core gravity frames, replay, streamed planet and carrier, densities and reversible edits; " + assertions + " assertions, plus 120 actual projectile presentation frames.");
    }
}
