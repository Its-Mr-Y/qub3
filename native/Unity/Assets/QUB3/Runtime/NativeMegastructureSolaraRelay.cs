using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // QUB3 v32.5 PvE Megastructure 01 — Solara Belt (`haven`, Lv 1-10): "Solaris Relay"
    // Stepped voxel solar-fan array spreading from a crisp white-and-slate service spine,
    // tiny illuminated cabin windows, trussed horizontal booms, translucent golden-amber
    // Hub-style solar glass blocks, and a glowing cyan/gold Lumen capacitor core.
    //
    // Coordinates are authored in right-handed SOURCE space and converted to Unity space
    // via Src(x, y, z) = (x, y, -z), matching NativeHubMegastructure and NativeZoneLandmarks.
    public sealed class NativeMegastructureSolaraRelay : IDisposable
    {
        public const string SectorId = "haven";
        public const string LandmarkName = "Solaris Relay";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 110f, -320f);

        static readonly Color ColWhiteHull = ParseHex("#dfe6ee");
        static readonly Color ColLightSlate = ParseHex("#adb9c7");
        static readonly Color ColMidSlate = ParseHex("#546478");
        static readonly Color ColDarkSlate = ParseHex("#2a3545");
        static readonly Color ColDeepRecess = ParseHex("#18202c");
        static readonly Color ColBrushedGold = ParseHex("#d8a43e");
        static readonly Color ColWarmGold = ParseHex("#b88228");
        static readonly Color ColWindowWarm = ParseHex("#ffe49c");
        static readonly Color ColLumenCyan = ParseHex("#4cf5ff");
        static readonly Color ColLumenGold = ParseHex("#ffd966");
        static readonly Color ColBeaconCyan = ParseHex("#6cf8ff");

        readonly GameObject root;
        readonly Transform coreSpinner;
        readonly Transform outerCoreSpinner;
        readonly Material lumenCyanMat;
        readonly Material lumenGoldMat;
        readonly Material beaconMat;
        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        float animTime;
        bool disposed;

        public GameObject Root { get { return root; } }

        public NativeMegastructureSolaraRelay(Transform parent)
        {
            root = new GameObject("Megastructure_haven_SolarisRelay");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = Src(SourceOrigin.x, SourceOrigin.y, SourceOrigin.z);

            try
            {
                Material hullMat = MakeLitMaterial(0.38f, 0.52f);
                Material metalMat = MakeLitMaterial(0.76f, 0.30f);
                Material windowGlowMat = MakeGlowMaterial(Color.white);
                lumenCyanMat = MakeGlowMaterial(ColLumenCyan);
                lumenGoldMat = MakeGlowMaterial(ColLumenGold);
                beaconMat = MakeGlowMaterial(ColBeaconCyan);

                // Hub-style translucent voxel glass blocks (lit warm amber solar glass + glowing aqua glass)
                Material transAmberGlass = MakeTranslucentMaterial(WithAlpha(ParseHex("#f2b83a"), 0.44f), false, false);
                Material transAmberBright = MakeTranslucentMaterial(WithAlpha(ParseHex("#ffd25c"), 0.36f), true, false);
                Material transCyanGlass = MakeTranslucentMaterial(WithAlpha(ParseHex("#4cf0f0"), 0.38f), true, false);

                var hullMb = new VoxelMeshBuilder();
                var goldMb = new VoxelMeshBuilder();
                var winGlowMb = new VoxelMeshBuilder();
                var beaconGlowMb = new VoxelMeshBuilder();
                var amberGlassMb = new VoxelMeshBuilder();
                var amberBrightMb = new VoxelMeshBuilder();
                var cyanGlassMb = new VoxelMeshBuilder();

                BuildServiceSpine(hullMb, goldMb, winGlowMb, beaconGlowMb, cyanGlassMb);
                BuildCentralCradleRing(hullMb, goldMb, winGlowMb);
                BuildHorizontalTrussBooms(hullMb, goldMb, winGlowMb, beaconGlowMb, amberGlassMb, amberBrightMb);
                BuildSteppedSolarFans(hullMb, goldMb, amberGlassMb, amberBrightMb);

                SpawnMesh(root.transform, "Solaris_Hull", hullMb, hullMat);
                SpawnMesh(root.transform, "Solaris_GoldMetal", goldMb, metalMat);
                SpawnMesh(root.transform, "Solaris_CabinWindows", winGlowMb, windowGlowMat);
                SpawnMesh(root.transform, "Solaris_Beacons", beaconGlowMb, beaconMat);
                SpawnMesh(root.transform, "Solaris_TranslucentSolarAmber", amberGlassMb, transAmberGlass);
                SpawnMesh(root.transform, "Solaris_TranslucentSolarInner", amberBrightMb, transAmberBright);
                SpawnMesh(root.transform, "Solaris_TranslucentCyanAtrium", cyanGlassMb, transCyanGlass);

                // Animated Lumen Capacitor Core cluster
                var coreGo = new GameObject("Solaris_LumenCoreInner");
                coreGo.transform.SetParent(root.transform, false);
                coreSpinner = coreGo.transform;

                var outerCoreGo = new GameObject("Solaris_LumenCoreOuter");
                outerCoreGo.transform.SetParent(root.transform, false);
                outerCoreSpinner = outerCoreGo.transform;

                BuildLumenCapacitorCore(coreSpinner, outerCoreSpinner, transCyanGlass, transAmberBright);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void BuildServiceSpine(
            VoxelMeshBuilder hull,
            VoxelMeshBuilder gold,
            VoxelMeshBuilder winGlow,
            VoxelMeshBuilder beaconGlow,
            VoxelMeshBuilder cyanGlass)
        {
            // Upper & lower symmetrical white-and-slate service spine towers flanking the central ring cradle
            for (int sy = -1; sy <= 1; sy += 2)
            {
                // Lower heavy neck block joining the ring cradle (y = 80..155)
                hull.AddBox(new Vector3(0f, sy * 116f, 0f), new Vector3(44f, 76f, 44f), Quaternion.identity, ColWhiteHull);
                hull.AddBox(new Vector3(0f, sy * 116f, 0f), new Vector3(50f, 54f, 30f), Quaternion.identity, ColLightSlate);
                hull.AddBox(new Vector3(0f, sy * 116f, 0f), new Vector3(30f, 54f, 50f), Quaternion.identity, ColDarkSlate);

                // Upper stepped command tower (y = 155..215)
                hull.AddBox(new Vector3(0f, sy * 184f, 0f), new Vector3(32f, 62f, 34f), Quaternion.identity, ColWhiteHull);
                hull.AddBox(new Vector3(0f, sy * 184f, 0f), new Vector3(36f, 44f, 22f), Quaternion.identity, ColMidSlate);

                // Tapered stepped voxel cap (y = 215..252)
                hull.AddBox(new Vector3(0f, sy * 228f, 0f), new Vector3(22f, 28f, 22f), Quaternion.identity, ColLightSlate);
                hull.AddBox(new Vector3(0f, sy * 248f, 0f), new Vector3(12f, 16f, 12f), Quaternion.identity, ColWhiteHull);

                // Twin tall comms antennae needles + glowing cyan beacon tips
                hull.AddBox(new Vector3(-3f, sy * 274f, 0f), new Vector3(2.4f, 42f, 2.4f), Quaternion.identity, ColDarkSlate);
                hull.AddBox(new Vector3(4f, sy * 268f, -2f), new Vector3(2.0f, 30f, 2.0f), Quaternion.identity, ColMidSlate);
                beaconGlow.AddBox(new Vector3(-3f, sy * 297f, 0f), new Vector3(4.5f, 4.5f, 4.5f), Quaternion.identity, Color.white);
                beaconGlow.AddBox(new Vector3(4f, sy * 285f, -2f), new Vector3(3.4f, 3.4f, 3.4f), Quaternion.identity, Color.white);

                // Structural collar ribs & gold trim bands along the spine
                float[] collarYs = { 90f, 122f, 152f, 182f, 210f };
                for (int c = 0; c < collarYs.Length; c++)
                {
                    float cy = sy * collarYs[c];
                    float w = c < 3 ? 52f : (c == 3 ? 38f : 28f);
                    hull.AddBox(new Vector3(0f, cy, 0f), new Vector3(w, 4.5f, w * 0.92f), Quaternion.identity, ColDarkSlate);
                    gold.AddBox(new Vector3(0f, cy + sy * 2.8f, 0f), new Vector3(w - 4f, 1.8f, w * 0.96f), Quaternion.identity, ColBrushedGold);
                }

                // Translucent cyan-aqua observation bay blocks inset into the white spine
                cyanGlass.AddBox(new Vector3(0f, sy * 164f, 17f), new Vector3(18f, 14f, 6f), Quaternion.identity, Color.white);
                cyanGlass.AddBox(new Vector3(0f, sy * 164f, -17f), new Vector3(18f, 14f, 6f), Quaternion.identity, Color.white);
                hull.AddBox(new Vector3(0f, sy * 164f, 0f), new Vector3(14f, 12f, 26f), Quaternion.identity, ColDeepRecess);

                // Vertical line of tiny illuminated warm cabin windows leading the eye straight to the Lumen core
                for (int k = 0; k < 11; k++)
                {
                    float wy = sy * (86f + k * 12f);
                    float zFace = k < 6 ? 25.4f : 17.6f;
                    float xSpan = k < 6 ? 10f : 7f;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        winGlow.AddBox(new Vector3(-xSpan, wy, side * zFace), new Vector3(4.2f, 2.2f, 1.0f), Quaternion.identity, ColWindowWarm);
                        winGlow.AddBox(new Vector3(0f, wy, side * zFace), new Vector3(5.6f, 2.2f, 1.0f), Quaternion.identity, ColWindowWarm);
                        winGlow.AddBox(new Vector3(xSpan, wy, side * zFace), new Vector3(4.2f, 2.2f, 1.0f), Quaternion.identity, ColWindowWarm);
                    }
                    // Side flank windows along +-X
                    float xFace = k < 6 ? 25.4f : 18.6f;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        winGlow.AddBox(new Vector3(side * xFace, wy, -5f), new Vector3(1.0f, 2.2f, 3.6f), Quaternion.identity, ColWindowWarm);
                        winGlow.AddBox(new Vector3(side * xFace, wy, 5f), new Vector3(1.0f, 2.2f, 3.6f), Quaternion.identity, ColWindowWarm);
                    }
                }

                // Miniature recessed service hatches / loading berths for scale
                for (int side = -1; side <= 1; side += 2)
                {
                    hull.AddBox(new Vector3(0f, sy * 102f, side * 25f), new Vector3(16f, 11f, 3f), Quaternion.identity, ColDeepRecess);
                    gold.AddBox(new Vector3(0f, sy * 108f, side * 26.2f), new Vector3(18f, 1.8f, 1.8f), Quaternion.identity, ColBrushedGold);
                }
            }
        }

        void BuildCentralCradleRing(VoxelMeshBuilder hull, VoxelMeshBuilder gold, VoxelMeshBuilder winGlow)
        {
            // Stepped voxel octagonal/circular cradle ring (r = 76m) framing the central Lumen capacitor bank
            const int segs = 24;
            const float ringR = 76f;
            for (int i = 0; i < segs; i++)
            {
                float a = i * (Mathf.PI * 2f / segs);
                Vector3 pos = new Vector3(Mathf.Cos(a) * ringR, Mathf.Sin(a) * ringR, 0f);
                Quaternion rot = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
                hull.AddBox(pos, new Vector3(18f, 22f, 36f), rot, (i % 2 == 0) ? ColWhiteHull : ColLightSlate);
                hull.AddBox(pos, new Vector3(22f, 8f, 40f), rot, ColDarkSlate);
                gold.AddBox(new Vector3(Mathf.Cos(a) * (ringR - 10f), Mathf.Sin(a) * (ringR - 10f), 0f),
                    new Vector3(3.5f, 19f, 32f), rot, ColBrushedGold);

                if (i % 3 == 0)
                {
                    Vector3 faceOff = new Vector3(0f, 0f, 18.6f);
                    winGlow.AddBox(pos + faceOff, new Vector3(4.5f, 4.5f, 1.0f), rot, ColWindowWarm);
                    winGlow.AddBox(pos - faceOff, new Vector3(4.5f, 4.5f, 1.0f), rot, ColWindowWarm);
                }
            }

            // Four cardinal coupling clamps anchoring spine & horizontal wing booms to the cradle ring
            Vector3[] cardinals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down };
            for (int c = 0; c < cardinals.Length; c++)
            {
                Vector3 d = cardinals[c];
                hull.AddBox(d * 78f, new Vector3(30f, 30f, 44f), Quaternion.identity, ColDarkSlate);
                gold.AddBox(d * 68f, new Vector3(18f, 18f, 46f), Quaternion.identity, ColBrushedGold);
            }
        }

        void BuildHorizontalTrussBooms(
            VoxelMeshBuilder hull,
            VoxelMeshBuilder gold,
            VoxelMeshBuilder winGlow,
            VoxelMeshBuilder beaconGlow,
            VoxelMeshBuilder amberGlass,
            VoxelMeshBuilder amberBright)
        {
            // Symmetrical left & right horizontal glazed truss booms extending x = +-92..+-336m
            for (int sx = -1; sx <= 1; sx += 2)
            {
                float xStart = 92f;
                float xEnd = 336f;
                float len = xEnd - xStart;
                float xMid = sx * (xStart + len * 0.5f);

                // Upper & lower armored white voxel frame rails
                hull.AddBox(new Vector3(xMid, 24f, 0f), new Vector3(len, 10f, 34f), Quaternion.identity, ColWhiteHull);
                hull.AddBox(new Vector3(xMid, -24f, 0f), new Vector3(len, 10f, 34f), Quaternion.identity, ColWhiteHull);
                hull.AddBox(new Vector3(xMid, 29f, 0f), new Vector3(len - 12f, 3.5f, 24f), Quaternion.identity, ColDarkSlate);
                hull.AddBox(new Vector3(xMid, -29f, 0f), new Vector3(len - 12f, 3.5f, 24f), Quaternion.identity, ColDarkSlate);

                // Central white-and-slate spine beam visible THROUGH the translucent golden boom gallery!
                hull.AddBox(new Vector3(xMid, 0f, 0f), new Vector3(len - 8f, 10f, 12f), Quaternion.identity, ColMidSlate);
                gold.AddBox(new Vector3(xMid, 0f, 0f), new Vector3(len - 14f, 4f, 16f), Quaternion.identity, ColBrushedGold);

                // Translucent golden-amber glazed conservatory walls along the full boom (Hub translucent block style)
                const int bays = 6;
                float bayLen = len / bays;
                for (int b = 0; b < bays; b++)
                {
                    float bx = sx * (xStart + (b + 0.5f) * bayLen);
                    float pillarX = sx * (xStart + b * bayLen);

                    // Heavy white/slate vertical bay pillar
                    hull.AddBox(new Vector3(pillarX, 0f, 0f), new Vector3(8f, 56f, 36f), Quaternion.identity, ColLightSlate);
                    hull.AddBox(new Vector3(pillarX, 0f, 0f), new Vector3(10f, 44f, 38f), Quaternion.identity, ColDarkSlate);

                    // Golden X-bracing trusses across front & back of each bay
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        float zTruss = sz * 15.5f;
                        gold.AddBox(new Vector3(bx, 0f, zTruss), new Vector3(bayLen * 1.12f, 3.4f, 2.8f), Quaternion.Euler(0f, 0f, 42f), ColBrushedGold);
                        gold.AddBox(new Vector3(bx, 0f, zTruss), new Vector3(bayLen * 1.12f, 3.4f, 2.8f), Quaternion.Euler(0f, 0f, -42f), ColBrushedGold);

                        // Recessed translucent amber voxel glass panes inside each bay
                        amberGlass.AddBox(new Vector3(bx, 0f, sz * 13.0f), new Vector3(bayLen - 9f, 36f, 3.0f), Quaternion.identity, Color.white);
                    }

                    // Inner warm glowing translucent atrium core block
                    if (b % 2 == 0)
                        amberBright.AddBox(new Vector3(bx, 0f, 0f), new Vector3(bayLen - 16f, 22f, 18f), Quaternion.identity, Color.white);

                    // Tiny warm illuminated maintenance gallery windows along the top/bottom rails
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        winGlow.AddBox(new Vector3(bx - 8f, 24f, sz * 17.5f), new Vector3(5.5f, 2.6f, 1.0f), Quaternion.identity, ColWindowWarm);
                        winGlow.AddBox(new Vector3(bx + 8f, 24f, sz * 17.5f), new Vector3(5.5f, 2.6f, 1.0f), Quaternion.identity, ColWindowWarm);
                        winGlow.AddBox(new Vector3(bx - 8f, -24f, sz * 17.5f), new Vector3(5.5f, 2.6f, 1.0f), Quaternion.identity, ColWindowWarm);
                        winGlow.AddBox(new Vector3(bx + 8f, -24f, sz * 17.5f), new Vector3(5.5f, 2.6f, 1.0f), Quaternion.identity, ColWindowWarm);
                    }
                }

                // Wingtip cap, docking berth, sensor mast & cyan approach beacon
                float tipX = sx * (xEnd + 8f);
                hull.AddBox(new Vector3(tipX, 0f, 0f), new Vector3(18f, 54f, 38f), Quaternion.identity, ColWhiteHull);
                hull.AddBox(new Vector3(sx * (xEnd + 20f), 0f, 0f), new Vector3(12f, 28f, 22f), Quaternion.identity, ColDarkSlate);
                hull.AddBox(new Vector3(sx * (xEnd + 36f), 0f, 0f), new Vector3(24f, 4.5f, 4.5f), Quaternion.identity, ColMidSlate);
                gold.AddBox(new Vector3(tipX, 0f, 0f), new Vector3(20f, 12f, 40f), Quaternion.identity, ColBrushedGold);
                beaconGlow.AddBox(new Vector3(sx * (xEnd + 50f), 0f, 0f), new Vector3(5.5f, 5.5f, 5.5f), Quaternion.identity, Color.white);
            }
        }

        void BuildSteppedSolarFans(
            VoxelMeshBuilder hull,
            VoxelMeshBuilder gold,
            VoxelMeshBuilder amberGlass,
            VoxelMeshBuilder amberBright)
        {
            // Four sweeping symmetrical stepped golden translucent solar fans (matching the concept silhouette!)
            // Each quadrant fans out 5 stepped radial golden-framed translucent voxel glass petals
            float[] petalAnglesDeg = { 13f, 26f, 39f, 52f, 65f };
            float[] petalLengths = { 300f, 282f, 260f, 232f, 198f };

            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int p = 0; p < petalAnglesDeg.Length; p++)
                    {
                        float deg = petalAnglesDeg[p];
                        float rad = deg * Mathf.Deg2Rad;
                        float innerR = 76f;
                        float outerR = petalLengths[p];
                        float span = outerR - innerR;
                        float midR = innerR + span * 0.5f;

                        Vector3 dir = new Vector3(sx * Mathf.Cos(rad), sy * Mathf.Sin(rad), 0f);
                        float rotZ = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                        Quaternion rot = Quaternion.Euler(0f, 0f, rotZ);

                        // Sleek stepped golden structural spine rib for this fan blade
                        gold.AddBox(dir * midR, new Vector3(span, 5.5f, 7.5f), rot, ColBrushedGold);
                        // Outer stepped voxel tip cap (creates the unmistakable stepped butterfly-fan silhouette!)
                        gold.AddBox(dir * (outerR + 4f), new Vector3(10f, 54f, 9f), rot, ColBrushedGold);
                        hull.AddBox(dir * (innerR + 10f), new Vector3(18f, 14f, 11f), rot, ColDarkSlate);

                        // Stepped translucent golden-amber voxel glass solar blocks filling the fan blade
                        const int tiers = 5;
                        float tierLen = (span - 10f) / tiers;
                        for (int t = 0; t < tiers; t++)
                        {
                            float tr = innerR + 8f + (t + 0.5f) * tierLen;
                            float bladeWidth = Mathf.Lerp(20f, 62f, (float)(t + 1) / tiers);
                            // Main translucent amber solar glass block
                            amberGlass.AddBox(dir * tr, new Vector3(tierLen - 2.6f, bladeWidth, 4.2f), rot, Color.white);
                            // Crisp gold cross-mullion rib between tiers so it reads as modular voxel blocks
                            gold.AddBox(dir * (innerR + 8f + (t + 1) * tierLen), new Vector3(2.4f, bladeWidth + 3f, 6.0f), rot, ColWarmGold);
                            // Bright inner sunlit glass core strip on alternating tiers
                            if (t == 1 || t == 3)
                                amberBright.AddBox(dir * tr, new Vector3(tierLen - 7f, bladeWidth * 0.60f, 6.2f), rot, Color.white);
                        }
                    }
                }
            }
        }

        void BuildLumenCapacitorCore(
            Transform innerRoot,
            Transform outerRoot,
            Material transCyanGlass,
            Material transAmberBright)
        {
            // Blazing voxel cluster of cyan-aqua and warm-gold Lumen capacitor cubes inside the central cradle
            var cyanCoreMb = new VoxelMeshBuilder();
            var goldCoreMb = new VoxelMeshBuilder();
            var cyanShellMb = new VoxelMeshBuilder();
            var goldShellMb = new VoxelMeshBuilder();

            // Central golden core block + 6 cardinal gold blocks + 8 diagonal cyan capacitor blocks
            goldCoreMb.AddBox(Vector3.zero, new Vector3(30f, 30f, 30f), Quaternion.identity, Color.white);
            Vector3[] cardinals =
            {
                new Vector3(26f, 0f, 0f), new Vector3(-26f, 0f, 0f),
                new Vector3(0f, 26f, 0f), new Vector3(0f, -26f, 0f),
                new Vector3(0f, 0f, 26f), new Vector3(0f, 0f, -26f)
            };
            for (int i = 0; i < cardinals.Length; i++)
            {
                cyanCoreMb.AddBox(cardinals[i], new Vector3(18f, 18f, 18f), Quaternion.identity, Color.white);
                cyanShellMb.AddBox(cardinals[i], new Vector3(24f, 24f, 24f), Quaternion.identity, Color.white);
            }

            // Outer staggered translucent voxel shell rotating slowly in the opposite direction
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 p = new Vector3(sx * 21f, sy * 21f, sz * 21f);
                goldCoreMb.AddBox(p, new Vector3(13f, 13f, 13f), Quaternion.identity, Color.white);
                goldShellMb.AddBox(p * 1.18f, new Vector3(18f, 18f, 18f), Quaternion.identity, Color.white);
            }

            SpawnMesh(innerRoot, "Solaris_LumenCoreCyan", cyanCoreMb, lumenCyanMat);
            SpawnMesh(innerRoot, "Solaris_LumenCoreGold", goldCoreMb, lumenGoldMat);
            SpawnMesh(outerRoot, "Solaris_LumenShellCyan", cyanShellMb, transCyanGlass);
            SpawnMesh(outerRoot, "Solaris_LumenShellGold", goldShellMb, transAmberBright);
        }

        public void Tick(float dt)
        {
            if (disposed) return;
            float step = Mathf.Clamp(dt, 0f, 0.1f);
            animTime += step;

            if (coreSpinner != null)
                coreSpinner.Rotate(new Vector3(0.25f, 1f, 0.15f).normalized, 9.5f * step, Space.Self);
            if (outerCoreSpinner != null)
                outerCoreSpinner.Rotate(new Vector3(-0.18f, 1f, 0.22f).normalized, -6.2f * step, Space.Self);

            float pulse = 0.5f + 0.5f * Mathf.Sin(animTime * 1.9f);
            if (lumenCyanMat != null)
                lumenCyanMat.color = Color.Lerp(ParseHex("#24d4e8"), ParseHex("#9effff"), pulse);
            if (lumenGoldMat != null)
                lumenGoldMat.color = Color.Lerp(ParseHex("#f2b63d"), ParseHex("#fff3b0"), 1f - pulse * 0.5f);
            if (beaconMat != null)
            {
                float blink = Mathf.Sin(animTime * 2.6f) > 0.15f ? 1f : 0.35f;
                beaconMat.color = ColBeaconCyan * blink;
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
