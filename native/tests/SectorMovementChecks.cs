using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using Qub3.Native;

// Compiles the production Flight/World directly. No alternate physics equations in tests.
internal static class SectorMovementChecks
{
    static void Require(bool yes, string reason)
    {
        if (!yes) throw new Exception(reason);
    }

    static string Sha(byte[] bytes)
    {
        using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    static void Near(double actual, double expected, double tolerance, string label)
    {
        Require(Math.Abs(actual - expected) < tolerance, label + " actual=" + actual + " source=" + expected);
    }

    static void Near(V3 actual, JToken expected, double tolerance, string label) =>
        Near((actual - FlightState.Vector(expected)).Length, 0, tolerance, label);

    public static int Main(string[] args)
    {
        try
        {
            if (args.Length != 1 && !(args.Length == 2 && args[1] == "--current")) throw new Exception("Supply repository root path");
            string root = args[0];
            string suffix = args.Length == 2 ? "-v325" : "";
            var fixture = JObject.Parse(File.ReadAllText(Path.Combine(root, "native/fixtures/sector-movement" + suffix + ".json")));
            if (suffix != "") CurrentFixtureReceipt.Verify(fixture, Path.Combine(root,"native/fixtures/sector-movement-v325.json"));
            Require(Sha(File.ReadAllBytes(Path.Combine(root, "shared.js"))) == (string)fixture["sharedSha256"], "shared source hash drift");
            string browser = File.ReadAllText(Path.Combine(root, "public/_partB.js"));
            int begin = browser.IndexOf("function applyCmd(s, c, replay) {", StringComparison.Ordinal);
            int end = browser.IndexOf("// authoritative state from the server:", begin, StringComparison.Ordinal);
            Require(begin >= 0 && end > begin, "browser applyCmd layout drift");
            Require(Sha(Encoding.UTF8.GetBytes(browser.Substring(begin, end - begin))) == (string)fixture["browserApplySha256"], "browser prediction source hash drift");
            Near(Flight.Step, (double)fixture["step"], 1e-15, "source tick");
            // A non-Hub ship may not replay commands against guessed free-boost state.
            var probe = (JObject)((JObject)((JArray)fixture["sections"])[0]["cases"][0])["initial"];
            var missing = (JObject)probe.DeepClone();
            ((JObject)missing["nativeFlight"]).Remove("free");
            bool refused = false;
            try { new FlightState().Authoritative(missing); }
            catch (InvalidOperationException) { refused = true; }
            Require(refused, "non-Hub snapshots must include free entitlement");
            ((JObject)missing["nativeFlight"])["hub"] = true;
            new FlightState().Authoritative(missing); // 1.2 Hub stays backward compatible.
            int count = 0, steps = 0;
            var sphereFixture = JObject.Parse(File.ReadAllText(Path.Combine(root, "native/fixtures/sector-sphere" + suffix + ".json")));
            Require((string)sphereFixture["sharedSha256"] == (string)fixture["sharedSha256"]
                && (string)sphereFixture["browserApplySha256"] == (string)fixture["browserApplySha256"], "arena source drift");
            // This separately labeled sphere fixture is a pure Body.Collide regression,
            // NOT an allowed native world mode/capability for Game.
            var cases = (JArray)fixture["sections"].DeepClone();
            cases.Add(((JArray)sphereFixture["sections"])[0].DeepClone());
            foreach (JObject section in cases)
            {
                string mode = (string)section["mode"];
                var world = new World();
                foreach (JObject message in (JArray)section["world"]) world.Read(message);
                Require(world.Ready && world.Bodies.Count == (mode == "arena-sphere" ? 1 : 2), mode + " source-generated bodies");
                Near(world.Bound, mode == "haven" ? 2600 : mode == "arena-sphere" ? 1000 : 3000, 1e-10, "sector bound");
                var bodies = (JArray)section["sourceBodies"];
                for (int i = 0; i < world.Bodies.Count; i++)
                {
                    var b = world.Bodies[i];
                    var source = bodies[i];
                    Require(b.Id == (int)source["id"] && b.Kind == (mode == "arena-sphere" ? "sphere" : "voxels"), mode + " source body kind/id");
                    if (mode != "arena-sphere") Require(b.Voxels.Count == (int)source["voxels"] * 4, mode + " packed voxel count");
                    Near(b.Position, source["position"], 1e-10, "source position");
                    Near(b.Radius, (double)source["radius"], 1e-10, "source radius");
                    // Source packVox uses signed Int8Array, not wire JSON ints or Int32Array.
                    var data = new byte[b.Voxels.Count];
                    for (int j = 0; j < b.Voxels.Count; j++) data[j] = unchecked((byte)b.Voxels[j]);
                    if (mode != "arena-sphere") Require(Sha(data) == (string)source["voxSha256"], mode + " source voxel content hash");
                }
                foreach (JObject test in (JArray)section["cases"])
                {
                    string label = (string)test["name"];
                    var state = new FlightState();
                    state.Authoritative((JObject)test["initial"]);
                    // Inject authoritative snapshot occupancy into this public collision hash set.
                    // Team20/15 owns production event/snapshot application; this validates only
                    // the predictor against already-applied mined cells, not wire ordering.
                    if (test["mined"] is JArray mined)
                        foreach (JArray row in mined)
                        {
                            Body body = world.Bodies.FirstOrDefault(b => b.Id == (int)row[0]);
                            Require(body != null && body.Kind == "voxels", label + " mined source body");
                            foreach (var token in (JArray)row[1])
                            {
                                int vi = (int)token;
                                Require(vi >= 0 && vi < body.Voxels.Count / 4, label + " mined index bound");
                                Require(body.SetFixtureSolid((body.Voxels[vi * 4], body.Voxels[vi * 4 + 1], body.Voxels[vi * 4 + 2]), false), label + " mined voxel was solid");
                            }
                        }
                    var commands = (JArray)test["commands"];
                    var expected = (JArray)test["expected"];
                    Require(expected.Count == commands.Count, label + " fixture frame count");
                    int corrections = 0;
                    for (int i = 0; i < commands.Count; i++)
                    {
                        Flight.Advance(state, Command.From((JArray)commands[i]));
                        var uncollided = state.Copy();
                        world.Collide(state);
                        if ((uncollided.Position-state.Position).Length>1e-8 || (uncollided.Velocity-state.Velocity).Length>1e-8) corrections++;
                        var e = expected[i];
                        string frame = label + " step " + (i + 1);
                        if (i == 0 && (label.Contains("cell-normal") || label.Contains("source-sphere-normal")))
                        {
                            // Engine-off free drift is known exactly: any correction here
                            // came from executed source collision (including face normals).
                            var free = FlightState.Vector(test["initial"]["p"])
                                + FlightState.Vector(test["initial"]["v"]) * Flight.Step;
                            Require((FlightState.Vector(e["p"]) - free).Length > .05, frame + " missing source collision impact");
                        }
                        Near(state.Position, e["p"], 1e-7, frame + " position");
                        Near(state.Velocity, e["v"], 1e-7, frame + " velocity");
                        Near(state.Angular, e["av"], 1e-8, frame + " angular");
                        var q = FlightState.Quaternion(e["q"]);
                        double dot = Math.Abs(state.Rotation.X * q.X + state.Rotation.Y * q.Y + state.Rotation.Z * q.Z + state.Rotation.W * q.W);
                        Near(dot, 1, 1e-11, frame + " orientation");
                        Near(state.Energy, (double)e["be"], 1e-10, frame + " energy");
                        Near(state.Cooldown, (double)e["bcd"], 1e-10, frame + " boost cooldown");
                        Near(state.Throttle, (double)e["thr"], 1e-10, frame + " throttle");
                        Require(state.EngineOff == (bool)e["eo"] && state.GearDown == (bool)e["gd"] && state.Parked == ((int)e["park"] > 0), frame + " gear/engine/park");
                        steps++;
                    }
                    if (suffix != "" && mode != "arena-sphere") Require(corrections == (int)test["collisionCorrections"], label + " executed collision coverage");
                    if (test["mined"] is JArray restore)
                        foreach (JArray row in restore)
                        {
                            Body body = world.Bodies.FirstOrDefault(b => b.Id == (int)row[0]);
                            foreach (var token in (JArray)row[1])
                            {
                                int vi = (int)token;
                                body.SetFixtureSolid((body.Voxels[vi * 4], body.Voxels[vi * 4 + 1], body.Voxels[vi * 4 + 2]), true);
                            }
                        }
                    count++;
                }
            }
            Console.WriteLine("PASS source-executed browser sector prediction: " + count + " cases / " + steps + " steps; independent source and geometry hashes");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine("FAIL " + error); return 1; }
    }
}
