using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    /// <summary>
    /// Velvet Abyss (sectorId: "abyss") centerpiece megastructure:
    /// "Harmonic Lure" — ~2,450m wide x ~2,950m tall translucent amethyst-and-teal
    /// jellyfish cathedral matching 02-abyss-velvet-abyss.jpg.
    /// </summary>
    public sealed class NativeMegastructureHarmonicLure : IDisposable
    {
        public const string SectorId = "abyss";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 0f, 0f);
        public static readonly Vector3 UnityOrigin = new Vector3(0f, 0f, 0f);

        const float S = 1.50f;

        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        GameObject root;
        Transform innerCore;
        Transform arcRing;
        float elapsed;

        static Vector3 Src(float x, float y, float z) { return new Vector3(x * S, y * S, -z * S); }
        static Vector3 Sz(float x, float y, float z) { return new Vector3(x * S, y * S, z * S); }

        public NativeMegastructureHarmonicLure(Transform parent)
        {
            try { Build(parent); }
            catch { Dispose(); throw; }
        }

        void Build(Transform parent)
        {
            root = new GameObject("Megastructure_HarmonicLure");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = UnityOrigin;

            Material obsMat = MakeLit("Lure_Obsidian", 0.36f, 0.42f);
            Material galleryMat = MakeLit("Lure_InteriorGallery", 0.25f, 0.50f);
            Material pinkGlassMat = MakeGlass("Lure_PinkBellGlass", new Color(0.84f, 0.42f, 0.90f, 0.40f));
            Material tealGlassMat = MakeGlass("Lure_TealSkirtGlass", new Color(0.36f, 0.88f, 0.88f, 0.42f));
            Material cyanGlowMat = MakeGlow("Lure_CyanArcs", Hex("#74f8ff"));
            Material winGlowMat = MakeGlow("Lure_WarmWindows", Hex("#ffecbd"));

            var obsMb = new Mb();
            var galMb = new Mb();
            var pinkMb = new Mb();
            var tealMb = new Mb();
            var cyanMb = new Mb();
            var winMb = new Mb();

            Color obsDark = Hex("#2d243b");
            Color obsMid = Hex("#433557");
            Color obsTrim = Hex("#5c4a75");
            Color galViolet = Hex("#7a4594");
            Color galBlue = Hex("#45658a");
            Color pinkTint = new Color(0.86f, 0.46f, 0.92f, 1f);
            Color tealTint = new Color(0.42f, 0.90f, 0.90f, 1f);

            // ================================================================
            // 1. FLARED TRANSLUCENT JELLYFISH CATHEDRAL BELL DOME (26 voxel layers!)
            // ================================================================
            int layers = 26;
            float domeBaseY = 40f;
            float domeH = 740f;
            float layerH = domeH / layers;
            for (int l = 0; l < layers; l++)
            {
                float t = (l + 0.5f) / layers; // 0 = wide flared skirt, 1 = apex
                // Graceful bell-curve profile: flares wide at bottom, curves smoothly to Gothic dome!
                float rBell = 485f * Mathf.Pow(1f - t * 0.94f, 0.54f) + 275f * Mathf.Pow(1f - t, 3.6f);
                float y = domeBaseY + t * domeH;
                int segs = Math.Max(16, Mathf.RoundToInt((rBell / 760f) * 44f));
                float segLen = (2f * Mathf.PI * rBell / segs) * 1.04f;
                bool isTealSkirt = t < 0.22f;
                Mb targetGlass = isTealSkirt ? tealMb : pinkMb;
                Color gCol = isTealSkirt ? tealTint : pinkTint;

                for (int s = 0; s < segs; s++)
                {
                    float a = (s / (float)segs) * Mathf.PI * 2f + (l % 2) * (Mathf.PI / segs);
                    Vector3 p = Src(Mathf.Cos(a) * rBell, y, Mathf.Sin(a) * rBell);
                    targetGlass.AddBoxRot(p, Sz(16f, layerH * 0.94f, segLen), Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), gCol);
                }

                // Interior cathedral structural gallery rings visible right through the glass!
                if (l % 4 == 2 && t < 0.88f)
                {
                    float rIn = rBell * 0.78f;
                    int gSegs = 24;
                    float gLen = (2f * Mathf.PI * rIn / gSegs) * 1.05f;
                    for (int s = 0; s < gSegs; s++)
                    {
                        float a = (s / (float)gSegs) * Mathf.PI * 2f;
                        galMb.AddBoxRot(Src(Mathf.Cos(a) * rIn, y, Mathf.Sin(a) * rIn), Sz(22f, 14f, gLen),
                            Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), l % 8 == 2 ? galViolet : galBlue);
                    }
                }
            }

            // 16 Curved Obsidian Gothic Meridian Ribs climbing the entire bell dome!
            int ribs = 16;
            for (int r = 0; r < ribs; r++)
            {
                float a = (r / (float)ribs) * Mathf.PI * 2f;
                Quaternion rot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                for (int l = 0; l < layers; l++)
                {
                    float t = (l + 0.5f) / layers;
                    float rBell = 485f * Mathf.Pow(1f - t * 0.94f, 0.54f) + 275f * Mathf.Pow(1f - t, 3.6f) + 10f;
                    float y = domeBaseY + t * domeH;
                    float ribW = Mathf.Lerp(28f, 14f, t);
                    obsMb.AddBoxRot(Src(Mathf.Cos(a) * rBell, y, Mathf.Sin(a) * rBell), Sz(ribW, layerH * 1.12f, ribW * 0.75f), rot, obsDark);
                }
                // Flared obsidian Gothic buttress fin at the skirt rim
                obsMb.AddBoxRot(Src(Mathf.Cos(a) * 735f, domeBaseY + 65f, Mathf.Sin(a) * 735f), Sz(34f, 130f, 22f), rot, obsMid);
            }

            // ================================================================
            // 2. ORNATE STEPPED GOTHIC CROWN SPIRE AT APEX (y = 780..1040 * S)
            // ================================================================
            float[] crownR = { 165f, 132f, 102f, 76f, 54f, 36f, 22f, 10f };
            float cy = domeBaseY + domeH - 10f;
            for (int c = 0; c < crownR.Length; c++)
            {
                float h = c < 4 ? 32f : 36f;
                int segs = c < 4 ? 12 : 8;
                float sl = (2f * Mathf.PI * crownR[c] / segs) * 1.08f;
                for (int s = 0; s < segs; s++)
                {
                    float a = (s / (float)segs) * Mathf.PI * 2f;
                    obsMb.AddBoxRot(Src(Mathf.Cos(a) * crownR[c], cy + h * 0.5f, Mathf.Sin(a) * crownR[c]),
                        Sz(22f, h, sl), Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), c % 2 == 0 ? obsMid : obsTrim);
                }
                cy += h;
            }
            obsMb.AddBox(Src(0f, cy + 45f, 0f), Sz(10f, 95f, 10f), obsTrim);

            // ================================================================
            // 3. WIDE CIRCULAR OBSIDIAN RIM DECK WITH LIT OBSERVATION WINDOWS
            // ================================================================
            int rimSegs = 48;
            float rimR = 795f;
            float rimLen = (2f * Mathf.PI * rimR / rimSegs) * 1.08f;
            for (int i = 0; i < rimSegs; i++)
            {
                float a = (i / (float)rimSegs) * Mathf.PI * 2f;
                Quaternion rot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                obsMb.AddBoxRot(Src(Mathf.Cos(a) * rimR, 18f, Mathf.Sin(a) * rimR), Sz(78f, 44f, rimLen), rot, i % 2 == 0 ? obsDark : obsMid);
                obsMb.AddBoxRot(Src(Mathf.Cos(a) * (rimR + 34f), 28f, Mathf.Sin(a) * (rimR + 34f)), Sz(16f, 14f, rimLen), rot, obsTrim);
                if (i % 3 == 0)
                    winMb.AddBoxRot(Src(Mathf.Cos(a) * (rimR + 40f), 16f, Mathf.Sin(a) * (rimR + 40f)), Sz(8f, 16f, rimLen * 0.52f), rot, Hex("#ffecc2"));
            }

            // ================================================================
            // 4. INTERIOR ROTATING LUMINOUS CORE TOWER (Visible through glass!)
            // ================================================================
            var coreObj = new GameObject("Lure_InnerCore");
            coreObj.transform.SetParent(root.transform, false);
            innerCore = coreObj.transform;
            var coreMb = new Mb();
            for (int k = 0; k < 5; k++)
            {
                float y = 140f + k * 115f;
                float r = 145f - k * 18f;
                for (int s = 0; s < 8; s++)
                {
                    float a = (s / 8f) * Mathf.PI * 2f;
                    coreMb.AddBoxRot(Src(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r), Sz(16f, 22f, r * 0.85f),
                        Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), Hex("#8cf4ff"));
                }
            }
            Spawn(innerCore, "Lure_InnerCoreMesh", coreMb, cyanGlowMat);

            // ================================================================
            // 5. SEVEN STAGGERED HANGING CRYSTAL RESONATOR SPIRES + ELECTRIC ARCS
            // ================================================================
            Vector3[] spireSpecs = {
                new Vector3(-440f, 540f, -150f), // (x, length, z)
                new Vector3(-240f, 680f, -320f),
                new Vector3( -70f, 520f,  260f),
                new Vector3(  85f, 490f, -180f),
                new Vector3( 245f, 850f, -260f), // Longest dramatic front-right spire!
                new Vector3( 415f, 670f, -110f),
                new Vector3(-310f, 590f,  280f)
            };
            Vector3[] tips = new Vector3[spireSpecs.Length];
            for (int i = 0; i < spireSpecs.Length; i++)
            {
                float sx = spireSpecs[i].x, len = spireSpecs[i].y, sz = spireSpecs[i].z;
                // 3 telescoping stepped organ-pipe tiers!
                float yTop = -8f;
                float[] tierFrac = { 0.46f, 0.32f, 0.22f };
                float[] tierR = { 56f, 38f, 22f };
                for (int t = 0; t < 3; t++)
                {
                    float th = len * tierFrac[t];
                    float ym = yTop - th * 0.5f;
                    // Obsidian collar ring
                    obsMb.AddBox(Src(sx, yTop - 10f, sz), Sz(tierR[t] * 2.25f, 22f, tierR[t] * 2.25f), obsDark);
                    // Translucent violet-pink crystal pipe body
                    pinkMb.AddBox(Src(sx, ym, sz), Sz(tierR[t] * 1.85f, th, tierR[t] * 1.85f), pinkTint);
                    // 4 vertical obsidian flute ribs + 4 glowing cyan vertical filaments
                    for (int f = 0; f < 4; f++)
                    {
                        float fa = f * Mathf.PI * 0.5f;
                        obsMb.AddBox(Src(sx + Mathf.Cos(fa) * tierR[t] * 1.02f, ym, sz + Mathf.Sin(fa) * tierR[t] * 1.02f), Sz(12f, th, 12f), obsMid);
                        float ga = fa + Mathf.PI * 0.25f;
                        cyanMb.AddBox(Src(sx + Mathf.Cos(ga) * tierR[t] * 0.72f, ym, sz + Mathf.Sin(ga) * tierR[t] * 0.72f), Sz(7f, th * 0.92f, 7f), Hex("#98faff"));
                    }
                    yTop -= th;
                }
                tips[i] = new Vector3(sx, yTop - 18f, sz);
                cyanMb.AddBox(Src(tips[i].x, tips[i].y, tips[i].z), Sz(22f, 36f, 22f), Hex("#a8fcff"));
            }

            // Crackling cyan electric energy arcs linking the hanging resonator tips!
            var arcObj = new GameObject("Lure_ArcChains");
            arcObj.transform.SetParent(root.transform, false);
            arcRing = arcObj.transform;
            var arcMb = new Mb();
            for (int i = 0; i < tips.Length; i++)
            {
                Vector3 a = tips[i], b = tips[(i + 1) % tips.Length];
                for (int k = 1; k < 10; k++)
                {
                    float f = k / 10f;
                    Vector3 p = Vector3.Lerp(a, b, f);
                    p.y += Mathf.Sin(f * Mathf.PI * 3f + i) * 28f;
                    p.x += Mathf.Cos(f * Mathf.PI * 5f + i) * 16f;
                    arcMb.AddBox(Src(p.x, p.y, p.z), Sz(14f, 14f, 14f), Hex("#7efaff"));
                }
            }
            Spawn(arcRing, "Lure_ArcChainsMesh", arcMb, cyanGlowMat);

            Spawn(root.transform, "Lure_ObsidianFrame", obsMb, obsMat);
            Spawn(root.transform, "Lure_InteriorGalleries", galMb, galleryMat);
            Spawn(root.transform, "Lure_PinkBellGlass", pinkMb, pinkGlassMat);
            Spawn(root.transform, "Lure_TealSkirtGlass", tealMb, tealGlassMat);
            Spawn(root.transform, "Lure_CyanFilaments", cyanMb, cyanGlowMat);
            Spawn(root.transform, "Lure_RimWindows", winMb, winGlowMat);
        }

        public void Tick(float dt)
        {
            if (root == null) return;
            elapsed += Mathf.Clamp(dt, 0f, 0.1f);
            if (innerCore != null) innerCore.localRotation = Quaternion.Euler(0f, elapsed * 5f, 0f);
            if (arcRing != null) arcRing.localPosition = new Vector3(0f, Mathf.Sin(elapsed * 2.2f) * 8f, 0f);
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
