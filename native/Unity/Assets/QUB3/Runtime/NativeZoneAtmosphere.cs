using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    /// <summary>
    /// Lightweight per-sector atmospheric weather & ambient particle field for all 9 QUB3 sectors.
    /// Renders 160 camera-centered soft-glow billboard motes in a single dynamic mesh draw call
    /// with a procedural 32x32 radial texture and zero per-frame managed allocations.
    /// </summary>
    public sealed class NativeZoneAtmosphere : MonoBehaviour
    {
        const int ParticleCount = 160;
        const int TextureSize = 32;
        const float BoxSize = 76f;
        const float HalfBox = BoxSize * 0.5f;
        const float ForwardOffset = 10f;
        const float NearFadeStart = 2.5f;
        const float NearFadeEnd = 6.5f;
        const float EdgeFadeStart = HalfBox * 0.72f;
        const float EdgeFadeEnd = HalfBox * 0.98f;
        const float TeleportResetDistanceSq = 90f * 90f;

        static readonly Vector3 MeshBoundsSize = new Vector3(BoxSize + 8f, BoxSize + 8f, BoxSize + 8f);

        struct SectorProfile
        {
            public Color ColorA;
            public Color ColorB;
            public float Alpha;
            public float SizeMin;
            public float SizeMax;
            public float LifetimeMin;
            public float LifetimeMax;
            public Vector3 DriftVelocity;
            public float TurbulenceStrength;
            public float TurbulenceFreq;
            public float TurbulenceScroll;
            public float PulseSpeed;
        }

        struct Particle
        {
            public Vector3 Pos;
            public float Age;
            public float Lifetime;
            public float ColorT;
            public float SizeT;
            public float Phase;
            public float ShimmerMul;
        }

        static readonly SectorProfile ProfileHub = new SectorProfile
        {
            // Calm subtle cyan/violet station stardust motes
            ColorA = ParseHex("#52e5ff"),
            ColorB = ParseHex("#9c7cff"),
            Alpha = 0.46f,
            SizeMin = 0.18f,
            SizeMax = 0.42f,
            LifetimeMin = 5.5f,
            LifetimeMax = 8.5f,
            DriftVelocity = new Vector3(0.30f, 0.25f, 0.20f),
            TurbulenceStrength = 0.35f,
            TurbulenceFreq = 0.08f,
            TurbulenceScroll = 0.35f,
            PulseSpeed = 1.1f,
        };

        static readonly SectorProfile ProfileHaven = new SectorProfile
        {
            // Warm golden-emerald solar pollen / sunlit nebula motes drifting gently upward
            ColorA = ParseHex("#ffd466"),
            ColorB = ParseHex("#5cf2a4"),
            Alpha = 0.54f,
            SizeMin = 0.22f,
            SizeMax = 0.55f,
            LifetimeMin = 5.0f,
            LifetimeMax = 7.8f,
            DriftVelocity = new Vector3(0.20f, 1.35f, 0.15f),
            TurbulenceStrength = 0.60f,
            TurbulenceFreq = 0.09f,
            TurbulenceScroll = 0.45f,
            PulseSpeed = 1.4f,
        };

        static readonly SectorProfile ProfileAbyss = new SectorProfile
        {
            // Bioluminescent deep-violet & neon-magenta floating abyssal spores with slow organic curl
            ColorA = ParseHex("#7b3fff"),
            ColorB = ParseHex("#ff3ec8"),
            Alpha = 0.62f,
            SizeMin = 0.24f,
            SizeMax = 0.62f,
            LifetimeMin = 6.0f,
            LifetimeMax = 9.2f,
            DriftVelocity = new Vector3(0.15f, 0.45f, -0.15f),
            TurbulenceStrength = 1.25f,
            TurbulenceFreq = 0.07f,
            TurbulenceScroll = 0.32f,
            PulseSpeed = 0.9f,
        };

        static readonly SectorProfile ProfileDrift = new SectorProfile
        {
            // Cool silver-amber metallic salvage dust & glittering debris flecks drifting across the belt
            ColorA = ParseHex("#c8d6e8"),
            ColorB = ParseHex("#e8a856"),
            Alpha = 0.50f,
            SizeMin = 0.16f,
            SizeMax = 0.44f,
            LifetimeMin = 4.8f,
            LifetimeMax = 7.4f,
            DriftVelocity = new Vector3(2.60f, -0.35f, 0.90f),
            TurbulenceStrength = 0.48f,
            TurbulenceFreq = 0.11f,
            TurbulenceScroll = 0.50f,
            PulseSpeed = 1.8f,
        };

        static readonly SectorProfile ProfileFoundry = new SectorProfile
        {
            // Rising fiery orange-red volcanic forge embers & heat sparks drifting upward rapidly
            ColorA = ParseHex("#ff7b24"),
            ColorB = ParseHex("#ff321c"),
            Alpha = 0.74f,
            SizeMin = 0.20f,
            SizeMax = 0.54f,
            LifetimeMin = 3.2f,
            LifetimeMax = 5.4f,
            DriftVelocity = new Vector3(0.35f, 4.80f, 0.25f),
            TurbulenceStrength = 1.45f,
            TurbulenceFreq = 0.14f,
            TurbulenceScroll = 1.20f,
            PulseSpeed = 2.8f,
        };

        static readonly SectorProfile ProfileReach = new SectorProfile
        {
            // Crisp glacial cyan-white crystalline prism shards / stardust ribbons
            ColorA = ParseHex("#7cf4ff"),
            ColorB = ParseHex("#eafcff"),
            Alpha = 0.58f,
            SizeMin = 0.18f,
            SizeMax = 0.48f,
            LifetimeMin = 4.5f,
            LifetimeMax = 6.8f,
            DriftVelocity = new Vector3(1.90f, 0.65f, 1.40f),
            TurbulenceStrength = 0.72f,
            TurbulenceFreq = 0.12f,
            TurbulenceScroll = 0.70f,
            PulseSpeed = 2.1f,
        };

        static readonly SectorProfile ProfileRim = new SectorProfile
        {
            // High-energy crimson-violet crackling void storm sparks with rapid erratic turbulence
            ColorA = ParseHex("#ff2965"),
            ColorB = ParseHex("#a83cff"),
            Alpha = 0.76f,
            SizeMin = 0.18f,
            SizeMax = 0.50f,
            LifetimeMin = 2.4f,
            LifetimeMax = 4.2f,
            DriftVelocity = new Vector3(1.20f, 0.80f, -1.60f),
            TurbulenceStrength = 3.20f,
            TurbulenceFreq = 0.22f,
            TurbulenceScroll = 2.60f,
            PulseSpeed = 4.2f,
        };

        static readonly SectorProfile ProfileCrucible = new SectorProfile
        {
            // Warfront solar-gold & obsidian-magenta plasma battle embers
            ColorA = ParseHex("#ffc845"),
            ColorB = ParseHex("#ff3ba7"),
            Alpha = 0.70f,
            SizeMin = 0.22f,
            SizeMax = 0.56f,
            LifetimeMin = 3.4f,
            LifetimeMax = 5.6f,
            DriftVelocity = new Vector3(0.85f, 2.70f, -0.55f),
            TurbulenceStrength = 1.65f,
            TurbulenceFreq = 0.15f,
            TurbulenceScroll = 1.35f,
            PulseSpeed = 2.5f,
        };

        static readonly SectorProfile ProfileStrike = new SectorProfile
        {
            // High-intensity imperial gold & crimson-magenta raid arena energy sparks
            ColorA = ParseHex("#ffd24c"),
            ColorB = ParseHex("#ff1f6b"),
            Alpha = 0.80f,
            SizeMin = 0.22f,
            SizeMax = 0.58f,
            LifetimeMin = 2.6f,
            LifetimeMax = 4.6f,
            DriftVelocity = new Vector3(0.55f, 3.10f, -0.75f),
            TurbulenceStrength = 2.45f,
            TurbulenceFreq = 0.19f,
            TurbulenceScroll = 2.10f,
            PulseSpeed = 3.8f,
        };

        readonly Particle[] particles = new Particle[ParticleCount];
        readonly Vector3[] vertices = new Vector3[ParticleCount * 4];
        readonly Color32[] colors = new Color32[ParticleCount * 4];

        Mesh quadBatchMesh;
        Texture2D glowTexture;
        Material particleMaterial;
        bool shaderUnavailable;

        string activeSector = "";
        SectorProfile currentProfile = ProfileHub;
        Vector3 prevCamPos;
        bool hasPrevCamPos;
        float animTime;
        uint rngState = 0x7A7E4B1Du;

        public void Tick(string sectorId, Camera cam, float dt)
        {
            if (cam == null || !cam.gameObject.activeInHierarchy || string.IsNullOrWhiteSpace(sectorId))
            {
                hasPrevCamPos = false;
                return;
            }

            if (!EnsureResources())
                return;

            Transform camTf = cam.transform;
            Vector3 camPos = camTf.position;
            Vector3 camForward = camTf.forward;
            Vector3 camRight = camTf.right;
            Vector3 camUp = camTf.up;
            Vector3 volumeCenter = camPos + camForward * ForwardOffset;

            bool teleported = hasPrevCamPos && (camPos - prevCamPos).sqrMagnitude > TeleportResetDistanceSq;
            prevCamPos = camPos;
            hasPrevCamPos = true;

            string normalized = NormalizeSector(sectorId);
            bool sectorChanged = !string.Equals(activeSector, normalized, StringComparison.Ordinal);

            if (sectorChanged)
            {
                activeSector = normalized;
                currentProfile = ResolveProfile(normalized);
                SeedAllParticles(volumeCenter, currentProfile);
            }
            else if (teleported)
            {
                SeedAllParticles(volumeCenter, currentProfile);
            }

            float step = Mathf.Clamp(dt, 0f, 0.1f);
            animTime += step;

            UpdateAndBuildMesh(volumeCenter, camPos, camRight, camUp, currentProfile, step);

            Graphics.DrawMesh(
                quadBatchMesh,
                Matrix4x4.identity,
                particleMaterial,
                0,
                cam,
                0,
                null,
                ShadowCastingMode.Off,
                false);
        }

        public void Clear()
        {
            if (quadBatchMesh != null)
            {
                SafeDestroy(quadBatchMesh);
                quadBatchMesh = null;
            }

            if (particleMaterial != null)
            {
                SafeDestroy(particleMaterial);
                particleMaterial = null;
            }

            if (glowTexture != null)
            {
                SafeDestroy(glowTexture);
                glowTexture = null;
            }

            activeSector = "";
            hasPrevCamPos = false;
            animTime = 0f;
            shaderUnavailable = false;
        }

        void OnDestroy() => Clear();

        bool EnsureResources()
        {
            if (shaderUnavailable)
                return false;

            if (quadBatchMesh != null && particleMaterial != null && glowTexture != null)
                return true;

            if (glowTexture == null)
                glowTexture = CreateRadialGlowTexture(TextureSize);

            if (particleMaterial == null)
            {
                particleMaterial = CreateSafeParticleMaterial(glowTexture);
                if (particleMaterial == null)
                {
                    shaderUnavailable = true;
                    return false;
                }
            }

            if (quadBatchMesh == null)
            {
                quadBatchMesh = new Mesh { name = "NativeZoneAtmosphereBatch" };
                quadBatchMesh.MarkDynamic();

                var uvs = new Vector2[ParticleCount * 4];
                var triangles = new int[ParticleCount * 6];
                for (int i = 0; i < ParticleCount; i++)
                {
                    int v = i * 4;
                    uvs[v + 0] = new Vector2(0f, 0f);
                    uvs[v + 1] = new Vector2(1f, 0f);
                    uvs[v + 2] = new Vector2(1f, 1f);
                    uvs[v + 3] = new Vector2(0f, 1f);

                    int t = i * 6;
                    triangles[t + 0] = v + 0;
                    triangles[t + 1] = v + 2;
                    triangles[t + 2] = v + 1;
                    triangles[t + 3] = v + 0;
                    triangles[t + 4] = v + 3;
                    triangles[t + 5] = v + 2;
                }

                quadBatchMesh.vertices = vertices;
                quadBatchMesh.uv = uvs;
                quadBatchMesh.colors32 = colors;
                quadBatchMesh.triangles = triangles;
                quadBatchMesh.bounds = new Bounds(Vector3.zero, MeshBoundsSize);
            }

            return true;
        }

        void SeedAllParticles(Vector3 center, SectorProfile profile)
        {
            for (int i = 0; i < ParticleCount; i++)
            {
                float life = Mathf.Lerp(profile.LifetimeMin, profile.LifetimeMax, Rand01());
                particles[i] = new Particle
                {
                    Pos = new Vector3(
                        center.x + (Rand01() - 0.5f) * BoxSize,
                        center.y + (Rand01() - 0.5f) * BoxSize,
                        center.z + (Rand01() - 0.5f) * BoxSize),
                    Age = Rand01() * life,
                    Lifetime = life,
                    ColorT = Rand01(),
                    SizeT = Rand01(),
                    Phase = Rand01() * Mathf.PI * 2f,
                    ShimmerMul = Mathf.Lerp(0.75f, 1.35f, Rand01()),
                };
            }
        }

        void RespawnParticle(ref Particle p, Vector3 center, SectorProfile profile)
        {
            p.Pos = new Vector3(
                center.x + (Rand01() - 0.5f) * BoxSize,
                center.y + (Rand01() - 0.5f) * BoxSize,
                center.z + (Rand01() - 0.5f) * BoxSize);
            p.Age = 0f;
            p.Lifetime = Mathf.Lerp(profile.LifetimeMin, profile.LifetimeMax, Rand01());
            p.ColorT = Rand01();
            p.SizeT = Rand01();
            p.Phase = Rand01() * Mathf.PI * 2f;
            p.ShimmerMul = Mathf.Lerp(0.75f, 1.35f, Rand01());
        }

        void UpdateAndBuildMesh(
            Vector3 volumeCenter,
            Vector3 camPos,
            Vector3 camRight,
            Vector3 camUp,
            SectorProfile profile,
            float step)
        {
            float freq = profile.TurbulenceFreq;
            float strength = profile.TurbulenceStrength;
            float scrollT = animTime * profile.TurbulenceScroll;
            Vector3 drift = profile.DriftVelocity;

            for (int i = 0; i < ParticleCount; i++)
            {
                ref Particle p = ref particles[i];
                p.Age += step;
                if (p.Age >= p.Lifetime)
                    RespawnParticle(ref p, volumeCenter, profile);

                // Smooth 3D curl-like turbulence + per-sector drift
                float nx = Mathf.Sin(p.Pos.y * freq + scrollT + p.Phase) * strength;
                float ny = Mathf.Cos(p.Pos.z * freq + scrollT * 1.13f + p.Phase * 1.7f) * strength;
                float nz = Mathf.Sin(p.Pos.x * freq - scrollT * 0.87f + p.Phase * 2.3f) * strength;

                p.Pos.x += (drift.x + nx) * step;
                p.Pos.y += (drift.y + ny) * step;
                p.Pos.z += (drift.z + nz) * step;

                // Seamless camera-centered toroidal wrap
                p.Pos.x = WrapCoord(p.Pos.x, volumeCenter.x);
                p.Pos.y = WrapCoord(p.Pos.y, volumeCenter.y);
                p.Pos.z = WrapCoord(p.Pos.z, volumeCenter.z);

                float normAge = p.Lifetime > 0.001f ? Mathf.Clamp01(p.Age / p.Lifetime) : 0.5f;
                float lifeFade = normAge < 0.18f
                    ? normAge / 0.18f
                    : (normAge > 0.76f ? (1f - normAge) / 0.24f : 1f);

                // Distance-based soft fade near camera lens and at volume boundary
                Vector3 toCam = p.Pos - camPos;
                float distToCam = toCam.magnitude;
                float nearFade = Mathf.Clamp01((distToCam - NearFadeStart) / (NearFadeEnd - NearFadeStart));

                float dx = Mathf.Abs(p.Pos.x - volumeCenter.x);
                float dy = Mathf.Abs(p.Pos.y - volumeCenter.y);
                float dz = Mathf.Abs(p.Pos.z - volumeCenter.z);
                float maxAxis = dx > dy ? (dx > dz ? dx : dz) : (dy > dz ? dy : dz);
                float edgeFade = 1f - Mathf.Clamp01((maxAxis - EdgeFadeStart) / (EdgeFadeEnd - EdgeFadeStart));

                float shimmer = 0.78f + 0.22f * Mathf.Sin(animTime * profile.PulseSpeed * p.ShimmerMul + p.Phase);
                float alpha = Mathf.Clamp01(profile.Alpha * lifeFade * nearFade * edgeFade * shimmer);

                // Gentle size swell over lifetime
                float sizeScale = normAge < 0.25f
                    ? Mathf.Lerp(0.55f, 1.0f, normAge / 0.25f)
                    : Mathf.Lerp(1.0f, 0.45f, (normAge - 0.25f) / 0.75f);
                float halfSize = Mathf.Lerp(profile.SizeMin, profile.SizeMax, p.SizeT) * sizeScale * 0.5f;

                Vector3 rx = camRight * halfSize;
                Vector3 uy = camUp * halfSize;

                int v = i * 4;
                vertices[v + 0] = p.Pos - rx - uy;
                vertices[v + 1] = p.Pos + rx - uy;
                vertices[v + 2] = p.Pos + rx + uy;
                vertices[v + 3] = p.Pos - rx + uy;

                Color c = Color.Lerp(profile.ColorA, profile.ColorB, p.ColorT);
                byte rByte = (byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f);
                byte gByte = (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f);
                byte bByte = (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f);
                byte aByte = (byte)Mathf.RoundToInt(alpha * 255f);
                var c32 = new Color32(rByte, gByte, bByte, aByte);

                colors[v + 0] = c32;
                colors[v + 1] = c32;
                colors[v + 2] = c32;
                colors[v + 3] = c32;
            }

            quadBatchMesh.vertices = vertices;
            quadBatchMesh.colors32 = colors;
            quadBatchMesh.bounds = new Bounds(volumeCenter, MeshBoundsSize);
        }

        static float WrapCoord(float coord, float center)
        {
            float delta = coord - center;
            if (delta > HalfBox)
                delta -= BoxSize * Mathf.Floor((delta + HalfBox) / BoxSize);
            else if (delta < -HalfBox)
                delta += BoxSize * Mathf.Floor((-delta + HalfBox) / BoxSize);
            return center + delta;
        }

        float Rand01()
        {
            rngState ^= rngState << 13;
            rngState ^= rngState >> 17;
            rngState ^= rngState << 5;
            return (rngState & 0x00FFFFFFu) / 16777216f;
        }

        static SectorProfile ResolveProfile(string normalizedSector)
        {
            switch (normalizedSector)
            {
                case "hub":      return ProfileHub;
                case "quarry":   return ProfileHaven;
                case "haven":    return ProfileHaven;
                case "abyss":    return ProfileAbyss;
                case "drift":    return ProfileDrift;
                case "foundry":  return ProfileFoundry;
                case "reach":    return ProfileReach;
                case "rim":      return ProfileRim;
                case "crucible": return ProfileCrucible;
                case "strike":   return ProfileStrike;
                default:         return ProfileHub;
            }
        }

        static string NormalizeSector(string sector)
        {
            return string.IsNullOrWhiteSpace(sector) ? "" : sector.Trim().ToLowerInvariant();
        }

        static Texture2D CreateRadialGlowTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false)
            {
                name = "NativeZoneAtmosphereGlow32",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };

            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float invHalf = 1f / half;

            for (int y = 0; y < size; y++)
            {
                float dy = (y - half) * invHalf;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) * invHalf;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float d = Mathf.Clamp01(1f - r);
                    // Crisp luminous core with soft radial halo, zero alpha at quad boundary.
                    float core = d * d * d;
                    float halo = d * d * 0.42f;
                    float alpha = Mathf.Clamp01(core + halo);
                    byte aByte = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[row + x] = new Color32(255, 255, 255, aByte);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        static Material CreateSafeParticleMaterial(Texture2D mainTex)
        {
            // Sprites/Default is guaranteed in Always Included Shaders across Windows/macOS/Linux,
            // supports vertex colors + alpha + _MainTex, and never produces missing-shader pink squares.
            Shader shader = Shader.Find("Sprites/Default");
            bool isStandardParticle = false;
            bool isShipFxAdditive = false;

            if (shader == null || !shader.isSupported)
            {
                shader = Shader.Find("Particles/Standard Unlit");
                isStandardParticle = shader != null && shader.isSupported;
            }
            if (shader == null || !shader.isSupported)
            {
                shader = Resources.Load<Shader>("ShipFxAdditive") ?? Shader.Find("QUB3/ShipFxAdditive");
                isShipFxAdditive = shader != null && shader.isSupported;
            }
            if (shader == null || !shader.isSupported)
            {
                shader = Shader.Find("Unlit/Transparent");
            }
            if (shader == null || !shader.isSupported)
                return null;

            var mat = new Material(shader)
            {
                name = "NativeZoneAtmosphereMat",
                color = Color.white,
            };

            if (mat.HasProperty("_MainTex"))
                mat.SetTexture("_MainTex", mainTex);

            if (isStandardParticle)
            {
                if (mat.HasProperty("_Mode")) mat.SetFloat("_Mode", 2f);
                if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.One);
                if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_ALPHABLEND_ON");
                mat.renderQueue = (int)RenderQueue.Transparent;
            }
            else if (isShipFxAdditive)
            {
                if (mat.HasProperty("_Radial")) mat.SetFloat("_Radial", 1f);
                if (mat.HasProperty("_Tint")) mat.SetColor("_Tint", Color.white);
            }

            return mat;
        }

        static Color ParseHex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
        }

        static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
