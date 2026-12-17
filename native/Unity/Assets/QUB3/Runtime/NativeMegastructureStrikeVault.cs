using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // QUB3 v32.5 Special Megastructure — Strike Arena (`strike`, 3-5p Strikes & 8-10p Flagship Raids):
    // "Sovereign Raid Containment Vault"
    // Ominous imperial-obsidian ritual boss-containment sanctum encircling the central raid
    // combat sphere (leaving r < 310m completely clear for active boss & squad encounters!).
    // Features four inward-slanted obsidian & imperial-gold monolith claws, twin golden-rimmed
    // containment rings, Hub-style translucent eclipse-violet/crimson/cyan stasis barrier
    // curtains & glowing claw rune chambers, plus four rotating octahedral sentinel crystal cages.
    //
    // Coordinates authored in right-handed SOURCE space and converted via Src(x, y, z) = (x, y, -z).
    public sealed class NativeMegastructureStrikeVault : IDisposable
    {
        public const string SectorId = "strike";
        public const string LandmarkName = "Sovereign Raid Containment Vault";
        public static readonly Vector3 SourceOrigin = Vector3.zero;

        static readonly Color ColObsidianDark = ParseHex("#12101a");
        static readonly Color ColObsidianMid = ParseHex("#231e30");
        static readonly Color ColObsidianEdge = ParseHex("#352e46");
        static readonly Color ColImperialGold = ParseHex("#d8a63c");
        static readonly Color ColGoldGlow = ParseHex("#ffd466");
        static readonly Color ColVioletGlow = ParseHex("#8c4dff");
        static readonly Color ColMagentaGlow = ParseHex("#ff2a7a");
        static readonly Color ColCyanGlow = ParseHex("#3cf0ff");
        static readonly Color ColWardenWin = ParseHex("#ffcf78");

        readonly GameObject root;
        readonly Transform[] sentinelNodes;
        readonly Material goldGlowMat;
        readonly Material violetGlowMat;
        readonly Material magentaGlowMat;
        readonly Material cyanGlowMat;
        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        float animTime;
        bool disposed;

        public GameObject Root { get { return root; } }

        public NativeMegastructureStrikeVault(Transform parent)
        {
            root = new GameObject("Megastructure_strike_SovereignVault");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = Src(SourceOrigin.x, SourceOrigin.y, SourceOrigin.z);

            sentinelNodes = new Transform[4];

            try
            {
                Material obsidianMat = MakeLitMaterial(0.76f, 0.28f);
                Material goldMat = MakeLitMaterial(0.84f, 0.24f);
                Material wardenWinMat = MakeGlowMaterial(ColWardenWin);
                goldGlowMat = MakeGlowMaterial(ColGoldGlow);
                violetGlowMat = MakeGlowMaterial(ColVioletGlow);
                magentaGlowMat = MakeGlowMaterial(ColMagentaGlow);
                cyanGlowMat = MakeGlowMaterial(ColCyanGlow);

                // Hub-style translucent stasis-barrier curtains & inset monolith rune chambers
                Material transViolet = MakeTranslucentMaterial(WithAlpha(ColVioletGlow, 0.36f), true, false);
                Material transMagenta = MakeTranslucentMaterial(WithAlpha(ColMagentaGlow, 0.36f), true, false);
                Material transCyan = MakeTranslucentMaterial(WithAlpha(ColCyanGlow, 0.34f), true, false);

                var obsMb = new VoxelMeshBuilder();
                var goldMb = new VoxelMeshBuilder();
                var winMb = new VoxelMeshBuilder();
                var goldGlowMb = new VoxelMeshBuilder();
                var vioGlowMb = new VoxelMeshBuilder();
                var magGlowMb = new VoxelMeshBuilder();
                var cyanGlowMb = new VoxelMeshBuilder();
                var vioGlassMb = new VoxelMeshBuilder();
                var magGlassMb = new VoxelMeshBuilder();
                var cyanGlassMb = new VoxelMeshBuilder();

                BuildContainmentRings(obsMb, goldMb, goldGlowMb, vioGlassMb, cyanGlassMb);
                BuildFourSlantedMonolithClaws(obsMb, goldMb, winMb, goldGlowMb, vioGlowMb, magGlowMb, cyanGlowMb, vioGlassMb, magGlassMb, cyanGlassMb);

                SpawnMesh(root.transform, "Vault_ObsidianMonoliths", obsMb, obsidianMat);
                SpawnMesh(root.transform, "Vault_ImperialGoldTrim", goldMb, goldMat);
                SpawnMesh(root.transform, "Vault_WardenWindows", winMb, wardenWinMat);
                SpawnMesh(root.transform, "Vault_GoldSeams", goldGlowMb, goldGlowMat);
                SpawnMesh(root.transform, "Vault_VioletRunes", vioGlowMb, violetGlowMat);
                SpawnMesh(root.transform, "Vault_MagentaRunes", magGlowMb, magentaGlowMat);
                SpawnMesh(root.transform, "Vault_CyanRunes", cyanGlowMb, cyanGlowMat);
                SpawnMesh(root.transform, "Vault_TranslucentVioletBarriers", vioGlassMb, transViolet);
                SpawnMesh(root.transform, "Vault_TranslucentMagentaChambers", magGlassMb, transMagenta);
                SpawnMesh(root.transform, "Vault_TranslucentCyanCurts", cyanGlassMb, transCyan);

                // Four floating rotating octahedral sentinel crystal cages suspended between the claws!
                for (int i = 0; i < 4; i++)
                {
                    float a = (i * 90f) * Mathf.Deg2Rad;
                    Vector3 pos = new Vector3(Mathf.Sin(a) * 370f, 56f, Mathf.Cos(a) * 370f);
                    var sGo = new GameObject("Vault_SentinelCrystal_" + i);
                    sGo.transform.SetParent(root.transform, false);
                    sGo.transform.localPosition = pos;
                    sentinelNodes[i] = sGo.transform;
                    BuildSentinelOctahedron(sGo.transform, obsidianMat, (i % 2 == 0) ? magentaGlowMat : cyanGlowMat, (i % 2 == 0) ? transMagenta : transViolet);
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void BuildContainmentRings(
            VoxelMeshBuilder obs,
            VoxelMeshBuilder gold,
            VoxelMeshBuilder goldGlow,
            VoxelMeshBuilder vioGlass,
            VoxelMeshBuilder cyanGlass)
        {
            // Lower massive containment ring (r = 415m, y = -68m) & Upper eclipse halo ring (r = 330m, y = +185m)
            const int segs = 32;
            float[] radii = { 415f, 330f };
            float[] ys = { -68f, 185f };
            float[] heights = { 34f, 24f };
            float[] depths = { 56f, 38f };

            for (int r = 0; r < 2; r++)
            {
                float rad = radii[r];
                float ry = ys[r];
                for (int i = 0; i < segs; i++)
                {
                    float a = i * (Mathf.PI * 2f / segs);
                    float segLen = (Mathf.PI * 2f * rad) / segs + 4f;
                    Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    Quaternion rot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);

                    obs.AddBox(dir * rad + new Vector3(0f, ry, 0f), new Vector3(segLen, heights[r], depths[r]), rot, (i % 2 == 0) ? ColObsidianDark : ColObsidianMid);
                    gold.AddBox(dir * (rad + depths[r] * 0.5f + 2f) + new Vector3(0f, ry, 0f), new Vector3(segLen, 8f, 6f), rot, ColImperialGold);
                    goldGlow.AddBox(dir * (rad + depths[r] * 0.5f + 5f) + new Vector3(0f, ry, 0f), new Vector3(segLen - 4f, 3.6f, 2.5f), rot, Color.white);
                    goldGlow.AddBox(dir * (rad - depths[r] * 0.5f - 3f) + new Vector3(0f, ry, 0f), new Vector3(segLen - 4f, 4.2f, 2.5f), rot, Color.white);
                }
            }

            // Secondary inner stepped ritual ring floor (r = 355m, y = -88m)
            for (int i = 0; i < segs; i++)
            {
                float a = i * (Mathf.PI * 2f / segs);
                float segLen = (Mathf.PI * 2f * 355f) / segs + 3f;
                Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Quaternion rot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                obs.AddBox(dir * 355f + new Vector3(0f, -88f, 0f), new Vector3(segLen, 16f, 34f), rot, ColObsidianEdge);
            }

            // Towering vertical Hub-style translucent containment barrier curtains bridging lower & upper rings!
            for (int b = 0; b < 8; b++)
            {
                float a = (b * 45f + 22.5f) * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Quaternion rot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f) * Quaternion.Euler(18f, 0f, 0f);
                Vector3 midPos = dir * 365f + new Vector3(0f, 58f, 0f);
                (b % 2 == 0 ? vioGlass : cyanGlass).AddBox(midPos, new Vector3(115f, 245f, 12f), rot, Color.white);
            }
        }

        void BuildFourSlantedMonolithClaws(
            VoxelMeshBuilder obs,
            VoxelMeshBuilder gold,
            VoxelMeshBuilder win,
            VoxelMeshBuilder goldGlow,
            VoxelMeshBuilder vioGlow,
            VoxelMeshBuilder magGlow,
            VoxelMeshBuilder cyanGlow,
            VoxelMeshBuilder vioGlass,
            VoxelMeshBuilder magGlass,
            VoxelMeshBuilder cyanGlass)
        {
            // Four monumental inward-leaning imperial-obsidian monolith claws at 45, 135, 225, 315 deg
            for (int c = 0; c < 4; c++)
            {
                float a = (45f + c * 90f) * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Quaternion baseRot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                // Lean inward toward the boss encounter bowl!
                Quaternion clawRot = baseRot * Quaternion.Euler(-22f, 0f, 0f);
                Vector3 clawMid = dir * 392f + new Vector3(0f, 55f, 0f);

                // Main colossal tapered obsidian monolith shaft (600m tall!)
                obs.AddBox(clawMid, new Vector3(72f, 580f, 92f), clawRot, ColObsidianDark);
                obs.AddBox(clawMid + clawRot * new Vector3(0f, -110f, 0f), new Vector3(92f, 340f, 114f), clawRot, ColObsidianMid);
                obs.AddBox(clawMid + clawRot * new Vector3(0f, 250f, -14f), new Vector3(54f, 92f, 64f), clawRot, ColObsidianEdge);

                // Blazing Imperial Gold spine channels climbing both outer & inner faces of each claw
                gold.AddBox(clawMid + clawRot * new Vector3(0f, 0f, 48f), new Vector3(16f, 560f, 8f), clawRot, ColImperialGold);
                goldGlow.AddBox(clawMid + clawRot * new Vector3(0f, 0f, 53f), new Vector3(6.5f, 540f, 3f), clawRot, Color.white);
                goldGlow.AddBox(clawMid + clawRot * new Vector3(0f, 0f, -48f), new Vector3(8.0f, 520f, 3f), clawRot, Color.white);

                // Glowing Hub-style translucent rune-chamber pods inset into the outer & inner monolith faces!
                VoxelMeshBuilder chamberGlass = (c % 2 == 0) ? vioGlass : cyanGlass;
                VoxelMeshBuilder chamberCore = (c % 2 == 0) ? vioGlow : cyanGlow;
                chamberGlass.AddBox(clawMid + clawRot * new Vector3(0f, 52f, 52f), new Vector3(38f, 165f, 24f), clawRot, Color.white);
                chamberCore.AddBox(clawMid + clawRot * new Vector3(0f, 52f, 46f), new Vector3(20f, 145f, 10f), clawRot, Color.white);
                // Lower crimson-magenta containment core window near the ring junction
                magGlass.AddBox(clawMid + clawRot * new Vector3(0f, -115f, -54f), new Vector3(44f, 96f, 22f), clawRot, Color.white);
                magGlow.AddBox(clawMid + clawRot * new Vector3(0f, -115f, -48f), new Vector3(24f, 78f, 10f), clawRot, Color.white);

                // Hundreds of tiny warm warden-gallery windows climbing both side flanks of each monolith (scale!)
                for (int w = 0; w < 14; w++)
                {
                    float wy = -210f + w * 32f;
                    for (int sx = -1; sx <= 1; sx += 2)
                    {
                        float xOff = sx * (wy < 40f ? 47f : 37f);
                        win.AddBox(clawMid + clawRot * new Vector3(xOff, wy, -12f), new Vector3(1.5f, 4.5f, 16f), clawRot, Color.white);
                        win.AddBox(clawMid + clawRot * new Vector3(xOff, wy, 14f), new Vector3(1.5f, 4.5f, 12f), clawRot, Color.white);
                    }
                }
            }
        }

        void BuildSentinelOctahedron(Transform parent, Material obsMat, Material coreGlow, Material transGlass)
        {
            var frameMb = new VoxelMeshBuilder();
            var coreMb = new VoxelMeshBuilder();
            var glassMb = new VoxelMeshBuilder();

            const float R = 48f;
            Vector3[] v =
            {
                new Vector3(0f, R, 0f), new Vector3(0f, -R, 0f),
                new Vector3(R, 0f, 0f), new Vector3(-R, 0f, 0f),
                new Vector3(0f, 0f, R), new Vector3(0f, 0f, -R)
            };
            int[,] e = { {0,2},{0,3},{0,4},{0,5},{1,2},{1,3},{1,4},{1,5},{2,4},{4,3},{3,5},{5,2} };
            for (int i = 0; i < e.GetLength(0); i++)
            {
                Vector3 a = v[e[i, 0]], b = v[e[i, 1]];
                Vector3 d = b - a;
                frameMb.AddBox((a + b) * 0.5f, new Vector3(5.5f, 5.5f, d.magnitude), Quaternion.LookRotation(d.normalized, Vector3.up), ColObsidianEdge);
            }
            coreMb.AddBox(Vector3.zero, new Vector3(22f, 22f, 22f), Quaternion.Euler(45f, 0f, 45f), Color.white);
            glassMb.AddBox(Vector3.zero, new Vector3(42f, 42f, 42f), Quaternion.Euler(45f, 0f, 45f), Color.white);

            SpawnMesh(parent, "Sentinel_Cage", frameMb, obsMat);
            SpawnMesh(parent, "Sentinel_Core", coreMb, coreGlow);
            SpawnMesh(parent, "Sentinel_Glass", glassMb, transGlass);
        }

        public void Tick(float dt)
        {
            if (disposed) return;
            float step = Mathf.Clamp(dt, 0f, 0.1f);
            animTime += step;

            for (int i = 0; i < sentinelNodes.Length; i++)
            {
                if (sentinelNodes[i] == null) continue;
                sentinelNodes[i].Rotate(Vector3.up, (i % 2 == 0 ? 18f : -18f) * step, Space.Self);
                float a = (i * 90f) * Mathf.Deg2Rad;
                float bob = Mathf.Sin(animTime * 1.15f + i * 1.57f) * 14f;
                sentinelNodes[i].localPosition = new Vector3(Mathf.Sin(a) * 370f, 56f + bob, Mathf.Cos(a) * 370f);
            }

            float p = 0.5f + 0.5f * Mathf.Sin(animTime * 2.1f);
            if (goldGlowMat != null) goldGlowMat.color = Color.Lerp(ParseHex("#cc9428"), ParseHex("#fff0a8"), p);
            if (violetGlowMat != null) violetGlowMat.color = Color.Lerp(ParseHex("#5c28cc"), ParseHex("#b888ff"), p);
            if (magentaGlowMat != null) magentaGlowMat.color = Color.Lerp(ParseHex("#b81052"), ParseHex("#ff66a8"), 1f - p);
            if (cyanGlowMat != null) cyanGlowMat.color = Color.Lerp(ParseHex("#1ac0e0"), ParseHex("#8cfaff"), p);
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
