using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    /// <summary>
    /// The Foundry (sectorId: "foundry") centerpiece megastructure:
    /// "Orbital Smelter" — ~3,900m tall x ~1,400m wide split vertical industrial
    /// furnace tower with molten plasma core slit matching 04-foundry-the-foundry.jpg.
    /// </summary>
    public sealed class NativeMegastructureOrbitalSmelter : IDisposable
    {
        public const string SectorId = "foundry";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 0f, 0f);
        public static readonly Vector3 UnityOrigin = new Vector3(0f, 0f, 0f);

        const float S = 1.48f;

        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        GameObject root;
        Transform plasmaCore;
        Transform astGroup;
        float elapsed;

        static Vector3 Src(float x, float y, float z) { return new Vector3(x * S, y * S, -z * S); }
        static Vector3 Sz(float x, float y, float z) { return new Vector3(x * S, y * S, z * S); }

        public NativeMegastructureOrbitalSmelter(Transform parent)
        {
            try { Build(parent); }
            catch { Dispose(); throw; }
        }

        void Build(Transform parent)
        {
            root = new GameObject("Megastructure_OrbitalSmelter");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = UnityOrigin;

            Material ironMat = MakeLit("Smelter_Iron", 0.48f, 0.56f);
            Material copperMat = MakeLit("Smelter_Copper", 0.62f, 0.36f);
            Material whiteCoreMat = MakeGlow("Smelter_WhiteHotCore", Hex("#fff5d4"));
            Material magmaGlowMat = MakeGlow("Smelter_MagmaGlow", Hex("#ff6a18"));
            Material winGlowMat = MakeGlow("Smelter_Windows", Hex("#ffcb66"));
            Material slagGlassMat = MakeGlass("Smelter_SlagVatGlass", new Color(0.96f, 0.52f, 0.14f, 0.44f));

            var ironMb = new Mb();
            var copMb = new Mb();
            var whiteMb = new Mb();
            var magmaMb = new Mb();
            var winMb = new Mb();
            var glassMb = new Mb();

            Color ironDark = Hex("#2d2724");
            Color ironMid = Hex("#423934");
            Color ironLight = Hex("#5c4f48");
            Color copDark = Hex("#734226");
            Color copMid = Hex("#995830");
            Color copBright = Hex("#bd7240");
            Color magmaOrange = Hex("#ff6e1a");
            Color magmaYellow = Hex("#ffbf4a");

            // ================================================================
            // 1. TWIN SPLIT INDUSTRIAL FURNACE HALVES (Gap = 86*S = 127m plasma slit!)
            // ================================================================
            for (int side = -1; side <= 1; side += 2)
            {
                // A. Twin massive tapered smokestack chimneys at the crown (y = 950..1310)
                for (int t = 0; t < 5; t++)
                {
                    float r = Mathf.Lerp(95f, 62f, t / 4f);
                    float y = 980f + t * 68f;
                    ironMb.AddBox(Src(side * 165f, y, 0f), Sz(r * 1.9f, 66f, r * 1.9f), t % 2 == 0 ? ironDark : ironMid);
                    copMb.AddBox(Src(side * 165f, y + 26f, 0f), Sz(r * 2.08f, 12f, r * 2.08f), copDark);
                }
                // Glowing ember chimney rim
                magmaMb.AddBox(Src(side * 165f, 1300f, 0f), Sz(96f, 16f, 96f), magmaOrange);

                // B. Heavy armored octagonal upper crown collar (y = 700..950)
                ironMb.AddBox(Src(side * 185f, 825f, 0f), Sz(265f, 240f, 440f), ironDark);
                ironMb.AddBox(Src(side * 195f, 825f, 0f), Sz(290f, 180f, 340f), ironMid);
                copMb.AddBox(Src(side * 185f, 932f, 0f), Sz(295f, 26f, 465f), copMid);
                copMb.AddBox(Src(side * 185f, 718f, 0f), Sz(295f, 24f, 465f), copDark);
                // Vertical industrial cooling vents on crown
                for (int v = -2; v <= 2; v++)
                    ironMb.AddBox(Src(side * 330f, 825f, v * 72f), Sz(24f, 195f, 26f), ironLight);

                // C. EIGHT MASSIVE STACKED COPPER RADIATOR FIN COLLARS (y = 260..690)
                ironMb.AddBox(Src(side * 175f, 475f, 0f), Sz(240f, 430f, 410f), ironDark);
                for (int f = 0; f < 8; f++)
                {
                    float fy = 290f + f * 52f;
                    float flare = 1.0f + Mathf.Sin((f / 7f) * Mathf.PI) * 0.22f;
                    copMb.AddBox(Src(side * 225f, fy, 0f), Sz(340f * flare, 22f, 540f * flare), f % 2 == 0 ? copBright : copMid);
                    ironMb.AddBox(Src(side * 205f, fy + 24f, 0f), Sz(280f * flare, 22f, 460f * flare), ironDark);
                }

                // D. MID-TOWER ARMORED REFINERY SHAFT WITH WARM WINDOWS (y = -130..260)
                ironMb.AddBox(Src(side * 175f, 65f, 0f), Sz(235f, 390f, 395f), ironMid);
                for (int r = -2; r <= 2; r++)
                {
                    ironMb.AddBox(Src(side * 298f, 65f, r * 74f), Sz(26f, 380f, 24f), ironDark);
                    for (int wy = 0; wy < 5; wy++)
                    {
                        float yw = -65f + wy * 62f;
                        winMb.AddBox(Src(side * 175f + side * 62f, yw, -202f), Sz(56f, 12f, 8f), magmaYellow);
                        winMb.AddBox(Src(side * 175f + side * 62f, yw,  202f), Sz(56f, 12f, 8f), magmaYellow);
                    }
                }

                // E. TWO STACKED TIERS OF MASSIVE TRANSLUCENT MOLTEN SLAG VAT WINDOWS (y = -660..-130)
                for (int tier = 0; tier < 2; tier++)
                {
                    float ty = -265f - tier * 255f;
                    // Heavy iron frame deck above & below each molten vat tier
                    ironMb.AddBox(Src(side * 205f, ty + 118f, 0f), Sz(310f, 28f, 515f), ironDark);
                    ironMb.AddBox(Src(side * 205f, ty - 118f, 0f), Sz(310f, 28f, 515f), ironDark);
                    copMb.AddBox(Src(side * 205f, ty + 102f, 0f), Sz(320f, 10f, 525f), copBright);

                    // Glowing molten ore crucible bubbling INSIDE the translucent vat!
                    magmaMb.AddBox(Src(side * 200f, ty - 18f, 0f), Sz(210f, 145f, 380f), magmaOrange);
                    whiteMb.AddBox(Src(side * 195f, ty - 42f, 0f), Sz(160f, 65f, 320f), magmaYellow);

                    // Translucent orange-amber vat glass wrapping all outer sides!
                    glassMb.AddBox(Src(side * 210f, ty, 0f), Sz(288f, 206f, 488f), new Color(0.96f, 0.54f, 0.14f, 1f));

                    // Heavy vertical dark-iron mullion ribs framing the vat windows
                    for (int m = -2; m <= 2; m++)
                    {
                        ironMb.AddBox(Src(side * 356f, ty, m * 112f), Sz(22f, 224f, 24f), ironDark);
                        ironMb.AddBox(Src(side * (95f + (m + 2) * 60f), ty, -246f), Sz(22f, 224f, 22f), ironDark);
                        ironMb.AddBox(Src(side * (95f + (m + 2) * 60f), ty,  246f), Sz(22f, 224f, 22f), ironDark);
                    }
                }

                // F. LOWER ARMORED REFINERY DECK & SPLIT TAPERED KEEL (y = -1320..-660)
                ironMb.AddBox(Src(side * 185f, -740f, 0f), Sz(260f, 145f, 445f), ironMid);
                copMb.AddBox(Src(side * 185f, -668f, 0f), Sz(280f, 18f, 465f), copMid);
                for (int wx = 0; wx < 4; wx++)
                {
                    winMb.AddBox(Src(side * (105f + wx * 48f), -735f, -226f), Sz(26f, 10f, 8f), magmaYellow);
                    winMb.AddBox(Src(side * (105f + wx * 48f), -760f, -226f), Sz(26f, 10f, 8f), magmaYellow);
                }
                // 6-step tapered split keel spire
                for (int k = 0; k < 6; k++)
                {
                    float frac = k / 5f;
                    float ky = -845f - k * 82f;
                    float kw = Mathf.Lerp(225f, 42f, frac);
                    float kd = Mathf.Lerp(380f, 75f, frac);
                    ironMb.AddBox(Src(side * (62f + kw * 0.5f), ky, 0f), Sz(kw, 80f, kd), k % 2 == 0 ? ironDark : ironMid);
                    if (k % 2 == 0) copMb.AddBox(Src(side * (62f + kw * 0.5f), ky, 0f), Sz(kw + 16f, 16f, kd + 16f), copDark);
                }
            }

            // Crown top bridge arch joining the two halves above the plasma slit
            copMb.AddBox(Src(0f, 920f, 0f), Sz(140f, 52f, 260f), copMid);
            ironMb.AddBox(Src(0f, 945f, 0f), Sz(120f, 28f, 220f), ironDark);

            // ================================================================
            // 2. BLINDING 3,100m VERTICAL MOLTEN PLASMA CORE SLIT (x = 0)
            // ================================================================
            var coreObj = new GameObject("Smelter_PlasmaCore");
            coreObj.transform.SetParent(root.transform, false);
            plasmaCore = coreObj.transform;
            whiteMb.AddBox(Src(0f, -120f, 0f), Sz(52f, 2060f, 360f), Hex("#fff6d9"));
            magmaMb.AddBox(Src(0f, -120f, 0f), Sz(92f, 2090f, 320f), magmaOrange);
            // Dripping molten sparks along the slit walls
            for (int d = -12; d <= 12; d++)
            {
                float dy = d * 78f - 80f;
                magmaMb.AddBox(Src((d % 2 == 0 ? 1f : -1f) * 56f, dy, -195f), Sz(16f, 24f, 16f), magmaYellow);
                magmaMb.AddBox(Src((d % 2 == 0 ? -1f : 1f) * 56f, dy + 30f, 195f), Sz(16f, 24f, 16f), magmaYellow);
            }
            Spawn(plasmaCore, "Smelter_WhiteCoreMesh", whiteMb, whiteCoreMat);

            // ================================================================
            // 3. ORBITING MAGMA-VEINED VOXEL ORE ASTEROIDS (Matching 04-foundry!)
            // ================================================================
            var astObj = new GameObject("Smelter_OreAsteroids");
            astObj.transform.SetParent(root.transform, false);
            astGroup = astObj.transform;
            var astRockMb = new Mb();
            var astLavaMb = new Mb();
            AddMagmaAsteroid(astRockMb, astLavaMb, -560f, -640f, -260f, 102f, ironDark, ironMid, magmaOrange, 91);
            AddMagmaAsteroid(astRockMb, astLavaMb, -740f, -440f, -180f,  64f, ironDark, ironMid, magmaOrange, 92);
            AddMagmaAsteroid(astRockMb, astLavaMb,  620f, -540f, -240f,  96f, ironDark, ironMid, magmaOrange, 93);
            AddMagmaAsteroid(astRockMb, astLavaMb,  480f, -790f, -160f,  52f, ironDark, ironMid, magmaOrange, 94);
            AddMagmaAsteroid(astRockMb, astLavaMb,  440f, -180f,  240f,  46f, ironDark, ironMid, magmaOrange, 95);
            Spawn(astGroup, "Smelter_AstRock", astRockMb, ironMat);
            Spawn(astGroup, "Smelter_AstLava", astLavaMb, magmaGlowMat);

            Spawn(root.transform, "Smelter_IronHull", ironMb, ironMat);
            Spawn(root.transform, "Smelter_CopperFins", copMb, copperMat);
            Spawn(root.transform, "Smelter_MagmaCore", magmaMb, magmaGlowMat);
            Spawn(root.transform, "Smelter_Windows", winMb, winGlowMat);
            Spawn(root.transform, "Smelter_SlagVatGlass", glassMb, slagGlassMat);
        }

        static void AddMagmaAsteroid(Mb rockMb, Mb lavaMb, float x, float y, float z, float r, Color a, Color b, Color lavaCol, int seed)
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
                if (h == 3 || h == 11)
                    lavaMb.AddBox(vp, new Vector3(vox * 1.04f, vox * 1.04f, vox * 1.04f), lavaCol);
                else
                    rockMb.AddBox(vp, new Vector3(vox * 1.02f, vox * 1.02f, vox * 1.02f), ((ix + iy + iz) & 1) == 0 ? a : b);
            }
        }

        public void Tick(float dt)
        {
            if (root == null) return;
            elapsed += Mathf.Clamp(dt, 0f, 0.1f);
            if (plasmaCore != null)
            {
                float pulse = 0.94f + 0.08f * Mathf.Sin(elapsed * 4.5f);
                plasmaCore.localScale = new Vector3(pulse, 1f, 1f);
            }
            if (astGroup != null) astGroup.localRotation = Quaternion.Euler(0f, elapsed * 0.3f, 0f);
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
