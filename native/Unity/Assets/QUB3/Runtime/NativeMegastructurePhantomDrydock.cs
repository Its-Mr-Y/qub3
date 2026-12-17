using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    /// <summary>
    /// Shattered Reach (sectorId: "reach") centerpiece megastructure:
    /// "Phantom Drydock" — ~3,650m x ~2,150m x ~3,550m forgotten moss-overgrown
    /// Art-Deco orbital city split by a 710m fly-through canyon matching 05-reach-shattered-reach.jpg.
    /// </summary>
    public sealed class NativeMegastructurePhantomDrydock : IDisposable
    {
        public const string SectorId = "reach";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 0f, 0f);
        public static readonly Vector3 UnityOrigin = new Vector3(0f, 0f, 0f);

        const float S = 1.48f;

        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        GameObject root;
        Transform beacons;
        float elapsed;

        static Vector3 Src(float x, float y, float z) { return new Vector3(x * S, y * S, -z * S); }
        static Vector3 Sz(float x, float y, float z) { return new Vector3(x * S, y * S, z * S); }

        public NativeMegastructurePhantomDrydock(Transform parent)
        {
            try { Build(parent); }
            catch { Dispose(); throw; }
        }

        void Build(Transform parent)
        {
            root = new GameObject("Megastructure_PhantomDrydock");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = UnityOrigin;

            Material stoneMat = MakeLit("Reach_Concrete", 0.14f, 0.80f);
            Material mossMat = MakeLit("Reach_SpaceMoss", 0.02f, 0.90f);
            Material tealGlassMat = MakeGlass("Reach_TealGlass", new Color(0.28f, 0.78f, 0.76f, 0.42f));
            Material beaconGlowMat = MakeGlow("Reach_GreenBeacons", Hex("#42ff9e"));

            var stoneMb = new Mb();
            var mossMb = new Mb();
            var glassMb = new Mb();
            var bcnMb = new Mb();

            Color concDark = Hex("#353e45");
            Color concMid = Hex("#48535c");
            Color concLight = Hex("#5e6b75");
            Color mossDark = Hex("#2d5c32");
            Color mossMid = Hex("#437d3d");
            Color mossBright = Hex("#629e4a");
            Color tealTint = new Color(0.32f, 0.82f, 0.80f, 1f);

            // ================================================================
            // 1. TWO COLOSSAL FLOATING RUINED CITY PLATES (Canyon gap = 480*S = 710m!)
            // ================================================================
            for (int side = -1; side <= 1; side += 2)
            {
                // Both authoritative side gates sit at |x|=1750, z=1020 in source space.
                // Cut the outer edge near those approaches; preserve the inner canyon wall.
                // The upper deck otherwise reaches the bottom of each 44m gate ring.
                AddGateNotchedSlab(stoneMb, side, 735f, -150f, 990f, 290f, 2360f, concDark);
                AddGateNotchedSlab(stoneMb, side, 745f, -20f, 950f, 65f, 2280f, concMid);
                // Stepped tapered under-slab hull ribs
                AddGateNotchedSlab(stoneMb, side, 740f, -345f, 820f, 120f, 2060f, concDark);
                stoneMb.AddBox(Src(side * 740f, -440f, 0f), Sz(620f, 80f, 1720f), Hex("#283036"));

                // Canyon-side vertical fluted Art-Deco cliff buttresses + cascading moss!
                for (int i = 0; i < 12; i++)
                {
                    float z = -1020f + i * 185f;
                    stoneMb.AddBox(Src(side * 245f, -150f, z), Sz(36f, 290f, 44f), concLight);
                    // Skeletal curved drydock gantry crane ribs protruding into the 710m canyon!
                    stoneMb.AddBox(Src(side * 165f, -20f, z), Sz(145f, 20f, 22f), concMid);
                    stoneMb.AddBoxRot(Src(side * 195f, -105f, z), Sz(20f, 185f, 18f), Quaternion.Euler(0f, 0f, side * -32f), concDark);
                    stoneMb.AddBox(Src(side * 102f, -42f, z), Sz(22f, 65f, 22f), concLight);
                    // Moss draping over the canyon ledge & gantry arms!
                    mossMb.AddBox(Src(side * 228f, 18f, z), Sz(44f, 18f, 110f), i % 2 == 0 ? mossMid : mossDark);
                    if (i % 2 == 0)
                        mossMb.AddBox(Src(side * 238f, -55f, z + 30f), Sz(18f, 125f, 28f), mossBright);
                    // Eerie pulsing green navigation beacon at every 3rd gantry tip!
                    if (i % 3 == 0)
                    {
                        stoneMb.AddBox(Src(side * 96f, 14f, z), Sz(10f, 52f, 10f), concLight);
                        bcnMb.AddBox(Src(side * 96f, 46f, z), Sz(18f, 18f, 18f), Hex("#42ff9e"));
                    }
                }
            }

            // ================================================================
            // 2. 22 RUINED ART-DECO SKYSCRAPERS WITH TEAL GLASS & SPACE MOSS
            // ================================================================
            // Format: (x, z, width, depth, height, ruinedTiltSide)
            float[,] towers = {
                // LEFT CITY PLATE (x < -280)
                { -445f, -720f, 185f, 185f, 540f, 0f },
                { -760f, -640f, 210f, 195f, 760f, 1f },
                { -465f, -210f, 190f, 185f, 640f, 0f },
                { -795f, -110f, 230f, 220f, 960f, 1f }, // Tall hero spire left!
                { -485f,  290f, 200f, 190f, 780f, 0f },
                { -820f,  420f, 215f, 205f, 690f, 1f },
                { -520f,  790f, 190f, 185f, 580f, 0f },
                { -880f,  860f, 205f, 195f, 640f, 0f },
                { -1060f,-360f, 185f, 185f, 520f, 0f },
                { -1040f, 160f, 195f, 185f, 610f, 1f },
                { -430f, -460f, 155f, 155f, 340f, 0f },
                // RIGHT CITY PLATE (x > +280)
                {  455f, -740f, 190f, 185f, 480f, 0f },
                {  785f, -660f, 215f, 200f, 720f, 1f },
                {  465f, -250f, 185f, 180f, 590f, 0f },
                {  790f,  150f, 235f, 220f, 990f, 1f }, // Tall hero spire right!
                {  475f,  310f, 195f, 190f, 740f, 0f },
                {  830f,  580f, 210f, 200f, 660f, 0f },
                {  510f,  820f, 195f, 185f, 550f, 1f },
                {  1050f,-220f, 190f, 185f, 540f, 0f },
                {  1040f, 320f, 200f, 190f, 620f, 1f },
                {  450f, -490f, 160f, 155f, 320f, 0f },
                {  840f, -240f, 180f, 180f, 490f, 0f }
            };

            for (int i = 0; i < towers.GetLength(0); i++)
            {
                AddArtDecoSkyscraper(stoneMb, mossMb, glassMb,
                    towers[i, 0], 10f, towers[i, 1],
                    towers[i, 2], towers[i, 3], towers[i, 4],
                    towers[i, 5] > 0.5f, i,
                    concDark, concMid, concLight, mossDark, mossMid, mossBright, tealTint);
            }

            // ================================================================
            // 3. TWO STEPPED TRANSLUCENT TEAL-GLASS OBSERVATORY DOMES!
            // ================================================================
            AddSteppedTealDome(stoneMb, mossMb, glassMb, -475f, 12f, -935f, 142f, concDark, concLight, mossMid, tealTint);
            AddSteppedTealDome(stoneMb, mossMb, glassMb,  485f, 12f,  -45f, 136f, concDark, concLight, mossBright, tealTint);

            // ================================================================
            // 4. TUBULAR TRANSLUCENT TEAL SKYBRIDGES BETWEEN TOWERS
            // ================================================================
            AddSkybridge(stoneMb, mossMb, glassMb, -610f, 275f, -390f, 340f, 44f, 42f, concMid, mossMid, tealTint);
            AddSkybridge(stoneMb, mossMb, glassMb, -630f, 320f,  100f, 360f, 44f, -35f, concMid, mossBright, tealTint);
            AddSkybridge(stoneMb, mossMb, glassMb,  625f, 290f,  -40f, 350f, 44f, 38f, concMid, mossMid, tealTint);
            AddSkybridge(stoneMb, mossMb, glassMb,  640f, 240f,  460f, 320f, 44f, -28f, concMid, mossBright, tealTint);

            var bcnObj = new GameObject("Reach_Beacons");
            bcnObj.transform.SetParent(root.transform, false);
            beacons = bcnObj.transform;
            Spawn(beacons, "Reach_BeaconsMesh", bcnMb, beaconGlowMat);

            Spawn(root.transform, "Reach_ConcreteCity", stoneMb, stoneMat);
            Spawn(root.transform, "Reach_SpaceMoss", mossMb, mossMat);
            Spawn(root.transform, "Reach_TealGlass", glassMb, tealGlassMat);
        }

        static void AddGateNotchedSlab(Mb mesh, int side, float centerX, float centerY,
            float width, float height, float depth, Color color)
        {
            // Concept-space gate center is 1020 / S. Keep a 296m-wide z approach
            // and trim the outer edge to |x|=1110*S=1643m, leaving 63m beyond
            // the gate ring's inner x bound. The central avenue is untouched.
            const float notchZ = 1020f / S;
            const float halfNotchZ = 100f;
            const float outerAfterNotch = 1110f;
            float minZ = -depth * 0.5f, maxZ = depth * 0.5f;
            float notchStart = notchZ - halfNotchZ, notchEnd = notchZ + halfNotchZ;
            float innerX = centerX - width * 0.5f;
            float middleWidth = outerAfterNotch - innerX;
            if (middleWidth <= 0f || notchStart <= minZ || notchEnd >= maxZ)
                throw new InvalidOperationException("Invalid Reach side-gate notch");
            float beforeDepth = notchStart - minZ;
            float afterDepth = maxZ - notchEnd;
            mesh.AddBox(Src(side * centerX, centerY, (minZ + notchStart) * 0.5f),
                Sz(width, height, beforeDepth), color);
            mesh.AddBox(Src(side * (innerX + middleWidth * 0.5f), centerY, notchZ),
                Sz(middleWidth, height, halfNotchZ * 2f), color);
            mesh.AddBox(Src(side * centerX, centerY, (notchEnd + maxZ) * 0.5f),
                Sz(width, height, afterDepth), color);
        }

        static void AddArtDecoSkyscraper(
            Mb stoneMb, Mb mossMb, Mb glassMb,
            float x, float baseY, float z, float w, float d, float h, bool blastedCrown, int idx,
            Color cDark, Color cMid, Color cLight, Color mDark, Color mMid, Color mBright, Color glassCol)
        {
            // 3 stepped Art-Deco tiers!
            float h1 = h * 0.56f;
            float h2 = h * 0.28f;
            float h3 = h * 0.16f;

            // Tier 1: Wide base with 4 thick Art-Deco corner piers + translucent teal glass curtain wall
            BuildTowerTier(stoneMb, glassMb, x, baseY, z, w, d, h1, cDark, cMid, glassCol);
            mossMb.AddBox(Src(x, baseY + h1 + 8f, z), Sz(w * 1.02f, 16f, d * 1.02f), idx % 2 == 0 ? mMid : mDark);

            // Tier 2: Set-back midsection
            float y2 = baseY + h1;
            BuildTowerTier(stoneMb, glassMb, x, y2, z, w * 0.74f, d * 0.74f, h2, cMid, cLight, glassCol);
            mossMb.AddBox(Src(x, y2 + h2 + 6f, z), Sz(w * 0.76f, 14f, d * 0.76f), mBright);

            // Tier 3: Crown (either intact Art-Deco spire or jagged blasted ruin!)
            float y3 = y2 + h2;
            if (blastedCrown)
            {
                stoneMb.AddBox(Src(x - w * 0.14f, y3 + h3 * 0.55f, z), Sz(w * 0.36f, h3 * 1.1f, d * 0.42f), cDark);
                stoneMb.AddBox(Src(x + w * 0.12f, y3 + h3 * 0.28f, z + d * 0.1f), Sz(w * 0.26f, h3 * 0.56f, d * 0.28f), cMid);
            }
            else
            {
                BuildTowerTier(stoneMb, glassMb, x, y3, z, w * 0.48f, d * 0.48f, h3, cMid, cLight, glassCol);
                stoneMb.AddBox(Src(x, y3 + h3 + 42f, z), Sz(14f, 84f, 14f), cLight);
            }

            // Cascading vertical space-moss vine curtains draping down the skyscraper sides!
            for (int v = 0; v < 3; v++)
            {
                float vx = x + (v - 1) * (w * 0.32f);
                float vh = h1 * (0.45f + ((idx + v) % 3) * 0.20f);
                mossMb.AddBox(Src(vx, baseY + h1 - vh * 0.5f, z - d * 0.51f), Sz(18f, vh, 12f), v % 2 == 0 ? mBright : mMid);
                mossMb.AddBox(Src(x + (v % 2 == 0 ? 1f : -1f) * (w * 0.51f), baseY + h1 * 0.65f, z + (v - 1) * (d * 0.28f)),
                    Sz(12f, vh * 0.85f, 20f), mDark);
            }
        }

        static void BuildTowerTier(Mb stoneMb, Mb glassMb, float x, float baseY, float z, float w, float d, float h, Color cDark, Color cMid, Color glassCol)
        {
            float ym = baseY + h * 0.5f;
            float pier = Mathf.Max(18f, w * 0.18f);
            // 4 Art-Deco corner piers
            for (int cx = -1; cx <= 1; cx += 2)
            for (int cz = -1; cz <= 1; cz += 2)
                stoneMb.AddBox(Src(x + cx * (w * 0.5f - pier * 0.5f), ym, z + cz * (d * 0.5f - pier * 0.5f)), Sz(pier, h, pier), cDark);
            // Horizontal floor slabs & mullions
            int floors = Math.Max(2, (int)(h / 95f));
            for (int f = 0; f <= floors; f++)
            {
                float fy = baseY + (f / (float)floors) * h;
                stoneMb.AddBox(Src(x, fy, z), Sz(w + 6f, 14f, d + 6f), cMid);
            }
            // Inner recessed core column + translucent teal glass curtain walls
            stoneMb.AddBox(Src(x, ym, z), Sz(w * 0.45f, h * 0.94f, d * 0.45f), cDark);
            glassMb.AddBox(Src(x, ym, z), Sz(w * 0.88f, h * 0.96f, d * 0.88f), glassCol);
        }

        static void AddSteppedTealDome(Mb stoneMb, Mb mossMb, Mb glassMb, float cx, float baseY, float cz, float r, Color cDark, Color cLight, Color mossCol, Color glassCol)
        {
            // Circular stone observatory drum
            int segs = 16;
            float drumH = 56f;
            float sl = (2f * Mathf.PI * r / segs) * 1.08f;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                stoneMb.AddBoxRot(Src(cx + Mathf.Cos(a) * r, baseY + drumH * 0.5f, cz + Mathf.Sin(a) * r),
                    Sz(24f, drumH, sl), Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), i % 2 == 0 ? cDark : cLight);
            }
            mossMb.AddBox(Src(cx, baseY + drumH + 4f, cz), Sz(r * 1.6f, 12f, r * 1.6f), mossCol);
            // 12-layer hollow stepped translucent teal glass dome!
            int layers = 12;
            float domeH = r * 0.86f;
            float lh = domeH / layers;
            for (int l = 0; l < layers; l++)
            {
                float phi = ((l + 0.5f) / layers) * (Mathf.PI * 0.47f);
                float rl = Mathf.Cos(phi) * r;
                float yl = baseY + drumH + Mathf.Sin(phi) * domeH;
                int ls = Math.Max(8, Mathf.RoundToInt((rl / r) * 24f));
                float lsl = (2f * Mathf.PI * rl / ls) * 1.04f;
                for (int s = 0; s < ls; s++)
                {
                    float a = (s / (float)ls) * Mathf.PI * 2f;
                    glassMb.AddBoxRot(Src(cx + Mathf.Cos(a) * rl, yl, cz + Mathf.Sin(a) * rl),
                        Sz(12f, lh * 0.95f, lsl), Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), glassCol);
                }
            }
        }

        static void AddSkybridge(Mb stoneMb, Mb mossMb, Mb glassMb, float x, float y, float z, float len, float diam, float yawDeg, Color cMid, Color mossCol, Color glassCol)
        {
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 c = Src(x, y, z);
            glassMb.AddBoxRot(c, Sz(len, diam * 0.86f, diam * 0.86f), rot, glassCol);
            for (int r = -3; r <= 3; r++)
                stoneMb.AddBoxRot(c + rot * Sz(r * (len / 7f), 0f, 0f), Sz(12f, diam * 1.08f, diam * 1.08f), rot, cMid);
            mossMb.AddBoxRot(c + rot * Sz(0f, diam * 0.54f, 0f), Sz(len * 0.72f, 10f, diam * 0.65f), rot, mossCol);
        }

        public void Tick(float dt)
        {
            if (root == null) return;
            elapsed += Mathf.Clamp(dt, 0f, 0.1f);
            if (beacons != null)
            {
                float s = 0.85f + 0.25f * Mathf.Sin(elapsed * 2.4f);
                beacons.localScale = new Vector3(1f, s, 1f);
            }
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
            readonly List<Vector3> verts = new List<Vector3>(32768);
            readonly List<Vector3> norms = new List<Vector3>(32768);
            readonly List<Color> cols = new List<Color>(32768);
            readonly List<int> tris = new List<int>(49152);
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
