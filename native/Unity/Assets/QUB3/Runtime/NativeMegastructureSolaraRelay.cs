using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    /// <summary>
    /// Solara Belt (sectorId: "haven") centerpiece megastructure:
    /// "Solara Relay" — ~3,150m wingspan x ~2,100m tall ultra-detail voxel butterfly
    /// solar-sail station matching 01-haven-solara-belt.jpg.
    /// </summary>
    public sealed class NativeMegastructureSolaraRelay : IDisposable
    {
        public const string SectorId = "haven";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 0f, 0f);
        public static readonly Vector3 UnityOrigin = new Vector3(0f, 0f, 0f);

        const float S = 1.48f;

        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        GameObject root;
        Transform coreSpinner;
        Transform astGroup;
        float elapsed;

        static Vector3 Src(float x, float y, float z) { return new Vector3(x * S, y * S, -z * S); }
        static Vector3 Sz(float x, float y, float z) { return new Vector3(x * S, y * S, z * S); }

        public NativeMegastructureSolaraRelay(Transform parent)
        {
            try { Build(parent); }
            catch { Dispose(); throw; }
        }

        void Build(Transform parent)
        {
            root = new GameObject("Megastructure_SolaraRelay");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = UnityOrigin;

            Material hullMat = MakeLit("Solara_Hull", 0.14f, 0.56f);
            Material darkMat = MakeLit("Solara_DarkMetal", 0.35f, 0.52f);
            Material goldMat = MakeLit("Solara_GoldFrame", 0.65f, 0.28f);
            Material winGlowMat = MakeGlow("Solara_Windows", Hex("#ffe194"));
            Material coreCyanMat = MakeGlow("Solara_CoreCyan", Hex("#62f6ff"));
            Material coreGoldMat = MakeGlow("Solara_CoreGold", Hex("#ffd05c"));
            Material sailGlassMat = MakeGlass("Solara_AmberSails", new Color(0.95f, 0.72f, 0.24f, 0.48f), 0f);

            var hullMb = new Mb();
            var darkMb = new Mb();
            var goldMb = new Mb();
            var winMb = new Mb();
            var sailMb = new Mb();
            var cyanMb = new Mb();
            var coreGoldMb = new Mb();

            Color whiteHull = Hex("#c2c9d4");
            Color lightHull = Hex("#a5b0bf");
            Color midHull = Hex("#8491a3");
            Color slateDark = Hex("#3f4857");
            Color slateDeep = Hex("#2a313d");
            Color goldMain = Hex("#c4963c");
            Color goldBright = Hex("#deb354");
            Color goldDark = Hex("#8f6924");
            Color winWarm = Hex("#ffe08c");
            Color sailCol = new Color(0.96f, 0.76f, 0.26f, 1f);

            // ================================================================
            // 1. CENTRAL ARMORED OCTAGONAL/CIRCULAR CRADLE RING (r = 250*S)
            // ================================================================
            int ringSegs = 32;
            float ringR = 248f;
            float ringSegLen = (2f * Mathf.PI * ringR / ringSegs) * 1.12f;
            for (int i = 0; i < ringSegs; i++)
            {
                float a = (i / (float)ringSegs) * Mathf.PI * 2f;
                float cx = Mathf.Cos(a) * ringR;
                float cy = Mathf.Sin(a) * ringR;
                Quaternion rot = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
                // Stepped white outer armor + dark recessed inner teeth + gold trim edge
                hullMb.AddBoxRot(Src(cx, cy, 0f), Sz(52f, ringSegLen, 98f), rot, i % 2 == 0 ? whiteHull : lightHull);
                darkMb.AddBoxRot(Src(Mathf.Cos(a) * (ringR - 30f), Mathf.Sin(a) * (ringR - 30f), 0f), Sz(22f, ringSegLen * 0.72f, 84f), rot, slateDark);
                goldMb.AddBoxRot(Src(Mathf.Cos(a) * (ringR + 26f), Mathf.Sin(a) * (ringR + 26f), 0f), Sz(14f, ringSegLen * 0.84f, 64f), rot, i % 2 == 0 ? goldBright : goldMain);
                if (i % 4 == 0)
                    winMb.AddBoxRot(Src(Mathf.Cos(a) * (ringR + 6f), Mathf.Sin(a) * (ringR + 6f), 50f), Sz(14f, 18f, 6f), rot, winWarm);
            }

            // ================================================================
            // 2. DORSAL & VENTRAL COMMAND SPIRES (y = +-260 to +-710 * S = 2,100m!)
            // ================================================================
            for (int sign = -1; sign <= 1; sign += 2)
            {
                // 8 stepped tapering armor sections per spire
                for (int t = 0; t < 8; t++)
                {
                    float frac = t / 7f;
                    float y = sign * (278f + t * 52f);
                    float w = Mathf.Lerp(152f, 44f, frac);
                    float d = Mathf.Lerp(122f, 40f, frac);
                    hullMb.AddBox(Src(0f, y, 0f), Sz(w, 50f, d), t % 2 == 0 ? whiteHull : lightHull);
                    // Dark side armor ribs & recessed mechanical channels
                    darkMb.AddBox(Src(0f, y, 0f), Sz(w + 14f, 22f, d * 0.56f), slateDark);
                    darkMb.AddBox(Src(0f, y, 0f), Sz(w * 0.52f, 48f, d + 12f), slateDeep);
                    // Gold collar bands
                    if (t == 1 || t == 4 || t == 6)
                        goldMb.AddBox(Src(0f, y, 0f), Sz(w + 18f, 9f, d + 16f), goldBright);
                    // Rows of tiny warm lit command windows on front & back faces
                    for (int wx = -1; wx <= 1; wx++)
                    {
                        float xOff = wx * (w * 0.24f);
                        winMb.AddBox(Src(xOff, y + sign * 8f, d * 0.51f), Sz(9f, 7f, 4f), winWarm);
                        winMb.AddBox(Src(xOff, y - sign * 10f, d * 0.51f), Sz(9f, 7f, 4f), winWarm);
                        winMb.AddBox(Src(xOff, y + sign * 8f, -d * 0.51f), Sz(9f, 7f, 4f), winWarm);
                    }
                }
                // Dual communication antenna masts at spire tips
                hullMb.AddBox(Src(-12f, sign * 705f, 0f), Sz(10f, 82f, 10f), lightHull);
                hullMb.AddBox(Src(14f, sign * 688f, 6f), Sz(7f, 54f, 7f), midHull);
                goldMb.AddBox(Src(-12f, sign * 748f, 0f), Sz(14f, 12f, 14f), goldBright);
            }

            // ================================================================
            // 3. TWIN HORIZONTAL X-TRUSS BOOMS (x = +-260 to +-1,020 * S = 3,020m!)
            // ================================================================
            for (int side = -1; side <= 1; side += 2)
            {
                // Armored docking hub collar joining cradle ring to boom
                hullMb.AddBox(Src(side * 282f, 0f, 0f), Sz(76f, 146f, 126f), whiteHull);
                goldMb.AddBox(Src(side * 282f, 0f, 0f), Sz(82f, 96f, 134f), goldMain);

                // Top & bottom continuous white armored rails + gold trim rails
                float boomMidX = side * 645f;
                float boomLen = 700f;
                for (int ry = -1; ry <= 1; ry += 2)
                {
                    hullMb.AddBox(Src(boomMidX, ry * 72f, 0f), Sz(boomLen, 32f, 102f), whiteHull);
                    goldMb.AddBox(Src(boomMidX, ry * 54f, 0f), Sz(boomLen, 12f, 110f), goldBright);
                    darkMb.AddBox(Src(boomMidX, ry * 42f, 0f), Sz(boomLen - 16f, 14f, 74f), slateDark);
                }
                // Central recessed spine machinery inside the open X-truss
                darkMb.AddBox(Src(boomMidX, 0f, 0f), Sz(boomLen - 20f, 34f, 48f), slateDeep);

                // 7 open golden X-brace truss bays per boom!
                int bays = 7;
                float bayW = boomLen / bays;
                for (int b = 0; b < bays; b++)
                {
                    float bx = side * (300f + (b + 0.5f) * bayW);
                    float postX = side * (300f + b * bayW);
                    // Vertical divider bulkhead posts
                    hullMb.AddBox(Src(postX, 0f, 0f), Sz(18f, 136f, 108f), lightHull);
                    goldMb.AddBox(Src(postX, 0f, 0f), Sz(10f, 142f, 114f), goldMain);
                    // Crossed golden diagonal X-truss beams on both front & back faces!
                    for (int fz = -1; fz <= 1; fz += 2)
                    {
                        goldMb.AddBoxRot(Src(bx, 0f, fz * 48f), Sz(118f, 11f, 10f), Quaternion.Euler(0f, 0f, 40f), goldBright);
                        goldMb.AddBoxRot(Src(bx, 0f, fz * 48f), Sz(118f, 11f, 10f), Quaternion.Euler(0f, 0f, -40f), goldMain);
                    }
                    // Warm lit interior bay strip
                    winMb.AddBox(Src(bx, 0f, 0f), Sz(bayW * 0.55f, 10f, 52f), winWarm);
                }

                // End-cap housing + forward sensor needle
                hullMb.AddBox(Src(side * 1005f, 0f, 0f), Sz(42f, 162f, 112f), whiteHull);
                goldMb.AddBox(Src(side * 1028f, 0f, 0f), Sz(16f, 112f, 84f), goldBright);
                darkMb.AddBox(Src(side * 1068f, 0f, 0f), Sz(72f, 22f, 22f), slateDark);
                hullMb.AddBox(Src(side * 1118f, 0f, 0f), Sz(44f, 10f, 10f), whiteHull);
            }

            // ================================================================
            // 4. FOUR GIANT PLEATED TRANSLUCENT AMBER-GOLD SOLAR SAIL WINGS
            // 6 overlapping stepped fan blades per quadrant with crisp voxel grid ribs!
            // ================================================================
            int bladesPerQuad = 6;
            for (int side = -1; side <= 1; side += 2)
            for (int vert = -1; vert <= 1; vert += 2)
            {
                for (int b = 0; b < bladesPerQuad; b++)
                {
                    float frac = b / (float)(bladesPerQuad - 1);
                    // Fan angle sweeps from 12 deg (near boom) up to 74 deg (near vertical spire)
                    float angleDeg = Mathf.Lerp(12f, 74f, frac);
                    float rad = angleDeg * Mathf.Deg2Rad;
                    float bladeLen = Mathf.Lerp(780f, 620f, Mathf.Abs(frac - 0.42f) * 1.15f);
                    float zOff = (b - 2.5f) * 14f; // Pleated depth stagger!
                    float startR = 235f;

                    // Stepped voxel outer gold spine + inner gold rib + grid of lit translucent amber panels
                    int steps = 11;
                    float stepLen = bladeLen / steps;
                    for (int st = 0; st < steps; st++)
                    {
                        float rDist = startR + (st + 0.5f) * stepLen;
                        float cx = side * Mathf.Cos(rad) * rDist;
                        float cy = vert * Mathf.Sin(rad) * rDist;
                        float bladeW = Mathf.Lerp(46f, 118f, (st + 0.5f) / steps);
                        Quaternion rot = Quaternion.Euler(0f, 0f, side * vert * angleDeg);

                        // Translucent amber-gold glass sail panel
                        sailMb.AddBoxRot(Src(cx, cy, zOff), Sz(stepLen * 0.92f, bladeW, 8f), rot, sailCol);
                        // Gold lattice grid ribs along the blade edges & cross-bars
                        goldMb.AddBoxRot(Src(cx, cy, zOff) + rot * Sz(0f, bladeW * 0.50f, 0f), Sz(stepLen * 1.04f, 11f, 14f), rot, goldBright);
                        goldMb.AddBoxRot(Src(cx, cy, zOff) + rot * Sz(0f, -bladeW * 0.50f, 0f), Sz(stepLen * 1.04f, 9f, 12f), rot, goldMain);
                        if (st % 2 == 0 || st == steps - 1)
                            goldMb.AddBoxRot(Src(cx, cy, zOff) + rot * Sz(stepLen * 0.46f, 0f, 0f), Sz(9f, bladeW + 8f, 14f), rot, st == steps - 1 ? goldBright : goldDark);
                    }
                }
            }

            // ================================================================
            // 5. ROTATING GLOWING CYAN & GOLD VOXEL CUBE CLUSTER CORE
            // ================================================================
            var coreObj = new GameObject("Solara_EnergyCore");
            coreObj.transform.SetParent(root.transform, false);
            coreSpinner = coreObj.transform;

            cyanMb.AddBox(Vector3.zero, Sz(110f, 110f, 110f), Hex("#a8fcff"));
            int[] offs = { -1, 0, 1 };
            foreach (int ix in offs)
            foreach (int iy in offs)
            foreach (int iz in offs)
            {
                int m = Math.Abs(ix) + Math.Abs(iy) + Math.Abs(iz);
                if (m == 0) continue;
                Vector3 cp = Src(ix * 62f, iy * 62f, iz * 62f);
                if (m == 1)
                    coreGoldMb.AddBox(cp, Sz(62f, 62f, 62f), Hex("#ffd464"));
                else if (m == 2)
                    cyanMb.AddBox(cp, Sz(52f, 52f, 52f), Hex("#58f4ff"));
                else
                    coreGoldMb.AddBox(cp, Sz(34f, 34f, 34f), Hex("#ffbe42"));
            }

            // ================================================================
            // 6. PERIMETER VOXEL ASTEROIDS (Matching 01-haven-solara-belt.jpg framing)
            // ================================================================
            var astObj = new GameObject("Solara_Asteroids");
            astObj.transform.SetParent(root.transform, false);
            astGroup = astObj.transform;
            var astMb = new Mb();
            AddVoxelBoulder(astMb, -940f, -540f, -140f, 92f, Hex("#6e675e"), Hex("#524d46"), 11);
            AddVoxelBoulder(astMb, 980f, 90f, 160f, 88f, Hex("#6e675e"), Hex("#524d46"), 22);
            AddVoxelBoulder(astMb, -1040f, 140f, 180f, 46f, Hex("#6e675e"), Hex("#524d46"), 33);
            AddVoxelBoulder(astMb, 880f, 340f, -180f, 44f, Hex("#6e675e"), Hex("#524d46"), 44);
            Spawn(astGroup, "Solara_AsteroidsMesh", astMb, darkMat);

            Spawn(root.transform, "Solara_WhiteHull", hullMb, hullMat);
            Spawn(root.transform, "Solara_DarkMetal", darkMb, darkMat);
            Spawn(root.transform, "Solara_GoldFrame", goldMb, goldMat);
            Spawn(root.transform, "Solara_Windows", winMb, winGlowMat);
            Spawn(root.transform, "Solara_AmberSails", sailMb, sailGlassMat);
            Spawn(coreSpinner, "Solara_CoreCyan", cyanMb, coreCyanMat);
            Spawn(coreSpinner, "Solara_CoreGold", coreGoldMb, coreGoldMat);
        }

        static void AddVoxelBoulder(Mb mb, float x, float y, float z, float r, Color a, Color b, int seed)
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
                mb.AddBox(c + new Vector3(ix * vox, iy * vox, iz * vox), new Vector3(vox * 1.02f, vox * 1.02f, vox * 1.02f), ((ix + iy + iz) & 1) == 0 ? a : b);
            }
        }

        public void Tick(float dt)
        {
            if (root == null) return;
            elapsed += Mathf.Clamp(dt, 0f, 0.1f);
            if (coreSpinner != null) coreSpinner.localRotation = Quaternion.Euler(elapsed * 8f, elapsed * 14f, elapsed * 5f);
            if (astGroup != null) astGroup.localRotation = Quaternion.Euler(0f, elapsed * 0.25f, 0f);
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
        Material MakeGlass(string n, Color col, float cull)
        {
            var m = new Material(Shader.Find("QUB3/CreatureTransparent") ?? Shader.Find("Unlit/Color")) { name = n };
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            if (m.HasProperty("_Unlit")) m.SetFloat("_Unlit", 0f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", cull);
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
