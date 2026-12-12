using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEditor;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    // Run with -executeMethod Qub3.UnityClient.Editor.RenderLifetimeChecks.Run (Edit mode).
    public static class RenderLifetimeChecks
    {
        static void Require(bool condition, string message)
        {
            if (!condition)
                throw new Exception("Render lifetime: " + message);
        }

        static bool Live(UnityEngine.Object value) =>
            value
            && (
                value is Mesh
                    ? Resources.FindObjectsOfTypeAll<Mesh>().Contains((Mesh)value)
                    : Resources.FindObjectsOfTypeAll<Material>().Contains((Material)value)
            );

        static Body Derelict(int id)
        {
            var body = new Body
            {
                Id = id,
                Kind = "voxels",
                Position = new V3(20, 0, 0),
            };
            body.Voxels.AddRange(new[] { 0, 0, 0, 0, 3, 0, 0, 2 }); // body and glow, unique meshes
            return body;
        }

        static Mesh[] GeneratedMeshes(int id)
        {
            var hulk = GameObject.Find("Original derelict " + id);
            Require(hulk, "missing actual generated derelict " + id);
            Require(hulk.GetComponent<OwnedUnityResources>(), "unique derelict lacks owner");
            var meshes = hulk.GetComponentsInChildren<MeshFilter>(true)
                .Select(filter => filter.sharedMesh)
                .ToArray();
            Require(meshes.Length == 2 && meshes.All(m => m), "body and glow meshes not generated");
            Require(meshes.Distinct().Count() == 2, "derelict meshes unexpectedly shared");
            return meshes;
        }

        static void WhaleAndShader()
        {
            var shader = Shader.Find("QUB3/OriginalVertexLit");
            Require(
                shader && OriginalArt.Lit.HasProperty("_EmissionColor"),
                "lit material/shader lacks emissive property"
            );
            string source = File.ReadAllText("Assets/Resources/Shaders/VoxelLit.shader");
            int declaration = source.IndexOf(
                "_EmissionColor(\"Source emissive\"",
                StringComparison.Ordinal
            );
            int light = source.IndexOf("c += _EmissionColor.rgb;", StringComparison.Ordinal);
            int fog = source.IndexOf("float fog=", StringComparison.Ordinal);
            Require(
                declaration >= 0 && light > declaration && fog > light,
                "lit shader emissive declaration or pre-fog contribution missing"
            );
            var defaultEmission = OriginalArt.Lit.GetColor("_EmissionColor");
            Require(
                defaultEmission.r == 0 && defaultEmission.g == 0 && defaultEmission.b == 0,
                "shared voxel lit material should not emit"
            );
            GameObject whale = null;
            try
            {
                whale = OriginalArt.Spawn("whale", null);
                var materials = whale
                    .GetComponentsInChildren<MeshRenderer>()
                    .SelectMany(renderer => renderer.sharedMaterials)
                    .Distinct()
                    .ToArray();
                var lit = materials.Where(m => m && m.shader == shader).ToArray();
                Require(lit.Length > 0, "whale has no source-lit material");
                var emitting = lit.Where(m => m.GetColor("_EmissionColor").maxColorComponent > 0)
                    .ToArray();
                Require(
                    emitting.Length == 1,
                    "whale has an unexpected number of emissive materials"
                );
                var emissive = emitting[0].GetColor("_EmissionColor");
                Require(
                    Mathf.Abs(emissive.r - 18f / 255) < 1e-6f
                        && Mathf.Abs(emissive.g - 32f / 255) < 1e-6f
                        && Mathf.Abs(emissive.b - 51f / 255) < 1e-6f,
                    "actual whale material is not source emissive 0x122033"
                );
            }
            finally
            {
                if (whale)
                    UnityEngine.Object.DestroyImmediate(whale);
            }
        }

        public static void Run()
        {
            Directory.CreateDirectory("Builds");
            var report = new JObject { ["unity"] = Application.unityVersion, ["passed"] = false };
            GameObject owner = null,
                secondOwner = null,
                clone = null,
                otherClone = null;
            WorldView view = null,
                second = null;
            Material startingSky = RenderSettings.skybox;
            int priorPixelLights = QualitySettings.pixelLightCount,
                priorCascades = QualitySettings.shadowCascades;
            ShadowQuality priorShadows = QualitySettings.shadows;
            float priorShadowDistance = QualitySettings.shadowDistance;
            try
            {
                Require(!EditorApplication.isPlaying, "run in Editor Edit mode");
                WhaleAndShader();
                // A live clone must keep its cached template mesh even after repeated world teardown.
                string hull = ((JObject)OriginalArt.Catalog["hulls"]).Properties().First().Name;
                var loadout = new JObject
                {
                    ["hull"] = hull,
                    ["skin"] = "",
                    ["paint"] = 0,
                    ["trim"] = 6,
                    ["eng"] = 0,
                    ["wep"] = "laser",
                };
                clone = OriginalArt.Ship(loadout, 0, null);
                otherClone = OriginalArt.Ship(loadout, 0, null);
                var templateMesh = clone.GetComponentInChildren<MeshFilter>(true).sharedMesh;
                Require(
                    templateMesh
                        && otherClone.GetComponentInChildren<MeshFilter>(true).sharedMesh
                            == templateMesh,
                    "two ship clones must share one cached mesh"
                );
                Require(
                    OriginalArt.Templates.Values.Any(t =>
                        t
                        && t.GetComponentsInChildren<MeshFilter>(true)
                            .Any(f => f.sharedMesh == templateMesh)
                    ),
                    "ship mesh does not belong to a cached template"
                );

                var world = new World();
                world.Bodies.Add(Derelict(9101));
                owner = new GameObject("Render lifetime view");
                view = owner.AddComponent<WorldView>();
                view.InitializeForEditorChecks();
                Require(
                    view.GetComponentsInChildren<Light>().Length == 1,
                    "owned sunlight should stay parented to the view"
                );
                var sky = RenderSettings.skybox;
                Require(sky && sky != startingSky && Live(sky), "view sky material not allocated");
                // First build warms the cached hub and motion meshes; measure steady-state after Clear.
                view.Build(world);
                var warm = GeneratedMeshes(9101);
                view.Clear();
                Require(warm.All(m => !m && !Live(m)), "warmup derelict meshes survived Clear");
                int baselineMeshes = Resources.FindObjectsOfTypeAll<Mesh>().Length;
                int baselineMaterials = Resources.FindObjectsOfTypeAll<Material>().Length;
                var cycles = new JArray();
                for (int i = 0; i < 4; i++)
                {
                    view.Build(world);
                    var meshes = GeneratedMeshes(9101);
                    Require(
                        meshes.All(Live),
                        "generated meshes absent from live Unity mesh registry"
                    );
                    Require(
                        meshes.All(m => m != templateMesh),
                        "owner captured cached template mesh"
                    );
                    int activeMeshes = Resources.FindObjectsOfTypeAll<Mesh>().Length;
                    Require(
                        activeMeshes == baselineMeshes + meshes.Length,
                        "active mesh count does not equal baseline plus owned meshes " + i
                    );
                    view.Clear();
                    view.Clear(); // idempotent teardown
                    Require(
                        meshes.All(m => !m && !Live(m)),
                        "derelict mesh retained after world teardown " + i
                    );
                    Require(
                        !GameObject.Find("Original derelict 9101"),
                        "old derelict root survived Clear"
                    );
                    Require(
                        Resources.FindObjectsOfTypeAll<Mesh>().Length == baselineMeshes,
                        "mesh count grew after repeated world teardown " + i
                    );
                    Require(
                        Resources.FindObjectsOfTypeAll<Material>().Length == baselineMaterials,
                        "material count grew after repeated world teardown " + i
                    );
                    Require(
                        templateMesh
                            && clone.GetComponentInChildren<MeshFilter>(true).sharedMesh
                                == templateMesh
                            && otherClone.GetComponentInChildren<MeshFilter>(true).sharedMesh
                                == templateMesh
                            && Live(templateMesh)
                            && templateMesh.vertexCount > 0,
                        "cached shared mesh was destroyed by per-view teardown"
                    );
                    cycles.Add(
                        new JObject
                        {
                            ["generatedMeshes"] = meshes.Length,
                            ["activeMeshCount"] = activeMeshes,
                            ["afterClearMeshCount"] = baselineMeshes,
                        }
                    );
                }
                // Also exercise teardown while an owned world is still built.
                view.Build(world);
                var last = GeneratedMeshes(9101);
                secondOwner = new GameObject("Second render lifetime view");
                second = secondOwner.AddComponent<WorldView>();
                second.InitializeForEditorChecks();
                var secondSky = RenderSettings.skybox;
                Require(secondSky && secondSky != sky, "second view sky not unique");
                view.DisposeForEditorChecks();
                UnityEngine.Object.DestroyImmediate(owner);
                owner = null;
                Require(last.All(m => !m && !Live(m)), "view OnDestroy retained world meshes");
                Require(
                    !sky && !Live(sky) && RenderSettings.skybox == secondSky,
                    "older view tore down the current view's sky"
                );
                second.DisposeForEditorChecks();
                UnityEngine.Object.DestroyImmediate(secondOwner);
                secondOwner = null;
                Require(
                    !secondSky && !Live(secondSky) && RenderSettings.skybox == startingSky,
                    "per-view sky not released or original sky not restored"
                );
                Require(
                    templateMesh && Live(templateMesh),
                    "template mesh lost after view destruction"
                );
                Require(
                    Resources.FindObjectsOfTypeAll<Mesh>().Length == baselineMeshes,
                    "final view destruction retained a mesh"
                );
                Require(
                    Resources.FindObjectsOfTypeAll<Material>().Length == baselineMaterials - 1,
                    "sky material count did not return to pre-view level"
                );
                report["passed"] = true;
                report["cycles"] = cycles;
                report["baselineMeshesAfterTemplateWarmup"] = baselineMeshes;
                report["baselineMaterialsAfterTemplateWarmup"] = baselineMaterials;
                report["afterViewDestroyMaterials"] = Resources
                    .FindObjectsOfTypeAll<Material>()
                    .Length;
                report["whaleEmissiveHex"] = "122033";
                report["templateCloneSurvived"] = true;
                Debug.Log(
                    "PASS render lifetime: whale emissive, four rebuilds, shared template and nested sky"
                );
            }
            catch (Exception error)
            {
                report["error"] = error.ToString();
                throw;
            }
            finally
            {
                if (second)
                    second.DisposeForEditorChecks();
                if (secondOwner)
                    UnityEngine.Object.DestroyImmediate(secondOwner);
                if (view)
                    view.DisposeForEditorChecks();
                if (owner)
                    UnityEngine.Object.DestroyImmediate(owner);
                if (clone)
                    UnityEngine.Object.DestroyImmediate(clone);
                if (otherClone)
                    UnityEngine.Object.DestroyImmediate(otherClone);
                // WorldView initializes active shadow settings. Edit-mode validation must not save
                // those runtime preferences over the owner's project QualitySettings asset.
                QualitySettings.pixelLightCount = priorPixelLights;
                QualitySettings.shadowCascades = priorCascades;
                QualitySettings.shadows = priorShadows;
                QualitySettings.shadowDistance = priorShadowDistance;
                report["qualitySettingsRestored"] =
                    QualitySettings.pixelLightCount == priorPixelLights
                    && QualitySettings.shadowCascades == priorCascades
                    && QualitySettings.shadows == priorShadows
                    && QualitySettings.shadowDistance == priorShadowDistance;
                File.WriteAllText("Builds/render-lifetime-checks.json", report.ToString());
            }
        }
    }
}
