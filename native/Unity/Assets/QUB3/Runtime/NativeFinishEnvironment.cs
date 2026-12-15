// Private reflection source: six source panels sampled into a bounded cubemap.
// This is NOT Three.js PMREM/GGX; no scene.environment or shared sky is changed.
using System;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    public sealed class NativeFinishEnvironment : IDisposable
    {
        const int Side = 128;
        Cubemap cube;
        string sector;
        bool disposed;
        public Cubemap Current => cube;

        readonly struct PreparedPanel
        {
            public readonly Vector3 Pos, Normal, Right, Up;
            public readonly float HalfW, HalfH;
            public readonly Color Radiance;

            public PreparedPanel(Vector3 pos, Vector3 normal, Vector3 right, Vector3 up,
                float halfW, float halfH, Color radiance)
            {
                Pos = pos;
                Normal = normal;
                Right = right;
                Up = up;
                HalfW = halfW;
                HalfH = halfH;
                Radiance = radiance;
            }
        }

        struct PanelHit
        {
            public float Distance;
            public float Alpha;
            public Color Radiance;
        }

        static Vector3 Ray(CubemapFace face, float u, float v)
        {
            var p = face switch
            {
                CubemapFace.PositiveX => new Vector3(1, -v, -u),
                CubemapFace.NegativeX => new Vector3(-1, -v, u),
                CubemapFace.PositiveY => new Vector3(u, 1, v),
                CubemapFace.NegativeY => new Vector3(u, -1, -v),
                CubemapFace.PositiveZ => new Vector3(u, -v, 1),
                _ => new Vector3(-u, -v, -1)
            };
            return p.normalized;
        }

        static float Feather(float edgeDist)
        {
            // Smooth 6% outer edge feather so metallic hull reflections look silky and anti-aliased.
            float t = Mathf.Clamp01((1f - edgeDist) / 0.06f);
            return t * t * (3f - 2f * t);
        }

        static float Hash3(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0x00FFFFFFu) / 16777216f;
            }
        }

        static Color SkyAmbient(Vector3 direction, Color tint)
        {
            float y = direction.y;
            float zenith = Mathf.Clamp01(y * 0.5f + 0.5f);
            float swirl = 0.5f + 0.5f * Mathf.Sin(direction.x * 3.1f + direction.z * 2.4f + Mathf.Sin(y * 2.2f) * 1.4f);
            float horizonWave = 0.08f * Mathf.Sin(direction.x * 2.5f - direction.z * 1.7f);
            float dy = y - horizonWave;
            float horizonBand = Mathf.Exp(-dy * dy * 5.8f);

            Color deepNadir = new Color(tint.r * 0.11f, tint.g * 0.13f, tint.b * 0.21f, 1f);
            Color deepZenith = new Color(tint.r * 0.14f, tint.g * 0.18f, tint.b * 0.28f, 1f);
            Color sky = Color.Lerp(deepNadir, deepZenith, zenith);

            Color warmHorizon = new Color(
                tint.r * 0.48f + 0.10f,
                tint.g * 0.40f + 0.06f,
                tint.b * 0.34f + 0.04f,
                1f
            );
            Color nebula = tint * (0.24f + 0.18f * swirl);
            sky = Color.Lerp(sky, warmHorizon, horizonBand * 0.72f) + nebula * (horizonBand * 0.38f + 0.06f);
            sky.a = 1f;
            return sky;
        }

        static Color StarGlint(Vector3 direction)
        {
            const float scale = 42f;
            float px = direction.x * scale, py = direction.y * scale, pz = direction.z * scale;
            int ix = Mathf.FloorToInt(px), iy = Mathf.FloorToInt(py), iz = Mathf.FloorToInt(pz);
            float h = Hash3(ix, iy, iz);
            if (h < 0.986f) return Color.black;

            float sx = 0.28f + 0.44f * Hash3(ix * 3 + 11, iy * 5 + 7, iz * 7 + 13);
            float sy = 0.28f + 0.44f * Hash3(ix * 5 + 19, iy * 7 + 23, iz * 3 + 29);
            float sz = 0.28f + 0.44f * Hash3(ix * 7 + 31, iy * 3 + 37, iz * 5 + 41);
            float dx = (px - ix) - sx, dy = (py - iy) - sy, dz = (pz - iz) - sz;
            float d2 = dx * dx + dy * dy + dz * dz;
            if (d2 >= 0.14f) return Color.black;

            float falloff = Mathf.Clamp01(1f - Mathf.Sqrt(d2) / 0.374f);
            float glint = falloff * falloff * falloff;
            float mag = 1.0f + 1.6f * ((h - 0.986f) / 0.014f);
            float temp = Hash3(ix + 101, iy + 211, iz + 307);
            Color starColor = Color.Lerp(
                new Color(0.78f, 0.90f, 1.0f, 0f),
                new Color(1.0f, 0.92f, 0.80f, 0f),
                temp
            );
            return starColor * (glint * mag);
        }

        static Color Sample(Vector3 direction, PreparedPanel[] panels, int panelCount, Color tint, PanelHit[] hits)
        {
            int hitCount = 0;
            for (int i = 0; i < panelCount; i++)
            {
                PreparedPanel panel = panels[i];
                float denom = Vector3.Dot(direction, panel.Normal);
                if (Mathf.Abs(denom) < 1e-6f) continue;
                float t = Vector3.Dot(panel.Pos, panel.Normal) / denom;
                if (t <= 0f) continue;
                Vector3 delta = direction * t - panel.Pos;
                float ax = Mathf.Abs(Vector3.Dot(delta, panel.Right)) / panel.HalfW;
                float ay = Mathf.Abs(Vector3.Dot(delta, panel.Up)) / panel.HalfH;
                if (ax >= 1f || ay >= 1f) continue;
                float alpha = Feather(ax) * Feather(ay);
                if (alpha <= 0f) continue;

                // Insert sorted back-to-front (largest t first) for clean feathered overlaps.
                int insert = hitCount;
                while (insert > 0 && hits[insert - 1].Distance < t)
                {
                    hits[insert] = hits[insert - 1];
                    insert--;
                }
                hits[insert] = new PanelHit { Distance = t, Alpha = alpha, Radiance = panel.Radiance };
                hitCount++;
            }

            Color color = SkyAmbient(direction, tint);
            float occlusion = 0f;
            for (int i = 0; i < hitCount; i++)
            {
                float a = hits[i].Alpha;
                color = Color.Lerp(color, hits[i].Radiance, a);
                occlusion += a * (1f - occlusion);
            }
            color += StarGlint(direction) * (1f - occlusion);
            color.a = 1f;
            return color;
        }

        public bool Select(string name)
        {
            if (disposed) return false;
            name = string.IsNullOrEmpty(name) ? "arena" : name;
            if (sector == name && cube) { NativeEnvironmentGlobals.Publish(cube); return true; }
            Retire();
            if (!ColorUtility.TryParseHtmlString(OriginalFinishSurfacePolicy.Tint(name), out Color tint)) return false;
            var panels = OriginalFinishSurfacePolicy.Panels(name);
            var prepared = new PreparedPanel[panels.Length];
            int panelCount = 0;
            foreach (var panel in panels)
            {
                if (!ColorUtility.TryParseHtmlString(panel.Color, out Color tinted)) continue;
                Vector3 p = new Vector3((float)panel.X, (float)panel.Y, (float)-panel.Z);
                Vector3 normal = -p.normalized;
                Vector3 up = Mathf.Abs(normal.y) > .95f ? Vector3.forward : Vector3.up;
                Vector3 right = Vector3.Cross(up, normal).normalized;
                up = Vector3.Cross(normal, right).normalized;
                prepared[panelCount++] = new PreparedPanel(
                    p, normal, right, up,
                    (float)panel.Width * .5f, (float)panel.Height * .5f,
                    tinted * (float)panel.Intensity
                );
            }
            var hits = new PanelHit[panelCount];
            var result = new Cubemap(Side, TextureFormat.RGBAHalf, true)
            {
                name = "QUB3 private finish environment " + name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            try
            {
                var colors = new Color[Side * Side];
                for (int f = 0; f < 6; f++)
                {
                    for (int y = 0; y < Side; y++)
                    for (int x = 0; x < Side; x++)
                        colors[y * Side + x] = Sample(
                            Ray((CubemapFace)f, (x + .5f) / Side * 2f - 1f, (y + .5f) / Side * 2f - 1f),
                            prepared, panelCount, tint, hits
                        );
                    result.SetPixels(colors, (CubemapFace)f);
                }
                result.Apply(true, false);
                cube = result; sector = name; NativeEnvironmentGlobals.Publish(cube); return true;
            }
            catch { OwnedUnityResources.Release(result); throw; }
        }

        public void Retire()
        {
            NativeEnvironmentGlobals.Withdraw(); OwnedUnityResources.Release(cube); cube = null; sector = null;
        }
        public void Dispose() { if (disposed) return; disposed = true; Retire(); }
    }
}
