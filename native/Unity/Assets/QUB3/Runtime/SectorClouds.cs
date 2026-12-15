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
    public sealed class SectorClouds : IDisposable, ISectorCloudAtmosphereTarget
    {
        public const int PuffsPerCloud = 18;
        public const int MaxClouds = 16; // shared.js genGasClouds, including its gate-adjacent first cloud.
        public const int MaxSprites = MaxClouds * PuffsPerCloud;
        readonly List<Puff> puffs = new List<Puff>(MaxSprites);
        readonly MaterialPropertyBlock runtimeBlock = new MaterialPropertyBlock();
        SectorCloudResources resources;
        Transform parentTransform;
        Camera flightCamera;
        double originX, originY, originZ;
        bool runtimeAnimated;
        public GameObject Root { get; private set; }
        public int SpriteCount => Root ? puffs.Count : 0;
        public bool HasCloudSprites => Root && resources && puffs.Count > 0;
        public Material OriginalCloudMaterial => Root && resources ? resources.Material : null;

        // The optional shader owns only its clone; original puff colors and base cloud material
        // remain under this source-art owner. Null restores BEFORE clone release.
        public void ForwardAtmosphereMaterial(Material optional)
        {
            if (!Root || !resources) return;
            Material selected = optional ? optional : resources.Material;
            foreach (var puff in puffs)
                if (puff.Transform)
                {
                    var renderer = puff.Renderer ? puff.Renderer : puff.Transform.GetComponent<MeshRenderer>();
                    if (renderer) renderer.sharedMaterial = selected;
                }
        }


        sealed class Puff
        {
            public double X, Y, Z;
            public float Diameter;
            public Color Color;
            public Transform Transform;
            public MeshRenderer Renderer;
            public float Phase;
            public float NormalizedRadius;
            public bool IsEnvelope;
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
                var center = Triple(cloud["center"], "center");
                double cx = (double)center[0], cy = (double)center[1], cz = (double)center[2];
                double radius = Number(cloud["radius"], "radius");
                if (radius <= 0 || radius > 10000) throw new InvalidDataException("Invalid cloud radius");
                var sprites = cloud["puffs"] as JArray;
                if (sprites == null || sprites.Count != PuffsPerCloud)
                    throw new InvalidDataException("Expected exactly eighteen source puffs per cloud");
                int puffInCloud = 0;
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
                    double px = (double)position[0], py = (double)position[1], pz = (double)position[2];
                    double dx = px - cx, dy = py - cy, dz = pz - cz;
                    float normR = radius > 1e-6
                        ? Mathf.Clamp01((float)(Math.Sqrt(dx * dx + dy * dy + dz * dz) / radius))
                        : 0f;
                    parsed.Add(new Puff {
                        X = px, Y = py, Z = pz,
                        Diameter = (float)diameter,
                        Color = new Color((float)color[0], (float)color[1], (float)color[2], (float)alpha),
                        Phase = (parsed.Count + 1) * 1.618034f,
                        NormalizedRadius = normR,
                        IsEnvelope = puffInCloud == 0,
                    });
                    puffInCloud++;
                }
            }
            Shader shader = parsed.Count == 0 ? null : Shader.Find("QUB3/SectorCloud");
            if (parsed.Count != 0 && !shader) throw new InvalidOperationException("Missing QUB3/SectorCloud shader");
            Clear();
            if (parsed.Count == 0) return; // Hub: no puffs, no owned GPU allocations.
            try
            {
                parentTransform = parent;
                flightCamera = parent.GetComponent<WorldView>()?.FlightCamera;
                Root = new GameObject("Original source gas clouds");
                Root.transform.SetParent(parent, false);
                resources = Root.AddComponent<SectorCloudResources>();
                resources.Owner = this;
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
                    puff.Renderer = renderer;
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

        static float SmoothStep01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        // Play-mode only volumetric layering, gentle drift/shimmer (on High/Ultra), and
        // smooth proximity/near-plane fade. Never executes in Edit-mode SectorCloudChecks.
        internal void TickRuntime()
        {
            if (!Application.isPlaying || !Root || !resources || puffs.Count == 0)
                return;
            if (!flightCamera && parentTransform)
                flightCamera = parentTransform.GetComponent<WorldView>()?.FlightCamera;
            bool hasCamera = flightCamera && flightCamera.isActiveAndEnabled;
            float ultraFx = Shader.GetGlobalFloat("_Qub3UltraFx");
            bool highOrUltra = ultraFx > 0.4f;

            if (!highOrUltra && !hasCamera && !runtimeAnimated)
                return;

            Vector3 camLocalPos = Vector3.zero;
            Vector3 camLocalFwd = Vector3.forward;
            float nearClip = 1.5f;
            if (hasCamera)
            {
                Transform camTf = flightCamera.transform;
                camLocalPos = Root.transform.InverseTransformPoint(camTf.position);
                camLocalFwd = Root.transform.InverseTransformDirection(camTf.forward);
                nearClip = Mathf.Max(1f, flightCamera.nearClipPlane + 1f);
            }

            bool activeEnhancement = highOrUltra || hasCamera;
            runtimeAnimated = activeEnhancement;
            float t = Time.unscaledTime;

            for (int i = 0; i < puffs.Count; i++)
            {
                var puff = puffs[i];
                if (!puff.Transform || !puff.Renderer)
                    continue;

                float baseX = (float)(puff.X - originX);
                float baseY = (float)(puff.Y - originY);
                float baseZ = (float)-(puff.Z - originZ);

                Vector3 pos;
                float scale;
                Color col = puff.Color;

                if (highOrUltra)
                {
                    float phase = puff.Phase;
                    float driftAmp = puff.Diameter * (puff.IsEnvelope ? 0.015f : 0.032f);
                    pos = new Vector3(
                        baseX + Mathf.Sin(t * 0.13f + phase) * driftAmp,
                        baseY + Mathf.Cos(t * 0.11f + phase * 1.27f) * driftAmp,
                        baseZ + Mathf.Sin(t * 0.15f - phase * 0.73f) * driftAmp
                    );

                    float breath = 1f + (puff.IsEnvelope ? 0.055f : 0.045f) * Mathf.Sin(t * 0.21f + phase * 0.85f);
                    scale = puff.Diameter * (puff.IsEnvelope ? 1.06f * breath : breath);

                    float shimmer = 0.93f + 0.14f * (0.5f + 0.5f * Mathf.Sin(t * 0.34f + phase * 1.63f));
                    float coreBias = 1f - puff.NormalizedRadius;
                    if (puff.IsEnvelope)
                    {
                        col.r *= 0.88f * shimmer;
                        col.g *= 0.94f * shimmer;
                        col.b *= 1.06f * shimmer;
                        col.a *= 0.72f;
                    }
                    else
                    {
                        float lum = Mathf.Lerp(0.90f, 1.16f, coreBias) * shimmer;
                        float rimCool = puff.NormalizedRadius * 0.08f;
                        col.r = Mathf.Clamp01(col.r * lum * (1f + coreBias * 0.05f - rimCool * 0.5f));
                        col.g = Mathf.Clamp01(col.g * lum);
                        col.b = Mathf.Clamp01(col.b * lum * (1f + rimCool));
                        col.a *= Mathf.Lerp(0.84f, 1.15f, coreBias) * (0.94f + 0.10f * Mathf.Sin(t * 0.27f + phase));
                    }
                }
                else
                {
                    pos = new Vector3(baseX, baseY, baseZ);
                    scale = puff.Diameter;
                }

                if (hasCamera)
                {
                    Vector3 delta = pos - camLocalPos;
                    float dist = delta.magnitude;
                    float radius = scale * 0.5f;
                    float radialFade = SmoothStep01((dist - radius * 0.22f) / Mathf.Max(1f, radius * 0.93f));
                    float forwardDepth = Vector3.Dot(delta, camLocalFwd);
                    float nearFade = SmoothStep01((forwardDepth - nearClip) / Mathf.Max(8f, radius * 0.45f));
                    col.a *= radialFade * nearFade;
                }

                puff.Transform.localPosition = pos;
                puff.Transform.localScale = new Vector3(scale, scale, scale);
                puff.Renderer.enabled = !hasCamera || col.a > 0.001f;
                runtimeBlock.SetColor("_Color", col);
                puff.Renderer.SetPropertyBlock(runtimeBlock);
            }
        }

        // _partA radTex: 64x64 canvas, radial 0..32, stops (0,1), (.25,.5), (1,0),
        // with smooth outer edge feathering to prevent visible billboard borders under wisps.
        static Texture2D RadialTexture()
        {
            var texture = new Texture2D(64, 64, TextureFormat.RGBA32, true, true) {
                name = "Owned source radial GLOW", wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear, anisoLevel = 4,
            };
            var pixels = new Color32[64 * 64];
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                double dx = (x + .5 - 32) / 32, dy = (y + .5 - 32) / 32;
                double r = Math.Sqrt(dx * dx + dy * dy);
                double alpha;
                if (r <= .25)
                {
                    alpha = 1 - 1.8 * r;
                }
                else if (r < .97)
                {
                    double u = (r - .25) / .72;
                    double smooth = u * u * (3 - 2 * u);
                    alpha = .55 * (1 - smooth);
                }
                else
                {
                    alpha = 0;
                }
                byte a = (byte)Math.Round(Math.Max(0, Math.Min(1, alpha)) * 255);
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
            this.originX = originX;
            this.originY = originY;
            this.originZ = originZ;
            if (!Root) return;
            foreach (var puff in puffs)
                if (puff.Transform)
                    puff.Transform.localPosition = new Vector3((float)(puff.X - originX),
                        (float)(puff.Y - originY), (float)-(puff.Z - originZ));
        }

        public void Clear()
        {
            if (Root) Root.SetActive(false); // Destroy is deferred in players; never draw old-sector puffs.
            if (resources)
            {
                resources.Owner = null;
                resources.ReleaseResources();
            }
            if (Root) OwnedUnityResources.Release(Root);
            Root = null;
            resources = null;
            parentTransform = null;
            flightCamera = null;
            runtimeAnimated = false;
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
        internal SectorClouds Owner;
        void LateUpdate() => Owner?.TickRuntime();
        public void ReleaseResources()
        {
            Owner = null;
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
