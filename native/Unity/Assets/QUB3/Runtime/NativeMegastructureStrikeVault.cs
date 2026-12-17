using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    /// <summary>
    /// Strike Arena (sectorId: "strike") centerpiece megastructure:
    /// "Strike Vault" — ~3,000m diameter x ~2,300m tall 4-claw obsidian boss
    /// containment cradle with golden edge strips, curved ice-blue forcefield walls,
    /// stepped violet energy bowl & 4 floating ward pylons matching 10-strike-arena-vault.jpg.
    /// </summary>
    public sealed class NativeMegastructureStrikeVault : IDisposable
    {
        public const string SectorId = "strike";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 0f, 0f);
        public static readonly Vector3 UnityOrigin = new Vector3(0f, 0f, 0f);

        const float S = 1.48f;

        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        GameObject root;
        readonly Transform[] wardPylons = new Transform[4];
        Transform energySwirl;
        float elapsed;

        static Vector3 Src(float x, float y, float z) { return new Vector3(x * S, y * S, -z * S); }
        static Vector3 Sz(float x, float y, float z) { return new Vector3(x * S, y * S, z * S); }

        public NativeMegastructureStrikeVault(Transform parent)
        {
            try { Build(parent); }
            catch { Dispose(); throw; }
        }

        void Build(Transform parent)
        {
            root = new GameObject("Megastructure_StrikeVault");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = UnityOrigin;

            Material obsMat = MakeLit("Strike_Obsidian", 0.44f, 0.50f);
            Material goldGlowMat = MakeGlow("Strike_GoldLight", Hex("#ffc852"));
            Material vioGlowMat = MakeGlow("Strike_VioletPanel", Hex("#c85aff"));
            Material cyanGlowMat = MakeGlow("Strike_CyanPanel", Hex("#52e8ff"));
            Material fieldGlassMat = MakeGlass("Strike_BlueForcefield", new Color(0.42f, 0.78f, 0.98f, 0.34f));
            Material bowlGlassMat = MakeGlass("Strike_VioletBowl", new Color(0.66f, 0.34f, 0.94f, 0.42f));

            var obsMb = new Mb();
            var goldMb = new Mb();
            var vioMb = new Mb();
            var cyanMb = new Mb();
            var fieldMb = new Mb();
            var bowlMb = new Mb();

            Color obsDark = Hex("#22202b");
            Color obsMid = Hex("#343040");
            Color obsLight = Hex("#4a4559");
            Color goldCol = Hex("#ffc852");
            Color vioCol = Hex("#cc5eff");
            Color cyanCol = Hex("#52e8ff");
            Color fieldTint = new Color(0.46f, 0.80f, 0.98f, 1f);
            Color bowlTint = new Color(0.68f, 0.38f, 0.95f, 1f);

            // ================================================================
            // 1. FOUR COLOSSAL 2,200m INWARD-LEANING OBSIDIAN CONTAINMENT CLAWS
            // ================================================================
            for (int c = 0; c < 4; c++)
            {
                float a = (c * 90f + 45f) * Mathf.Deg2Rad;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                Quaternion yRot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                bool isViolet = (c % 2 == 0);
                Mb panelMb = isViolet ? vioMb : cyanMb;
                Color panelCol = isViolet ? vioCol : cyanCol;

                // 20 stepped trapezoidal armored claw segments rising from y = -620 to +860!
                int segs = 20;
                for (int i = 0; i < segs; i++)
                {
                    float t = i / (float)(segs - 1);
                    // Curves slightly outward at lower ring, then leans aggressively inward toward the top!
                    float r = Mathf.Lerp(820f, 520f, t) + Mathf.Sin(t * Mathf.PI) * 145f;
                    float y = Mathf.Lerp(-620f, 860f, t);
                    float w = Mathf.Lerp(175f, 86f, t);
                    float d = Mathf.Lerp(210f, 115f, t);

                    Vector3 p = Src(ca * r, y, sa * r);
                    obsMb.AddBoxRot(p, Sz(d, 82f, w), yRot, i % 2 == 0 ? obsDark : obsMid);
                    // Continuous glowing golden light strip running up the outer & inner spine edges!
                    goldMb.AddBoxRot(Src(ca * (r + d * 0.51f), y, sa * (r + d * 0.51f)), Sz(10f, 84f, 16f), yRot, goldCol);
                    // Rows of tiny warm golden viewing slit windows along both flanks of the claw!
                    for (int wSide = -1; wSide <= 1; wSide += 2)
                    {
                        if (i % 2 == 1)
                            goldMb.AddBoxRot(p + yRot * Sz(0f, 0f, wSide * (w * 0.51f)), Sz(d * 0.58f, 12f, 6f), yRot, goldCol);
                    }
                    // Recessed glowing translucent violet/cyan reactor panels along the upper & lower faces!
                    if (i >= 5 && i <= 16)
                    {
                        panelMb.AddBoxRot(Src(ca * (r + d * 0.44f), y, sa * (r + d * 0.44f)), Sz(22f, 68f, w * 0.48f), yRot, panelCol);
                        panelMb.AddBoxRot(Src(ca * (r - d * 0.44f), y, sa * (r - d * 0.44f)), Sz(22f, 68f, w * 0.44f), yRot, panelCol);
                    }
                }
            }

            // ================================================================
            // 2. TWO CONCENTRIC GOLDEN-RIMMED CONTAINMENT RINGS (Lower & Upper)
            // ================================================================
            BuildContainmentRing(obsMb, goldMb, 940f, -155f, 110f, 68f, 48, obsDark, obsLight, goldCol);
            BuildContainmentRing(obsMb, goldMb, 740f, -155f,  72f, 48f, 40, obsMid, obsLight, goldCol);
            BuildContainmentRing(obsMb, goldMb, 705f,  525f,  64f, 44f, 40, obsDark, obsLight, goldCol);

            // ================================================================
            // 3. CURVED TRANSLUCENT ICE-BLUE FORCEFIELD CURTAIN WALLS (4 arcs!)
            // ================================================================
            int curtainCols = 48;
            float curtainR = 720f;
            float curtainH = 640f;
            float cSegLen = (2f * Mathf.PI * curtainR / curtainCols) * 1.04f;
            for (int i = 0; i < curtainCols; i++)
            {
                float a = (i / (float)curtainCols) * Mathf.PI * 2f;
                // Leave crisp gaps where the 4 obsidian claws pass through
                float mod = Mathf.Repeat(a * Mathf.Rad2Deg + 45f, 90f);
                if (mod < 8f || mod > 82f) continue;
                Quaternion rot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                fieldMb.AddBoxRot(Src(Mathf.Cos(a) * curtainR, 185f, Mathf.Sin(a) * curtainR), Sz(14f, curtainH, cSegLen), rot, fieldTint);
            }

            // ================================================================
            // 4. COLOSSAL STEPPED VIOLET HEMISPHERICAL ENERGY BOWL UNDERSIDE!
            // ================================================================
            int bowlLayers = 16;
            float bowlR = 710f;
            float bowlDepth = 440f;
            float blh = bowlDepth / bowlLayers;
            for (int l = 0; l < bowlLayers; l++)
            {
                float phi = ((l + 0.5f) / bowlLayers) * (Mathf.PI * 0.47f);
                float rl = Mathf.Cos(phi) * bowlR;
                float yl = -185f - Mathf.Sin(phi) * bowlDepth;
                int segs = Math.Max(12, Mathf.RoundToInt((rl / bowlR) * 32f));
                float sl = (2f * Mathf.PI * rl / segs) * 1.04f;
                for (int s = 0; s < segs; s++)
                {
                    float a = (s / (float)segs) * Mathf.PI * 2f + (l % 2) * (Mathf.PI / segs);
                    bowlMb.AddBoxRot(Src(Mathf.Cos(a) * rl, yl, Mathf.Sin(a) * rl), Sz(16f, blh * 0.95f, sl),
                        Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), bowlTint);
                }
            }

            // Swirling violet-and-gold energy vortex rings hovering inside the lower bowl!
            var swirlObj = new GameObject("Strike_EnergyVortex");
            swirlObj.transform.SetParent(root.transform, false);
            energySwirl = swirlObj.transform;
            var swVioMb = new Mb();
            var swGoldMb = new Mb();
            for (int k = 0; k < 24; k++)
            {
                float a = (k / 24f) * Mathf.PI * 2f;
                float r = 180f + (k % 3) * 135f;
                swVioMb.AddBoxRot(Src(Mathf.Cos(a) * r, -235f - (k % 2) * 30f, Mathf.Sin(a) * r), Sz(42f, 16f, 115f),
                    Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), vioCol);
                if (k % 2 == 0)
                    swGoldMb.AddBoxRot(Src(Mathf.Cos(a + 0.2f) * (r * 0.72f), -265f, Mathf.Sin(a + 0.2f) * (r * 0.72f)), Sz(26f, 12f, 88f),
                        Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), goldCol);
            }
            Spawn(energySwirl, "Strike_VortexViolet", swVioMb, vioGlowMat);
            Spawn(energySwirl, "Strike_VortexGold", swGoldMb, goldGlowMat);

            // ================================================================
            // 5. FOUR ROTATING WIREFRAME OCTAHEDRAL WARD PYLONS BETWEEN CLAWS
            // ================================================================
            for (int w = 0; w < 4; w++)
            {
                float a = (w * 90f) * Mathf.Deg2Rad;
                var wObj = new GameObject("Strike_WardPylon_" + w);
                wObj.transform.SetParent(root.transform, false);
                wObj.transform.localPosition = Src(Mathf.Cos(a) * 680f, 190f, Mathf.Sin(a) * 680f);
                wardPylons[w] = wObj.transform;

                var wfMb = new Mb();
                var wcMb = new Mb();
                // Wireframe diamond/octahedron obsidian cage + glowing magenta core crystal
                float sz = 115f;
                for (int q = 0; q < 4; q++)
                {
                    float qa = q * 90f;
                    wfMb.AddBoxRot(Sz(0f, sz * 0.36f, 0f), Sz(14f, sz * 1.15f, 14f), Quaternion.Euler(0f, qa, 35f), obsLight);
                    wfMb.AddBoxRot(Sz(0f, -sz * 0.36f, 0f), Sz(14f, sz * 1.15f, 14f), Quaternion.Euler(0f, qa, -35f), obsLight);
                }
                wfMb.AddBox(Vector3.zero, Sz(sz * 1.25f, 16f, 16f), obsMid);
                wfMb.AddBox(Vector3.zero, Sz(16f, 16f, sz * 1.25f), obsMid);
                wcMb.AddBoxRot(Vector3.zero, Sz(64f, 64f, 64f), Quaternion.Euler(45f, 45f, 0f), vioCol);

                Spawn(wObj.transform, "Strike_WardFrame_" + w, wfMb, obsMat);
                Spawn(wObj.transform, "Strike_WardCore_" + w, wcMb, vioGlowMat);
            }

            Spawn(root.transform, "Strike_ObsidianCradle", obsMb, obsMat);
            Spawn(root.transform, "Strike_GoldTrim", goldMb, goldGlowMat);
            Spawn(root.transform, "Strike_VioletPanels", vioMb, vioGlowMat);
            Spawn(root.transform, "Strike_CyanPanels", cyanMb, cyanGlowMat);
            Spawn(root.transform, "Strike_BlueForcefield", fieldMb, fieldGlassMat);
            Spawn(root.transform, "Strike_VioletBowl", bowlMb, bowlGlassMat);
        }

        static void BuildContainmentRing(Mb obsMb, Mb goldMb, float radius, float y, float w, float h, int segs, Color obsDark, Color obsLight, Color goldCol)
        {
            float segLen = (2f * Mathf.PI * radius / segs) * 1.08f;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                Quaternion rot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                obsMb.AddBoxRot(Src(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius), Sz(w, h, segLen), rot, i % 2 == 0 ? obsDark : obsLight);
                // Continuous bright golden perimeter light track!
                goldMb.AddBoxRot(Src(Mathf.Cos(a) * (radius + w * 0.51f), y, Mathf.Sin(a) * (radius + w * 0.51f)), Sz(10f, h * 0.34f, segLen * 0.92f), rot, goldCol);
                goldMb.AddBoxRot(Src(Mathf.Cos(a) * radius, y + h * 0.51f, Mathf.Sin(a) * radius), Sz(w * 0.25f, 8f, segLen * 0.85f), rot, goldCol);
            }
        }

        public void Tick(float dt)
        {
            if (root == null) return;
            elapsed += Mathf.Clamp(dt, 0f, 0.1f);
            if (energySwirl != null) energySwirl.localRotation = Quaternion.Euler(0f, elapsed * 4.2f, 0f);
            for (int i = 0; i < wardPylons.Length; i++)
            {
                if (wardPylons[i] != null)
                    wardPylons[i].localRotation = Quaternion.Euler(0f, elapsed * (18f + i * 3f), 0f);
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
