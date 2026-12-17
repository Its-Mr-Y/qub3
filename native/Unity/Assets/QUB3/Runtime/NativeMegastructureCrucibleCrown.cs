using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    /// <summary>
    /// The Crucible (sectorId: "crucible") centerpiece megastructure:
    /// "Crucible Crown" — ~3,450m wide x ~3,050m tall twin inward-curving Solaris Cyan
    /// vs Obsidian Magenta faction citadel horns + dual-energy suspended crown ring,
    /// matching 07-crucible-warfront.jpg.
    /// </summary>
    public sealed class NativeMegastructureCrucibleCrown : IDisposable
    {
        public const string SectorId = "crucible";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 0f, 0f);
        public static readonly Vector3 UnityOrigin = new Vector3(0f, 0f, 0f);

        const float S = 1.48f;

        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        GameObject root;
        Transform crownRing;
        float elapsed;

        // Logical x: -Left (Cyan), +Right (Magenta) facing arriving camera at +Z_unity
        static Vector3 Src(float x, float y, float z) { return new Vector3(-x * S, y * S, -z * S); }
        static Vector3 Sz(float x, float y, float z) { return new Vector3(x * S, y * S, z * S); }

        public NativeMegastructureCrucibleCrown(Transform parent)
        {
            try { Build(parent); }
            catch { Dispose(); throw; }
        }

        void Build(Transform parent)
        {
            root = new GameObject("Megastructure_CrucibleCrown");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = UnityOrigin;

            Material obsMat = MakeLit("Crucible_Obsidian", 0.45f, 0.46f);
            Material trimMat = MakeLit("Crucible_SteelTrim", 0.52f, 0.38f);
            Material cyanGlowMat = MakeGlow("Crucible_CyanGlow", Hex("#42f0ff"));
            Material magGlowMat = MakeGlow("Crucible_MagentaGlow", Hex("#ff3e9e"));
            Material cyanGlassMat = MakeGlass("Crucible_CyanGlass", new Color(0.28f, 0.88f, 0.98f, 0.44f));
            Material magGlassMat = MakeGlass("Crucible_MagentaGlass", new Color(0.98f, 0.28f, 0.64f, 0.44f));

            var obsMb = new Mb();
            var trimMb = new Mb();
            var cGlowMb = new Mb();
            var mGlowMb = new Mb();
            var cGlassMb = new Mb();
            var mGlassMb = new Mb();

            Color obsDark = Hex("#1d1e29");
            Color obsMid = Hex("#2d2f3f");
            Color obsLight = Hex("#42455c");
            Color cyanCol = Hex("#48f2ff");
            Color magCol = Hex("#ff409e");
            Color cyanTint = new Color(0.32f, 0.90f, 0.98f, 1f);
            Color magTint = new Color(0.98f, 0.32f, 0.66f, 1f);

            // ================================================================
            // 1. TWIN COLOSSAL FACTION CITADEL HORNS (Left = Cyan, Right = Magenta)
            // ================================================================
            for (int side = -1; side <= 1; side += 2)
            {
                bool isCyan = side < 0;
                Mb gMb = isCyan ? cGlowMb : mGlowMb;
                Mb glMb = isCyan ? cGlassMb : mGlassMb;
                Color fCol = isCyan ? cyanCol : magCol;
                Color fTint = isCyan ? cyanTint : magTint;

                float baseX = side * 820f;

                // A. Massive Gothic-Futuristic Stepped Obsidian Citadel Base Tower (y = -880..-80)
                obsMb.AddBox(Src(baseX, -480f, 0f), Sz(290f, 820f, 440f), obsDark);
                // Stepped outer citadel cathedral buttress wing with tall arched stained-glass galleries!
                obsMb.AddBox(Src(baseX + side * 165f, -540f, 0f), Sz(195f, 640f, 360f), obsMid);
                // Tall glowing translucent Gothic stained-glass galleries on front, back & outer flanks!
                for (int tier = 0; tier < 3; tier++)
                {
                    float gy = -720f + tier * 205f;
                    glMb.AddBox(Src(baseX, gy, -222f), Sz(150f, 148f, 18f), fTint);
                    glMb.AddBox(Src(baseX, gy,  222f), Sz(150f, 148f, 18f), fTint);
                    glMb.AddBox(Src(baseX + side * 265f, gy - 40f, 0f), Sz(18f, 142f, 220f), fTint);
                    // Vertical obsidian Gothic mullions dividing the glass
                    obsMb.AddBox(Src(baseX - 45f, gy, -228f), Sz(14f, 160f, 16f), obsDark);
                    obsMb.AddBox(Src(baseX + 45f, gy, -228f), Sz(14f, 160f, 16f), obsDark);
                }
                // Continuous vertical neon faction trim strips framing the citadel tower
                gMb.AddBox(Src(baseX - side * 148f, -470f, -195f), Sz(12f, 760f, 12f), fCol);
                gMb.AddBox(Src(baseX + side * 148f, -470f, -195f), Sz(12f, 760f, 12f), fCol);

                // B. Faceted Inward-Facing Power Core Bay with Glowing X-Star Reactor (Matching 07-crucible!)
                float coreX = baseX - side * 155f;
                float coreY = -220f;
                obsMb.AddBox(Src(coreX, coreY, 0f), Sz(72f, 260f, 220f), obsMid);
                glMb.AddBox(Src(coreX - side * 24f, coreY, 0f), Sz(42f, 220f, 180f), fTint);
                // Glowing X-star reactor core visible inside the glass!
                gMb.AddBoxRot(Src(coreX - side * 22f, coreY, 0f), Sz(16f, 165f, 24f), Quaternion.Euler(45f, 0f, 0f), fCol);
                gMb.AddBoxRot(Src(coreX - side * 22f, coreY, 0f), Sz(16f, 165f, 24f), Quaternion.Euler(-45f, 0f, 0f), fCol);
                gMb.AddBox(Src(coreX - side * 22f, coreY, 0f), Sz(22f, 56f, 56f), Color.Lerp(fCol, Color.white, 0.45f));

                // C. Outward-Sweeping Translucent Winged Crest Fins (10 stepped voxel crystal feathers!)
                for (int w = 0; w < 10; w++)
                {
                    float frac = w / 9f;
                    float wx = baseX + side * (175f + w * 22f);
                    float wh = Mathf.Lerp(420f, 140f, frac);
                    float wy = -120f + wh * 0.5f - w * 14f;
                    glMb.AddBox(Src(wx, wy, 0f), Sz(18f, wh, 140f - w * 8f), fTint);
                    gMb.AddBox(Src(wx, wy + wh * 0.48f, 0f), Sz(22f, 14f, 144f - w * 8f), fCol);
                }

                // D. Broadside Heavy Naval Turret Barrels jutting outward
                for (int t = 0; t < 2; t++)
                {
                    float ty = -620f + t * 240f;
                    trimMb.AddBox(Src(baseX + side * 280f, ty, -80f), Sz(125f, 16f, 16f), obsLight);
                    trimMb.AddBox(Src(baseX + side * 280f, ty + 20f, -80f), Sz(125f, 16f, 16f), obsLight);
                }

                // E. SWEEPING CURVED OBSIDIAN CITADEL HORN (24 stepped tapering armor segments!)
                int hornSegs = 24;
                for (int h = 0; h < hornSegs; h++)
                {
                    float t = h / (float)(hornSegs - 1);
                    float ang = Mathf.Lerp(0f, 76f, t) * Mathf.Deg2Rad;
                    float hx = side * (820f - (1f - Mathf.Cos(ang)) * 695f);
                    float hy = -65f + Mathf.Sin(ang) * 1160f;
                    float segW = Mathf.Lerp(235f, 34f, t);
                    float segD = Mathf.Lerp(320f, 52f, t);
                    float pitch = side * Mathf.Lerp(4f, 70f, t);
                    Quaternion q = Quaternion.Euler(0f, 0f, pitch);
                    obsMb.AddBoxRot(Src(hx, hy, 0f), Sz(segW, 64f, segD), q, h % 2 == 0 ? obsDark : obsMid);
                    // Glowing horizontal neon faction rungs along both front & back of the horn curve!
                    if (h % 2 == 0 && h > 0)
                    {
                        gMb.AddBoxRot(Src(hx, hy, 0f) + q * Sz(0f, 0f,  segD * 0.51f), Sz(segW * 0.84f, 12f, 8f), q, fCol);
                        gMb.AddBoxRot(Src(hx, hy, 0f) + q * Sz(0f, 0f, -segD * 0.51f), Sz(segW * 0.84f, 12f, 8f), q, fCol);
                    }
                    // Subtle inner spine ridge
                    trimMb.AddBoxRot(Src(hx, hy, 0f) + q * Sz(-side * segW * 0.50f, 0f, 0f), Sz(14f, 56f, segD * 0.65f), q, obsLight);
                }

                // Heavy bridge strut anchoring horn to the suspended Energy Crown Ring at y = +590
                trimMb.AddBox(Src(side * 440f, 590f, 0f), Sz(290f, 34f, 44f), obsLight);
            }

            // ================================================================
            // 2. SUSPENDED HALF-CYAN / HALF-MAGENTA ENERGY CROWN RING + LIGHTNING ARCS!
            // ================================================================
            var ringObj = new GameObject("Crucible_EnergyCrownRing");
            ringObj.transform.SetParent(root.transform, false);
            ringObj.transform.localPosition = Src(0f, 590f, 0f);
            crownRing = ringObj.transform;

            var rArmMb = new Mb();
            var rCyanMb = new Mb();
            var rMagMb = new Mb();

            int rSegs = 32;
            float rRad = 320f;
            float rLen = (2f * Mathf.PI * rRad / rSegs) * 1.12f;
            for (int i = 0; i < rSegs; i++)
            {
                float a = (i / (float)rSegs) * Mathf.PI * 2f;
                float rx = Mathf.Cos(a) * rRad;
                float rz = Mathf.Sin(a) * rRad;
                Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                rArmMb.AddBoxRot(Src(rx, 0f, rz), Sz(52f, 68f, rLen), rot, i % 2 == 0 ? obsMid : obsLight);
                // Left half (rx < 0) = Solaris Cyan, Right half (rx >= 0) = Obsidian Magenta!
                if (rx < 0f)
                    rCyanMb.AddBoxRot(Src(rx * 0.92f, 0f, rz * 0.92f), Sz(26f, 44f, rLen * 0.88f), rot, cyanCol);
                else
                    rMagMb.AddBoxRot(Src(rx * 0.92f, 0f, rz * 0.92f), Sz(26f, 44f, rLen * 0.88f), rot, magCol);
            }
            // Jagged crackling cyan & magenta plasma lightning arcs clashing across the crown center!
            for (int k = 0; k < 10; k++)
            {
                float f = k / 9f;
                float x = Mathf.Lerp(-280f, 0f, f);
                float z = Mathf.Sin(f * Mathf.PI * 4f) * 75f;
                float y = Mathf.Cos(f * Mathf.PI * 3f) * 28f;
                rCyanMb.AddBox(Src(x, y, z), Sz(24f, 16f, 24f), cyanCol);
                rMagMb.AddBox(Src(-x, -y, -z), Sz(24f, 16f, 24f), magCol);
            }

            Spawn(crownRing, "Crucible_RingArmor", rArmMb, trimMat);
            Spawn(crownRing, "Crucible_RingCyan", rCyanMb, cyanGlowMat);
            Spawn(crownRing, "Crucible_RingMag", rMagMb, magGlowMat);

            Spawn(root.transform, "Crucible_ObsidianHorns", obsMb, obsMat);
            Spawn(root.transform, "Crucible_SteelTrim", trimMb, trimMat);
            Spawn(root.transform, "Crucible_CyanNeon", cGlowMb, cyanGlowMat);
            Spawn(root.transform, "Crucible_MagentaNeon", mGlowMb, magGlowMat);
            Spawn(root.transform, "Crucible_CyanGlass", cGlassMb, cyanGlassMat);
            Spawn(root.transform, "Crucible_MagentaGlass", mGlassMb, magGlassMat);
        }

        public void Tick(float dt)
        {
            if (root == null) return;
            elapsed += Mathf.Clamp(dt, 0f, 0.1f);
            if (crownRing != null) crownRing.localPosition = Src(0f, 590f + Mathf.Sin(elapsed * 1.4f) * 14f, 0f);
        }

        static void SafeDestroy(UnityEngine.Object obj)
        {
            if (!obj) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        public void Dispose()
        {
            for (int i = 0; i < ownedMeshes.Count; i++) SafeDestroy(ownedMeshes[i]);
            for (int i = 0; i < ownedMaterials.Count; i++) SafeDestroy(ownedMaterials[i]);
            ownedMeshes.Clear(); ownedMaterials.Clear();
            if (root != null) { root.SetActive(false); SafeDestroy(root); root = null; }
        }

        void Spawn(Transform p, string n, Mb mb, Material mat)
        {
            Mesh m = mb.Build(n); ownedMeshes.Add(m);
            var go = new GameObject(n); go.transform.SetParent(p, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
        }
        Material MakeLit(string n, float metal, float rough)
        {
            var m = new Material(Shader.Find("QUB3/OriginalVertexLit") ?? Shader.Find("Standard")) { name = n };
            if (m.HasProperty("_Standard")) m.SetFloat("_Standard", 1f);
            if (m.HasProperty("_Metalness")) m.SetFloat("_Metalness", metal);
            if (m.HasProperty("_Roughness")) m.SetFloat("_Roughness", rough);
            if (m.HasProperty("_FogScale")) m.SetFloat("_FogScale", 0.25f); ownedMaterials.Add(m); return m;
        }
        Material MakeGlow(string n, Color col)
        {
            var m = new Material(Shader.Find("QUB3/OriginalVertexGlow") ?? Shader.Find("Unlit/Color")) { name = n };
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            if (m.HasProperty("_FogScale")) m.SetFloat("_FogScale", 0.25f); ownedMaterials.Add(m); return m;
        }
        Material MakeGlass(string n, Color col)
        {
            var m = new Material(Shader.Find("QUB3/CreatureTransparent") ?? Shader.Find("Unlit/Color")) { name = n };
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            if (m.HasProperty("_Unlit")) m.SetFloat("_Unlit", 0f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 2f);
            m.renderQueue = 3000; if (m.HasProperty("_FogScale")) m.SetFloat("_FogScale", 0.25f); ownedMaterials.Add(m); return m;
        }
        static Color Hex(string h) { Color c; return ColorUtility.TryParseHtmlString(h, out c) ? c : Color.white; }

        sealed class Mb
        {
            readonly List<Vector3> verts = new List<Vector3>(16384);
            readonly List<Vector3> norms = new List<Vector3>(16384);
            readonly List<Color> cols = new List<Color>(16384);
            readonly List<int> tris = new List<int>(24576);
            static readonly Vector3[] FaceN = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left, Vector3.up, Vector3.down };
            static readonly Vector3[,] FaceV = {
                { new Vector3(-0.5f,-0.5f, 0.5f), new Vector3( 0.5f,-0.5f, 0.5f), new Vector3( 0.5f, 0.5f, 0.5f), new Vector3(-0.5f, 0.5f, 0.5f) },
                { new Vector3( 0.5f,-0.5f,-0.5f), new Vector3(-0.5f,-0.5f,-0.5f), new Vector3(-0.5f, 0.5f,-0.5f), new Vector3( 0.5f, 0.5f,-0.5f) },
                { new Vector3( 0.5f,-0.5f, 0.5f), new Vector3( 0.5f,-0.5f,-0.5f), new Vector3( 0.5f, 0.5f,-0.5f), new Vector3( 0.5f, 0.5f, 0.5f) },
                { new Vector3(-0.5f,-0.5f,-0.5f), new Vector3(-0.5f,-0.5f, 0.5f), new Vector3(-0.5f, 0.5f, 0.5f), new Vector3(-0.5f, 0.5f,-0.5f) },
                { new Vector3(-0.5f, 0.5f, 0.5f), new Vector3( 0.5f, 0.5f, 0.5f), new Vector3( 0.5f, 0.5f,-0.5f), new Vector3(-0.5f, 0.5f,-0.5f) },
                { new Vector3(-0.5f,-0.5f,-0.5f), new Vector3( 0.5f,-0.5f,-0.5f), new Vector3( 0.5f,-0.5f, 0.5f), new Vector3(-0.5f,-0.5f, 0.5f) }
            };
            public void AddBox(Vector3 c, Vector3 s, Color col) { AddBoxRot(c, s, Quaternion.identity, col); }
            public void AddBoxRot(Vector3 c, Vector3 s, Quaternion r, Color col)
            {
                for (int f = 0; f < 6; f++)
                {
                    int b = verts.Count; Vector3 n = r * FaceN[f];
                    for (int k = 0; k < 4; k++) { Vector3 lv = FaceV[f, k]; verts.Add(c + r * new Vector3(lv.x * s.x, lv.y * s.y, lv.z * s.z)); norms.Add(n); cols.Add(col); }
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 1); tris.Add(b); tris.Add(b + 3); tris.Add(b + 2);
                }
            }
            public Mesh Build(string n)
            {
                var m = new Mesh { name = n };
                if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
                m.SetVertices(verts); m.SetNormals(norms); m.SetColors(cols); m.SetTriangles(tris, 0); m.RecalculateBounds(); return m;
            }
        }
    }
}
