using System;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient.Editor
{
    // Coordinator-only Edit-mode entry point. Does not launch a player/server or refresh fixtures.
    // First run: node native/tools/export-sector-art.cjs --current --verify (executes original JS offline).
    public static class SectorCloudChecks
    {
        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Sector clouds: " + message);
        }

        static void Near(float actual, double expected, string message)
        {
            Require(Math.Abs(actual - expected) <= Math.Max(.00015, Math.Abs(expected) * 1e-7), message);
        }

        static void Reject(Action action, string message)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Sector clouds: accepted " + message);
        }

        static void SourceReceipt(JObject catalog)
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
            foreach (string file in new[] { "shared.js", "public/_partA.js" })
            {
                using (var sha = SHA256.Create())
                {
                    string actual = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(root, file))))
                        .Replace("-", "").ToLowerInvariant();
                    Require(actual == (string)catalog["sourceSha256"][file], "source export receipt drift " + file);
                }
            }
            string source = File.ReadAllText(Path.Combine(root, "public/_partA.js"));
            // Pin the texture derivation to the real source, not a second copied C# puff generator.
            Require(source.Contains("c.width = c.height = 64;")
                && source.Contains("createRadialGradient(32, 32, 0, 32, 32, 32)")
                && source.Contains("g.addColorStop(0, 'rgba(255,255,255,1)')")
                && source.Contains("g.addColorStop(0.25, 'rgba(255,255,255,.5)')")
                && source.Contains("g.addColorStop(1, 'rgba(255,255,255,0)')"), "source radial texture changed");
        }

        static void Compare(SectorClouds clouds, JArray groups, double ox, double oy, double oz)
        {
            Require(clouds.SpriteCount == groups.Count * 18, "sprite count differs from executed original source");
            Require(clouds.SpriteCount <= SectorClouds.MaxSprites, "sprite budget exceeded");
            if (groups.Count == 0)
            {
                Require(!clouds.Root, "Hub allocated gas root");
                return;
            }
            var filters = clouds.Root.GetComponentsInChildren<MeshFilter>(true);
            var renderers = clouds.Root.GetComponentsInChildren<MeshRenderer>(true);
            Require(filters.Length == clouds.SpriteCount && renderers.Length == clouds.SpriteCount, "missing puffs");
            Require(clouds.Root.GetComponentsInChildren<Collider>(true).Length == 0, "gas altered physics");
            Require(clouds.Root.GetComponentsInChildren<ParticleSystem>(true).Length == 0, "gas depends on simulation time");
            var mesh = filters[0].sharedMesh;
            var material = renderers[0].sharedMaterial;
            Require(mesh.vertexCount == 4 && mesh.triangles.Length == 6, "not bounded quad geometry");
            Require(mesh.bounds.size.x >= 1.4142f && mesh.bounds.size.z >= 1.4142f, "camera-plane culling bounds too small");
            Require(material.shader.name == "QUB3/SectorCloud", "wrong sprite shader");
            var texture = material.GetTexture("_MainTex") as Texture2D;
            Require(texture && texture.width == 64 && texture.height == 64 && texture.mipmapCount == 7,
                "source radial texture size/mips changed");
            Require(texture.filterMode == FilterMode.Trilinear && texture.wrapMode == TextureWrapMode.Clamp,
                "source radial filtering changed");
            // Pixel values are deliberately not called a browser raster golden.
            Require(texture.GetPixel(31, 31).a > .95f && texture.GetPixel(0, 0).a == 0,
                "radial texture is inverted or not transparent outside the disk");
            var block = new MaterialPropertyBlock();
            int index = 0;
            foreach (JObject group in groups)
            foreach (JObject reference in (JArray)group["puffs"])
            {
                var renderer = renderers[index];
                var t = renderer.transform;
                var p = (JArray)reference["position"];
                var color = (JArray)reference["color"];
                Near(t.localPosition.x, (double)p[0] - ox, "puff X " + index);
                Near(t.localPosition.y, (double)p[1] - oy, "puff Y " + index);
                Near(t.localPosition.z, -((double)p[2] - oz), "puff Z handedness " + index);
                Near(t.localScale.x, (double)reference["diameter"], "puff source diameter");
                Require(t.localScale.x == t.localScale.y && t.localScale.x == t.localScale.z,
                    "nonuniform source sprite scale");
                Require(t.localRotation == Quaternion.identity, "invented sprite rotation");
                Require(filters[index].sharedMesh == mesh && renderer.sharedMaterial == material,
                    "allocated per-puff mesh/material");
                renderer.GetPropertyBlock(block);
                var tint = block.GetColor("_Color");
                Near(tint.r, (double)color[0], "unmanaged red");
                Near(tint.g, (double)color[1], "unmanaged green");
                Near(tint.b, (double)color[2], "unmanaged blue");
                Near(tint.a, (double)reference["opacity"], "source opacity");
                Require(renderer.shadowCastingMode == ShadowCastingMode.Off && !renderer.receiveShadows,
                    "sprite casts/receives shadows");
                index++;
            }
        }

        static void Released(SectorCloudResources owner, Mesh mesh, Material material, Texture texture)
        {
            Require(!owner && !mesh && !material && !texture, "owned resource survived Edit-mode teardown");
        }

        public static void Run()
        {
            Require(!Application.isPlaying, "run these checks in Edit mode");
            Require(QualitySettings.activeColorSpace == ColorSpace.Gamma,
                "faithful unmanaged shader acceptance requires the pinned built-in Gamma project");
            var catalogAsset = Resources.Load<TextAsset>(CurrentSectorResources.Path("catalog"));
            var cloudAsset = Resources.Load<TextAsset>(CurrentSectorResources.Path("clouds"));
            Require(catalogAsset && cloudAsset, "missing canonical source-executed exports");
            var catalog = JObject.Parse(catalogAsset.text);
            CurrentSectorResources.ValidateCatalog(catalog);
            SourceReceipt(catalog);
            var canonical = JObject.Parse(cloudAsset.text);
            var shader = Shader.Find("QUB3/SectorCloud");
            Require(shader && !ShaderUtil.ShaderHasError(shader), "missing/erroring cloud shader");
            string shaderSource = File.ReadAllText(Path.Combine(Application.dataPath, "Resources/Shaders/SectorCloud.shader"));
            Require(shaderSource.Contains("ZWrite Off") && shaderSource.Contains("ZTest LEqual")
                && shaderSource.Contains("Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha")
                && shaderSource.Contains("\"DisableBatching\"=\"True\""), "source sprite render state changed");
            GameObject parent = new GameObject("Sector cloud checks parent");
            var clouds = new SectorClouds();
            var unrelated = new Material(shader);
            try
            {
                foreach (string sector in CurrentSectorResources.Names)
                {
                    var groups = CurrentSectorResources.Clouds(catalog, canonical, sector);
                    clouds.Build(parent.transform, groups);
                    Compare(clouds, groups, 0, 0, 0);
                    clouds.Rebase(1440.125, -22.25, 3000.5);
                    Compare(clouds, groups, 1440.125, -22.25, 3000.5);
                    if (clouds.Root)
                    {
                        var owner = clouds.Root.GetComponent<SectorCloudResources>();
                        var mesh = owner.Mesh;
                        var material = owner.Material;
                        var texture = owner.Texture;
                        clouds.Clear();
                        Released(owner, mesh, material, texture);
                    }
                    clouds.Clear();
                    Require(unrelated, "released an unrelated material");
                }
                // Shift original source data, not a synthetic/reimplemented puff model, to test
                // centimeter/sub-meter fidelity of double subtraction before conversion to float.
                const double far = 1e9;
                var farGroups = (JArray)canonical["haven"].DeepClone();
                foreach (JObject group in farGroups)
                {
                    var center = (JArray)group["center"];
                    for (int axis = 0; axis < 3; axis++) center[axis] = (double)center[axis] + far;
                    foreach (JObject puff in (JArray)group["puffs"])
                    {
                        var p = (JArray)puff["position"];
                        for (int axis = 0; axis < 3; axis++) p[axis] = (double)p[axis] + far;
                    }
                }
                clouds.Build(parent.transform, farGroups, far, far, far);
                Compare(clouds, farGroups, far, far, far);
                clouds.Rebase(far + .03125, far - .0625, far + .125);
                Compare(clouds, farGroups, far + .03125, far - .0625, far + .125);
                var currentRoot = clouds.Root;
                var source = (JArray)canonical["haven"];
                Reject(() => clouds.Build(parent.transform, null), "missing catalog");
                var tooMany = new JArray();
                for (int i = 0; i < 17; i++) tooMany.Add(source[0].DeepClone());
                Reject(() => clouds.Build(parent.transform, tooMany), "unbounded clouds");
                var invalid = (JArray)source.DeepClone();
                ((JArray)invalid[0]["puffs"]).RemoveAt(0);
                Reject(() => clouds.Build(parent.transform, invalid), "wrong puff count");
                invalid = (JArray)source.DeepClone();
                invalid[0]["puffs"][0]["diameter"] = -1;
                Reject(() => clouds.Build(parent.transform, invalid), "negative diameter");
                invalid[0]["puffs"][0]["diameter"] = 1;
                invalid[0]["puffs"][0]["opacity"] = 1.1;
                Reject(() => clouds.Build(parent.transform, invalid), "invalid opacity");
                invalid[0]["puffs"][0]["opacity"] = .13;
                invalid[0]["puffs"][0]["position"] = new JArray(0, double.NaN, 0);
                Reject(() => clouds.Build(parent.transform, invalid), "nonfinite position");
                invalid[0]["puffs"][0]["position"] = new JArray(0, 0);
                Reject(() => clouds.Build(parent.transform, invalid), "malformed triple");
                Require(clouds.Root == currentRoot && clouds.SpriteCount == 288,
                    "invalid build partially replaced the previous presentation");
                var finalOwner = clouds.Root.GetComponent<SectorCloudResources>();
                var finalMesh = finalOwner.Mesh;
                var finalMaterial = finalOwner.Material;
                var finalTexture = finalOwner.Texture;
                UnityEngine.Object.DestroyImmediate(parent); // no explicit helper Clear: owner hook must release.
                Released(finalOwner, finalMesh, finalMaterial, finalTexture);
                Require(clouds.SpriteCount == 0, "dead parent still reports live sprites");
                clouds.Clear();
                clouds.Dispose();
                Require(unrelated, "parent cleanup released an unrelated material");
                Debug.Log("PASS SectorCloudChecks: executed-source puffs, origins, bounds, lifecycle, rejected inputs; no rendered-image claim");
            }
            finally
            {
                clouds.Dispose();
                if (parent) UnityEngine.Object.DestroyImmediate(parent);
                UnityEngine.Object.DestroyImmediate(unrelated);
            }
        }
    }
}
