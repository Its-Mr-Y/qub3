using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    /// <summary>
    /// GPU-instanced 3D parallax space dust and velocity speed streaks rendered in a single
    /// Graphics.DrawMeshInstanced draw call with zero per-frame managed allocations.
    /// </summary>
    public sealed class NativeSpaceDust : MonoBehaviour
    {
        const int UltraCount = 512;
        const int HighCount = 220;
        const float BoxSize = 104f;
        const float HalfBox = BoxSize * 0.5f;
        const float NearFadeStart = 2.2f;
        const float NearFadeEnd = 4.5f;
        const float FarFadeStart = 40f;
        const float FarFadeEnd = 52f;
        const float UltraMaxStreak = 3.8f;
        const float HighMaxStreak = 2.35f;

        struct MoteSeed
        {
            public Vector3 Position;
            public Vector3 Color;
            public float BaseAlpha;
            public float BaseSize;
            public float Phase;
            public float ShimmerFreq;
            public float StreakScale;
        }

        readonly Matrix4x4[] matrices = new Matrix4x4[UltraCount];
        readonly Vector4[] instanceColors = new Vector4[UltraCount];
        readonly MoteSeed[] seeds = new MoteSeed[UltraCount];

        MaterialPropertyBlock propBlock;
        Mesh quadMesh;
        Material material;
        bool seedsReady;
        bool unavailable;

        bool enhanced;
        int qualityLevel;
        bool atmosphere;
        bool reducedMotion;

        float clock;
        Vector3 smoothedVelocity;
        bool hasPrevFrame;
        Vector3 prevCamPos;
        Vector3 prevRebaseAccum;
        float rebaseSign = 1f;

        static uint NextRand(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state;
        }

        static float Rand01(ref uint state) => (NextRand(ref state) & 0x00FFFFFFu) / 16777216f;

        void EnsureSeeds()
        {
            if (seedsReady) return;
            seedsReady = true;

            uint rng = 0x51A7D057u;
            for (int i = 0; i < UltraCount; i++)
            {
                Vector3 pos = new Vector3(
                    Rand01(ref rng) * BoxSize,
                    Rand01(ref rng) * BoxSize,
                    Rand01(ref rng) * BoxSize
                );

                // Subtle starlight white, faint synthwave cyan, violet, and pale gold flecks.
                float cPick = Rand01(ref rng);
                Vector3 rgb;
                if (cPick < 0.46f)
                    rgb = new Vector3(0.92f, 0.96f, 1.00f);
                else if (cPick < 0.74f)
                    rgb = new Vector3(0.45f, 0.92f, 1.00f);
                else if (cPick < 0.90f)
                    rgb = new Vector3(0.75f, 0.58f, 1.00f);
                else
                    rgb = new Vector3(1.00f, 0.88f, 0.62f);

                seeds[i] = new MoteSeed
                {
                    Position = pos,
                    Color = rgb,
                    BaseAlpha = Mathf.Lerp(0.18f, 0.46f, Rand01(ref rng)),
                    BaseSize = Mathf.Lerp(0.09f, 0.18f, Rand01(ref rng)),
                    Phase = Rand01(ref rng) * Mathf.PI * 2f,
                    ShimmerFreq = Mathf.Lerp(1.6f, 4.2f, Rand01(ref rng)),
                    StreakScale = Mathf.Lerp(0.72f, 1.0f, Rand01(ref rng)),
                };
            }
        }

        bool EnsureResources()
        {
            if (unavailable) return false;
            EnsureSeeds();
            if (propBlock == null) propBlock = new MaterialPropertyBlock();

            if (!quadMesh)
            {
                quadMesh = new Mesh { name = "QUB3 space dust quad" };
                quadMesh.vertices = new[]
                {
                    new Vector3(-0.5f, -0.5f, 0f),
                    new Vector3(0.5f, -0.5f, 0f),
                    new Vector3(0.5f, 0.5f, 0f),
                    new Vector3(-0.5f, 0.5f, 0f),
                };
                quadMesh.uv = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(1f, 0f),
                    new Vector2(1f, 1f),
                    new Vector2(0f, 1f),
                };
                quadMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                quadMesh.RecalculateNormals();
                quadMesh.RecalculateBounds();
            }

            if (!material)
            {
                Shader shader = Resources.Load<Shader>("Shaders/SpaceDust") ?? Shader.Find("QUB3/SpaceDust");
                if (!shader || !shader.isSupported)
                {
                    unavailable = true;
                    return false;
                }
                material = new Material(shader)
                {
                    name = "QUB3 space dust",
                    enableInstancing = true,
                };
            }

            return true;
        }

        public void Configure(bool enhanced, int qualityLevel, bool atmosphere, bool reducedMotion)
        {
            this.enhanced = enhanced;
            this.qualityLevel = qualityLevel;
            this.atmosphere = atmosphere;
            this.reducedMotion = reducedMotion;
        }

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);

        static float WrapCoord(float worldCamCoord) =>
            worldCamCoord - Mathf.Floor(worldCamCoord / BoxSize) * BoxSize;

        static float Smooth01(float t)
        {
            float x = Mathf.Clamp01(t);
            return x * x * (3f - 2f * x);
        }

        public void Tick(Camera flightCamera, Vector3 shipVelocityUnity, Vector3 rebaseAccum, float dt)
        {
            if (!enhanced || !atmosphere || reducedMotion || qualityLevel < 2 || !flightCamera || unavailable)
                return;
            if (!Finite(dt) || !Finite(shipVelocityUnity) || !Finite(rebaseAccum))
                return;

            Transform camTf = flightCamera.transform;
            Vector3 camPos = camTf.position;
            if (!Finite(camPos)) return;

            if (!EnsureResources()) return;

            float stepDt = Mathf.Clamp(dt, 0f, 0.1f);
            clock += stepDt;

            // Detect rebaseAccum sign convention automatically on origin shifts so dust never pops.
            if (hasPrevFrame)
            {
                Vector3 dRebase = rebaseAccum - prevRebaseAccum;
                if (dRebase.sqrMagnitude > 1f)
                {
                    Vector3 dCam = camPos - prevCamPos;
                    if ((dCam + dRebase).sqrMagnitude < (dCam - dRebase).sqrMagnitude)
                        rebaseSign = 1f;
                    else
                        rebaseSign = -1f;
                }
            }
            hasPrevFrame = true;
            prevCamPos = camPos;
            prevRebaseAccum = rebaseAccum;

            Vector3 worldCamPos = camPos + rebaseAccum * rebaseSign;
            float camModX = WrapCoord(worldCamPos.x);
            float camModY = WrapCoord(worldCamPos.y);
            float camModZ = WrapCoord(worldCamPos.z);

            float velBlend = stepDt > 0f ? 1f - Mathf.Exp(-stepDt * 12f) : 1f;
            smoothedVelocity = Vector3.Lerp(smoothedVelocity, shipVelocityUnity, velBlend);
            float speed = smoothedVelocity.magnitude;

            bool isUltra = qualityLevel >= 3;
            int activeCount = isUltra ? UltraCount : HighCount;
            float maxStreakLen = isUltra ? UltraMaxStreak : HighMaxStreak;

            float speedT = Mathf.Clamp01((speed - 6f) / 128f);
            float streakNorm = Mathf.Pow(speedT, 0.85f);
            float boostAlphaMul = 1f + 0.16f * speedT;
            bool canStreak = speed > 2f && streakNorm > 0.005f;
            Vector3 streakDir = canStreak ? -smoothedVelocity / speed : Vector3.zero;

            Vector3 camForward = camTf.forward;
            Vector3 camRight = camTf.right;
            Vector3 camUp = camTf.up;

            int drawCount = 0;
            for (int i = 0; i < activeCount; i++)
            {
                MoteSeed seed = seeds[i];

                float dx = seed.Position.x - camModX;
                if (dx < -HalfBox) dx += BoxSize;
                else if (dx >= HalfBox) dx -= BoxSize;

                float dy = seed.Position.y - camModY;
                if (dy < -HalfBox) dy += BoxSize;
                else if (dy >= HalfBox) dy -= BoxSize;

                float dz = seed.Position.z - camModZ;
                if (dz < -HalfBox) dz += BoxSize;
                else if (dz >= HalfBox) dz -= BoxSize;

                float distSq = dx * dx + dy * dy + dz * dz;
                if (distSq <= NearFadeStart * NearFadeStart || distSq >= FarFadeEnd * FarFadeEnd)
                    continue;

                float dist = Mathf.Sqrt(distSq);
                float nearFade = Smooth01((dist - NearFadeStart) / (NearFadeEnd - NearFadeStart));
                float farFade = 1f - Smooth01((dist - FarFadeStart) / (FarFadeEnd - FarFadeStart));
                float fade = nearFade * farFade;
                if (fade <= 0.002f) continue;

                Vector3 motePos = new Vector3(camPos.x + dx, camPos.y + dy, camPos.z + dz);
                Vector3 toCam = new Vector3(-dx / dist, -dy / dist, -dz / dist);

                Vector3 axisX;
                Vector3 axisY;
                float streakLen;
                if (canStreak)
                {
                    Vector3 proj = streakDir - toCam * Vector3.Dot(streakDir, toCam);
                    float projLenSq = proj.sqrMagnitude;
                    if (projLenSq > 0.0004f)
                    {
                        float projLen = Mathf.Sqrt(projLenSq);
                        axisY = proj / projLen;
                        axisX = Vector3.Cross(axisY, toCam);
                        float xLen = axisX.magnitude;
                        axisX = xLen > 1e-4f ? axisX / xLen : camRight;
                        streakLen = Mathf.Lerp(seed.BaseSize, maxStreakLen * seed.StreakScale,
                            streakNorm * Mathf.Clamp01(projLen * 1.15f));
                    }
                    else
                    {
                        axisX = camRight;
                        axisY = camUp;
                        streakLen = seed.BaseSize;
                    }
                }
                else
                {
                    axisX = camRight;
                    axisY = camUp;
                    streakLen = seed.BaseSize;
                }

                float width = seed.BaseSize * Mathf.Lerp(1f, 0.58f, streakNorm);

                Matrix4x4 m;
                m.m00 = axisX.x * width; m.m01 = axisY.x * streakLen; m.m02 = toCam.x; m.m03 = motePos.x;
                m.m10 = axisX.y * width; m.m11 = axisY.y * streakLen; m.m12 = toCam.y; m.m13 = motePos.y;
                m.m20 = axisX.z * width; m.m21 = axisY.z * streakLen; m.m22 = toCam.z; m.m23 = motePos.z;
                m.m30 = 0f;              m.m31 = 0f;                  m.m32 = 0f;      m.m33 = 1f;
                matrices[drawCount] = m;

                float shimmer = 0.86f + 0.14f * Mathf.Sin(clock * seed.ShimmerFreq + seed.Phase);
                float alpha = Mathf.Clamp(seed.BaseAlpha * boostAlphaMul * shimmer * fade, 0f, 0.52f);
                instanceColors[drawCount] = new Vector4(seed.Color.x, seed.Color.y, seed.Color.z, alpha);
                drawCount++;
            }

            if (drawCount <= 0) return;

            propBlock.SetVectorArray("_Color", instanceColors);
            Graphics.DrawMeshInstanced(
                quadMesh,
                0,
                material,
                matrices,
                drawCount,
                propBlock,
                ShadowCastingMode.Off,
                false,
                0,
                flightCamera,
                LightProbeUsage.Off
            );
        }

        public void Clear()
        {
            clock = 0f;
            smoothedVelocity = Vector3.zero;
            hasPrevFrame = false;
            prevCamPos = Vector3.zero;
            prevRebaseAccum = Vector3.zero;
            rebaseSign = 1f;
        }

        void OnDestroy()
        {
            Clear();
            OwnedUnityResources.Release(quadMesh);
            quadMesh = null;
            OwnedUnityResources.Release(material);
            material = null;
        }
    }
}
