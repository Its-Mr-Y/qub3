using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEditor;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    // Edit-mode entry for coordinator; workers do not launch Unity Editor/player.
    public static class SectorRenderChecks
    {
        static void Assert(bool ok, string message)
        {
            if (!ok) throw new Exception("Sector renderer: " + message);
        }

        static void Near(Color a, Color b, string label)
        {
            Assert(Mathf.Abs(a.r - b.r) < 2e-6f && Mathf.Abs(a.g - b.g) < 2e-6f
                && Mathf.Abs(a.b - b.b) < 2e-6f, label + " color mismatch " + a + " != " + b);
        }

        static World WorldFor(string sector, JObject catalog, JObject clouds)
        {
            var world = new World { Sector = sector, VoxelSize = 1.5 };
            var gates = new JArray();
            foreach (JObject gate in (JArray)catalog["sectors"][sector]["gates"])
                gates.Add(new JObject { ["to"] = gate["to"].DeepClone(),
                    ["p"] = gate["position"].DeepClone() });
            world.Gates = gates;
            var wireClouds = new JArray();
            foreach (JObject cloud in (JArray)clouds[sector])
                wireClouds.Add(new JObject { ["id"] = cloud["id"].DeepClone(),
                    ["p"] = cloud["center"].DeepClone(), ["r"] = cloud["radius"].DeepClone(),
                    ["kind"] = "gas" });
            world.Clouds = wireClouds;
            return world;
        }

        public static void Run()
        {
            Assert(!EditorApplication.isPlaying, "must run in Edit mode");
            var catalogAsset = Resources.Load<TextAsset>(CurrentSectorResources.Path("catalog"));
            var cloudsAsset = Resources.Load<TextAsset>(CurrentSectorResources.Path("clouds"));
            var gatesAsset = Resources.Load<TextAsset>(CurrentSectorResources.Path("gate"));
            Assert(catalogAsset && cloudsAsset && gatesAsset, "source catalog/gate/cloud imports missing");
            var catalog = JObject.Parse(catalogAsset.text);
            CurrentSectorResources.ValidateCatalog(catalog);
            var clouds = JObject.Parse(cloudsAsset.text);
            var gates = JObject.Parse(gatesAsset.text);
            Assert(Shader.Find("QUB3/SectorCloud"), "cloud material shader missing");
            Assert(gates["variants"]["red"] != null, "PvP red gate variant missing");
            // Source _partA.js rockCell palette/noise are exercised through the actual helper meshes.
            var samples = SectorVoxelMeshBuilder.Build(new[] { 0,0,0,0, 3,7,5,3 }, 0);
            try
            {
                var surface = samples.Single(part => !part.IsGlow).Mesh.colors[0];
                var ore = samples.Single(part => part.IsGlow).Mesh.colors[0];
                Near(surface, new Color(.46f, .43f, .40f) * .78f, "plain asteroid");
                Near(ore, new Color(.72f, .35f, 1f), "ore glow");
            }
            finally { foreach (var part in samples) OwnedUnityResources.Release(part.Mesh); }
            Material previousSky = RenderSettings.skybox;
            GameObject host = null;
            try
            {
                host = new GameObject("Sector render check host");
                var view = host.AddComponent<WorldView>();
                view.InitializeForEditorChecks();
                foreach (string sector in CurrentSectorResources.Names)
                {
                    var world = WorldFor(sector, catalog, clouds);
                    view.Build(world);
                    Assert(view.VisualReady, "zero-rock world should have no pending meshes");
                    Assert(Shader.GetGlobalColor("_Qub3Fog") ==
                        OriginalArt.ColorOf("#" + (string)catalog["sectors"][sector]["fog"]),
                        "source fog changed for " + sector);
                    Assert(GameObject.Find("Gate to " + (sector == "hub" ? "rim" : "hub")),
                        "source voxel gate missing in " + sector);
                    Assert((GameObject.Find("hub") != null) == (sector == "hub"),
                        "phantom Hub model in " + sector);
                    view.Clear();
                }
                // Mesher receives source ordinal removals (not packed-integer offsets).
                var removed = new HashSet<int> { 1, 2 };
                var packed = new[] { 0,0,0,0, 1,0,0,2, 0,1,0,0, 1,1,0,2 };
                var original = SectorVoxelMeshBuilder.BuildCoarse(packed, 2, 1.5f, removed);
                try { Assert(original.Count == 0, "two surviving cells must not become a phantom coarse block"); }
                finally { foreach (var part in original) OwnedUnityResources.Release(part.Mesh); }
                var asteroid = new Body { Kind = "voxels", SourceKind = "asteroid", Tint = 2,
                    Position = new V3(10, 0, -10), Id = 7, SourceId = 7 };
                asteroid.Add(new JArray(packed), 0);
                var rockWorld = WorldFor("haven", catalog, clouds);
                rockWorld.AddFixtureBody(asteroid);
                var rockParent = new GameObject("One authoritative source rock");
                try
                {
                    var sectorView = new SectorView(rockWorld, rockParent, "haven");
                    Assert(!sectorView.InitialReady, "initial rock art must not claim ready before Tick");
                    sectorView.Tick(new V3(2000, 0, 0));
                    Assert(sectorView.InitialReady, "mandatory rock surface not installed");
                    var mesh = rockParent.GetComponentsInChildren<MeshFilter>(true)
                        .Select(f => f.sharedMesh).Where(m => m).ToArray();
                    Assert(mesh.Length > 0 && mesh.All(m => m), "source rock generated no owned mesh");
                    sectorView.VoxelChanged(7);
                    Assert(mesh.All(m => !m), "affected old rock meshes survived invalidation");
                    sectorView.Tick(new V3(2000,0,0));
                    Assert(rockParent.GetComponentsInChildren<MeshFilter>(true).Length > 0,
                        "one-body edit did not rebuild source surface");
                    asteroid.Position = new V3(1e9 + .0123, 0, -1e9 + .0789);
                    sectorView.Rebase(new V3(1e9, 0, -1e9));
                    // Subtract as double before float conversion, preserving cm-scale offsets.
                    var rock = rockParent.transform.Find("Authoritative asteroid 7");
                    Assert(rock && Math.Abs(rock.localPosition.x - .0123) < 1e-6
                        && Math.Abs(rock.localPosition.z + .0789) < 1e-6,
                        "source rock far-origin centimeter rebase failed");
                }
                finally
                {
                    foreach (var owner in rockParent.GetComponentsInChildren<OwnedUnityResources>(true))
                        owner.ReleaseMeshes();
                    UnityEngine.Object.DestroyImmediate(rockParent);
                }
                var batchWorld = WorldFor("haven", catalog, clouds);
                for (int i = 0; i < 17; i++)
                {
                    var body = new Body { Kind = "voxels", SourceKind = "asteroid", Tint = 2,
                        Id = i, SourceId = i, Position = new V3(i * 20, 0, 0) };
                    body.Add(new JArray(packed), 0);
                    batchWorld.AddFixtureBody(body);
                }
                var batchParent = new GameObject("Bounded source mesh scheduling check");
                try
                {
                    var batchView = new SectorView(batchWorld, batchParent, "haven");
                    int ticks = 0;
                    while (!batchView.InitialReady && ticks++ < 17)
                    {
                        int before = batchView.InitialCompleted;
                        batchView.Tick(new V3(2000, 0, 0));
                        int count = batchView.InitialCompleted - before;
                        Assert(count >= 1 && count <= 8, "initial batch must make bounded real progress");
                        Assert(batchView.InitialReady == (batchView.InitialCompleted == 17),
                            "batch may not grant readiness before every original surface exists");
                    }
                    Assert(batchView.InitialReady, "bounded batch failed to finish finite work");
                    Assert(batchWorld.Bodies.All(b => b.Voxels.SequenceEqual(packed)),
                        "presentation scheduling changed authoritative source cells");
                }
                finally
                {
                    foreach (var owner in batchParent.GetComponentsInChildren<OwnedUnityResources>(true))
                        owner.ReleaseMeshes();
                    UnityEngine.Object.DestroyImmediate(batchParent);
                }
                view.DisposeForEditorChecks();
                Assert(RenderSettings.skybox == previousSky, "sector view leaked global sky ownership");
            }
            finally
            {
                if (host) UnityEngine.Object.DestroyImmediate(host);
            }
            Debug.Log("PASS source-derived sector palette, gate, clouds, staged mined cells and sky ownership");
        }
    }
}
