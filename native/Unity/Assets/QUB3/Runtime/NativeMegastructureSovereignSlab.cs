using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    /// <summary>
    /// Black Rim (sectorId: "rim") centerpiece megastructure — LARGEST BY FAR:
    /// "Sovereign Slab" — ~5,250m long x ~2,150m tall obliterated Hub-style brutalist
    /// double-deck slab blasted open around a tilted 700m QUB3 prototype cube,
    /// matching 06-rim-black-rim.jpg.
    /// </summary>
    public sealed class NativeMegastructureSovereignSlab : IDisposable
    {
        public const string SectorId = "rim";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 0f, 0f);
        public static readonly Vector3 UnityOrigin = new Vector3(0f, 0f, 0f);

        const float S = 1.46f;

        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        GameObject root;
        Transform protoCube;
        Transform debrisRing;
        float elapsed;

        static Vector3 Src(float x, float y, float z) { return new Vector3(x * S, y * S, -z * S); }
        static Vector3 Sz(float x, float y, float z) { return new Vector3(x * S, y * S, z * S); }

        public NativeMegastructureSovereignSlab(Transform parent)
        {
            try { Build(parent); }
            catch { Dispose(); throw; }
        }

        void Build(Transform parent)
        {
            root = new GameObject("Megastructure_SovereignSlab");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = UnityOrigin;

            Material armorMat = MakeLit("Rim_ObsidianArmor", 0.45f, 0.56f);
            Material trussMat = MakeLit("Rim_ExposedSteel", 0.52f, 0.48f);
            Material violetGlowMat = MakeGlow("Rim_VioletEnergy", Hex("#c452ff"));
            Material winGlowMat = MakeGlow("Rim_DeadWindows", Hex("#ffd896"));
            Material magentaGlassMat = MakeGlass("Rim_MagentaGlass", new Color(0.86f, 0.24f, 0.72f, 0.42f));
            Material iceGlassMat = MakeGlass("Rim_IceBlueGlass", new Color(0.38f, 0.78f, 0.96f, 0.40f));

            var armorMb = new Mb();
            var trussMb = new Mb();
            var vioMb = new Mb();
            var winMb = new Mb();
            var magMb = new Mb();
            var iceMb = new Mb();

            Color hullDark = Hex("#252830");
            Color hullMid = Hex("#363b47");
            Color hullLight = Hex("#4d5463");
            Color steelRib = Hex("#5c6373");
            Color vioCol = Hex("#c452ff");
            Color magTint = new Color(0.86f, 0.26f, 0.72f, 1f);
            Color iceTint = new Color(0.40f, 0.80f, 0.96f, 1f);

            // ================================================================
            // 1. TWO COLOSSAL OBLITERATED HUB-STYLE DOUBLE-DECK SLAB HALVES
            // Total length: 3,600 * 1.46 = 5,256 METERS! Central chasm = 1,350m!
            // ================================================================
            for (int side = -1; side <= 1; side += 2)
            {
                // A. Outer intact brutalist double-deck armored wings (x = +-920 to +-1800)
                // Upper deck & lower deck separated by a deep recessed mid-seam trench!
                armorMb.AddBox(Src(side * 1360f,  235f, 0f), Sz(880f, 390f, 1080f), hullDark);
                armorMb.AddBox(Src(side * 1360f, -235f, 0f), Sz(880f, 390f, 1080f), hullDark);
                armorMb.AddBox(Src(side * 1360f,    0f, 0f), Sz(860f,  95f,  980f), hullMid);

                // Heavy Hub-style vertical wrap-around armor ribs + recessed armored bays + violet dorsal trim!
                for (int r = 0; r < 6; r++)
                {
                    float rx = side * (970f + r * 158f);
                    armorMb.AddBox(Src(rx, 0f, 0f), Sz(44f, 895f, 1145f), r % 2 == 0 ? hullMid : hullLight);
                    // Glowing violet energy trim lines running across the dorsal roof ribs
                    if (r < 4)
                        vioMb.AddBox(Src(rx, 452f, 0f), Sz(14f, 10f, 1120f), vioCol);
                    // Faint horizontal recessed slit windows along the intact hull sides
                    if (r < 5)
                    {
                        for (int row = -2; row <= 2; row++)
                        {
                            if (row == 0) continue;
                            winMb.AddBox(Src(rx + side * 78f, row * 125f, -544f), Sz(86f, 10f, 8f), Hex("#f0c888"));
                            winMb.AddBox(Src(rx + side * 78f, row * 125f,  544f), Sz(86f, 10f, 8f), Hex("#f0c888"));
                        }
                    }
                }

                // B. BLASTED-OPEN INTERIOR CROSS-SECTION ZONE (x = +-460 to +-920)
                // Exposed 4-level skeletal interior steel deck grids & vertical girders!
                for (int level = 0; level < 4; level++)
                {
                    float ly = -395f + level * 262f;
                    trussMb.AddBox(Src(side * 690f, ly, 0f), Sz(460f, 26f, 1020f), hullMid);
                    // Exposed steel I-beam floor grid protruding raggedly into the chasm!
                    for (int iz = -3; iz <= 3; iz++)
                        trussMb.AddBox(Src(side * 620f, ly, iz * 145f), Sz(540f, 18f, 20f), steelRib);
                }
                // Vertical exposed steel column grid + shattered translucent magenta & ice-blue containment bays!
                for (int ix = 0; ix < 4; ix++)
                for (int iz = -3; iz <= 3; iz++)
                {
                    float cx = side * (500f + ix * 128f);
                    float cz = iz * 150f;
                    trussMb.AddBox(Src(cx, 0f, cz), Sz(20f, 820f, 20f), steelRib);
                    if (ix < 3 && Math.Abs(iz) <= 2)
                    {
                        // Shattered translucent glowing magenta & ice-blue glass panels inside the blasted guts!
                        if ((ix + iz + 10) % 4 == 0)
                            iceMb.AddBox(Src(cx + side * 58f, -180f + (ix % 2) * 320f, cz), Sz(105f, 210f, 125f), iceTint);
                        else
                            magMb.AddBox(Src(cx + side * 58f, -120f + ((ix + iz) % 2) * 260f, cz), Sz(110f, 225f, 130f), magTint);
                    }
                }
                // Torn jagged roof & keel overhangs + broken dangling diagonal trusses!
                armorMb.AddBox(Src(side * 690f,  438f, 0f), Sz(470f, 52f, 1080f), hullDark);
                armorMb.AddBox(Src(side * 690f, -438f, 0f), Sz(470f, 52f, 1080f), hullDark);
                trussMb.AddBoxRot(Src(side * 440f,  150f, -210f), Sz(240f, 22f, 22f), Quaternion.Euler(0f, 0f, side * -34f), steelRib);
                trussMb.AddBoxRot(Src(side * 425f, -165f,  180f), Sz(260f, 22f, 22f), Quaternion.Euler(0f, 0f, side *  28f), steelRib);

                // C. THREE GIANT TORN SWEPT-BACK DORSAL ARMOR FINS PER SIDE (Matching 06-rim!)
                for (int f = 0; f < 3; f++)
                {
                    float fx = side * (620f + f * 125f);
                    float fz = -240f + f * 240f;
                    float fh = 340f - f * 42f;
                    armorMb.AddBoxRot(Src(fx, 560f, fz), Sz(74f, fh, 118f), Quaternion.Euler(0f, 0f, side * 24f), f % 2 == 0 ? hullMid : hullDark);
                    trussMb.AddBoxRot(Src(fx - side * 28f, 570f, fz), Sz(18f, fh * 0.9f, 44f), Quaternion.Euler(0f, 0f, side * 24f), steelRib);
                }
            }

            // ================================================================
            // 2. COLOSSAL 700m TILTED SKELETAL QUB3 PROTOTYPE CUBE IN CHASM!
            // ================================================================
            var cubeObj = new GameObject("Rim_PrototypeCube");
            cubeObj.transform.SetParent(root.transform, false);
            cubeObj.transform.localRotation = Quaternion.Euler(28f, 34f, 18f);
            protoCube = cubeObj.transform;
            var cubeMb = new Mb();
            var cubeCoreMb = new Mb();

            float cs = 460f; // 460 * 1.46 = 672m edge length!
            float half = cs * 0.5f;
            float beam = 36f;
            // 12 heavy trussed skeletal edges of the prototype QUB3 cube
            for (int a = -1; a <= 1; a += 2)
            for (int b = -1; b <= 1; b += 2)
            {
                cubeMb.AddBox(Src(0f, a * half, b * half), Sz(cs + beam, beam, beam), hullLight);
                cubeMb.AddBox(Src(a * half, 0f, b * half), Sz(beam, cs + beam, beam), hullLight);
                cubeMb.AddBox(Src(a * half, b * half, 0f), Sz(beam, beam, cs + beam), hullLight);
            }
            // Internal broken cross-girders + flickering dead violet-magenta core inside!
            cubeMb.AddBoxRot(Vector3.zero, Sz(cs * 1.25f, 18f, 18f), Quaternion.Euler(0f, 45f, 45f), steelRib);
            cubeMb.AddBoxRot(Vector3.zero, Sz(cs * 1.25f, 18f, 18f), Quaternion.Euler(0f, -45f, 45f), steelRib);
            cubeCoreMb.AddBox(Vector3.zero, Sz(110f, 110f, 110f), vioCol);

            Spawn(protoCube, "Rim_ProtoCubeFrame", cubeMb, trussMat);
            Spawn(protoCube, "Rim_ProtoCubeCore", cubeCoreMb, violetGlowMat);

            // ================================================================
            // 3. FLOATING BLASTED HULL DEBRIS & VIOLET-VEINED VOXEL ASTEROIDS
            // ================================================================
            var debObj = new GameObject("Rim_DebrisField");
            debObj.transform.SetParent(root.transform, false);
            debrisRing = debObj.transform;
            var debRockMb = new Mb();
            var debVioMb = new Mb();

            AddVoidAsteroid(debRockMb, debVioMb, -1420f,  680f, -260f, 145f, hullDark, hullMid, vioCol, 101);
            AddVoidAsteroid(debRockMb, debVioMb,  1360f, -640f, -340f, 155f, hullDark, hullMid, vioCol, 102);
            AddVoidAsteroid(debRockMb, debVioMb,  -980f,  790f,  180f,  74f, hullDark, hullMid, vioCol, 103);
            AddVoidAsteroid(debRockMb, debVioMb,  1620f, -490f, -220f,  72f, hullDark, hullMid, vioCol, 104);
            // Blasted floating hull chunks tumbling near the chasm
            debRockMb.AddBoxRot(Src(-190f, -540f, -240f), Sz(130f, 65f, 110f), Quaternion.Euler(22f, 35f, -18f), hullMid);
            debRockMb.AddBoxRot(Src( 260f,  590f, -180f), Sz(145f, 70f, 120f), Quaternion.Euler(-15f, 24f, 30f), hullDark);
            debVioMb.AddBoxRot(Src( 260f,  590f, -180f), Sz(150f, 12f, 124f), Quaternion.Euler(-15f, 24f, 30f), vioCol);

            Spawn(debrisRing, "Rim_DebrisRock", debRockMb, armorMat);
            Spawn(debrisRing, "Rim_DebrisViolet", debVioMb, violetGlowMat);

            Spawn(root.transform, "Rim_SlabArmor", armorMb, armorMat);
            Spawn(root.transform, "Rim_ExposedSteel", trussMb, trussMat);
            Spawn(root.transform, "Rim_VioletTrim", vioMb, violetGlowMat);
            Spawn(root.transform, "Rim_Windows", winMb, winGlowMat);
            Spawn(root.transform, "Rim_MagentaGlass", magMb, magentaGlassMat);
            Spawn(root.transform, "Rim_IceBlueGlass", iceMb, iceGlassMat);
        }

        static void AddVoidAsteroid(Mb rockMb, Mb vioMb, float x, float y, float z, float r, Color a, Color b, Color vioCol, int seed)
        {
            Vector3 c = Src(x, y, z);
            int half = 3;
            float vox = (r * S) / 3.2f;
            for (int ix = -half; ix <= half; ix++)
            for (int iy = -half; iy <= half; iy++)
            for (int iz = -half; iz <= half; iz++)
            {
                float d2 = ix * ix + iy * iy + iz * iz;
                int h = ((ix * 73856093) ^ (iy * 19349663) ^ (iz * 83492791) ^ (seed * 2654435)) & 15;
                if (d2 > 9.0f + (h - 7.5f) * 0.24f || d2 < 3.5f) continue;
                Vector3 vp = c + new Vector3(ix * vox, iy * vox, iz * vox);
                if (h == 4 || h == 12) vioMb.AddBox(vp, new Vector3(vox * 1.04f, vox * 1.04f, vox * 1.04f), vioCol);
                else rockMb.AddBox(vp, new Vector3(vox * 1.02f, vox * 1.02f, vox * 1.02f), ((ix + iy + iz) & 1) == 0 ? a : b);
            }
        }

        public void Tick(float dt)
        {
            if (root == null) return;
            elapsed += Mathf.Clamp(dt, 0f, 0.1f);
            if (protoCube != null) protoCube.localRotation = Quaternion.Euler(28f + elapsed * 1.5f, 34f + elapsed * 2.2f, 18f);
            if (debrisRing != null) debrisRing.localRotation = Quaternion.Euler(0f, elapsed * 0.15f, 0f);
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
