using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Source _visualfx.js is the optional WebGL flame shader; these are the distinct
    // _partB.js achievement-particle shapes. Fixed buffers, shared meshes/material.
    // Source stitch/aurora ribbons are drawn by the same accepted-plume call.
    public sealed class ShipAchievementPlume : IDisposable
    {
        const int MaxParticles = 39;
        // Matches ShipFxView's fixed slots. No actor ID can grow this resource pool.
        const int MaxSlots = 64;
        sealed class RibbonSlot
        {
            public readonly Mesh[] Meshes = new Mesh[3];
            public readonly Vector3[][] Positions = new Vector3[3][];
            public readonly Color[][] Colors = new Color[3][];
            public bool HasColors, Stitch;
            public Color Core, Edge;
        }
        static readonly int[] RibbonTriangles = MakeRibbonTriangles();
        readonly RibbonSlot[] ribbonSlots = new RibbonSlot[MaxSlots];
        readonly Material ribbonMaterial;
        readonly Material material;
        readonly Mesh cube, octahedron, torus;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly Dictionary<int, Matrix4x4[]> matrices = new Dictionary<int, Matrix4x4[]>();
        readonly Dictionary<int, Vector4[]> tints = new Dictionary<int, Vector4[]>();
        bool disposed;

        static readonly Dictionary<string, string> shapes = new Dictionary<string, string>
        {
            { "slagShower", "cinder" }, { "lanternShoal", "shoal" },
            { "bitstream", "bits" }, { "slipRings", "rings" },
            { "victoryStitch", "stitch" }, { "rimAurora", "aurora" },
        };
        static readonly Dictionary<string, int> counts = new Dictionary<string, int>
        {
            { "cinder", 24 }, { "shoal", 21 }, { "bits", 39 },
            { "rings", 8 }, { "stitch", 4 }, { "aurora", 16 },
        };

        public ShipAchievementPlume()
        {
            var shader = Resources.Load<Shader>("CombatAdditive");
            if (!shader) throw new InvalidOperationException("Missing source-compatible additive instance shader");
            try
            {
                material = new Material(shader) { name = "Source achievement particles", enableInstancing = true };
                var ribbonShader = Resources.Load<Shader>("ShipFxAdditive");
                if (!ribbonShader) throw new InvalidOperationException("Missing source ribbon vertex-color shader");
                ribbonMaterial = new Material(ribbonShader) { name = "Source achievement ribbons" };
                ribbonMaterial.SetColor("_Tint", Color.white);
                ribbonMaterial.SetFloat("_Radial", 0);
                cube = MakeCube();
                octahedron = MakeOctahedron();
                torus = MakeTorus();
            }
            catch { Dispose(); throw; }
        }

        static Mesh MakeCube()
        {
            // Three.BoxGeometry(1,1,1): same primitive shape, per-instance transform.
            var mesh = new Mesh { name = "Achievement cube (shared)" };
            mesh.vertices = new[] {
                new Vector3(-.5f,-.5f,-.5f), new Vector3(.5f,-.5f,-.5f),
                new Vector3(.5f,.5f,-.5f), new Vector3(-.5f,.5f,-.5f),
                new Vector3(-.5f,-.5f,.5f), new Vector3(.5f,-.5f,.5f),
                new Vector3(.5f,.5f,.5f), new Vector3(-.5f,.5f,.5f),
            };
            mesh.triangles = new[] {0,2,1, 0,3,2, 4,5,6, 4,6,7,
                0,1,5, 0,5,4, 1,2,6, 1,6,5, 2,3,7, 2,7,6, 3,0,4, 3,4,7};
            return mesh;
        }

        static Mesh MakeOctahedron()
        {
            // Three.OctahedronGeometry(1) uses vertices on the unit axes.
            var mesh = new Mesh { name = "Achievement octahedron (shared)" };
            mesh.vertices = new[] { Vector3.up, Vector3.down, Vector3.right,
                Vector3.left, Vector3.forward, Vector3.back };
            mesh.triangles = new[] {0,2,4, 0,4,3, 0,3,5, 0,5,2,
                1,4,2, 1,3,4, 1,5,3, 1,2,5};
            return mesh;
        }

        static Mesh MakeTorus()
        {
            // Browser TorusGeometry(1,.055,4,24). One bounded mesh, not per-particle geometry.
            const int radial = 4, tubular = 24;
            var vertices = new Vector3[(radial + 1) * (tubular + 1)];
            var triangles = new int[radial * tubular * 6];
            for (int j = 0; j <= radial; j++)
                for (int i = 0; i <= tubular; i++)
                {
                    double u = i * Math.PI * 2 / tubular, v = j * Math.PI * 2 / radial;
                    vertices[j * (tubular + 1) + i] = new Vector3(
                        (float)((1 + .055 * Math.Cos(v)) * Math.Cos(u)),
                        (float)((1 + .055 * Math.Cos(v)) * Math.Sin(u)),
                        (float)(-.055 * Math.Sin(v)));
                }
            int k = 0;
            for (int j = 1; j <= radial; j++)
                for (int i = 1; i <= tubular; i++)
                {
                    int a = (tubular + 1) * j + i - 1, b = (tubular + 1) * (j - 1) + i - 1;
                    int c = b + 1, d = a + 1;
                    triangles[k++] = a; triangles[k++] = b; triangles[k++] = d;
                    triangles[k++] = b; triangles[k++] = c; triangles[k++] = d;
                }
            var mesh = new Mesh { name = "Achievement rings (shared)" };
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            return mesh;
        }

        static int[] MakeRibbonTriangles()
        {
            var indices = new int[ShipAchievementRibbon.Segments * 6];
            for (int i = 0; i < ShipAchievementRibbon.Segments; i++)
            {
                int a = i * 2, k = i * 6;
                indices[k] = a; indices[k + 1] = a + 1; indices[k + 2] = a + 2;
                indices[k + 3] = a + 1; indices[k + 4] = a + 3; indices[k + 5] = a + 2;
            }
            return indices;
        }

        static Mesh MakeRibbonMesh(Vector3[] positions, Color[] colors)
        {
            var mesh = new Mesh { name = "Pooled original achievement ribbon" };
            try
            {
                mesh.MarkDynamic();
                mesh.vertices = positions;
                mesh.colors = colors;
                mesh.SetTriangles(RibbonTriangles, 0);
                return mesh;
            }
            catch { OwnedUnityResources.Release(mesh); throw; }
        }

        void DrawRibbons(int slot, bool stitch, Color core, Color edge, Vector3 socket,
            Quaternion rotation, float hullSize, double time, double power)
        {
            var pool = ribbonSlots[slot] ?? (ribbonSlots[slot] = new RibbonSlot());
            int lanes = ShipAchievementRibbon.Lanes(stitch);
            bool colorsChanged = !pool.HasColors || pool.Stitch != stitch || pool.Core != core || pool.Edge != edge;
            // Build/refresh colors only on a shape or loadout switch; positions change every tick.
            for (int lane = 0; lane < lanes; lane++)
            {
                if (pool.Meshes[lane] == null)
                {
                    pool.Positions[lane] = new Vector3[ShipAchievementRibbon.Vertices];
                    pool.Colors[lane] = new Color[ShipAchievementRibbon.Vertices];
                    pool.Meshes[lane] = MakeRibbonMesh(pool.Positions[lane], pool.Colors[lane]);
                    colorsChanged = true;
                }
                if (colorsChanged)
                {
                    ShipAchievementRibbon.FillColors(stitch, lane, core, edge, pool.Colors[lane]);
                    pool.Meshes[lane].colors = pool.Colors[lane];
                }
                ShipAchievementRibbon.Fill(stitch, lane, time, power, pool.Positions[lane]);
                pool.Meshes[lane].SetVertices(pool.Positions[lane], 0, ShipAchievementRibbon.Vertices);
                pool.Meshes[lane].RecalculateBounds();
                Graphics.DrawMesh(pool.Meshes[lane], Matrix4x4.TRS(socket, rotation, Vector3.one * hullSize),
                    ribbonMaterial, 0);
            }
            pool.Stitch = stitch;
            pool.Core = core;
            pool.Edge = edge;
            pool.HasColors = true;
        }

        public void Draw(int slot, string trail, Color core, Color edge, Vector3 socket,
            Quaternion rotation, float hullSize, double throttle, bool boosting, double time)
        {
            if (disposed || slot < 0 || slot >= MaxSlots || trail == null || !shapes.TryGetValue(trail, out var shape)) return;
            int count = counts[shape];
            if (!matrices.TryGetValue(slot, out var transforms))
            {
                transforms = new Matrix4x4[MaxParticles];
                tints.Add(slot, new Vector4[MaxParticles]);
                matrices.Add(slot, transforms);
            }
            var colors = tints[slot];
            double power = boosting ? 1.8 : .62 + .38 * Math.Max(0, throttle);
            for (int i = 0; i < count; i++)
            {
                var p = ShipFxRules.AchievementParticle(shape, i, count, time, power);
                Quaternion spin = Quaternion.AngleAxis((float)(p.RotX * Mathf.Rad2Deg), Vector3.right)
                    * Quaternion.AngleAxis((float)(p.RotY * Mathf.Rad2Deg), Vector3.up)
                    * Quaternion.AngleAxis((float)(p.RotZ * Mathf.Rad2Deg), Vector3.forward);
                // Source geometry's local +Z is reflected into Unity -Z.
                transforms[i] = Matrix4x4.TRS(socket + rotation *
                    (new Vector3((float)p.X, (float)p.Y, (float)-p.Z) * hullSize),
                    rotation * spin, new Vector3((float)p.ScaleX, (float)p.ScaleY, (float)p.ScaleZ) * hullSize);
                var shade = Color.Lerp(core, edge, shape == "stitch" || shape == "aurora" ? 0 : i % 3 != 0 ? .86f : .18f);
                colors[i] = shade * (float)Math.Max(0, 1 - p.U) * .88f; // source material opacity .88
            }
            block.SetVectorArray("_Tint", colors);
            var mesh = shape == "rings" ? torus : shape == "shoal" || shape == "aurora" ? octahedron : cube;
            Graphics.DrawMeshInstanced(mesh, 0, material, transforms, count, block, ShadowCastingMode.Off, false);
            if (shape == "stitch" || shape == "aurora")
                DrawRibbons(slot, shape == "stitch", core, edge, socket, rotation, hullSize, time, power);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            OwnedUnityResources.Release(material);
            OwnedUnityResources.Release(ribbonMaterial);
            for (int i = 0; i < ribbonSlots.Length; i++)
                if (ribbonSlots[i] != null)
                    foreach (var mesh in ribbonSlots[i].Meshes) OwnedUnityResources.Release(mesh);
            OwnedUnityResources.Release(cube);
            OwnedUnityResources.Release(octahedron);
            OwnedUnityResources.Release(torus);
            matrices.Clear(); tints.Clear();
        }
    }
}
