using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // QUB3 v32.5 PvE Megastructure 04 — The Foundry (`foundry`, Lv 30-40): "Orbital Smelter"
    // Colossal brutalist vertical soot-black & oxidized-copper crucible tower gripped by
    // stepped cooling fins, twin summit blast chimneys venting embers, massive Hub-style
    // translucent molten-amber furnace observation walls, fine coolant pipes/maintenance decks,
    // and a single blazing white-hot vertical casting seam shining through the split core.
    //
    // Coordinates authored in right-handed SOURCE space and converted via Src(x, y, z) = (x, y, -z).
    public sealed class NativeMegastructureOrbitalSmelter : IDisposable
    {
        public const string SectorId = "foundry";
        public const string LandmarkName = "Orbital Smelter";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 60f, 80f);

        static readonly Color ColSootBlack = ParseHex("#1c1a1e");
        static readonly Color ColSlagIron = ParseHex("#2f2a2d");
        static readonly Color ColCopperDark = ParseHex("#543124");
        static readonly Color ColCopperOxide = ParseHex("#8c4a2b");
        static readonly Color ColCopperPipe = ParseHex("#a86238");
        static readonly Color ColDeckWindow = ParseHex("#ffd278");
        static readonly Color ColWhiteHot = ParseHex("#fff6d4");
        static readonly Color ColMagmaCore = ParseHex("#ff6e1c");

        readonly GameObject root;
        readonly Transform[] emberLayers;
        readonly Material castingSeamMat;
        readonly Material magmaInnerMat;
        readonly Material emberMat;
        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        float animTime;
        bool disposed;

        public GameObject Root { get { return root; } }

        public NativeMegastructureOrbitalSmelter(Transform parent)
        {
            root = new GameObject("Megastructure_foundry_OrbitalSmelter");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = Src(SourceOrigin.x, SourceOrigin.y, SourceOrigin.z);

            emberLayers = new Transform[3];

            try
            {
                Material sootMat = MakeLitMaterial(0.68f, 0.50f);
                Material copperMat = MakeLitMaterial(0.80f, 0.38f);
                Material deckWinMat = MakeGlowMaterial(Color.white);
                castingSeamMat = MakeGlowMaterial(ColWhiteHot);
                magmaInnerMat = MakeGlowMaterial(ColMagmaCore);
                emberMat = MakeGlowMaterial(ParseHex("#ff9436"));

                // Heat-tempered Hub-style translucent molten glass walls for the twin furnace galleries
                Material transAmberFurnace = MakeTranslucentMaterial(WithAlpha(ParseHex("#ff8c28"), 0.44f), true, false);
                Material transSmokedCopper = MakeTranslucentMaterial(WithAlpha(ParseHex("#d45218"), 0.42f), false, false);

                var ironMb = new VoxelMeshBuilder();
                var copperMb = new VoxelMeshBuilder();
                var deckWinMb = new VoxelMeshBuilder();
                var seamMb = new VoxelMeshBuilder();
                var magmaMb = new VoxelMeshBuilder();
                var amberGlassMb = new VoxelMeshBuilder();
                var copperGlassMb = new VoxelMeshBuilder();

                BuildSplitCrucibleTower(ironMb, copperMb, deckWinMb, seamMb, magmaMb);
                BuildSteppedCoolingFins(ironMb, copperMb);
                BuildTranslucentFurnaceGalleries(ironMb, copperMb, magmaMb, amberGlassMb, copperGlassMb);
                BuildSummitChimneys(ironMb, copperMb, magmaMb);
                BuildLowerTaperedJaws(ironMb, copperMb, deckWinMb, seamMb);

                SpawnMesh(root.transform, "Smelter_SootIron", ironMb, sootMat);
                SpawnMesh(root.transform, "Smelter_OxidizedCopper", copperMb, copperMat);
                SpawnMesh(root.transform, "Smelter_MaintenanceDecks", deckWinMb, deckWinMat);
                SpawnMesh(root.transform, "Smelter_WhiteHotCastingSeam", seamMb, castingSeamMat);
                SpawnMesh(root.transform, "Smelter_MoltenCore", magmaMb, magmaInnerMat);
                SpawnMesh(root.transform, "Smelter_TranslucentAmberFurnace", amberGlassMb, transAmberFurnace);
                SpawnMesh(root.transform, "Smelter_TranslucentCopperGlazing", copperGlassMb, transSmokedCopper);

                // Rising molten ember plumes venting from the twin summit chimneys
                for (int g = 0; g < emberLayers.Length; g++)
                {
                    var layerGo = new GameObject("Smelter_EmberPlume_" + g);
                    layerGo.transform.SetParent(root.transform, false);
                    emberLayers[g] = layerGo.transform;

                    var eMb = new VoxelMeshBuilder();
                    for (int k = 0; k < 14; k++)
                    {
                        int idx = g * 14 + k;
                        float cx = (idx % 2 == 0) ? -48f : 48f;
                        float a = idx * 2.399963f;
                        float rad = 6f + (idx % 5) * 4.5f;
                        float y = 415f + ((idx * 23) % 130);
                        float sz = 2.8f + (idx % 3) * 1.1f;
                        eMb.AddBox(new Vector3(cx + Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad),
                            new Vector3(sz, sz, sz), Quaternion.identity, Color.white);
                    }
                    SpawnMesh(layerGo.transform, "Embers_" + g, eMb, emberMat);
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void BuildSplitCrucibleTower(
            VoxelMeshBuilder iron,
            VoxelMeshBuilder copper,
            VoxelMeshBuilder deckWin,
            VoxelMeshBuilder seam,
            VoxelMeshBuilder magma)
        {
            // Two massive split vertical armored crucible halves flanking x = +-58m, leaving a 24m central casting cleft!
            for (int sx = -1; sx <= 1; sx += 2)
            {
                // Upper furnace crown block (y = 220..325)
                iron.AddBox(new Vector3(sx * 54f, 272f, 0f), new Vector3(84f, 108f, 148f), Quaternion.identity, ColSootBlack);
                copper.AddBox(new Vector3(sx * 54f, 272f, 0f), new Vector3(92f, 22f, 156f), Quaternion.identity, ColCopperDark);

                // Upper-mid shaft inside the cooling fins (y = 65..220)
                iron.AddBox(new Vector3(sx * 50f, 142f, 0f), new Vector3(76f, 158f, 134f), Quaternion.identity, ColSlagIron);

                // Mid maintenance waist (y = -45..+65)
                iron.AddBox(new Vector3(sx * 48f, 10f, 0f), new Vector3(74f, 114f, 128f), Quaternion.identity, ColSootBlack);

                // Structural vertical armor ribs + external oxidized-copper coolant pipes (scale cues!)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    iron.AddBox(new Vector3(sx * 92f, 95f, sz * 44f), new Vector3(14f, 440f, 18f), Quaternion.identity, ColSlagIron);
                    // Twin parallel coolant pipes climbing the full height of the crucible
                    copper.AddBox(new Vector3(sx * 98f, 95f, sz * 18f), new Vector3(6.5f, 460f, 6.5f), Quaternion.identity, ColCopperPipe);
                    copper.AddBox(new Vector3(sx * 98f, 95f, sz * 30f), new Vector3(5.0f, 440f, 5.0f), Quaternion.identity, ColCopperOxide);
                    // Pipe clamp brackets
                    for (int y = -110; y <= 300; y += 45)
                        iron.AddBox(new Vector3(sx * 96f, y, sz * 24f), new Vector3(11f, 4f, 22f), Quaternion.identity, ColSootBlack);
                }

                // Repeated tiny illuminated maintenance deck window bands (front & back faces!)
                float[] deckYs = { 295f, 250f, 48f, 28f, 8f, -12f, -32f, -268f, -286f, -304f };
                for (int d = 0; d < deckYs.Length; d++)
                {
                    float wy = deckYs[d];
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        float zFace = (wy > 200f ? 75f : (wy < -240f ? 62f : 65f)) * sz;
                        for (int k = 0; k < 4; k++)
                        {
                            float wx = sx * (28f + k * 14f);
                            deckWin.AddBox(new Vector3(wx, wy, zFace), new Vector3(6.5f, 2.4f, 1.2f), Quaternion.identity, ColDeckWindow);
                        }
                    }
                }
            }

            // Heavy curved oxidized-copper bridge arch linking the two crucible halves at y = 320m
            copper.AddBox(new Vector3(0f, 326f, 0f), new Vector3(168f, 26f, 138f), Quaternion.identity, ColCopperOxide);
            iron.AddBox(new Vector3(0f, 314f, 0f), new Vector3(178f, 14f, 148f), Quaternion.identity, ColSootBlack);

            // THE SINGLE BLINDING WHITE-HOT VERTICAL CASTING SEAM (y = -395 .. +290m!)
            // Subdivided vertical white-hot inner core flanked by glowing molten-orange cheek lips
            for (int s = 0; s < 6; s++)
            {
                float sy = -335f + s * 114f;
                seam.AddBox(new Vector3(0f, sy, 0f), new Vector3(15f, 114f, 152f), Quaternion.identity, Color.white);
                magma.AddBox(new Vector3(0f, sy, 0f), new Vector3(26f, 114f, 138f), Quaternion.identity, Color.white);
            }

            // Soot-black cross-baffle bars casting rhythmic shadows across the glowing casting seam
            for (int y = -310; y <= 250; y += 92)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    iron.AddBox(new Vector3(0f, y, sz * 75f), new Vector3(36f, 7f, 6f), Quaternion.identity, ColSootBlack);
                }
            }
        }

        void BuildSteppedCoolingFins(VoxelMeshBuilder iron, VoxelMeshBuilder copper)
        {
            // Colossal stepped horizontal radiator cooling fins gripping the upper-mid crucible (y = 75..215m)
            const int finCount = 8;
            for (int f = 0; f < finCount; f++)
            {
                float fy = 82f + f * 18.5f;
                // Slightly broader fins in the middle for dramatic brutalist stepped silhouette
                float bulge = Mathf.Sin((float)f / (finCount - 1) * Mathf.PI);
                float spanX = 248f + bulge * 42f;
                float spanZ = 186f + bulge * 36f;

                for (int sx = -1; sx <= 1; sx += 2)
                {
                    float halfX = spanX * 0.5f;
                    float finCenter = sx * (18f + (halfX - 18f) * 0.5f);
                    float finW = halfX - 18f;
                    iron.AddBox(new Vector3(finCenter, fy, 0f), new Vector3(finW, 8.5f, spanZ), Quaternion.identity,
                        (f % 2 == 0) ? ColSootBlack : ColSlagIron);
                    copper.AddBox(new Vector3(sx * (halfX - 3f), fy, 0f), new Vector3(6f, 9.5f, spanZ - 8f), Quaternion.identity, ColCopperOxide);
                }
            }
        }

        void BuildTranslucentFurnaceGalleries(
            VoxelMeshBuilder iron,
            VoxelMeshBuilder copper,
            VoxelMeshBuilder magma,
            VoxelMeshBuilder amberGlass,
            VoxelMeshBuilder copperGlass)
        {
            // Two colossal stacked glowing molten-glass furnace belly tiers (y = -88m & y = -184m)
            // Built out of Hub-style translucent fiery-amber & smoked-copper voxel blocks with churning magma visible inside!
            float[] tierYs = { -94f, -188f };
            for (int t = 0; t < tierYs.Length; t++)
            {
                float ty = tierYs[t];
                float tierH = 78f;

                // Heavy soot-black horizontal armored belt collars framing each translucent furnace tier
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    iron.AddBox(new Vector3(sx * 76f, ty + tierH * 0.5f + 5f, 0f), new Vector3(122f, 12f, 168f), Quaternion.identity, ColSootBlack);
                    iron.AddBox(new Vector3(sx * 76f, ty - tierH * 0.5f - 5f, 0f), new Vector3(122f, 12f, 168f), Quaternion.identity, ColSootBlack);
                    copper.AddBox(new Vector3(sx * 76f, ty + tierH * 0.5f + 11f, 0f), new Vector3(114f, 4f, 162f), Quaternion.identity, ColCopperDark);

                    // Churning glowing molten magma reactor core VISIBLE RIGHT BEHIND the translucent glass blocks!
                    magma.AddBox(new Vector3(sx * 74f, ty, 0f), new Vector3(92f, tierH - 12f, 126f), Quaternion.identity, Color.white);
                    // Dark interior furnace baffles & slag ribs silhouetted inside the molten chamber
                    iron.AddBox(new Vector3(sx * 74f, ty - 14f, 0f), new Vector3(100f, 16f, 134f), Quaternion.identity, ColSootBlack);
                    iron.AddBox(new Vector3(sx * 74f, ty + 16f, 0f), new Vector3(96f, 8f, 132f), Quaternion.identity, ColCopperDark);

                    // Outer Hub-style translucent fiery-amber voxel glass walls on all 3 outward faces (+-X, +-Z)!
                    // Front & back (+-Z) translucent glass gallery blocks
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        amberGlass.AddBox(new Vector3(sx * 74f, ty, sz * 78f), new Vector3(106f, tierH - 4f, 8f), Quaternion.identity, Color.white);
                        // Heavy vertical steel mullions dividing the translucent glass into crisp modular voxel bays
                        for (int m = 0; m < 4; m++)
                        {
                            float mx = sx * (26f + m * 32f);
                            iron.AddBox(new Vector3(mx, ty, sz * 81f), new Vector3(6.5f, tierH + 4f, 8f), Quaternion.identity, ColSlagIron);
                        }
                        iron.AddBox(new Vector3(sx * 74f, ty, sz * 81f), new Vector3(110f, 5.5f, 8f), Quaternion.identity, ColSootBlack);
                    }

                    // Outer side (+-X) smoked-copper translucent glass wall
                    copperGlass.AddBox(new Vector3(sx * 130f, ty, 0f), new Vector3(8f, tierH - 4f, 146f), Quaternion.identity, Color.white);
                    for (int m = -2; m <= 2; m++)
                        iron.AddBox(new Vector3(sx * 133f, ty, m * 34f), new Vector3(8f, tierH + 4f, 6.5f), Quaternion.identity, ColSlagIron);
                }
            }
        }

        void BuildSummitChimneys(VoxelMeshBuilder iron, VoxelMeshBuilder copper, VoxelMeshBuilder magma)
        {
            // Twin heavy octagonal-voxel industrial blast chimneys rising at y = 335..435m
            for (int sx = -1; sx <= 1; sx += 2)
            {
                float cx = sx * 48f;
                iron.AddBox(new Vector3(cx, 362f, 0f), new Vector3(54f, 54f, 54f), Quaternion.identity, ColSootBlack);
                iron.AddBox(new Vector3(cx, 405f, 0f), new Vector3(42f, 44f, 42f), Quaternion.identity, ColSlagIron);
                copper.AddBox(new Vector3(cx, 384f, 0f), new Vector3(58f, 8f, 58f), Quaternion.identity, ColCopperDark);
                copper.AddBox(new Vector3(cx, 426f, 0f), new Vector3(46f, 7f, 46f), Quaternion.identity, ColCopperOxide);
                // Glowing furnace throat inside each chimney
                magma.AddBox(new Vector3(cx, 430f, 0f), new Vector3(26f, 6f, 26f), Quaternion.identity, Color.white);
            }
        }

        void BuildLowerTaperedJaws(VoxelMeshBuilder iron, VoxelMeshBuilder copper, VoxelMeshBuilder deckWin, VoxelMeshBuilder seam)
        {
            // Heavy stepped lower crucible cone tapering to twin brutalist slag-drip jaws (y = -240..-445m)
            for (int sx = -1; sx <= 1; sx += 2)
            {
                iron.AddBox(new Vector3(sx * 54f, -278f, 0f), new Vector3(86f, 76f, 122f), Quaternion.identity, ColSootBlack);
                copper.AddBox(new Vector3(sx * 54f, -252f, 0f), new Vector3(94f, 10f, 128f), Quaternion.identity, ColCopperDark);
                iron.AddBox(new Vector3(sx * 44f, -342f, 0f), new Vector3(64f, 64f, 94f), Quaternion.identity, ColSlagIron);
                iron.AddBox(new Vector3(sx * 32f, -396f, 0f), new Vector3(42f, 54f, 62f), Quaternion.identity, ColSootBlack);
                copper.AddBox(new Vector3(sx * 24f, -432f, 0f), new Vector3(24f, 32f, 36f), Quaternion.identity, ColCopperOxide);
            }
            // Fiery slag-drip nozzle glow at the very bottom cleft
            seam.AddBox(new Vector3(0f, -412f, 0f), new Vector3(12f, 52f, 52f), Quaternion.identity, Color.white);
        }

        public void Tick(float dt)
        {
            if (disposed) return;
            float step = Mathf.Clamp(dt, 0f, 0.1f);
            animTime += step;

            float pulse = 0.5f + 0.5f * Mathf.Sin(animTime * 2.5f);
            if (castingSeamMat != null)
                castingSeamMat.color = Color.Lerp(ParseHex("#ffd98a"), ColWhiteHot, pulse);
            if (magmaInnerMat != null)
                magmaInnerMat.color = Color.Lerp(ParseHex("#cc3b0c"), ParseHex("#ff8b2e"), 0.5f + 0.5f * Mathf.Sin(animTime * 3.1f + 0.7f));
            if (emberMat != null)
                emberMat.color = Color.Lerp(ParseHex("#e86018"), ParseHex("#ffc45c"), pulse);

            for (int g = 0; g < emberLayers.Length; g++)
            {
                if (emberLayers[g] == null) continue;
                float frac = Mathf.Repeat(animTime * (0.14f + g * 0.04f) + g * 0.33f, 1f);
                emberLayers[g].localPosition = new Vector3(0f, frac * 115f, 0f);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (root != null) SafeDestroy(root);
            for (int i = 0; i < ownedMeshes.Count; i++) SafeDestroy(ownedMeshes[i]);
            ownedMeshes.Clear();
            for (int i = 0; i < ownedMaterials.Count; i++) SafeDestroy(ownedMaterials[i]);
            ownedMaterials.Clear();
        }

        static Vector3 Src(float x, float y, float z) { return new Vector3(x, y, -z); }

        static Color ParseHex(string hex)
        {
            Color c;
            return ColorUtility.TryParseHtmlString(hex, out c) ? c : Color.white;
        }

        static Color WithAlpha(Color c, float a) { return new Color(c.r, c.g, c.b, a); }

        static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        Material MakeLitMaterial(float metalness, float roughness)
        {
            Shader s = Shader.Find("QUB3/OriginalVertexLit")
                ?? Shader.Find("Unlit/Color")
                ?? Shader.Find("Standard");
            var m = new Material(s) { color = Color.white };
            if (m.HasProperty("_Standard")) m.SetFloat("_Standard", 1f);
            if (m.HasProperty("_Metalness")) m.SetFloat("_Metalness", metalness);
            if (m.HasProperty("_Roughness")) m.SetFloat("_Roughness", roughness);
            ownedMaterials.Add(m);
            return m;
        }

        Material MakeGlowMaterial(Color tint)
        {
            Shader s = Shader.Find("QUB3/OriginalVertexGlow")
                ?? Shader.Find("Unlit/Color")
                ?? Shader.Find("Sprites/Default");
            var m = new Material(s) { color = tint };
            ownedMaterials.Add(m);
            return m;
        }

        Material MakeTranslucentMaterial(Color tint, bool unlit, bool doubleSided)
        {
            Shader s = Shader.Find("QUB3/CreatureTransparent")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("Unlit/Color");
            var m = new Material(s) { color = tint };
            if (m.HasProperty("_Unlit")) m.SetFloat("_Unlit", unlit ? 1f : 0f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", doubleSided ? 0f : 2f);
            ownedMaterials.Add(m);
            return m;
        }

        GameObject SpawnMesh(Transform parent, string name, VoxelMeshBuilder builder, Material mat)
        {
            if (builder.VertexCount == 0) return null;
            Mesh mesh = builder.ToMesh(name);
            ownedMeshes.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        sealed class VoxelMeshBuilder
        {
            readonly List<Vector3> verts = new List<Vector3>(1024);
            readonly List<Vector3> norms = new List<Vector3>(1024);
            readonly List<Color> cols = new List<Color>(1024);
            readonly List<int> tris = new List<int>(2048);

            public int VertexCount { get { return verts.Count; } }

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color col)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                cols.Add(col); cols.Add(col); cols.Add(col); cols.Add(col);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }

            public void AddBox(Vector3 center, Vector3 size, Quaternion rot, Color col)
            {
                Vector3 h = size * 0.5f;
                Vector3 p0 = center + rot * new Vector3(-h.x, -h.y, -h.z);
                Vector3 p1 = center + rot * new Vector3( h.x, -h.y, -h.z);
                Vector3 p2 = center + rot * new Vector3( h.x,  h.y, -h.z);
                Vector3 p3 = center + rot * new Vector3(-h.x,  h.y, -h.z);
                Vector3 p4 = center + rot * new Vector3(-h.x, -h.y,  h.z);
                Vector3 p5 = center + rot * new Vector3( h.x, -h.y,  h.z);
                Vector3 p6 = center + rot * new Vector3( h.x,  h.y,  h.z);
                Vector3 p7 = center + rot * new Vector3(-h.x,  h.y,  h.z);

                AddQuad(p0, p3, p2, p1, rot * Vector3.back, col);
                AddQuad(p5, p6, p7, p4, rot * Vector3.forward, col);
                AddQuad(p4, p7, p3, p0, rot * Vector3.left, col);
                AddQuad(p1, p2, p6, p5, rot * Vector3.right, col);
                AddQuad(p3, p7, p6, p2, rot * Vector3.up, col);
                AddQuad(p4, p0, p1, p5, rot * Vector3.down, col);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(verts);
                mesh.SetNormals(norms);
                mesh.SetColors(cols);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
