using System;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using Qub3.Native;

// Standalone C#9 checker. Compile the actual production Core/MathD, Flight and World.
// Define SECTOR_COLLISION_WORLD_MINE only for the reviewed World.Mine implementation.
// Without it, mined tests use explicit public-Solid projection and do NOT certify wire mining.
internal static class SectorCollisionChecks
{
    const string SharedPin = "5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa";
    const string SerializerPin = "cab7f7b32df40cab40e4acfcfe82472cb667f84b02d2acf7e1c3b27d5859c2bf";

    static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static string Sha(byte[] bytes)
    {
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    static void Near(double actual, double expected, double tolerance, string label)
    {
        Require(!double.IsNaN(actual) && !double.IsInfinity(actual) && Math.Abs(actual - expected) <= tolerance,
            label + ": native=" + actual.ToString("R") + " source=" + expected.ToString("R") + " tolerance=" + tolerance);
    }

    static void Near(V3 actual, JToken expected, double tolerance, string label)
    {
        Near(actual.X, (double)expected[0], tolerance, label + ".x");
        Near(actual.Y, (double)expected[1], tolerance, label + ".y");
        Near(actual.Z, (double)expected[2], tolerance, label + ".z");
    }

    static World Load(JObject fixture, int? bodyId, V3 shift, double bound)
    {
        var world = new World();
#if SECTOR_COLLISION_WORLD_MINE
        world.StrictSector = true;
        world.BeginSectorEpoch(1, (int)fixture["wire"][0]["mid"]);
#endif
        foreach (JObject original in (JArray)fixture["wire"])
        {
            if (original["body"] is JObject body && (!bodyId.HasValue || (int)body["id"] != bodyId.Value)) continue;
            if (original["vox"] != null && (!bodyId.HasValue || (int)original["id"] != bodyId.Value)) continue;
            var message = (JObject)original.DeepClone();
            if ((bool?)message["begin"] == true)
            {
#if SECTOR_COLLISION_WORLD_MINE
                message["sector"] = fixture["mode"];
                message["clouds"] = new JArray();
                message["bodyCount"] = bodyId.HasValue ? 1 : 0;
                message["voxelIntegers"] = bodyId.HasValue ? (int)fixture["sourceBodies"][bodyId.Value]["voxels"] * 4 : 0;
#else
                message["bound"] = bound;
#endif
            }
            if (message["body"] is JObject b)
            {
#if SECTOR_COLLISION_WORLD_MINE
                b["id"] = 0; // Isolated world still obeys the real sequential-wire-ID contract.
                b["voxelIntegers"] = (int)fixture["sourceBodies"][bodyId.Value]["voxels"] * 4;
                if ((string)b["sourceKind"] == "asteroid") b["tint"] = 0; // Collision-independent test metadata.
#else
                var p = FlightState.Vector(b["p"]) + shift;
                b["p"] = new JArray(p.X, p.Y, p.Z);
#endif
            }
#if SECTOR_COLLISION_WORLD_MINE
            if (message["vox"] != null) message["id"] = 0;
#endif
            world.Read(message);
        }
#if SECTOR_COLLISION_WORLD_MINE
        // Far-origin is a pure collision numeric test, not a claim that 1e9 wire
        // coordinates pass the production transport's intentionally bounded schema.
        world.Bound = bound;
        foreach (var body in world.Bodies) body.Position += shift;
#endif
        Require(world.Ready, "world never completed");
        Require(world.Bodies.Count == (bodyId.HasValue ? 1 : 0), "isolated source body count");
        return world;
    }

#if SECTOR_COLLISION_VOXEL_EDITS
    static World editWorld;
    static SectorVoxelEdits edits;
#endif

    static void Cell(World world, Body body, JObject source, int index, bool removed)
    {
        Require(index >= 0 && index < body.Voxels.Count / 4, "fixture mined index out of range");
#if SECTOR_COLLISION_VOXEL_EDITS
        if (!object.ReferenceEquals(editWorld, world))
        {
            edits = new SectorVoxelEdits();
            edits.Begin(1, world.Mid);
            edits.RegisterField(1, world.Mid, (int)source["sourceId"], body.Id, body.Voxels, body.Solid);
            Require(edits.Complete(1, world.Mid), "actual authoritative edit helper completion");
            editWorld = world;
        }
        edits.Apply(1, world.Mid, (int)source["sourceId"], index, removed);
#elif SECTOR_COLLISION_WORLD_MINE
        world.Mine((int)source["sourceId"], index, removed);
#else
        // This explicit baseline-only projection tests World.Collide on actual mined
        // geometry, not protocol handling. It never impersonates a production Mine API.
        int i = index * 4;
        var key = (body.Voxels[i], body.Voxels[i + 1], body.Voxels[i + 2]);
        if (removed) body.Solid.Remove(key);
        else body.Solid.Add(key);
#endif
    }

    static void Mine(World world, JObject fixture, int? id, JArray gone)
    {
        if (!id.HasValue) return;
        var body = world.Bodies[0];
        var source = (JObject)fixture["sourceBodies"][id.Value];
        if ((string)source["sourceKind"] == "hulk") return; // Original goneOf always ignores hulks.
        foreach (JToken index in gone) Cell(world, body, source, (int)index, true);
    }

    static void CheckGeometry(JObject fixture)
    {
        foreach (JObject source in (JArray)fixture["sourceBodies"])
        {
            int id = (int)source["id"];
            var world = Load(fixture, id, new V3(), 1e12);
            var body = world.Bodies[0];
            #if SECTOR_COLLISION_WORLD_MINE
            Require(body.Id == 0 && body.Kind == "voxels", "isolated sequential source body id/kind");
#else
            Require(body.Id == id && body.Kind == "voxels", "source body id/kind");
#endif
            Require(body.Voxels.Count == (int)source["voxels"] * 4, "source packed voxel count");
            Near(body.Position, source["position"], 1e-10, "source body position");
            Near(body.Radius, (double)source["radius"], 1e-10, "source body radius");
            var bytes = new byte[body.Voxels.Count];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = unchecked((byte)body.Voxels[i]);
            Require(Sha(bytes) == (string)source["voxSha256"], "source Int8 voxel hash mismatch");
            Require(body.Solid.Count == body.Voxels.Count / 4, "all source cells indexed exactly once");
#if SECTOR_COLLISION_WORLD_MINE
            if ((string)source["sourceKind"] == "hulk")
            {
                bool rejected = false;
                try { world.Mine((int)source["sourceId"], 0, true); }
                catch (InvalidOperationException) { rejected = true; }
                Require(rejected, "production mining must reject a hulk source id");
            }
#endif
        }
    }

    public static int Main(string[] args)
    {
        try
        {
            Require(args.Length == 1 || (args.Length == 2 && args[1] == "--current"), "Supply repository root path");
            string root = Path.GetFullPath(args[0]);
            bool current = args.Length == 2;
            string suffix = current ? "-v325" : "";
            string sharedHash = Sha(File.ReadAllBytes(Path.Combine(root, "shared.js")));
            if (!current) Require(sharedHash == SharedPin, "pinned shared.js source drift");
            // Historical mode retains its original immutable source and serializer pins.
            // --current uses independently source-executed v325 geometry and exact current receipts.
            int cases = 0, cells = 0, sourceSweeps = 0;
            foreach (string mode in new[] { "haven", "drift", "rim" })
            {
                var fixture = JObject.Parse(File.ReadAllText(Path.Combine(root, "native/fixtures/sector-collision-" + mode + suffix + ".json")));
                Require((int)fixture["schema"] == (current ? 2 : 1) && (string)fixture["mode"] == mode, "fixture mode/schema");
                if (current) {
                    CurrentFixtureReceipt.Verify(fixture,Path.Combine(root,"native/fixtures/sector-collision-" + mode + suffix + ".json"));
                    Require((string)fixture["sourceHashes"]["shared.js"] == sharedHash, "current shared receipt drift");
                    Require((string)fixture["sourceHashes"]["native-protocol.cjs"] == Sha(File.ReadAllBytes(Path.Combine(root,"native-protocol.cjs"))), "current serializer receipt drift");
                } else Require((string)fixture["pins"]["shared"] == SharedPin && (string)fixture["pins"]["worldSerializer"] == SerializerPin, "fixture pin drift");
                Require((bool)fixture["nativeSweepCoverage"] == false, "do not claim native projectile sweep parity");
                CheckGeometry(fixture);
                foreach (JObject test in (JArray)fixture["cases"])
                {
                    string label = mode + "/" + (string)test["name"];
                    int? id = (int?)test["body"];
                    var shift = FlightState.Vector(test["shift"]);
                    var world = Load(fixture, id, shift, (double)test["bound"]);
                    Mine(world, fixture, id, (JArray)test["mined"]);
                    if (test["restoreIndex"].Type != JTokenType.Null && id.HasValue && (string)fixture["sourceBodies"][id.Value]["sourceKind"] == "asteroid")
                    {
                        var source = (JObject)fixture["sourceBodies"][id.Value];
                        int restoredIndex = (int)test["restoreIndex"];
                        Cell(world, world.Bodies[0], source, restoredIndex, true);
                        Cell(world, world.Bodies[0], source, restoredIndex, false);
                    }
                    var initial = test["initial"];
                    var s = new FlightState { Position = FlightState.Vector(initial["p"]), Velocity = FlightState.Vector(initial["v"]), Radius = (double)initial["radius"], Hub = false };
                    world.Collide(s);
                    // Source and native retain doubles at far origin; the 2um allowance
                    // accounts for JS hypot vs C# sqrt/cancellation, not float rebasing.
                    double tolerance = shift.Length > 1e8 ? 2e-6 : 2e-9;
                    Near(s.Position, test["expected"]["p"], tolerance, label + " position/normal");
                    Near(s.Velocity, test["expected"]["v"], tolerance, label + " velocity/normal");
                    cases++;
                }
                foreach (JObject test in (JArray)fixture["occupancy"])
                {
                    int id = (int)test["body"];
                    var world = Load(fixture, id, new V3(), 1e12);
                    Mine(world, fixture, id, (JArray)test["mined"]);
                    var c = test["cell"];
                    Require(world.Bodies[0].Solid.Contains(((int)c[0], (int)c[1], (int)c[2])) == (bool)test["solid"], mode + " native occupancy differs from actual voxSolid");
                    cells++;
                }
                sourceSweeps += ((JArray)fixture["sweeps"]).Count;
            }
#if SECTOR_COLLISION_VOXEL_EDITS
            const string mining = "production SectorVoxelEdits shared collision occupancy remove/restore";
#elif SECTOR_COLLISION_WORLD_MINE
            const string mining = "production World.Mine remove/restore";
#else
            const string mining = "baseline Solid projection ONLY (live mined protocol NOT certified)";
#endif
            Console.WriteLine("PASS native World.Collide: " + cases + " source-executed collision cases / " + cells + " occupancy checks; " + mining);
            Console.WriteLine("GAP: " + sourceSweeps + " hitsWorld segment/point cases are source-only; no native sweep API at this checkpoint. Crash callbacks are Node-authoritative and not native damage tests.");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine("FAIL " + error); return 1; }
    }
}
