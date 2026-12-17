using System;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    public static class GreenhouseOrbitChecks
    {
        static void Require(bool condition, string label)
        {
            if (!condition) throw new InvalidDataException("GreenhouseOrbitChecks: " + label);
        }

        static void VerifyApproach(Mesh mesh, bool exterior)
        {
            var vertices = mesh.vertices;
            if (exterior)
                foreach (var p in vertices)
                    Require(p.x >= -220 && p.x <= 220 && p.y >= -132 && p.y <= 142 && p.z >= -60 && p.z <= 190,
                        "art envelope " + p.ToString("F4"));
            var t = mesh.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                var a = vertices[t[i]];
                var b = vertices[t[i + 1]];
                var c = vertices[t[i + 2]];
                Require(Math.Min(a.x, Math.Min(b.x, c.x)) > 20 || Math.Max(a.x, Math.Max(b.x, c.x)) < -20
                    || Math.Min(a.y, Math.Min(b.y, c.y)) > 20 || Math.Max(a.y, Math.Max(b.y, c.y)) < -20,
                    "obstruction in the two-sided 40 x 40 m approach corridor");
            }
        }

        public static void Run()
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-orbitFixture");
            Require(index >= 0 && index + 1 < args.Length, "pass JS vectors via -orbitFixture");
            var rows = JArray.Parse(File.ReadAllText(args[index + 1]));
            var parent = new GameObject("Orbit check parent");
            var art = new GreenhouseView(parent.transform);
            art.Exterior();
            var world = new World { Sector = "hub", Mid = 7, Ready = true,
                Gates = new JArray(new JObject { ["to"] = "greenhouse", ["p"] = new JArray(0, 220, 1860) }) };
            var ring = SectorGateVisual.Build(parent.transform, world.Gates, new V3());
            var navigation = new SectorNavigation();
            try
            {
                foreach (JObject row in rows)
                {
                    double epoch = (double)row["epoch"], ts = (double)row["ts"];
                    var expected = FlightState.Vector(row["p"]);
                    var received = World.GreenhouseOrbit(epoch, ts, out double yaw);
                    Require((received - expected).Length < 1e-8 && Math.Abs(yaw - (double)row["yaw"]) < 1e-12,
                        "JS/native agreement at " + ts);
                }
                // The route oracle's envelope must contain the actual render vertices;
                // triangle bounds must also leave the centerline open from either side.
                foreach (var filter in art.Root.GetComponentsInChildren<MeshFilter>()) VerifyApproach(filter.sharedMesh, true);
                foreach (var filter in ring.GetComponentsInChildren<MeshFilter>()) VerifyApproach(filter.sharedMesh, false);
                var ringMesh = ring.GetComponentInChildren<MeshFilter>().sharedMesh;
                const long start = 1797494400000;
                Require(!world.ObserveGateOrbit(new JObject { ["mid"] = 8, ["epoch"] = start, ["ts"] = start }, 100), "stale MID rejected");
                Require(world.ObserveGateOrbit(new JObject { ["mid"] = 7, ["epoch"] = start, ["ts"] = start - 5000 }, 100), "schedule receipt");
                Require(!world.ObserveGateOrbit(new JObject { ["mid"] = 7, ["epoch"] = start + 1, ["ts"] = start }, 105), "cannot replace epoch");
                Require(!world.ObserveGateOrbit(new JObject { ["mid"] = 7, ["epoch"] = start, ["ts"] = start - 6000 }, 106), "cannot replay old clock");
                for (int i = 0; i < 4; i++)
                {
                    double now = 115 + (i + 1) * 450;
                    world.AdvanceGateOrbit(now);
                    var origin = i % 2 == 0 ? new V3() : new V3(1000, -2000, 3000);
                    var ringOrigin = WorldView.Position(origin);
                    ring.transform.localPosition = ringOrigin; // compare in wire-origin coordinates
                    ring.MoveGreenhouse(world, origin);
                    art.MoveExterior(world);
                    var mesh = ring.transform.GetChild(0);
                    Require(Vector3.Distance(mesh.position, art.Root.position) < .001f, "exterior/ring rebase parity");
                    Require(ringMesh == ring.GetComponentInChildren<MeshFilter>().sharedMesh, "no mesh recreation");
                    var source = world.GardenGatePosition;
                    navigation.Update(world, "hub", new V3(0, 300, 0), new Q4(0, 0, 0, 1), true, now);
                    Require(navigation.Gates.Count == 1 && (navigation.Gates[0].Position - source).Length < 1e-6, "HUD marker");
                    var dot = NativeStarMap.GardenMapPoint(source, Vector2.zero, 1f / 1860);
                    Require(Vector2.Distance(dot, new Vector2((float)(source.X / 1860), (float)(-source.Z / 1860))) < 1e-6f,
                        "Hub-local Star Map marker");
                }
                var watch = Stopwatch.StartNew();
                for (int i = 0; i < 10000; ++i)
                {
                    world.AdvanceGateOrbit(1915 + i / 60.0);
                    ring.MoveGreenhouse(world, new V3());
                    art.MoveExterior(world);
                }
                UnityEngine.Debug.Log($"ORBIT NATIVE PASS: {rows.Count} JS vectors, four cardinal phases, ring/exterior/rebase, HUD/map; "
                    + $"10000 pose+transform updates in {watch.Elapsed.TotalMilliseconds:F2} ms (headless CPU only)");
            }
            finally
            {
                art.Dispose();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }
    }
}
