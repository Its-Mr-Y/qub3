using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // QUB3 v32.5 PvE Megastructure 02 — Velvet Abyss (`abyss`, Lv 10-20): "Harmonic Lure"
    // Colossal stepped-voxel translucent bell-shaped canopy (orchid-magenta, violet, and
    // turquoise Hub-style translucent blocks) framed by dark-indigo meridian ribs, a flared
    // mooring rim with tiny illuminated berths, and long unequal hanging voxel chimes whose
    // turquoise tip lights travel sequentially like a call and answer.
    //
    // Coordinates authored in right-handed SOURCE space and converted via Src(x, y, z) = (x, y, -z).
    public sealed class NativeMegastructureHarmonicLure : IDisposable
    {
        public const string SectorId = "abyss";
        public const string LandmarkName = "Harmonic Lure";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 140f, -180f);

        static readonly Color ColIndigoDark = ParseHex("#1b1630");
        static readonly Color ColIndigoMid = ParseHex("#2f2652");
        static readonly Color ColAmethystRib = ParseHex("#4b397a");
        static readonly Color ColRimSlate = ParseHex("#242942");
        static readonly Color ColWindowWarm = ParseHex("#ffdfaa");
        static readonly Color ColTurquoise = ParseHex("#48f5ff");
        static readonly Color ColOrchidGlow = ParseHex("#f266e8");

        readonly GameObject root;
        readonly Transform innerCoreSpin;
        readonly Transform moteOrbit;
        readonly Material[] chimeTipMats;
        readonly Material arcGlowMat;
        readonly Material orchidCoreMat;
        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        float animTime;
        bool disposed;

        public GameObject Root { get { return root; } }

        public NativeMegastructureHarmonicLure(Transform parent)
        {
            root = new GameObject("Megastructure_abyss_HarmonicLure");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = Src(SourceOrigin.x, SourceOrigin.y, SourceOrigin.z);

            chimeTipMats = new Material[7];

            try
            {
                Material ribMat = MakeLitMaterial(0.45f, 0.38f);
                Material metalMat = MakeLitMaterial(0.68f, 0.34f);
                Material winGlowMat = MakeGlowMaterial(Color.white);
                orchidCoreMat = MakeGlowMaterial(ColOrchidGlow);
                arcGlowMat = MakeGlowMaterial(ColTurquoise);
                for (int i = 0; i < chimeTipMats.Length; i++)
                    chimeTipMats[i] = MakeGlowMaterial(ColTurquoise);

                // Hub-style translucent voxel glass blocks (orchid-magenta bell, violet crown, turquoise skirt)
                Material transMagenta = MakeTranslucentMaterial(WithAlpha(ParseHex("#e052e8"), 0.40f), false, false);
                Material transViolet = MakeTranslucentMaterial(WithAlpha(ParseHex("#9248f0"), 0.36f), true, false);
                Material transTurquoise = MakeTranslucentMaterial(WithAlpha(ParseHex("#48f0f8"), 0.38f), true, false);

                var ribMb = new VoxelMeshBuilder();
                var rimMb = new VoxelMeshBuilder();
                var winMb = new VoxelMeshBuilder();
                var magentaGlassMb = new VoxelMeshBuilder();
                var violetGlassMb = new VoxelMeshBuilder();
                var turqGlassMb = new VoxelMeshBuilder();
                var arcMb = new VoxelMeshBuilder();

                BuildBellCanopy(ribMb, rimMb, winMb, magentaGlassMb, violetGlassMb, turqGlassMb);
                BuildCrownSpire(ribMb, violetGlassMb, winMb);
                BuildHangingChimes(ribMb, magentaGlassMb, violetGlassMb, turqGlassMb, arcMb);

                SpawnMesh(root.transform, "Harmonic_Ribs", ribMb, ribMat);
                SpawnMesh(root.transform, "Harmonic_MooringRim", rimMb, metalMat);
                SpawnMesh(root.transform, "Harmonic_RimWindows", winMb, winGlowMat);
                SpawnMesh(root.transform, "Harmonic_TranslucentMagentaBell", magentaGlassMb, transMagenta);
                SpawnMesh(root.transform, "Harmonic_TranslucentVioletDome", violetGlassMb, transViolet);
                SpawnMesh(root.transform, "Harmonic_TranslucentTurquoiseSkirt", turqGlassMb, transTurquoise);
                SpawnMesh(root.transform, "Harmonic_TurquoiseSignalArcs", arcMb, arcGlowMat);

                // Slowly rotating inner bioluminescent resonance lattice visible through the translucent canopy
                var coreGo = new GameObject("Harmonic_InnerLattice");
                coreGo.transform.SetParent(root.transform, false);
                innerCoreSpin = coreGo.transform;
                BuildInnerResonanceCore(innerCoreSpin, ribMat, orchidCoreMat, transTurquoise);

                // Drifting bioluminescent mote halo around the open space beneath the chimes
                var moteGo = new GameObject("Harmonic_BiolumeMotes");
                moteGo.transform.SetParent(root.transform, false);
                moteOrbit = moteGo.transform;
                BuildBiolumeMotes(moteOrbit, arcGlowMat, orchidCoreMat);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // Bell radius curve from y = 0 (flared rim) up to y = 212 (crown neck)
        static float BellRadiusAt(float t)
        {
            // t in [0..1]: lush curved bell/jellyfish dome with full rounded shoulders + flared rim
            float u = Mathf.Clamp01(t);
            float dome = Mathf.Sqrt(Mathf.Max(0.01f, 1f - u * u)) * 162f;
            float flare = Mathf.Pow(1f - u, 4.2f) * 54f;
            return 14f + dome + flare;
        }

        void BuildBellCanopy(
            VoxelMeshBuilder ribs,
            VoxelMeshBuilder rim,
            VoxelMeshBuilder winGlow,
            VoxelMeshBuilder magentaGlass,
            VoxelMeshBuilder violetGlass,
            VoxelMeshBuilder turqGlass)
        {
            const int meridianCount = 12;
            const int tiers = 14;
            const float domeH = 212f;

            // 1. Stepped voxel translucent bell dome + 12 meridian ribs
            for (int k = 0; k < tiers; k++)
            {
                float t0 = (float)k / tiers;
                float t1 = (float)(k + 1) / tiers;
                float tm = (t0 + t1) * 0.5f;
                float y0 = t0 * domeH;
                float y1 = t1 * domeH;
                float ym = (y0 + y1) * 0.5f;
                float r0 = BellRadiusAt(t0);
                float r1 = BellRadiusAt(t1);
                float rm = (r0 + r1) * 0.5f;
                float tierH = (y1 - y0) + 1.5f;
                float pitchRad = Mathf.Atan2(r0 - r1, y1 - y0);

                // Horizontal structural latitude ring every 3rd tier (creates crisp voxel grid panels!)
                bool hasLatBand = (k == 0 || k == 3 || k == 6 || k == 9 || k == 12);

                for (int m = 0; m < meridianCount; m++)
                {
                    float a0 = m * (Mathf.PI * 2f / meridianCount);
                    float aMid = (m + 0.5f) * (Mathf.PI * 2f / meridianCount);
                    float segArc = (Mathf.PI * 2f * rm) / meridianCount;

                    // Meridian dark-indigo rib segment
                    Vector3 ribDir = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0));
                    Quaternion ribRot = Quaternion.Euler(0f, a0 * Mathf.Rad2Deg, 0f) * Quaternion.Euler(-pitchRad * Mathf.Rad2Deg, 0f, 0f);
                    ribs.AddBox(ribDir * (rm + 1.8f) + new Vector3(0f, ym, 0f),
                        new Vector3(7.5f, tierH * 1.08f, 9.5f), ribRot, (k % 2 == 0) ? ColIndigoDark : ColAmethystRib);

                    // Stepped translucent Hub-style voxel glass block spanning between meridian ribs
                    Vector3 panelDir = new Vector3(Mathf.Sin(aMid), 0f, Mathf.Cos(aMid));
                    Quaternion panelRot = Quaternion.Euler(0f, aMid * Mathf.Rad2Deg, 0f) * Quaternion.Euler(-pitchRad * Mathf.Rad2Deg, 0f, 0f);
                    Vector3 panelPos = panelDir * rm + new Vector3(0f, ym, 0f);
                    Vector3 panelSize = new Vector3(segArc - 6.5f, tierH - 1.8f, 5.2f);

                    if (k <= 1)
                        turqGlass.AddBox(panelPos, panelSize, panelRot, Color.white);
                    else if (k >= 10 || ((k + m) % 4 == 0))
                        violetGlass.AddBox(panelPos, panelSize, panelRot, Color.white);
                    else
                        magentaGlass.AddBox(panelPos, panelSize, panelRot, Color.white);

                    if (hasLatBand)
                    {
                        ribs.AddBox(panelDir * (rm + 2.4f) + new Vector3(0f, y0, 0f),
                            new Vector3(segArc, 3.6f, 6.2f), Quaternion.Euler(0f, aMid * Mathf.Rad2Deg, 0f), ColIndigoMid);
                    }
                }
            }

            // 2. Flared circular mooring rim (r = 214..232m) with tiny illuminated observation windows & docking berths
            const int rimSegs = 36;
            const float rimR = 224f;
            for (int i = 0; i < rimSegs; i++)
            {
                float a = i * (Mathf.PI * 2f / rimSegs);
                float segLen = (Mathf.PI * 2f * rimR) / rimSegs + 2f;
                Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Quaternion rot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);

                rim.AddBox(dir * rimR + new Vector3(0f, -4f, 0f), new Vector3(segLen, 16f, 24f), rot, ColRimSlate);
                rim.AddBox(dir * (rimR + 8f) + new Vector3(0f, -12f, 0f), new Vector3(segLen * 0.92f, 4f, 10f), rot, ColIndigoDark);
                // Translucent turquoise underside accent rim
                turqGlass.AddBox(dir * (rimR - 10f) + new Vector3(0f, -12f, 0f), new Vector3(segLen - 2f, 4.5f, 12f), rot, Color.white);

                // Tiny warm mooring bay windows & docking hatches (scale cues!)
                if (i % 2 == 0)
                {
                    winGlow.AddBox(dir * (rimR + 12.6f) + new Vector3(0f, -3f, 0f), new Vector3(5.5f, 2.6f, 1.0f), rot, ColWindowWarm);
                    winGlow.AddBox(dir * (rimR + 12.6f) + new Vector3(0f, -7f, 0f), new Vector3(3.2f, 1.8f, 1.0f), rot, ColTurquoise);
                }
                if (i % 6 == 0)
                {
                    // Recessed mooring berth bay frame
                    rim.AddBox(dir * (rimR + 13f) + new Vector3(0f, -4f, 0f), new Vector3(22f, 11f, 5f), rot, ColIndigoDark);
                    winGlow.AddBox(dir * (rimR + 16f) + new Vector3(0f, 0.5f, 0f), new Vector3(16f, 1.4f, 1.0f), rot, ColTurquoise);
                }
            }
        }

        void BuildCrownSpire(VoxelMeshBuilder ribs, VoxelMeshBuilder violetGlass, VoxelMeshBuilder winGlow)
        {
            // Ornate stepped voxel crown spire atop the bell canopy (y = 210..308m)
            ribs.AddBox(new Vector3(0f, 224f, 0f), new Vector3(54f, 22f, 54f), Quaternion.identity, ColIndigoMid);
            ribs.AddBox(new Vector3(0f, 244f, 0f), new Vector3(36f, 22f, 36f), Quaternion.identity, ColAmethystRib);
            ribs.AddBox(new Vector3(0f, 264f, 0f), new Vector3(22f, 20f, 22f), Quaternion.identity, ColIndigoDark);
            ribs.AddBox(new Vector3(0f, 286f, 0f), new Vector3(10f, 28f, 10f), Quaternion.identity, ColAmethystRib);
            ribs.AddBox(new Vector3(0f, 308f, 0f), new Vector3(3.5f, 22f, 3.5f), Quaternion.identity, ColIndigoMid);

            // Translucent violet crown lantern blocks
            violetGlass.AddBox(new Vector3(0f, 234f, 0f), new Vector3(44f, 14f, 44f), Quaternion.identity, Color.white);
            violetGlass.AddBox(new Vector3(0f, 254f, 0f), new Vector3(28f, 14f, 28f), Quaternion.identity, Color.white);
            winGlow.AddBox(new Vector3(0f, 322f, 0f), new Vector3(6f, 6f, 6f), Quaternion.identity, ColTurquoise);
        }

        void BuildHangingChimes(
            VoxelMeshBuilder ribs,
            VoxelMeshBuilder magentaGlass,
            VoxelMeshBuilder violetGlass,
            VoxelMeshBuilder turqGlass,
            VoxelMeshBuilder arcMb)
        {
            // 7 long, unequal hanging voxel chimes with generous open sky gaps between them
            // (angleDeg, radius, length)
            float[] angles = { 18f, 70f, 126f, 178f, 234f, 286f, 336f };
            float[] radii = { 132f, 92f, 142f, 108f, 136f, 84f, 118f };
            float[] lengths = { 215f, 295f, 175f, 255f, 320f, 190f, 240f };

            Vector3[] tips = new Vector3[angles.Length];

            for (int i = 0; i < angles.Length; i++)
            {
                float a = angles[i] * Mathf.Deg2Rad;
                float cx = Mathf.Sin(a) * radii[i];
                float cz = Mathf.Cos(a) * radii[i];
                float len = lengths[i];
                float topY = -12f;

                // Stepped 3-tier telescopic voxel chime column (dark collars + glowing translucent glass shaft)
                float tier1Len = len * 0.44f;
                float tier2Len = len * 0.34f;
                float tier3Len = len * 0.22f;

                float y1 = topY - tier1Len * 0.5f;
                float y2 = topY - tier1Len - tier2Len * 0.5f;
                float y3 = topY - tier1Len - tier2Len - tier3Len * 0.5f;

                // Top mounting socket collar
                ribs.AddBox(new Vector3(cx, topY - 4f, cz), new Vector3(26f, 12f, 26f), Quaternion.identity, ColIndigoDark);
                // Structural vertical corner rails + translucent magenta/violet chime body blocks
                ribs.AddBox(new Vector3(cx, y1, cz), new Vector3(11f, tier1Len, 11f), Quaternion.identity, ColIndigoMid);
                magentaGlass.AddBox(new Vector3(cx, y1, cz), new Vector3(22f, tier1Len - 4f, 22f), Quaternion.identity, Color.white);
                ribs.AddBox(new Vector3(cx, topY - tier1Len, cz), new Vector3(24f, 5f, 24f), Quaternion.identity, ColAmethystRib);

                ribs.AddBox(new Vector3(cx, y2, cz), new Vector3(8.5f, tier2Len, 8.5f), Quaternion.identity, ColIndigoDark);
                violetGlass.AddBox(new Vector3(cx, y2, cz), new Vector3(16.5f, tier2Len - 4f, 16.5f), Quaternion.identity, Color.white);
                ribs.AddBox(new Vector3(cx, topY - tier1Len - tier2Len, cz), new Vector3(18f, 4.5f, 18f), Quaternion.identity, ColAmethystRib);

                turqGlass.AddBox(new Vector3(cx, y3, cz), new Vector3(11.5f, tier3Len - 2f, 11.5f), Quaternion.identity, Color.white);
                ribs.AddBox(new Vector3(cx, y3, cz), new Vector3(5.5f, tier3Len, 5.5f), Quaternion.identity, ColIndigoMid);

                // Dedicated per-chime glowing tip beacon (animated sequentially in Tick as call-and-answer!)
                Vector3 tipPos = new Vector3(cx, topY - len - 5f, cz);
                tips[i] = tipPos;
                var tipMb = new VoxelMeshBuilder();
                tipMb.AddBox(tipPos, new Vector3(9.5f, 12f, 9.5f), Quaternion.identity, Color.white);
                tipMb.AddBox(tipPos + new Vector3(0f, -9f, 0f), new Vector3(4.5f, 7f, 4.5f), Quaternion.identity, Color.white);
                SpawnMesh(root.transform, "Harmonic_ChimeTip_" + i, tipMb, chimeTipMats[i]);
            }

            // Delicate stepped voxel turquoise signal-pulse wisps linking neighboring chime tips
            for (int i = 0; i < tips.Length; i++)
            {
                Vector3 a = tips[i];
                Vector3 b = tips[(i + 1) % tips.Length];
                const int steps = 8;
                for (int s = 1; s < steps; s++)
                {
                    float u = (float)s / steps;
                    Vector3 pt = Vector3.Lerp(a, b, u);
                    float sag = Mathf.Sin(u * Mathf.PI) * 16f;
                    float wave = Mathf.Sin(u * Mathf.PI * 3f + i) * 6f;
                    pt.y -= sag;
                    pt.x += wave;
                    arcMb.AddBox(pt, new Vector3(3.2f, 3.2f, 3.2f), Quaternion.identity, Color.white);
                }
            }
        }

        void BuildInnerResonanceCore(Transform parent, Material ribMat, Material glowMat, Material transTurquoise)
        {
            var frameMb = new VoxelMeshBuilder();
            var glowMb = new VoxelMeshBuilder();
            var glassMb = new VoxelMeshBuilder();

            // Suspended octagonal resonance lantern rings floating inside the hollow bell canopy
            float[] ringYs = { 48f, 108f, 158f };
            float[] ringRs = { 98f, 72f, 44f };
            for (int r = 0; r < ringYs.Length; r++)
            {
                const int segs = 12;
                for (int i = 0; i < segs; i++)
                {
                    float a = i * (Mathf.PI * 2f / segs);
                    Vector3 p = new Vector3(Mathf.Sin(a) * ringRs[r], ringYs[r], Mathf.Cos(a) * ringRs[r]);
                    Quaternion rot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                    float segW = (Mathf.PI * 2f * ringRs[r]) / segs;
                    frameMb.AddBox(p, new Vector3(segW - 2f, 6f, 8f), rot, ColAmethystRib);
                    if (i % 2 == 0)
                        glowMb.AddBox(p, new Vector3(segW * 0.45f, 3.5f, 10f), rot, Color.white);
                }
            }

            // Central floating crystal lantern column
            glowMb.AddBox(new Vector3(0f, 96f, 0f), new Vector3(18f, 68f, 18f), Quaternion.identity, Color.white);
            glassMb.AddBox(new Vector3(0f, 96f, 0f), new Vector3(34f, 86f, 34f), Quaternion.identity, Color.white);

            SpawnMesh(parent, "Harmonic_CoreFrame", frameMb, ribMat);
            SpawnMesh(parent, "Harmonic_CoreOrchidGlow", glowMb, glowMat);
            SpawnMesh(parent, "Harmonic_CoreGlass", glassMb, transTurquoise);
        }

        void BuildBiolumeMotes(Transform parent, Material turqMat, Material orchidMat)
        {
            var turqMb = new VoxelMeshBuilder();
            var orchidMb = new VoxelMeshBuilder();
            for (int i = 0; i < 28; i++)
            {
                float a = i * 2.399963f;
                float r = 70f + (i % 7) * 32f;
                float y = -280f + ((i * 47) % 440);
                float sz = 2.8f + (i % 3) * 1.1f;
                Vector3 p = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                (i % 2 == 0 ? turqMb : orchidMb).AddBox(p, new Vector3(sz, sz, sz), Quaternion.identity, Color.white);
            }
            SpawnMesh(parent, "Harmonic_MotesTurq", turqMb, turqMat);
            SpawnMesh(parent, "Harmonic_MotesOrchid", orchidMb, orchidMat);
        }

        public void Tick(float dt)
        {
            if (disposed) return;
            float step = Mathf.Clamp(dt, 0f, 0.1f);
            animTime += step;

            if (innerCoreSpin != null)
                innerCoreSpin.Rotate(Vector3.up, 4.5f * step, Space.Self);
            if (moteOrbit != null)
            {
                moteOrbit.Rotate(Vector3.up, -2.2f * step, Space.Self);
                moteOrbit.localPosition = new Vector3(0f, Mathf.Sin(animTime * 0.65f) * 12f, 0f);
            }

            // Call-and-answer traveling turquoise pulse across the 7 chime tips
            for (int i = 0; i < chimeTipMats.Length; i++)
            {
                if (chimeTipMats[i] == null) continue;
                float wave = 0.5f + 0.5f * Mathf.Sin(animTime * 2.4f - i * 0.9f);
                float bright = Mathf.Pow(wave, 2.2f);
                chimeTipMats[i].color = Color.Lerp(ParseHex("#1a7288"), ParseHex("#9effff"), bright);
            }
            if (arcGlowMat != null)
            {
                float p = 0.5f + 0.5f * Mathf.Sin(animTime * 1.7f);
                arcGlowMat.color = Color.Lerp(ParseHex("#24b8cc"), ParseHex("#8cfaff"), p);
            }
            if (orchidCoreMat != null)
            {
                float p = 0.5f + 0.5f * Mathf.Sin(animTime * 1.3f + 1.2f);
                orchidCoreMat.color = Color.Lerp(ParseHex("#b832b8"), ParseHex("#ff8cf5"), p);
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
