using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Presentation only: canonical puffs are exported by executing _partA.js buildGasClouds.
    // These are not gas volumes/colliders and must never be used to grant gameplay effects.
    public sealed class SectorClouds : IDisposable
    {
        public const int PuffsPerCloud = 18;
        public const int MaxClouds = 16; // shared.js genGasClouds, including its gate-adjacent first cloud.
        public const int MaxSprites = MaxClouds * PuffsPerCloud;
        readonly List<Puff> puffs = new List<Puff>(MaxSprites);
        SectorCloudResources resources;
        public GameObject Root { get; private set; }
        public int SpriteCount => Root ? puffs.Count : 0;

        sealed class Puff
        {
            public double X, Y, Z;
            public float Diameter;
            public Color Color;
            public Transform Transform;
        }

        static double Number(JToken token, string field)
        {
            if (token == null || (token.Type != JTokenType.Integer && token.Type != JTokenType.Float))
                throw new InvalidDataException("Cloud " + field + " must be a number");
            double value = (double)token;
            if (double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) > 1e12)
                throw new InvalidDataException("Cloud " + field + " is not finite/bounded");
            return value;
        }

        static JArray Triple(JToken token, string field)
        {
            var triple = token as JArray;
            if (triple == null || triple.Count != 3)
                throw new InvalidDataException("Cloud " + field + " must have three numbers");
            for (int i = 0; i < 3; i++) Number(triple[i], field);
            return triple;
        }

        static void Origin(double x, double y, double z)
        {
            if (double.IsNaN(x) || double.IsInfinity(x) || Math.Abs(x) > 1e12
                || double.IsNaN(y) || double.IsInfinity(y) || Math.Abs(y) > 1e12
                || double.IsNaN(z) || double.IsInfinity(z) || Math.Abs(z) > 1e12)
                throw new ArgumentOutOfRangeException("origin", "Cloud origin must be finite/bounded");
        }

        // Input is clouds.json[sector], NOT protocol {p,r} records. No runtime JS/RNG.
        // Parent is an identity presentation root. Do not shift that parent as well as calling Rebase.
        // Validate the complete bounded catalog before replacing an existing presentation.
        public void Build(Transform parent, JArray cloudGroups,
            double originX = 0, double originY = 0, double originZ = 0)
        {
            if (!parent) throw new ArgumentNullException(nameof(parent));
            Origin(originX, originY, originZ);
            if (cloudGroups == null || cloudGroups.Count > MaxClouds)
                throw new InvalidDataException("Cloud catalog missing or over the sixteen-cloud bound");
            var parsed = new List<Puff>(cloudGroups.Count * PuffsPerCloud);
            foreach (var cloud in cloudGroups)
            {
                if (!(cloud is JObject)) throw new InvalidDataException("Invalid cloud group");
                Triple(cloud["center"], "center");
                double radius = Number(cloud["radius"], "radius");
                if (radius <= 0 || radius > 10000) throw new InvalidDataException("Invalid cloud radius");
                var sprites = cloud["puffs"] as JArray;
                if (sprites == null || sprites.Count != PuffsPerCloud)
                    throw new InvalidDataException("Expected exactly eighteen source puffs per cloud");
                foreach (var sprite in sprites)
                {
                    if (!(sprite is JObject)) throw new InvalidDataException("Invalid cloud puff");
                    var position = Triple(sprite["position"], "position");
                    var color = Triple(sprite["color"], "color");
                    double diameter = Number(sprite["diameter"], "diameter");
                    double alpha = Number(sprite["opacity"], "opacity");
                    if (diameter <= 0 || diameter > 20000 || alpha < 0 || alpha > 1)
                        throw new InvalidDataException("Invalid cloud diameter/opacity");
                    for (int i = 0; i < 3; i++)
                        if ((double)color[i] < 0 || (double)color[i] > 1)
                            throw new InvalidDataException("Cloud RGB is outside unmanaged [0,1]");
                    parsed.Add(new Puff {
                        X = (double)position[0], Y = (double)position[1], Z = (double)position[2],
                        Diameter = (float)diameter,
                        Color = new Color((float)color[0], (float)color[1], (float)color[2], (float)alpha),
                    });
                }
            }
            Shader shader = parsed.Count == 0 ? null : Shader.Find("QUB3/SectorCloud");
            if (parsed.Count != 0 && !shader) throw new InvalidOperationException("Missing QUB3/SectorCloud shader");
            Clear();
            if (parsed.Count == 0) return; // Hub: no puffs, no owned GPU allocations.
            try
            {
                Root = new GameObject("Original source gas clouds");
                Root.transform.SetParent(parent, false);
                resources = Root.AddComponent<SectorCloudResources>();
                var mesh = resources.Mesh = new Mesh { name = "Owned gas billboard quad" };
                mesh.vertices = new[] {
                    new Vector3(-.5f, -.5f, 0), new Vector3(.5f, -.5f, 0),
                    new Vector3(.5f, .5f, 0), new Vector3(-.5f, .5f, 0),
                };
                mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                // Shader turns the quad in view space. Bound every possible camera orientation,
                // including its diagonals, rather than culling against a zero-thickness XY plane.
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1.414214f);
                var texture = resources.Texture = RadialTexture();
                var material = resources.Material = new Material(shader) { name = "Owned source gas sprites" };
                material.SetTexture("_MainTex", texture);
                var block = new MaterialPropertyBlock();
                foreach (var puff in parsed)
                {
                    var obj = new GameObject("Source gas puff " + puffs.Count);
                    obj.layer = parent.gameObject.layer;
                    obj.transform.SetParent(Root.transform, false);
                    obj.transform.localScale = Vector3.one * puff.Diameter;
                    obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = obj.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    renderer.lightProbeUsage = LightProbeUsage.Off;
                    renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    block.SetColor("_Color", puff.Color); // source color management is disabled.
                    renderer.SetPropertyBlock(block);
                    puff.Transform = obj.transform;
                    puffs.Add(puff);
                }
                Rebase(originX, originY, originZ);
            }
            catch
            {
                Clear();
                throw;
            }
        }

        // _partA radTex: 64x64 canvas, radial 0..32, stops (0,1), (.25,.5), (1,0).
        // Sample at texel centers, retain 8-bit alpha and mipmapped trilinear filtering.
        // Canvas rasterization/rounding may differ by one alpha byte; not a browser-pixel golden.
        static Texture2D RadialTexture()
        {
            var texture = new Texture2D(64, 64, TextureFormat.RGBA32, true, true) {
                name = "Owned source radial GLOW", wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear, anisoLevel = 1,
            };
            var pixels = new Color32[64 * 64];
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                double dx = (x + .5 - 32) / 32, dy = (y + .5 - 32) / 32;
                double r = Math.Sqrt(dx * dx + dy * dy);
                double alpha = r <= .25 ? 1 - 2 * r : Math.Max(0, (1 - r) * 2 / 3);
                byte a = (byte)Math.Round(alpha * 255);
                // A transparent canvas pixel has zero RGB after canvas premultiplied storage.
                // Retain that edge behavior when the texture/mips are filtered as straight RGBA.
                pixels[y * 64 + x] = a == 0 ? new Color32(0, 0, 0, 0) : new Color32(255, 255, 255, a);
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            return texture;
        }

        public void Rebase(double originX, double originY, double originZ)
        {
            Origin(originX, originY, originZ);
            if (!Root) return;
            foreach (var puff in puffs)
                if (puff.Transform)
                    puff.Transform.localPosition = new Vector3((float)(puff.X - originX),
                        (float)(puff.Y - originY), (float)-(puff.Z - originZ));
        }

        public void Clear()
        {
            if (Root) Root.SetActive(false); // Destroy is deferred in players; never draw old-sector puffs.
            if (resources) resources.ReleaseResources();
            if (Root) OwnedUnityResources.Release(Root);
            Root = null;
            resources = null;
            puffs.Clear();
        }

        public void Dispose() => Clear();
    }

    // Dynamic-only resource owner. Parent teardown also releases GPU allocations without relying
    // on caller discipline; imported Resources and unrelated materials are never captured/released.
    // Cleanup-only lifecycle callbacks must also run for owned Edit-mode resources.
    [ExecuteAlways]
    public sealed class SectorCloudResources : MonoBehaviour
    {
        public Mesh Mesh;
        public Material Material;
        public Texture2D Texture;
        public void ReleaseResources()
        {
            OwnedUnityResources.Release(Mesh);
            OwnedUnityResources.Release(Material);
            OwnedUnityResources.Release(Texture);
            Mesh = null;
            Material = null;
            Texture = null;
        }
        void OnDestroy() => ReleaseResources();
    }
}
