using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Qub3.UnityClient.Editor
{
    // Edit-mode integration checks, never a substitute for a graphical player/driver test.
    // No network, reflection, source replacement, fixture regeneration or Editor setting persistence.
    public static class SectorLifecycleChecks
    {
        static readonly string[] Sectors = CurrentSectorResources.Names.ToArray();
        static readonly string[] GlobalColors =
        {
            "_Qub3SunColor", "_Qub3HemiSky", "_Qub3HemiGround", "_Qub3Ambient", "_Qub3Fog",
        };
        const string Direction = "_Qub3SunDirection";
        const string ReportPath = "Builds/sector-lifecycle-checks.json";
        const double PrecisionTolerance = 0.000002; // 2 micrometers, not a float-at-1e9 tolerance.

        static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException("Sector lifecycle: " + message);
        }

        static T[] Registry<T>() where T : Object => Resources.FindObjectsOfTypeAll<T>();
        static GameObject[] SceneObjects() => Registry<GameObject>()
            .Where(o => o && o.scene.IsValid() && !EditorUtility.IsPersistent(o)).ToArray();

        sealed class Counts
        {
            public readonly int Meshes = Registry<Mesh>().Length;
            public readonly int Materials = Registry<Material>().Length;
            public readonly int Textures = Registry<Texture>().Length;
            public readonly int Objects = SceneObjects().Length;
            public readonly int Cameras = Registry<Camera>().Count(c => c && c.gameObject.scene.IsValid());
            public readonly int Lights = Registry<Light>().Count(c => c && c.gameObject.scene.IsValid());
            public readonly int Particles = Registry<ParticleSystem>().Count(c => c && c.gameObject.scene.IsValid());

            public JObject Json() => new JObject
            {
                ["meshes"] = Meshes, ["materials"] = Materials, ["textures"] = Textures,
                ["sceneObjectsIncludingInactiveTemplates"] = Objects, ["cameras"] = Cameras,
                ["lights"] = Lights, ["particleSystems"] = Particles,
            };

            public void Equal(Counts other, string label)
            {
                Require(Json().ToString() == other.Json().ToString(), label + " count drift; expected "
                    + Json().ToString(Newtonsoft.Json.Formatting.None) + "; actual "
                    + other.Json().ToString(Newtonsoft.Json.Formatting.None));
            }
        }

        sealed class Globals : IDisposable
        {
            readonly Material sky = RenderSettings.skybox;
            readonly Color[] colors = GlobalColors.Select(Shader.GetGlobalColor).ToArray();
            readonly Vector4 direction = Shader.GetGlobalVector(Direction);
            readonly int pixels = QualitySettings.pixelLightCount;
            readonly int cascades = QualitySettings.shadowCascades;
            readonly ShadowQuality shadows = QualitySettings.shadows;
            readonly float distance = QualitySettings.shadowDistance;
            readonly bool fog = RenderSettings.fog;
            readonly Color fogColor = RenderSettings.fogColor;
            readonly FogMode fogMode = RenderSettings.fogMode;
            readonly float fogDensity = RenderSettings.fogDensity;
            readonly float fogStart = RenderSettings.fogStartDistance;
            readonly float fogEnd = RenderSettings.fogEndDistance;
            readonly UnityEngine.Rendering.AmbientMode ambientMode = RenderSettings.ambientMode;
            readonly Color ambientLight = RenderSettings.ambientLight;
            readonly Color ambientSky = RenderSettings.ambientSkyColor;
            readonly Color ambientEquator = RenderSettings.ambientEquatorColor;
            readonly Color ambientGround = RenderSettings.ambientGroundColor;
            readonly float ambientIntensity = RenderSettings.ambientIntensity;
            readonly Light sun = RenderSettings.sun;
            readonly UnityEngine.Random.State random = UnityEngine.Random.state;

            public void Dispose()
            {
                RenderSettings.skybox = sky;
                RenderSettings.sun = sun;
                QualitySettings.pixelLightCount = pixels;
                QualitySettings.shadowCascades = cascades;
                QualitySettings.shadows = shadows;
                QualitySettings.shadowDistance = distance;
                RenderSettings.fog = fog;
                RenderSettings.fogColor = fogColor;
                RenderSettings.fogMode = fogMode;
                RenderSettings.fogDensity = fogDensity;
                RenderSettings.fogStartDistance = fogStart;
                RenderSettings.fogEndDistance = fogEnd;
                RenderSettings.ambientMode = ambientMode;
                RenderSettings.ambientLight = ambientLight;
                RenderSettings.ambientSkyColor = ambientSky;
                RenderSettings.ambientEquatorColor = ambientEquator;
                RenderSettings.ambientGroundColor = ambientGround;
                RenderSettings.ambientIntensity = ambientIntensity;
                for (int i = 0; i < GlobalColors.Length; i++)
                    Shader.SetGlobalColor(GlobalColors[i], colors[i]);
                Shader.SetGlobalVector(Direction, direction);
                UnityEngine.Random.state = random;
            }
        }

        sealed class Fixtures
        {
            public readonly JObject Catalog = Json("catalog");
            public readonly JObject References = Json("references");
            public readonly JObject Clouds = Json("clouds");
            public readonly Texture2D[] Panoramas;
            public readonly Texture2D Stars;
            public readonly JObject Loadout;

            public Fixtures()
            {
                VerifySources(Catalog);
                VerifySources(References);
                var skyProfiles = JObject.Parse(Resources.Load<TextAsset>("WorldSkies/profiles").text);
                Panoramas = Sectors.Select(s =>
                {
                    int custom = (int?)skyProfiles[s]?["panorama"] ?? 0;
                    return custom > 0
                        ? Resources.Load<Texture2D>("WorldSkies/sky-" + custom)
                        : Resources.Load<Texture2D>(CurrentSectorResources.Root + (string)Catalog["sectors"][s]["panoramaResource"]);
                }).ToArray();
                Stars = Resources.Load<Texture2D>("OriginalArt/stars");
                Require(Panoramas.All(t => t) && Stars, "imported original sky textures missing");
                string hull = ((JObject)OriginalArt.Catalog["hulls"]).Properties().First().Name;
                Loadout = new JObject
                {
                    ["hull"] = hull, ["skin"] = "", ["paint"] = 0, ["trim"] = 6,
                    ["eng"] = 0, ["wep"] = "laser",
                };
            }

            static JObject Json(string name)
            {
                var asset = Resources.Load<TextAsset>(CurrentSectorResources.Root + name);
                Require(asset, "missing original source export " + name);
                return JObject.Parse(asset.text);
            }

            static void VerifySources(JObject document)
            {
                var hashes = document["sourceSha256"] as JObject;
                Require(hashes != null && hashes.Count >= 2, "missing source provenance");
                string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
                foreach (var pin in hashes.Properties())
                {
                    using (var stream = File.OpenRead(Path.Combine(root, pin.Name)))
                    using (var sha = SHA256.Create())
                    {
                        string hash = BitConverter.ToString(sha.ComputeHash(stream))
                            .Replace("-", "").ToLowerInvariant();
                        Require(hash == (string)pin.Value, "source/export drift: " + pin.Name);
                    }
                }
            }

            // Sample geometry is executed-original-JS data, not a copied C# generation model.
            // It is a bounded lifecycle fixture, NOT a full-field geometry parity assertion.
            public World World(string sector, V3? farOrigin = null)
            {
                var world = new World();
                var gates = new JArray();
                foreach (JObject gate in Catalog["sectors"][sector]["gates"])
                    gates.Add(new JObject
                    {
                        ["to"] = (string)gate["to"],
                        ["p"] = farOrigin.HasValue
                            ? Vector(farOrigin.Value + new V3(.0123, .0456, .0789))
                            : gate["position"].DeepClone(),
                    });
                var clouds = new JArray();
                foreach (JObject cloud in Clouds[sector])
                    clouds.Add(new JObject
                    {
                        ["id"] = (int)cloud["id"], ["p"] = cloud["center"].DeepClone(),
                        ["r"] = (double)cloud["radius"], ["kind"] = "gas",
                    });
                world.Read(new JObject
                {
                    ["begin"] = true, ["mid"] = 20261212, ["mode"] = sector, ["sector"] = sector,
                    ["bound"] = 3300, ["voxelSize"] = (double)Catalog["voxelMeters"],
                    ["torus"] = new JObject { ["R"] = 81, ["r"] = 13 },
                    ["gates"] = gates, ["clouds"] = clouds,
                });
                int id = 0;
                foreach (string kind in new[] { "asteroids", "derelicts" })
                {
                    var source = (JArray)References["field"][sector][kind];
                    if (source.Count == 0) continue;
                    var sample = (JObject)source[0];
                    var cells = new JArray();
                    foreach (JObject cell in sample["samples"])
                        foreach (JToken value in cell["voxel"])
                            cells.Add(value.DeepClone());
                    Require(cells.Count >= 4, "source sample has no cells");
                    var position = farOrigin.HasValue
                        ? Vector(farOrigin.Value + new V3(.0234 + id * .01, .0567, .0891))
                        : (JArray)sample["center"].DeepClone();
                    world.Read(new JObject
                    {
                        ["mid"] = world.Mid,
                        ["body"] = new JObject
                        {
                            ["id"] = id, ["kind"] = "voxels", ["sourceId"] = (int)sample["id"],
                            ["sourceKind"] = kind == "asteroids" ? "asteroid" : "hulk",
                            ["tint"] = (int?)sample["tint"] ?? 0, ["p"] = position,
                            ["r"] = (double)sample["radius"],
                        },
                    });
                    world.Read(new JObject
                    {
                        ["mid"] = world.Mid, ["id"] = id++, ["offset"] = 0, ["vox"] = cells,
                    });
                }
                world.Read(new JObject { ["mid"] = world.Mid, ["end"] = true });
                Require(world.Ready, "actual World did not complete fixture assembly");
                return world;
            }
        }

        static JArray Vector(V3 p) => new JArray(p.X, p.Y, p.Z);

        static Game Game(Fixtures data, World world, V3 position, Session session)
        {
            var infos = new JArray();
            foreach (var actor in new[] { (41, ""), (42, "guardian"), (43, "dreadnought") })
                infos.Add(EditorRemoteFixture.Info(actor.Item1, 0, "Lifecycle " + actor.Item1,
                    data.Loadout, position + new V3((actor.Item1 - 41) * .01, .02, .03),
                    actor.Item2));
            var game = EditorRemoteFixture.Admit(session, world, infos);
            game.Predictor.State.Position = position;
            game.Predictor.State.Radius = 3;
            return game;
        }

        static WorldView NewView(string name)
        {
            var owner = new GameObject(name);
            WorldView view = null;
            try
            {
                view = owner.AddComponent<WorldView>();
                view.InitializeForEditorChecks();
                Require(view.FlightCamera, "actual view has no camera");
                return view;
            }
            catch
            {
                try { if (view) view.DisposeForEditorChecks(); }
                finally { if (owner) Object.DestroyImmediate(owner); }
                throw;
            }
        }

        static void DestroyView(ref WorldView view)
        {
            if (!view) return;
            var owner = view.gameObject;
            try { view.DisposeForEditorChecks(); }
            finally { Object.DestroyImmediate(owner); view = null; }
        }

        static void DrawReady(WorldView view, Game game)
        {
            // Bounded synchronous stepping of the actual deferred geometry queue, not an emulated mesh.
            for (int i = 0; i < 32; i++)
                view.Draw(game, game.Predictor.State.Position, 2 + i / 60.0);
            Require(view.VisualReady, "actual deferred sector mesh queue did not become ready");
        }

        static GameObject FindScene(string name) => SceneObjects().SingleOrDefault(o => o.name == name);

        static void AssertActors(Game game, string sector)
        {
            var root = FindScene("Replicated voxel ships");
            Require(root && root.transform.childCount == game.Ships.Count,
                sector + " actual actor count does not match authoritative replicated set");
            foreach (Transform actor in root.transform)
            {
                var filters = actor.GetComponentsInChildren<MeshFilter>(true);
                Require(actor.gameObject.activeSelf && filters.Length > 0
                    && filters.All(f => f.sharedMesh && f.sharedMesh.vertexCount > 0),
                    sector + " admitted actor hidden or missing/destroyed cached mesh: " + actor.name);
            }
            foreach (string capital in new[] { "guardian", "dreadnought" })
                Require(root.GetComponentsInChildren<Transform>(true).Count(t => t.name == capital) == 1,
                    sector + " missing or duplicate actual " + capital + " actor");
        }

        static void NoOldHub(bool inHub)
        {
            var objects = SceneObjects();
            Require(objects.Count(o => o.name == "hub" && o.activeInHierarchy) == (inHub ? 1 : 0),
                "old Hub station active in wrong sector");
            Require(objects.Count(o => o.name == "whale") == 0,
                "retired whale object present in scene");
        }

        static void AssertBorrowed(Mesh templateMesh, Material[] materials, Texture2D[] textures)
        {
            Require(templateMesh && templateMesh.vertexCount > 0 && Registry<Mesh>().Contains(templateMesh),
                "cached ship-template mesh destroyed by teardown");
            Require(materials.All(m => m && Registry<Material>().Contains(m)),
                "borrowed cached material destroyed by teardown");
            Require(textures.All(t => t && Registry<Texture2D>().Contains(t)),
                "imported panorama/stars texture destroyed by teardown");
        }

        static Object[] CachedTemplateResources()
        {
            Require(OriginalArt.Templates.Values.All(t => t), "cached template root destroyed");
            return OriginalArt.Templates.Values.SelectMany(t =>
                t.GetComponentsInChildren<MeshFilter>(true).Select(f => (Object)f.sharedMesh)
                .Concat(t.GetComponentsInChildren<Renderer>(true)
                    .SelectMany(r => r.sharedMaterials).Select(m => (Object)m)))
                .Distinct().ToArray();
        }

        static JObject WorldCycles(Fixtures data)
        {
            WorldView view = null;
            GameObject clone = null, secondClone = null;
            using var session = EditorRemoteFixture.Session(); // Offline scaffold shared by all 16 cycles.
            try
            {
                clone = OriginalArt.Ship(data.Loadout, 0, null);
                secondClone = OriginalArt.Ship(data.Loadout, 0, null);
                var template = clone.GetComponentInChildren<MeshFilter>(true).sharedMesh;
                Require(template && secondClone.GetComponentInChildren<MeshFilter>(true).sharedMesh == template,
                    "real ship clones do not share cached template mesh");
                var borrowedMaterials = clone.GetComponentsInChildren<Renderer>(true)
                    .SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().ToArray();
                var borrowedTextures = data.Panoramas.Concat(new[] { data.Stars })
                    .Concat(Resources.LoadAll<Texture2D>("WorldSkies")).Distinct().ToArray();
                view = NewView("Sector lifecycle actual WorldView");
                for (int step = 0; step < WorldView.StaticArtPreloadTotal; step++)
                    view.WarmStaticArtStep();
                Require(view.StaticArtPreloadReady && view.StaticArtPreloadCompleted == 3,
                    "Hub and greenhouse static art did not finish startup prewarm: "
                    + view.StaticArtPreloadError);
                var cachedHubObject = SceneObjects().Single(o => o.name == "hub");
                var cachedGardens = SceneObjects().Where(o => o.name == "Greenhouse").ToArray();
                Require(cachedGardens.Length == 2 && !cachedHubObject.activeInHierarchy
                    && cachedGardens.All(o => !o.activeInHierarchy),
                    "prewarmed Hub/greenhouse art visible before a world is admitted");
                // Warm every actual template, gear mesh, sector asset and shader used below before counting.
                foreach (string sector in Sectors)
                {
                    var world = data.World(sector);
                    var focus = world.Bodies.Count > 0 ? world.Bodies[0].Position : new V3();
                    var game = Game(data, world, focus, session);
                    view.Build(world);
                    DrawReady(view, game);
                    AssertActors(game, sector);
                    NoOldHub(sector == "hub");
                    view.Clear();
                }
                var cached = CachedTemplateResources();
                Require(cached.Length > 0 && cached.All(o => o), "cached resources invalid after warmup");
                var baseline = new Counts();
                var cycles = new JArray();
                var activeBaselines = new Dictionary<string, Counts>();
                for (int cycle = 0; cycle < 4; cycle++)
                foreach (string sector in Sectors)
                {
                    var beforeMeshes = new HashSet<Mesh>(Registry<Mesh>());
                    var beforeMaterials = new HashSet<Material>(Registry<Material>());
                    var beforeTextures = new HashSet<Texture>(Registry<Texture>());
                    var beforeObjects = new HashSet<GameObject>(SceneObjects());
                    var world = data.World(sector);
                    var focus = world.Bodies.Count > 0 ? world.Bodies[0].Position : new V3();
                    var game = Game(data, world, focus, session);
                    view.Build(world);
                    DrawReady(view, game);
                    AssertActors(game, sector);
                    NoOldHub(sector == "hub");
                    Require(SceneObjects().Single(o => o.name == "hub") == cachedHubObject,
                        "Hub structure rebuilt instead of reusing the startup cache");
                    var visibleObjects = SceneObjects();
                    Require(cachedGardens.All(g => visibleObjects.Contains(g)),
                        "greenhouse structure rebuilt instead of reusing the startup cache");
                    Require(cachedGardens.Count(g => g.activeInHierarchy)
                        == (sector == "hub" || sector == "greenhouse" ? 1 : 0),
                        "greenhouse art active in the wrong sector");
                    Require(RenderSettings.skybox && RenderSettings.skybox.GetTexture("_MainTex")
                        == data.Panoramas[Array.IndexOf(Sectors, sector)],
                        sector + " view sky not using an imported original panorama");
                    var active = new Counts();
                    if (cycle == 0) activeBaselines.Add(sector, active);
                    else activeBaselines[sector].Equal(active, sector + " active cycle " + cycle);
                    var uniqueMeshes = Registry<Mesh>().Where(m => !beforeMeshes.Contains(m)).ToArray();
                    var uniqueMaterials = Registry<Material>().Where(m => !beforeMaterials.Contains(m)).ToArray();
                    var uniqueTextures = Registry<Texture>().Where(t => !beforeTextures.Contains(t)).ToArray();
                    var actorsAndObjects = SceneObjects().Where(o => !beforeObjects.Contains(o)).ToArray();
                    Require(uniqueMeshes.Length > 0, sector + " fixture did not build actual owned geometry");
                    Require(!uniqueMeshes.Contains(template), "cached template captured as unique mesh");
                    view.Clear();
                    view.Clear();
                    Require(uniqueMeshes.All(m => !m), sector + " unique generated mesh survived Clear");
                    Require(uniqueMaterials.All(m => !m), sector + " unique material survived Clear");
                    Require(uniqueTextures.All(t => !t), sector + " unique texture survived Clear");
                    Require(actorsAndObjects.All(o => !o), sector + " actor/world object survived Clear");
                    baseline.Equal(new Counts(), sector + " cleared cycle " + cycle);
                    AssertBorrowed(template, borrowedMaterials, borrowedTextures);
                    Require(cached.All(o => o), sector + " destroyed a cached template mesh/material");
                    cycles.Add(new JObject
                    {
                        ["cycle"] = cycle, ["sector"] = sector, ["active"] = active.Json(),
                        ["uniqueMeshes"] = uniqueMeshes.Length, ["uniqueMaterials"] = uniqueMaterials.Length,
                        ["uniqueTextures"] = uniqueTextures.Length, ["actorCount"] = game.Ships.Count,
                        ["afterClear"] = new Counts().Json(),
                    });
                }
                // Teardown with a fully built world, not just an already empty view.
                var lastMeshes = new HashSet<Mesh>(Registry<Mesh>());
                var lastMaterials = new HashSet<Material>(Registry<Material>());
                var lastTextures = new HashSet<Texture>(Registry<Texture>());
                var lastObjects = new HashSet<GameObject>(SceneObjects());
                var lastWorld = data.World("rim");
                view.Build(lastWorld);
                DrawReady(view, Game(data, lastWorld, lastWorld.Bodies[0].Position, session));
                var lastUnique = Registry<Mesh>().Where(m => !lastMeshes.Contains(m)).Cast<Object>()
                    .Concat(Registry<Material>().Where(m => !lastMaterials.Contains(m)))
                    .Concat(Registry<Texture>().Where(t => !lastTextures.Contains(t)))
                    .Concat(SceneObjects().Where(o => !lastObjects.Contains(o))).ToArray();
                var camera = view.FlightCamera;
                var ownedSky = RenderSettings.skybox;
                var lamps = view.GetComponentsInChildren<Light>(true);
                DestroyView(ref view);
                Require(lastUnique.All(o => !o) && !camera && !ownedSky && lamps.All(l => !l),
                    "destroying a built WorldView retained unique geometry, camera, sky or light");
                Require(!cachedHubObject && cachedGardens.All(g => !g),
                    "destroying WorldView retained preloaded Hub or greenhouse art");
                AssertBorrowed(template, borrowedMaterials, borrowedTextures);
                return new JObject { ["baselineAfterWarmup"] = baseline.Json(), ["cycles"] = cycles };
            }
            finally
            {
                DestroyView(ref view);
                if (secondClone) Object.DestroyImmediate(secondClone);
                if (clone) Object.DestroyImmediate(clone);
            }
        }

        static JObject HelperCycles(Fixtures data)
        {
            var owner = new GameObject("Sector lifecycle direct helpers");
            var sky = owner.AddComponent<SectorSky>();
            var clouds = new SectorClouds();
            SectorGateVisual gates = null;
            SectorActorVisual actor = null;
            try
            {
                // Warm shader/material dependencies, then test their true per-helper ownership.
                var lit = OriginalArt.Lit;
                var glow = OriginalArt.Glow;
                var baseline = new Counts();
                var cycles = new JArray();
                for (int cycle = 0; cycle < 4; cycle++)
                foreach (string sector in Sectors)
                {
                    var meshes = new HashSet<Mesh>(Registry<Mesh>());
                    var materials = new HashSet<Material>(Registry<Material>());
                    var textures = new HashSet<Texture>(Registry<Texture>());
                    var objects = new HashSet<GameObject>(SceneObjects());
                    sky.Build(sector);
                    sky.Tick(1234.5);
                    Require(sky.IsBuilt && sky.SkyMaterial == RenderSettings.skybox,
                        "actual SectorSky did not own sky for " + sector);
                    var world = data.World(sector);
                    gates = SectorGateVisual.Build(owner.transform, world.Gates, new V3());
                    Require(gates.GateCount == world.Gates.Count && gates.OwnedMeshCount > 0,
                        "actual gate helper did not build source gates");
                    clouds.Build(owner.transform, (JArray)data.Clouds[sector]);
                    Require(clouds.SpriteCount == ((JArray)data.Clouds[sector]).Count * 18,
                        "actual cloud helper did not build all source puffs");
                    // Capital path intentionally requires no ordinary-hull color factory.
                    actor = SectorActorVisual.Create("guardian", "Lifecycle direct capital", null, 0,
                        Color.white, "", owner.transform, null);
                    Require(actor.Model && actor.Capital && !actor.Gear,
                        "actual capital actor component did not use cached capital model");
                    var newMeshes = Registry<Mesh>().Where(m => !meshes.Contains(m)).ToArray();
                    var newMaterials = Registry<Material>().Where(m => !materials.Contains(m)).ToArray();
                    var newTextures = Registry<Texture>().Where(t => !textures.Contains(t)).ToArray();
                    var newObjects = SceneObjects().Where(o => !objects.Contains(o)).ToArray();
                    int spriteCount = clouds.SpriteCount;
                    Object.DestroyImmediate(actor.gameObject);
                    actor = null;
                    clouds.Clear();
                    clouds.Clear();
                    gates.Clear();
                    gates.Clear();
                    Object.DestroyImmediate(gates.gameObject);
                    gates = null;
                    sky.Clear();
                    sky.Clear();
                    Require(newMeshes.All(m => !m) && newMaterials.All(m => !m)
                        && newTextures.All(t => !t) && newObjects.All(o => !o),
                        sector + " direct helper retained unique resources/objects");
                    Require(lit && glow && data.Panoramas.All(t => t) && data.Stars,
                        "direct helper destroyed borrowed materials/textures");
                    baseline.Equal(new Counts(), sector + " direct helper clear " + cycle);
                    cycles.Add(new JObject
                    {
                        ["sector"] = sector, ["cycle"] = cycle, ["sprites"] = spriteCount,
                        ["ownedMeshes"] = newMeshes.Length, ["ownedMaterials"] = newMaterials.Length,
                        ["ownedTextures"] = newTextures.Length,
                    });
                }
                return new JObject { ["cycles"] = cycles, ["actualComponents"] = new JArray(
                    "SectorSky", "SectorGateVisual", "SectorClouds", "SectorActorVisual") };
            }
            finally
            {
                try
                {
                    if (actor) Object.DestroyImmediate(actor.gameObject);
                    clouds.Dispose();
                    if (gates) { gates.Clear(); Object.DestroyImmediate(gates.gameObject); }
                    if (sky) sky.Clear();
                }
                finally { if (owner) Object.DestroyImmediate(owner); }
            }
        }

        static JObject NestedViewSky(Fixtures data)
        {
            Material original = RenderSettings.skybox;
            WorldView first = null, second = null;
            try
            {
                var baseline = new Counts();
                first = NewView("Sector lifecycle older sky view");
                first.Build(data.World("haven"));
                var firstSky = RenderSettings.skybox;
                second = NewView("Sector lifecycle newer sky view");
                second.Build(data.World("rim"));
                var secondSky = RenderSettings.skybox;
                Require(firstSky && secondSky && firstSky != secondSky,
                    "per-view sky materials are not unique");
                DestroyView(ref first);
                Require(!firstSky && RenderSettings.skybox == secondSky && secondSky,
                    "older view destroyed or replaced newer view sky");
                DestroyView(ref second);
                Require(!secondSky && RenderSettings.skybox == original,
                    "last view did not restore original sky (out-of-order disposal)");
                baseline.Equal(new Counts(), "nested out-of-order view destruction");
                // Also exercise normal stack order; a surviving older view must regain ownership.
                first = NewView("Sector lifecycle parent sky view");
                first.Build(data.World("drift"));
                firstSky = RenderSettings.skybox;
                second = NewView("Sector lifecycle child sky view");
                second.Build(data.World("haven"));
                secondSky = RenderSettings.skybox;
                DestroyView(ref second);
                Require(!secondSky && firstSky && RenderSettings.skybox == firstSky,
                    "newer view did not restore surviving older sky");
                DestroyView(ref first);
                Require(!firstSky && RenderSettings.skybox == original,
                    "normal-order disposal did not restore original sky");
                baseline.Equal(new Counts(), "nested normal-order view destruction");
                return new JObject { ["bothDisposalOrders"] = true };
            }
            finally
            {
                try { DestroyView(ref second); }
                finally { DestroyView(ref first); }
            }
        }

        static void Close(Vector3 actual, Vector3 expected, string label)
        {
            Require(Math.Abs(actual.x - expected.x) <= PrecisionTolerance
                && Math.Abs(actual.y - expected.y) <= PrecisionTolerance
                && Math.Abs(actual.z - expected.z) <= PrecisionTolerance,
                label + " lost centimeter-scale position; expected " + expected.ToString("R")
                + "; actual " + actual.ToString("R"));
        }

        static JObject HelperFarOrigin(Fixtures data)
        {
            var owner = new GameObject("Sector lifecycle far-origin helper parent");
            var clouds = new SectorClouds();
            SectorGateVisual gates = null;
            try
            {
                var origin = new V3(1e9, -1e9, 1e9);
                // Translation is an adversarial test input, not a regenerated reference/golden.
                var groups = new JArray(data.Clouds["haven"][0].DeepClone());
                var first = FlightState.Vector(groups[0]["puffs"][0]["position"]);
                var translation = origin - first + new V3(.0123, .0456, .0789);
                groups[0]["center"] = Vector(FlightState.Vector(groups[0]["center"]) + translation);
                foreach (JObject puff in groups[0]["puffs"])
                    puff["position"] = Vector(FlightState.Vector(puff["position"]) + translation);
                clouds.Build(owner.transform, groups, origin.X, origin.Y, origin.Z);
                Require(clouds.SpriteCount == 18 && clouds.Root, "actual far-origin cloud did not build");
                Close(clouds.Root.transform.GetChild(0).position,
                    new Vector3(.0123f, .0456f, -.0789f), "actual far-origin source cloud puff");
                var records = new JArray(new JObject
                {
                    ["to"] = "hub", ["p"] = Vector(origin + new V3(.0234, .0567, .0891)),
                });
                gates = SectorGateVisual.Build(owner.transform, records, origin);
                var gate = gates.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Gate to hub");
                Close(gate.position, new Vector3(.0234f, .0567f, -.0891f), "actual far-origin helper gate");
                var shifted = origin + new V3(.01, .02, .03);
                clouds.Rebase(shifted.X, shifted.Y, shifted.Z);
                gates.Rebase(shifted);
                Close(clouds.Root.transform.GetChild(0).position,
                    WorldView.Position(FlightState.Vector(groups[0]["puffs"][0]["position"]) - shifted),
                    "cloud puff after second rebase");
                Close(gate.position, WorldView.Position(FlightState.Vector(records[0]["p"]) - shifted),
                    "voxel gate after second rebase");
                return new JObject { ["actualPuffAndGateTransforms"] = true,
                    ["toleranceMeters"] = PrecisionTolerance };
            }
            finally
            {
                try
                {
                    clouds.Dispose();
                    if (gates) { gates.Clear(); Object.DestroyImmediate(gates.gameObject); }
                }
                finally { if (owner) Object.DestroyImmediate(owner); }
            }
        }

        static JObject FarOrigin(Fixtures data)
        {
            using var session = EditorRemoteFixture.Session();
            WorldView view = null;
            try
            {
                view = NewView("Sector lifecycle far-origin view");
                var origins = new[] { new V3(1e9, -1e9, 1e9), new V3(-1e9, 1e9, -1e9) };
                foreach (var origin in origins)
                {
                    var world = data.World("haven", origin);
                    var game = Game(data, world, origin, session);
                    view.Build(world);
                    DrawReady(view, game);
                    Close(view.Relative(origin + new V3(.0123, .0456, .0789)),
                        new Vector3(.0123f, .0456f, -.0789f), "double subtraction helper");
                    // Unlike the old helper-only check, inspect transforms created by actual WorldView.
                    foreach (var body in world.Bodies)
                    {
                        string name = body.Id == 0 ? "Authoritative asteroid " : "Original derelict ";
                        var obj = FindScene(name + body.Id);
                        Require(obj, "missing actual far-origin body " + body.Id);
                        Close(obj.transform.position, WorldView.Position(body.Position - origin), name + body.Id);
                    }
                    foreach (JObject gate in world.Gates)
                    {
                        var gateObject = FindScene("Gate to " + (string)gate["to"]);
                        Require(gateObject, "missing actual far-origin voxel gate");
                        Close(gateObject.transform.position,
                            WorldView.Position(FlightState.Vector(gate["p"]) - origin),
                            "actual voxel gate " + (string)gate["to"]);
                    }
                    var actorRoot = FindScene("Replicated voxel ships");
                    Require(actorRoot, "missing actual far-origin actor root");
                    var capital = actorRoot.GetComponentsInChildren<Transform>(true)
                        .Single(t => t.name == "guardian");
                    Require(capital.gameObject.activeSelf, "far-origin admitted capital hidden");
                    Close(capital.position, new Vector3(.01f, .02f, -.03f), "actual remote actor");
                    Require(view.FlightCamera.transform.position.magnitude < 100,
                        "actual camera was not rebased with actors");
                    view.Clear();
                }
                return new JObject { ["origins"] = 2, ["toleranceMeters"] = PrecisionTolerance,
                    ["actualBodyActorCameraTransforms"] = true };
            }
            finally { DestroyView(ref view); }
        }

        [MenuItem("QUB3/Validate sector lifecycle and far origin")]
        public static void Run()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode && !Application.isPlaying,
                "run only in Editor Edit mode");
            var report = new JObject
            {
                ["unity"] = Application.unityVersion, ["passed"] = false,
                ["evidenceKind"] = "actual Unity Editor objects; no graphical render acceptance",
                ["graphicalPlayerShaderAcceptance"] = "PENDING: serialized coordinator graphical player run",
                ["reflectionUsed"] = false,
                ["farOriginScope"] = "presentation stress beyond the authoritative wire coordinate cap; not server acceptance",
                ["cachePolicy"] = "normal lazy OriginalArt caches stay warm; borrowed resources are never unloaded",
            };
            var globals = new Globals();
            try
            {
                Require(Application.unityVersion == "6000.0.62f1", "wrong pinned Unity version");
                Require(Registry<WorldView>().Length == 0 && Registry<SectorSky>().Length == 0,
                    "close existing WorldView/SectorSky owners before running isolated checks");
                var data = new Fixtures();
                report["sourceSha256"] = data.References["sourceSha256"].DeepClone();
                report["worldCycles"] = WorldCycles(data);
                report["helperCycles"] = HelperCycles(data);
                report["nestedViewSky"] = NestedViewSky(data);
                report["helperFarOrigin"] = HelperFarOrigin(data);
                report["farOrigin"] = FarOrigin(data);
                report["passed"] = true;
                Debug.Log("PASS sector lifecycle: sixteen actual WorldView cycles, cached resources, nested sky, far origin. Graphical player pending.");
            }
            catch (Exception error)
            {
                report["error"] = error.ToString();
                throw;
            }
            finally
            {
                try { globals.Dispose(); }
                finally
                {
                    Directory.CreateDirectory("Builds");
                    File.WriteAllText(ReportPath, report.ToString());
                }
            }
        }
    }
}
