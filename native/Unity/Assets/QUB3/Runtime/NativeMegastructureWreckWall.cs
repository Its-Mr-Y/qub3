using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    /// <summary>
    /// The Drift (sectorId: "drift") centerpiece megastructure:
    /// "Wreck Wall" — ~3,450m wide x ~1,450m tall twin welded capital-ship scavenger
    /// fortress flanking a 640m fly-through canyon matching 03-drift-the-drift.jpg.
    /// </summary>
    public sealed class NativeMegastructureWreckWall : IDisposable
    {
        public const string SectorId = "drift";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 0f, 0f);
        public static readonly Vector3 UnityOrigin = new Vector3(0f, 0f, 0f);

        const float S = 1.48f;

        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        GameObject root;
        Transform beacons;
        Transform astGroup;
        float elapsed;

        static Vector3 Src(float x, float y, float z) { return new Vector3(x * S, y * S, -z * S); }
        static Vector3 Sz(float x, float y, float z) { return new Vector3(x * S, y * S, z * S); }

        public NativeMegastructureWreckWall(Transform parent)
        {
            try { Build(parent); }
            catch { Dispose(); throw; }
        }

        void Build(Transform parent)
        {
            root = new GameObject("Megastructure_WreckWall");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = UnityOrigin;

            Material hullMat = MakeLit("Wreck_Steel", 0.42f, 0.68f);
            Material rustMat = MakeLit("Wreck_Rust", 0.22f, 0.84f);
            Material winGlowMat = MakeGlow("Wreck_WarmWindows", Hex("#ffd678"));
            Material beaconGlowMat = MakeGlow("Wreck_RedBeacons", Hex("#ff3b30"));
            Material amberGlassMat = MakeGlass("Wreck_AmberGlass", new Color(0.95f, 0.56f, 0.16f, 0.40f));
            Material yellowGlassMat = MakeGlass("Wreck_YellowGlass", new Color(0.95f, 0.84f, 0.28f, 0.38f));
            Material cyanGlassMat = MakeGlass("Wreck_CyanGlass", new Color(0.36f, 0.88f, 0.90f, 0.38f));

            var hullMb = new Mb();
            var rustMb = new Mb();
            var winMb = new Mb();
            var bcnMb = new Mb();
            var ambMb = new Mb();
            var yelMb = new Mb();
            var cyaMb = new Mb();

            Color steelDark = Hex("#363b42");
            Color steelMid = Hex("#4d535c");
            Color steelLight = Hex("#686f7a");
            Color rustDark = Hex("#6b3322");
            Color rustBright = Hex("#8f472d");
            Color rustOchre = Hex("#7a4a2b");
            Color winWarm = Hex("#ffd87d");

            // ================================================================
            // 1. TWIN WELDED CAPITAL-SHIP HULKS FLANKING 640m FLY-THROUGH CANYON
            // ================================================================
            for (int side = -1; side <= 1; side += 2)
            {
                // Main stepped armored hull spine (x = +-360 to +-1160)
                hullMb.AddBox(Src(side * 760f, -20f, 0f), Sz(740f, 430f, 310f), steelDark);
                hullMb.AddBox(Src(side * 960f, 20f, 0f), Sz(360f, 510f, 340f), steelMid);
                hullMb.AddBox(Src(side * 620f, -150f, 0f), Sz(460f, 180f, 280f), steelDark);

                // Heavy vertical rusted capital-ship armor ribs + recessed steel plates
                for (int r = 0; r < 11; r++)
                {
                    float rx = side * (410f + r * 68f);
                    rustMb.AddBox(Src(rx, -10f, 0f), Sz(22f, 455f, 336f), r % 2 == 0 ? rustDark : rustBright);
                    hullMb.AddBox(Src(rx + side * 34f, -10f, 0f), Sz(14f, 430f, 322f), steelLight);
                }

                // Multi-level external steel catwalks & open vertical lattice scaffolding towers!
                for (int level = 0; level < 3; level++)
                {
                    float cy = -180f + level * 145f;
                    hullMb.AddBox(Src(side * 740f, cy, -182f), Sz(620f, 14f, 42f), steelLight);
                    hullMb.AddBox(Src(side * 740f, cy + 16f, -200f), Sz(620f, 6f, 6f), steelMid);
                    // Vertical lattice scaffolding supports along the front face
                    for (int p = 0; p < 5; p++)
                    {
                        float px = side * (460f + p * 145f);
                        hullMb.AddBox(Src(px, cy - 68f, -186f), Sz(12f, 138f, 12f), steelMid);
                        hullMb.AddBoxRot(Src(px + side * 36f, cy - 68f, -186f), Sz(96f, 8f, 8f), Quaternion.Euler(0f, 0f, 42f), steelLight);
                    }
                }

                // Angled broken UPPER capital-ship prow jutting aggressively into the central canyon!
                Quaternion upperRot = Quaternion.Euler(0f, 0f, side * -20f);
                Vector3 uPos = Src(side * 370f, 155f, 0f);
                hullMb.AddBoxRot(uPos, Sz(440f, 165f, 210f), upperRot, steelMid);
                for (int b = -3; b <= 3; b++)
                {
                    Vector3 off = upperRot * Sz(b * 56f, 0f, 0f);
                    rustMb.AddBoxRot(uPos + off, Sz(22f, 178f, 224f), upperRot, b % 2 == 0 ? rustBright : rustDark);
                    // Glowing horizontal deck slit windows along the broken prow!
                    winMb.AddBoxRot(uPos + off + upperRot * Sz(0f, -18f, -108f), Sz(34f, 12f, 6f), upperRot, winWarm);
                    winMb.AddBoxRot(uPos + off + upperRot * Sz(0f, 22f, -108f), Sz(26f, 10f, 6f), upperRot, winWarm);
                }
                // Jagged torn structural steel girders jutting from the broken prow tip!
                for (int g = -2; g <= 2; g++)
                {
                    Vector3 gPos = uPos + upperRot * Sz(-side * (245f + (Math.Abs(g) % 2) * 35f), g * 30f, (g % 2) * 38f);
                    hullMb.AddBoxRot(gPos, Sz(110f, 14f, 14f), upperRot, steelLight);
                }

                // Angled broken LOWER keel wreck jutting into the lower canyon!
                Quaternion lowerRot = Quaternion.Euler(0f, 0f, side * 14f);
                Vector3 lPos = Src(side * 380f, -195f, 0f);
                rustMb.AddBoxRot(lPos, Sz(360f, 130f, 195f), lowerRot, rustDark);
                hullMb.AddBoxRot(lPos, Sz(320f, 96f, 210f), lowerRot, steelDark);
                for (int g = -2; g <= 2; g++)
                {
                    Vector3 gPos = lPos + lowerRot * Sz(-side * 205f, g * 24f, 0f);
                    hullMb.AddBoxRot(gPos, Sz(95f, 12f, 12f), lowerRot, steelLight);
                    winMb.AddBoxRot(lPos + lowerRot * Sz(g * 52f, 12f, -106f), Sz(26f, 10f, 6f), lowerRot, winWarm);
                }

                // Scattered warm lit cabin/corridor windows across the main hulk
                for (int wy = -2; wy <= 2; wy++)
                for (int wx = 0; wx < 5; wx++)
                {
                    if ((wx + wy + 4) % 2 == 0)
                        winMb.AddBox(Src(side * (460f + wx * 125f), wy * 74f, -158f), Sz(28f, 14f, 8f), winWarm);
                }

                // ============================================================
                // 2. STACKED FRAMED TRANSLUCENT SALVAGE GLASS CUBES (Amber / Yellow / Cyan!)
                // ============================================================
                // Outer 2x2 stacked salvage vault wall (matches left & right edges of 03-drift!)
                AddSalvageCube(hullMb, winMb, ambMb, side * 1015f, 145f, -135f, 125f, steelLight, winWarm, new Color(0.95f, 0.56f, 0.16f, 1f));
                AddSalvageCube(hullMb, winMb, ambMb, side * 880f,  145f, -135f, 125f, steelLight, winWarm, new Color(0.95f, 0.56f, 0.16f, 1f));
                AddSalvageCube(hullMb, winMb, cyaMb, side * 1015f,  10f, -135f, 125f, steelLight, winWarm, new Color(0.36f, 0.88f, 0.90f, 1f));
                AddSalvageCube(hullMb, winMb, yelMb, side * 880f,   10f, -135f, 125f, steelLight, winWarm, new Color(0.95f, 0.84f, 0.28f, 1f));
                // Lower front salvage cubes protruding over the canyon catwalk!
                AddSalvageCube(hullMb, winMb, ambMb, side * 625f, -140f, -175f, 118f, steelLight, winWarm, new Color(0.95f, 0.56f, 0.16f, 1f));
                AddSalvageCube(hullMb, winMb, cyaMb, side * 500f, -140f, -175f, 112f, steelLight, winWarm, new Color(0.36f, 0.88f, 0.90f, 1f));
                // Mid-canyon glowing yellow salvage cube nestled under the broken prow!
                AddSalvageCube(hullMb, winMb, yelMb, side * 440f,  -15f, -145f, 108f, steelLight, winWarm, new Color(0.95f, 0.84f, 0.28f, 1f));
                // Lower outer cyan cube
                AddSalvageCube(hullMb, winMb, cyaMb, side * 970f, -145f, -155f, 105f, steelLight, winWarm, new Color(0.36f, 0.88f, 0.90f, 1f));
            }

            // ================================================================
            // 3. THREE TALL LATTICE-TRUSS GANTRY CRANES + PULSING RED BEACONS
            // ================================================================
            AddGantryCrane(hullMb, rustMb, bcnMb, -620f, 220f, 20f, 320f, 290f,  1f, steelLight, rustOchre);
            AddGantryCrane(hullMb, rustMb, bcnMb, -430f, 220f, -40f, 240f, 220f, 1f, steelMid, rustDark);
            AddGantryCrane(hullMb, rustMb, bcnMb,  640f, 235f, 10f, 340f, 310f, -1f, steelLight, rustOchre);

            // ================================================================
            // 4. PERIMETER VOXEL ASTEROIDS (Matching 03-drift-the-drift.jpg!)
            // ================================================================
            var astObj = new GameObject("Wreck_Asteroids");
            astObj.transform.SetParent(root.transform, false);
            astGroup = astObj.transform;
            var astMb = new Mb();
            AddVoxelBoulder(astMb, -1160f, 390f, 120f, 74f, Hex("#5c534c"), Hex("#453e39"), 51);
            AddVoxelBoulder(astMb,  1060f, -410f, -180f, 86f, Hex("#5c534c"), Hex("#453e39"), 52);
            AddVoxelBoulder(astMb,  1240f, -320f, -120f, 52f, Hex("#5c534c"), Hex("#453e39"), 53);
            AddVoxelBoulder(astMb,  -520f, -460f, -140f, 44f, Hex("#5c534c"), Hex("#453e39"), 54);
            Spawn(astGroup, "Wreck_AsteroidsMesh", astMb, rustMat);

            var bcnObj = new GameObject("Wreck_Beacons");
            bcnObj.transform.SetParent(root.transform, false);
            beacons = bcnObj.transform;
            Spawn(beacons, "Wreck_BeaconsMesh", bcnMb, beaconGlowMat);

            Spawn(root.transform, "Wreck_SteelHull", hullMb, hullMat);
            Spawn(root.transform, "Wreck_RustArmor", rustMb, rustMat);
            Spawn(root.transform, "Wreck_Windows", winMb, winGlowMat);
            Spawn(root.transform, "Wreck_AmberGlass", ambMb, amberGlassMat);
            Spawn(root.transform, "Wreck_YellowGlass", yelMb, yellowGlassMat);
            Spawn(root.transform, "Wreck_CyanGlass", cyaMb, cyanGlassMat);
        }

        static void AddSalvageCube(Mb frameMb, Mb glowMb, Mb glassMb, float x, float y, float z, float size, Color frameCol, Color coreCol, Color glassCol)
        {
            float half = size * 0.5f;
            float beam = size * 0.10f;
            // 12-edge dark-steel welded cube frame
            for (int a = -1; a <= 1; a += 2)
            for (int b = -1; b <= 1; b += 2)
            {
                frameMb.AddBox(Src(x, y + a * half, z + b * half), Sz(size + beam, beam, beam), frameCol);
                frameMb.AddBox(Src(x + a * half, y, z + b * half), Sz(beam, size + beam, beam), frameCol);
                frameMb.AddBox(Src(x + a * half, y + b * half, z), Sz(beam, beam, size + beam), frameCol);
            }
            // Internal salvage cargo crate + warm interior light visible inside the glass!
            frameMb.AddBox(Src(x, y - size * 0.16f, z), Sz(size * 0.52f, size * 0.36f, size * 0.52f), Hex("#4a423b"));
            glowMb.AddBox(Src(x, y + size * 0.08f, z), Sz(size * 0.34f, size * 0.24f, size * 0.34f), coreCol);
            // Lit translucent glass cube walls
            glassMb.AddBox(Src(x, y, z), Sz(size * 0.94f, size * 0.94f, size * 0.94f), glassCol);
        }

        static void AddGantryCrane(Mb steelMb, Mb rustMb, Mb bcnMb, float x, float baseY, float z, float mastH, float boomLen, float dir, Color steelCol, Color rustCol)
        {
            // Open lattice tower mast (4 corner legs + diagonal X-braces!)
            float mw = 26f;
            for (int cx = -1; cx <= 1; cx += 2)
            for (int cz = -1; cz <= 1; cz += 2)
                steelMb.AddBox(Src(x + cx * mw * 0.5f, baseY + mastH * 0.5f, z + cz * mw * 0.5f), Sz(6f, mastH, 6f), steelCol);
            int rungs = 7;
            for (int r = 0; r < rungs; r++)
            {
                float ry = baseY + (r + 0.5f) * (mastH / rungs);
                steelMb.AddBox(Src(x, ry, z), Sz(mw + 4f, 5f, mw + 4f), rustCol);
            }
            // Operator cab + horizontal jib boom + counterweight + red beacon!
            float topY = baseY + mastH;
            rustMb.AddBox(Src(x, topY + 12f, z), Sz(44f, 34f, 38f), rustCol);
            steelMb.AddBox(Src(x + dir * (boomLen * 0.32f), topY + 28f, z), Sz(boomLen, 16f, 18f), steelCol);
            rustMb.AddBox(Src(x - dir * (boomLen * 0.22f), topY + 24f, z), Sz(52f, 28f, 30f), rustCol);
            // Dangling salvage cable & hook
            steelMb.AddBox(Src(x + dir * (boomLen * 0.65f), topY - 45f, z), Sz(5f, 130f, 5f), steelCol);
            bcnMb.AddBox(Src(x, topY + 46f, z), Sz(14f, 14f, 14f), Hex("#ff3b30"));
            bcnMb.AddBox(Src(x + dir * (boomLen * 0.80f), topY + 38f, z), Sz(12f, 12f, 12f), Hex("#ff3b30"));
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
            if (beacons != null)
            {
                float s = 0.85f + 0.25f * Mathf.Sin(elapsed * 3.2f);
                beacons.localScale = new Vector3(1f, s, 1f);
            }
            if (astGroup != null) astGroup.localRotation = Quaternion.Euler(0f, elapsed * 0.22f, 0f);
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
