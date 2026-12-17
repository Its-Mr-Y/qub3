using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    /// <summary>
    /// Haven Mining World (sectorId: "quarry") centerpiece megastructure:
    /// "Haven Ore-Terrace Conservatory" — ~3,100m megalophobia-scale, ultra-high-detail
    /// voxel build matching haven_ore_terrace_conservatory_1797470988303.jpg.
    /// </summary>
    public sealed class NativeMegastructureHavenSanctuary : IDisposable
    {
        public const string SectorId = "quarry";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 0f, 0f);
        public static readonly Vector3 UnityOrigin = new Vector3(0f, 0f, 0f);

        // Uniform 1.48x megalophobia scale multiplier (~3,100m total span!)
        const float S = 1.48f;

        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        GameObject root;
        Transform outerRing;
        Transform innerRing;
        Transform asteroidBelt;
        float elapsed;

        // Logical concept-art coords (x: +Right, y: +Up, z: +Back / -Front) -> Unity world coords (scaled by S)
        static Vector3 Src(float x, float y, float z) { return new Vector3(-x * S, y * S, -z * S); }
        static Vector3 Sz(float x, float y, float z) { return new Vector3(x * S, y * S, z * S); }

        public NativeMegastructureHavenSanctuary(Transform parent)
        {
            try { Build(parent); }
            catch { Dispose(); throw; }
        }

        void Build(Transform parent)
        {
            root = new GameObject("Megastructure_HavenSanctuary");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = UnityOrigin;

            Material stoneMat = MakeLit("Haven_Stone", 0.05f, 0.84f);
            Material brassMat = MakeLit("Haven_Brass", 0.58f, 0.34f);
            Material foliageMat = MakeLit("Haven_Foliage", 0.02f, 0.88f);
            Material lanternMat = MakeGlow("Haven_LanternGlow", Hex("#ffe096"));
            Material seaGlassMat = MakeGlass("Haven_SeaGlass", new Color(0.54f, 0.86f, 0.82f, 0.34f));
            Material amberGlassMat = MakeGlass("Haven_AmberGlass", new Color(0.90f, 0.68f, 0.34f, 0.38f));
            Material vatGlassMat = MakeGlass("Haven_VatGlass", new Color(0.76f, 0.88f, 0.96f, 0.25f));
            Material crystalBlueMat = MakeGlow("Haven_CrystalBlue", Hex("#5cc2ff"));
            Material crystalGoldMat = MakeGlow("Haven_CrystalGold", Hex("#ffc04d"));
            Material crystalVioletMat = MakeGlow("Haven_CrystalViolet", Hex("#c274ff"));

            var stoneMb = new Mb();
            var brassMb = new Mb();
            var leafMb = new Mb();
            var glowMb = new Mb();
            var seaMb = new Mb();
            var amberMb = new Mb();
            var vatMb = new Mb();
            var blueMb = new Mb();
            var goldMb = new Mb();
            var violetMb = new Mb();

            // Rich, non-clipping aged travertine, antique bronze, botanical greens & timber palette
            Color ivoryLight = Hex("#b5aa96");
            Color ivoryMid = Hex("#9e927d");
            Color ivoryWarm = Hex("#8a7e69");
            Color paverTone = Hex("#948873");
            Color paverDark = Hex("#7d725f");
            Color stoneUnder = Hex("#696053");
            Color stoneDeep = Hex("#474139");
            Color astRockA = Hex("#635c54");
            Color astRockB = Hex("#4c4640");
            Color brassMain = Hex("#a68446");
            Color brassBright = Hex("#bd9a58");
            Color brassDark = Hex("#755b2c");
            Color roofTimber = Hex("#664e34");
            Color roofDark = Hex("#4a3723");
            Color woodPier = Hex("#8f7149");
            Color trunkCol = Hex("#523922");
            Color leafRich = Hex("#3c7333");
            Color leafBright = Hex("#5e913e");
            Color leafDark = Hex("#274d22");
            Color leafMoss = Hex("#4b783a");
            Color leafSun = Hex("#7da64b");
            Color leafAmber = Hex("#b38130");
            Color leafGold = Hex("#cc983f");
            Color lanternWarm = Hex("#ffdc8a");

            // ================================================================
            // 1. MULTI-TIERED CIRCULAR FLOATING ISLAND & ARCHITECTURAL CLIFF
            // ================================================================
            // Main island plateau (y = -58..0, r = 640)
            BuildSteppedCylinder(stoneMb, 0f, -58f, 0f, 640f, 58f, 32, paverTone, ivoryWarm);
            // Recessed dark stone promenade ring + outer stone parapet + bronze cornice bands
            BuildRingWall(stoneMb, 0f, 0f, 0f, 636f, 16f, 16f, 32, ivoryLight);
            BuildRingWall(stoneMb, 0f, 1f, 0f, 616f, 22f, 4f, 32, paverDark);
            BuildRingWall(brassMb, 0f, -10f, 0f, 648f, 10f, 12f, 32, brassMain);
            BuildRingWall(brassMb, 0f, -48f, 0f, 638f, 10f, 12f, 32, brassDark);

            // 48 fluted outer cliff pilasters + crenellated merlons + warm lit porthole bays
            for (int i = 0; i < 48; i++)
            {
                float a = (i / 48f) * Mathf.PI * 2f;
                float cx = Mathf.Cos(a) * 636f;
                float cz = Mathf.Sin(a) * 636f;
                Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                stoneMb.AddBoxRot(Src(cx, -26f, cz), Sz(22f, 74f, 24f), rot, i % 2 == 0 ? ivoryLight : ivoryMid);
                stoneMb.AddBoxRot(Src(cx, 15f, cz), Sz(16f, 12f, 18f), rot, ivoryLight);
                // Recessed warm porthole bay between every second pilaster
                if (i % 2 == 0)
                {
                    float wa = a + Mathf.PI / 48f;
                    Quaternion wrot = Quaternion.Euler(0f, -wa * Mathf.Rad2Deg, 0f);
                    stoneMb.AddBoxRot(Src(Mathf.Cos(wa) * 635f, -26f, Mathf.Sin(wa) * 635f), Sz(14f, 32f, 22f), wrot, stoneUnder);
                    glowMb.AddBoxRot(Src(Mathf.Cos(wa) * 640f, -26f, Mathf.Sin(wa) * 640f), Sz(8f, 18f, 14f), wrot, lanternWarm);
                }
            }

            // Stepped tapered masonry & craggy rock keel underneath (y = -58 down to -350)
            float[] keelRadii = { 590f, 525f, 450f, 370f, 285f, 205f, 130f, 72f, 32f };
            float[] keelH = { 32f, 34f, 36f, 36f, 36f, 34f, 32f, 28f, 24f };
            float ky = -58f;
            for (int k = 0; k < keelRadii.Length; k++)
            {
                ky -= keelH[k];
                Color kc = k < 2 ? ivoryWarm : (k < 5 ? stoneUnder : stoneDeep);
                BuildSteppedCylinder(stoneMb, 0f, ky, 0f, keelRadii[k], keelH[k] + 2f, k < 4 ? 24 : 14, kc, stoneDeep);
                if (k < 6)
                {
                    int ribs = 20;
                    for (int r = 0; r < ribs; r++)
                    {
                        float ra = (r / (float)ribs) * Mathf.PI * 2f + k * 0.13f;
                        stoneMb.AddBoxRot(Src(Mathf.Cos(ra) * keelRadii[k], ky + keelH[k] * 0.5f, Mathf.Sin(ra) * keelRadii[k]),
                            Sz(22f, keelH[k] + 8f, 22f), Quaternion.Euler(0f, -ra * Mathf.Rad2Deg, 0f), stoneUnder);
                    }
                }
            }

            // Tier 2 Terrace (y = 0..64, r = 475) + crenellated stone parapet + bronze molding + lush rim hedge
            BuildSteppedCylinder(stoneMb, -10f, 0f, 35f, 475f, 64f, 28, paverTone, ivoryMid);
            BuildRingWall(brassMb, -10f, 58f, 35f, 482f, 8f, 10f, 28, brassMain);
            BuildRingWall(stoneMb, -10f, 68f, 35f, 472f, 12f, 12f, 28, ivoryLight);
            BuildCrenellations(stoneMb, -10f, 78f, 35f, 472f, 36, 12f, 8f, 14f, ivoryLight);
            BuildRingWall(leafMb, -10f, 66f, 35f, 456f, 18f, 9f, 28, leafMoss);

            // Tier 3 Upper Sanctuary Terrace (y = 64..126, r = 325) + parapet + bronze trim + garden ring
            BuildSteppedCylinder(stoneMb, -5f, 64f, 45f, 325f, 62f, 24, paverTone, ivoryMid);
            BuildRingWall(brassMb, -5f, 120f, 45f, 332f, 8f, 10f, 24, brassBright);
            BuildRingWall(stoneMb, -5f, 130f, 45f, 322f, 10f, 12f, 24, ivoryLight);
            BuildCrenellations(stoneMb, -5f, 140f, 45f, 322f, 28, 10f, 7f, 12f, ivoryLight);
            BuildRingWall(leafMb, -5f, 128f, 45f, 306f, 16f, 9f, 24, leafRich);

            // ================================================================
            // 2. ALL 6 ULTRA-FINE STEPPED VOXEL BIODOMES (18-22 voxel glass layers!)
            // ================================================================
            // #1 GRAND BACK-LEFT CONSERVATORY DOME (Massive 276-unit / 408m radius skyline focal dome!)
            BuildBiodome(stoneMb, brassMb, leafMb, glowMb, seaMb,
                -122f, 118f, 222f, 276f, 22, false,
                ivoryLight, ivoryMid, brassMain, trunkCol, leafRich, leafBright, leafDark, leafSun, lanternWarm, 101);

            // #2 LARGE BACK-RIGHT CONSERVATORY DOME
            BuildBiodome(stoneMb, brassMb, leafMb, glowMb, seaMb,
                298f, 106f, 152f, 208f, 18, false,
                ivoryLight, ivoryMid, brassMain, trunkCol, leafRich, leafBright, leafDark, leafSun, lanternWarm, 202);

            // #3 SMALL BACK-CENTER DOME (tucked between #1 and #2)
            BuildBiodome(stoneMb, brassMb, leafMb, glowMb, seaMb,
                105f, 118f, 308f, 116f, 13, false,
                ivoryLight, ivoryMid, brassMain, trunkCol, leafRich, leafBright, leafDark, leafSun, lanternWarm, 303);

            // #4 LARGE FRONT-LEFT CONSERVATORY DOME
            BuildBiodome(stoneMb, brassMb, leafMb, glowMb, seaMb,
                -285f, 36f, -192f, 214f, 18, false,
                ivoryLight, ivoryMid, brassMain, trunkCol, leafRich, leafBright, leafDark, leafSun, lanternWarm, 404);

            // #5 SMALL MID-LEFT DOME (tucked behind/left of #4)
            BuildBiodome(stoneMb, brassMb, leafMb, glowMb, seaMb,
                -448f, 42f, -72f, 106f, 12, false,
                ivoryLight, ivoryMid, brassMain, trunkCol, leafRich, leafBright, leafDark, leafSun, lanternWarm, 505);

            // #6 WARM AMBER-GOLD FRONT-CENTER-LEFT DOME (with fluted cliff turret pedestal!)
            BuildBiodome(stoneMb, brassMb, leafMb, glowMb, amberMb,
                -98f, 26f, -382f, 132f, 14, true,
                ivoryLight, ivoryMid, brassBright, trunkCol, leafAmber, leafGold, roofTimber, leafGold, lanternWarm, 606);

            // ================================================================
            // 3. ALL 4 MONUMENTAL CRYSTAL SPECIMEN VATS (2 left + 2 right, 24+ crystal spires!)
            // ================================================================
            // Left-Front: Sapphire-Ice Blue Crystal Vat
            BuildCrystalVat(stoneMb, brassMb, glowMb, vatMb, blueMb,
                -535f, 18f, 40f, 90f, 250f,
                ivoryLight, ivoryMid, stoneUnder, brassMain, lanternWarm,
                Hex("#2f96ff"), Hex("#96e5ff"), 701);

            // Left-Back (taller): Warm Amber-Gold Crystal Vat
            BuildCrystalVat(stoneMb, brassMb, glowMb, vatMb, goldMb,
                -448f, 64f, 228f, 92f, 285f,
                ivoryLight, ivoryMid, stoneUnder, brassBright, lanternWarm,
                Hex("#ffa426"), Hex("#ffe68f"), 702);

            // Right-Front: Warm Amber-Gold Crystal Vat
            BuildCrystalVat(stoneMb, brassMb, glowMb, vatMb, goldMb,
                438f, 18f, -152f, 90f, 255f,
                ivoryLight, ivoryMid, stoneUnder, brassBright, lanternWarm,
                Hex("#ffa426"), Hex("#ffe68f"), 703);

            // Right-Back (taller): Amethyst-Violet Crystal Vat
            BuildCrystalVat(stoneMb, brassMb, glowMb, vatMb, violetMb,
                528f, 54f, 22f, 92f, 285f,
                ivoryLight, ivoryMid, stoneUnder, brassMain, lanternWarm,
                Hex("#a64dff"), Hex("#e6bcff"), 704);

            // ================================================================
            // 4. CENTRAL CLASSICAL ROTUNDA PAVILION, BRIDGES & LANDSCAPED PLAZA
            // ================================================================
            float rx = 5f, ry = 126f, rz = 12f;
            // Two-step circular classical podium + balustrade posts
            BuildSteppedCylinder(stoneMb, rx, ry, rz, 128f, 12f, 20, ivoryLight, ivoryMid);
            BuildSteppedCylinder(stoneMb, rx, ry + 12f, rz, 108f, 10f, 20, ivoryLight, paverTone);
            BuildRingWall(brassMb, rx, ry + 20f, rz, 112f, 4f, 5f, 20, brassBright);
            // 12 fluted classical colonnade pillars
            for (int c = 0; c < 12; c++)
            {
                float a = (c / 12f) * Mathf.PI * 2f + Mathf.PI / 12f;
                float px = rx + Mathf.Cos(a) * 72f;
                float pz = rz + Mathf.Sin(a) * 72f;
                stoneMb.AddBox(Src(px, ry + 60f, pz), Sz(11f, 76f, 11f), ivoryLight);
                brassMb.AddBox(Src(px, ry + 25f, pz), Sz(16f, 7f, 16f), brassMain);
                brassMb.AddBox(Src(px, ry + 96f, pz), Sz(18f, 9f, 18f), brassBright);
            }
            // Warm glowing golden interior hearth + perimeter floor lanterns
            glowMb.AddBox(Src(rx, ry + 42f, rz), Sz(32f, 38f, 32f), lanternWarm);
            for (int l = 0; l < 6; l++)
            {
                float a = (l / 6f) * Mathf.PI * 2f;
                glowMb.AddBox(Src(rx + Mathf.Cos(a) * 95f, ry + 24f, rz + Mathf.Sin(a) * 95f), Sz(8f, 10f, 8f), lanternWarm);
            }
            // Detailed overhanging cornice + 9-tier stepped bronze-and-ivory conical roof + tall spire finial
            BuildSteppedCylinder(stoneMb, rx, ry + 100f, rz, 98f, 12f, 12, ivoryLight, ivoryMid);
            BuildRingWall(brassMb, rx, ry + 110f, rz, 102f, 6f, 6f, 12, brassBright);
            float[] roofR = { 90f, 80f, 70f, 60f, 50f, 40f, 30f, 21f, 12f };
            for (int t = 0; t < roofR.Length; t++)
            {
                BuildSteppedCylinder(brassMb, rx, ry + 116f + t * 9f, rz, roofR[t], 9f, 12,
                    t % 2 == 0 ? brassBright : brassMain, brassDark);
            }
            brassMb.AddBox(Src(rx, ry + 216f, rz), Sz(7f, 48f, 7f), brassBright);
            glowMb.AddBox(Src(rx, ry + 240f, rz), Sz(10f, 10f, 10f), lanternWarm);

            // Two elevated balustraded ivory-and-bronze walkways linking Rotunda to Dome #1 & Dome #2
            AddWalkwayBridge(stoneMb, brassMb, -55f, ry + 10f, 112f, 44f, 155f, -32f, ivoryLight, brassMain);
            AddWalkwayBridge(stoneMb, brassMb, 145f, ry + 10f, 82f, 44f, 175f, 58f, ivoryLight, brassMain);

            // Lush landscaped garden terraces, stone curbs & 24+ sculpted voxel trees
            Vector3[] gardenBeds = {
                new Vector3(-135f, 126f, -32f), new Vector3(142f, 126f, -15f),
                new Vector3(178f, 126f, -92f),  new Vector3(-15f, 64f, -188f),
                new Vector3(105f, 64f, -205f),  new Vector3(-155f, 64f, -135f),
                new Vector3(252f, 64f, -138f),  new Vector3(26f, 4f, -432f),
                new Vector3(-22f, 4f, -495f),   new Vector3(362f, 4f, -262f),
                new Vector3(-188f, 4f, -438f),  new Vector3(208f, 126f, -165f)
            };
            for (int g = 0; g < gardenBeds.Length; g++)
            {
                Vector3 gb = gardenBeds[g];
                stoneMb.AddBox(Src(gb.x, gb.y + 3f, gb.z), Sz(88f, 6f, 70f), ivoryMid);
                leafMb.AddBox(Src(gb.x, gb.y + 7f, gb.z), Sz(78f, 8f, 60f), g % 2 == 0 ? leafRich : leafMoss);
                AddVoxelTree(leafMb, gb.x - 19f, gb.y + 11f, gb.z + 11f, 1.05f + (g % 3) * 0.22f, trunkCol, leafRich, leafBright, leafSun);
                AddVoxelTree(leafMb, gb.x + 20f, gb.y + 11f, gb.z - 12f, 0.88f + ((g + 1) % 3) * 0.22f, trunkCol, leafDark, leafBright, leafSun);
            }

            // ================================================================
            // 5. FRONT-RIGHT MINING VILLAGE, BALUSTRADED GRAND STAIRCASE & 3 PIERS
            // ================================================================
            // Upper grand staircase (Tier 3 -> Tier 2) with side stone balustrades
            for (int s = 0; s < 12; s++)
            {
                float sy = 124f - s * 5.2f;
                float sz = -160f - s * 8.2f;
                stoneMb.AddBox(Src(132f, sy, sz), Sz(56f, 8f, 12f), s % 2 == 0 ? ivoryLight : ivoryMid);
                stoneMb.AddBox(Src(102f, sy + 7f, sz), Sz(8f, 14f, 12f), ivoryLight);
                stoneMb.AddBox(Src(162f, sy + 7f, sz), Sz(8f, 14f, 12f), ivoryLight);
            }
            // Lower grand staircase (Tier 2 -> Tier 1 harbor promenade) with balustrades
            for (int s = 0; s < 12; s++)
            {
                float sy = 62f - s * 5.2f;
                float sz = -296f - s * 9.0f;
                stoneMb.AddBox(Src(162f, sy, sz), Sz(60f, 8f, 13f), s % 2 == 0 ? ivoryLight : ivoryMid);
                stoneMb.AddBox(Src(130f, sy + 7f, sz), Sz(8f, 14f, 13f), ivoryLight);
                stoneMb.AddBox(Src(194f, sy + 7f, sz), Sz(8f, 14f, 13f), ivoryLight);
            }

            // Detailed voxel gabled cottages with 5-step roofs, stone chimneys & glowing windows
            // Upper terrace row (Tier 2, y = 64)
            AddVoxelCottage(stoneMb, glowMb, 58f, 64f, -278f, 60f, 42f, 48f, 0f, ivoryLight, ivoryWarm, roofTimber, roofDark, lanternWarm);
            AddVoxelCottage(stoneMb, glowMb, 240f, 64f, -258f, 64f, 44f, 50f, 12f, ivoryMid, ivoryWarm, roofTimber, roofDark, lanternWarm);
            AddVoxelCottage(stoneMb, glowMb, 316f, 64f, -222f, 60f, 42f, 48f, 20f, ivoryLight, ivoryWarm, roofTimber, roofDark, lanternWarm);

            // Lower harbor terrace row (Tier 1, y = 0)
            AddVoxelCottage(stoneMb, glowMb, 74f, 0f, -432f, 64f, 44f, 50f, -6f, ivoryLight, ivoryWarm, roofTimber, roofDark, lanternWarm);
            AddVoxelCottage(stoneMb, glowMb, 146f, 0f, -418f, 60f, 42f, 48f, 0f, ivoryMid, ivoryWarm, roofTimber, roofDark, lanternWarm);
            AddVoxelCottage(stoneMb, glowMb, 246f, 0f, -384f, 64f, 44f, 50f, 14f, ivoryLight, ivoryWarm, roofTimber, roofDark, lanternWarm);
            AddVoxelCottage(stoneMb, glowMb, 324f, 0f, -338f, 60f, 42f, 48f, 24f, ivoryMid, ivoryWarm, roofTimber, roofDark, lanternWarm);
            AddVoxelCottage(stoneMb, glowMb, 378f, 0f, -285f, 54f, 38f, 44f, 32f, ivoryLight, ivoryWarm, roofTimber, roofDark, lanternWarm);

            // Classical terraced manor hall on the left upper terrace (between Dome #1 & Left-Back Vat)
            AddVoxelCottage(stoneMb, glowMb, -322f, 118f, 112f, 92f, 56f, 68f, -24f, ivoryLight, ivoryWarm, roofTimber, roofDark, lanternWarm);

            // 3 PROTRUDING Ivory-and-Timber Docking Piers jutting OUT over space from the front-right rim
            for (int p = 0; p < 3; p++)
            {
                float px = 142f + p * 98f;
                float pz = -640f + p * 38f;
                float yaw = 18f;
                Quaternion prot = Quaternion.Euler(0f, yaw, 0f);
                stoneMb.AddBoxRot(Src(px, -4f, pz), Sz(42f, 20f, 235f), prot, ivoryLight);
                stoneMb.AddBoxRot(Src(px, -24f, pz + 32f), Sz(28f, 24f, 138f), prot, stoneUnder);
                // Timber deck cross-planks + side mooring bollards
                for (int pl = -4; pl <= 4; pl++)
                {
                    Vector3 off = prot * Sz(0f, 8f, pl * 24f);
                    stoneMb.AddBoxRot(Src(px, -4f, pz) + off, Sz(52f, 6f, 13f), prot, woodPier);
                    if (pl % 2 == 0)
                    {
                        stoneMb.AddBoxRot(Src(px, -4f, pz) + prot * Sz(-22f, 13f, pl * 24f), Sz(7f, 10f, 7f), prot, ivoryMid);
                        stoneMb.AddBoxRot(Src(px, -4f, pz) + prot * Sz( 22f, 13f, pl * 24f), Sz(7f, 10f, 7f), prot, ivoryMid);
                    }
                }
                Vector3 tip = Src(px, 9f, pz) + prot * Sz(0f, 0f, 108f);
                stoneMb.AddBox(tip, Sz(18f, 22f, 18f), ivoryLight);
                glowMb.AddBox(tip + Sz(0f, 16f, 0f), Sz(12f, 12f, 12f), lanternWarm);
            }

            // ================================================================
            // 6. TWO ICONIC MACHINED RIBBED ANTIQUE-BRONZE ORBITAL HALO RINGS
            // ================================================================
            // Outer Equatorial Halo Ring (r = 965 * 1.48 = 1,428m radius -> 2,856m ring diameter!)
            var outObj = new GameObject("Haven_OuterBrassHalo");
            outObj.transform.SetParent(root.transform, false);
            outObj.transform.localRotation = Quaternion.Euler(6f, 0f, -4f);
            outerRing = outObj.transform;
            var outMb = new Mb();
            BuildMachinedBrassRing(outMb, 965f, 44f, 36f, 180, brassMain, brassBright, brassDark);
            Spawn(outerRing, "Haven_OuterBrassHaloMesh", outMb, brassMat);

            // Inner Tilted Meridian Ring: sweeps cleanly IN FRONT of the central rotunda & arches HIGH over Back-Right!
            var inObj = new GameObject("Haven_InnerBrassHalo");
            inObj.transform.SetParent(root.transform, false);
            inObj.transform.localPosition = Src(125f, 195f, 115f);
            inObj.transform.localRotation = Quaternion.Euler(19f, 0f, -15f);
            innerRing = inObj.transform;
            var inMb = new Mb();
            BuildMachinedBrassRing(inMb, 540f, 30f, 26f, 132, brassBright, brassMain, brassDark);
            Spawn(innerRing, "Haven_InnerBrassHaloMesh", inMb, brassMat);

            // ================================================================
            // 7. SCULPTED STEPPED-VOXEL ORE ASTEROIDS (Matching concept art!)
            // ================================================================
            var astObj = new GameObject("Haven_OreAsteroids");
            astObj.transform.SetParent(root.transform, false);
            asteroidBelt = astObj.transform;
            var astStoneMb = new Mb();
            var astBlueMb = new Mb();
            var astGoldMb = new Mb();
            var astVioletMb = new Mb();

            AddVoxelOreAsteroid(astStoneMb, astBlueMb,   -820f, -195f, -725f, 108f, astRockA, astRockB, Hex("#52b8ff"), 801);
            AddVoxelOreAsteroid(astStoneMb, astGoldMb,   -625f, -245f, -850f,  60f, astRockA, astRockB, Hex("#ffbe50"), 802);
            AddVoxelOreAsteroid(astStoneMb, astVioletMb,  755f, -195f, -690f, 102f, astRockA, astRockB, Hex("#c070ff"), 803);
            AddVoxelOreAsteroid(astStoneMb, astVioletMb,  900f, -155f, -515f,  52f, astRockA, astRockB, Hex("#c070ff"), 804);
            AddVoxelOreAsteroid(astStoneMb, astGoldMb,   -975f,  -80f, -335f,  62f, astRockA, astRockB, Hex("#ffbe50"), 805);
            AddVoxelOreAsteroid(astStoneMb, astBlueMb,    830f,  315f,  465f,  58f, astRockA, astRockB, Hex("#52b8ff"), 806);
            AddVoxelOreAsteroid(astStoneMb, astGoldMb,    615f,  360f,  585f,  38f, astRockA, astRockB, Hex("#ffbe50"), 807);

            Spawn(asteroidBelt, "Haven_OreAsteroidsStone", astStoneMb, stoneMat);
            Spawn(asteroidBelt, "Haven_OreAsteroidsBlue", astBlueMb, crystalBlueMat);
            Spawn(asteroidBelt, "Haven_OreAsteroidsGold", astGoldMb, crystalGoldMat);
            Spawn(asteroidBelt, "Haven_OreAsteroidsViolet", astVioletMb, crystalVioletMat);

            // Spawn main island batched meshes
            Spawn(root.transform, "Haven_StoneArchitecture", stoneMb, stoneMat);
            Spawn(root.transform, "Haven_BrassTrim", brassMb, brassMat);
            Spawn(root.transform, "Haven_BotanicalGardens", leafMb, foliageMat);
            Spawn(root.transform, "Haven_WarmLanterns", glowMb, lanternMat);
            Spawn(root.transform, "Haven_SeaGlassDomes", seaMb, seaGlassMat);
            Spawn(root.transform, "Haven_AmberDome", amberMb, amberGlassMat);
            Spawn(root.transform, "Haven_CrystalVatGlass", vatMb, vatGlassMat);
            Spawn(root.transform, "Haven_BlueCrystals", blueMb, crystalBlueMat);
            Spawn(root.transform, "Haven_GoldCrystals", goldMb, crystalGoldMat);
            Spawn(root.transform, "Haven_VioletCrystals", violetMb, crystalVioletMat);
        }

        // ====================================================================
        // ARCHITECTURAL VOXEL BUILDERS
        // ====================================================================

        static void BuildSteppedCylinder(Mb mb, float cx, float baseY, float cz, float radius, float height, int segs, Color topCol, Color sideCol)
        {
            mb.AddBox(Src(cx, baseY + height * 0.5f, cz), Sz(radius * 1.42f, height, radius * 1.42f), topCol);
            mb.AddBoxRot(Src(cx, baseY + height * 0.5f, cz), Sz(radius * 1.42f, height, radius * 1.42f), Quaternion.Euler(0f, 45f, 0f), topCol);
            float segLen = (2f * Mathf.PI * radius / segs) * 1.08f;
            float depth = radius * 0.24f;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                float rMid = radius - depth * 0.45f;
                Vector3 p = Src(cx + Mathf.Cos(a) * rMid, baseY + height * 0.5f, cz + Mathf.Sin(a) * rMid);
                Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                mb.AddBoxRot(p, Sz(depth, height, segLen), rot, i % 2 == 0 ? topCol : sideCol);
            }
        }

        static void BuildRingWall(Mb mb, float cx, float baseY, float cz, float radius, float thickness, float height, int segs, Color col)
        {
            float segLen = (2f * Mathf.PI * radius / segs) * 1.06f;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                Vector3 p = Src(cx + Mathf.Cos(a) * radius, baseY + height * 0.5f, cz + Mathf.Sin(a) * radius);
                Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                mb.AddBoxRot(p, Sz(thickness, height, segLen), rot, col);
            }
        }

        static void BuildCrenellations(Mb mb, float cx, float baseY, float cz, float radius, int count, float w, float h, float d, Color col)
        {
            for (int i = 0; i < count; i++)
            {
                float a = (i / (float)count) * Mathf.PI * 2f;
                Vector3 p = Src(cx + Mathf.Cos(a) * radius, baseY, cz + Mathf.Sin(a) * radius);
                mb.AddBoxRot(p, Sz(w, h, d), Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f), col);
            }
        }

        static void BuildMachinedBrassRing(Mb mb, float radius, float width, float height, int segs, Color mainCol, Color brightCol, Color darkCol)
        {
            float segLen = (2f * Mathf.PI * radius / segs) * 1.08f;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                Vector3 p = Src(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                // Continuous recessed dark-bronze center core channel
                mb.AddBoxRot(p, Sz(width * 0.80f, height * 0.80f, segLen), rot, darkCol);
                // Raised top/bottom notched voxel rib flange
                mb.AddBoxRot(p, Sz(width * 1.08f, height * 1.10f, segLen * 0.62f), rot, i % 2 == 0 ? mainCol : brightCol);
                // Subtle outer stepped cap block for rich gear-tooth silhouette
                mb.AddBoxRot(p + rot * Sz(width * 0.20f, height * 0.22f, 0f), Sz(width * 0.72f, height * 0.62f, segLen * 0.48f), rot, brightCol);
            }
        }

        static void AddWalkwayBridge(Mb stoneMb, Mb brassMb, float cx, float cy, float cz, float w, float len, float yawDeg, Color stoneCol, Color brassCol)
        {
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 c = Src(cx, cy, cz);
            stoneMb.AddBoxRot(c, Sz(w, 14f, len), rot, stoneCol);
            // Side stone balustrades & brass handrails
            stoneMb.AddBoxRot(c + rot * Sz(-w * 0.44f, 11f, 0f), Sz(6f, 12f, len), rot, stoneCol);
            stoneMb.AddBoxRot(c + rot * Sz( w * 0.44f, 11f, 0f), Sz(6f, 12f, len), rot, stoneCol);
            brassMb.AddBoxRot(c + rot * Sz(-w * 0.44f, 18f, 0f), Sz(8f, 4f, len), rot, brassCol);
            brassMb.AddBoxRot(c + rot * Sz( w * 0.44f, 18f, 0f), Sz(8f, 4f, len), rot, brassCol);
        }

        static void BuildBiodome(
            Mb stoneMb, Mb brassMb, Mb leafMb, Mb glowMb, Mb glassMb,
            float cx, float baseY, float cz, float radius, int layers, bool isAmber,
            Color ivoryLight, Color ivoryMid, Color brassCol, Color trunkCol,
            Color leafA, Color leafB, Color leafC, Color leafD, Color lanternCol, int seed)
        {
            // 1. Fluted Circular Stone Plinth + Bronze Cornices + Warm Lit Base Arches
            float plinthH = radius * 0.25f;
            BuildSteppedCylinder(stoneMb, cx, baseY, cz, radius * 1.04f, plinthH, 24, ivoryLight, ivoryMid);
            BuildRingWall(brassMb, cx, baseY + plinthH - 6f, cz, radius * 1.07f, 10f, 12f, 24, brassCol);
            BuildRingWall(brassMb, cx, baseY + 6f, cz, radius * 1.06f, 8f, 10f, 24, brassCol);

            int pilasters = 16;
            for (int i = 0; i < pilasters; i++)
            {
                float a = (i / (float)pilasters) * Mathf.PI * 2f;
                Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                stoneMb.AddBoxRot(Src(cx + Mathf.Cos(a) * radius * 1.05f, baseY + plinthH * 0.52f, cz + Mathf.Sin(a) * radius * 1.05f),
                    Sz(13f, plinthH + 10f, 15f), rot, ivoryLight);
                if (i % 2 == 0)
                {
                    float wa = a + Mathf.PI / pilasters;
                    glowMb.AddBoxRot(Src(cx + Mathf.Cos(wa) * radius * 1.05f, baseY + plinthH * 0.48f, cz + Mathf.Sin(wa) * radius * 1.05f),
                        Sz(8f, plinthH * 0.42f, 12f), Quaternion.Euler(0f, -wa * Mathf.Rad2Deg, 0f), lanternCol);
                }
            }

            // Grand Glowing Arched Golden Entry Portal facing center (0,0,0)
            float toCenterA = Mathf.Atan2(-cz, -cx);
            Vector3 portalPos = Src(cx + Mathf.Cos(toCenterA) * radius * 1.03f, baseY + plinthH * 0.58f, cz + Mathf.Sin(toCenterA) * radius * 1.03f);
            Quaternion portalRot = Quaternion.Euler(0f, -toCenterA * Mathf.Rad2Deg, 0f);
            stoneMb.AddBoxRot(portalPos, Sz(26f, plinthH * 1.24f, radius * 0.28f), portalRot, ivoryLight);
            brassMb.AddBoxRot(portalPos + Sz(0f, plinthH * 0.56f, 0f), Sz(30f, 10f, radius * 0.30f), portalRot, brassCol);
            glowMb.AddBoxRot(portalPos, Sz(30f, plinthH * 0.84f, radius * 0.16f), portalRot, lanternCol);

            // 2. Lush Multi-Tiered Terraced Voxel Garden, Trees, Arches & Lanterns INSIDE the dome
            float gardenBase = baseY + plinthH;
            int tiers = radius > 165f ? 4 : 2;
            for (int t = 0; t < tiers; t++)
            {
                float tr = radius * (0.84f - t * 0.20f);
                float ty = gardenBase + t * (radius * 0.16f);
                BuildSteppedCylinder(stoneMb, cx, ty, cz, tr, 9f, 16, ivoryMid, ivoryMid);
                BuildSteppedCylinder(leafMb, cx, ty + 9f, cz, tr * 0.94f, 8f, 16, t % 2 == 0 ? leafA : leafB, leafC);

                int treeCount = Math.Max(5, (int)(tr / 21f));
                for (int k = 0; k < treeCount; k++)
                {
                    float a = (k / (float)treeCount) * Mathf.PI * 2f + t * 0.55f + seed * 0.1f;
                    float dist = tr * 0.68f;
                    float tx = cx + Mathf.Cos(a) * dist;
                    float tz = cz + Mathf.Sin(a) * dist;
                    float sc = (radius / 185f) * (0.72f + ((k + t) % 3) * 0.22f);
                    AddVoxelTree(leafMb, tx, ty + 17f, tz, sc, trunkCol, k % 2 == 0 ? leafA : leafC, leafB, leafD);
                    if (k % 2 == 0)
                        glowMb.AddBox(Src(tx, ty + 28f, tz), Sz(10f, 10f, 10f), lanternCol);
                }
            }
            float topY = gardenBase + tiers * (radius * 0.16f);
            AddVoxelTree(leafMb, cx, topY, cz, (radius / 145f) * 1.25f, trunkCol, leafA, leafB, leafD);
            glowMb.AddBox(Src(cx, topY + 26f, cz), Sz(15f, 15f, 15f), lanternCol);

            // 3. ULTRA-FINE HOLLOW STEPPED VOXEL GLASS HEMISPHERE SHELL (18-22 layers!)
            float domeH = radius * 1.00f;
            float layerH = domeH / layers;
            float wallThick = Mathf.Clamp(radius * 0.052f, 6f, 13f);
            Color glassCol = isAmber ? new Color(0.94f, 0.76f, 0.40f, 1f) : new Color(0.60f, 0.89f, 0.85f, 1f);

            for (int l = 0; l < layers; l++)
            {
                float t0 = (l + 0.5f) / layers;
                float phi = t0 * (Mathf.PI * 0.48f);
                float rLayer = Mathf.Cos(phi) * radius;
                float yLayer = gardenBase + Mathf.Sin(phi) * domeH;
                if (rLayer < wallThick * 1.5f)
                {
                    glassMb.AddBox(Src(cx, yLayer, cz), Sz(rLayer * 2.1f, layerH * 0.96f, rLayer * 2.1f), glassCol);
                    continue;
                }
                int segs = Math.Max(12, Mathf.RoundToInt((rLayer / radius) * 38f));
                float segLen = (2f * Mathf.PI * rLayer / segs) * 1.03f;
                for (int s = 0; s < segs; s++)
                {
                    float a = (s / (float)segs) * Mathf.PI * 2f + (l % 2) * (Mathf.PI / segs);
                    Vector3 p = Src(cx + Mathf.Cos(a) * rLayer, yLayer, cz + Mathf.Sin(a) * rLayer);
                    Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                    glassMb.AddBoxRot(p, Sz(wallThick, layerH * 0.95f, segLen), rot, glassCol);
                }
            }
            glassMb.AddBox(Src(cx, gardenBase + domeH + layerH * 0.25f, cz),
                Sz(radius * 0.30f, layerH * 0.85f, radius * 0.30f), glassCol);
        }

        static void BuildCrystalVat(
            Mb stoneMb, Mb brassMb, Mb glowMb, Mb glassMb, Mb crystalMb,
            float cx, float baseY, float cz, float radius, float glassH,
            Color ivoryLight, Color ivoryMid, Color stoneUnder, Color brassCol, Color lanternCol,
            Color crystalMain, Color crystalBright, int seed)
        {
            // 1. Detailed Fluted Stone Pedestal + Recessed Warm Arched Windows
            float pedH = 92f;
            BuildSteppedCylinder(stoneMb, cx, baseY, cz, radius * 1.16f, pedH, 16, ivoryLight, ivoryMid);
            BuildRingWall(brassMb, cx, baseY + pedH - 6f, cz, radius * 1.20f, 9f, 10f, 16, brassCol);
            BuildRingWall(brassMb, cx, baseY + 8f, cz, radius * 1.19f, 8f, 10f, 16, brassCol);
            for (int w = 0; w < 8; w++)
            {
                float a = (w / 8f) * Mathf.PI * 2f;
                Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                stoneMb.AddBoxRot(Src(cx + Mathf.Cos(a) * radius * 1.17f, baseY + pedH * 0.5f, cz + Mathf.Sin(a) * radius * 1.17f),
                    Sz(12f, 44f, 10f), rot, ivoryLight);
                float wa = a + Mathf.PI / 8f;
                Quaternion wrot = Quaternion.Euler(0f, -wa * Mathf.Rad2Deg, 0f);
                glowMb.AddBoxRot(Src(cx + Mathf.Cos(wa) * radius * 1.17f, baseY + pedH * 0.5f, cz + Mathf.Sin(wa) * radius * 1.17f),
                    Sz(10f, 30f, 18f), wrot, lanternCol);
            }

            // 2. Dense Multi-Tiered Starburst Glowing Crystal Cluster (24+ tapered voxel crystal spires!)
            float chamberBase = baseY + pedH;
            // Rocky crystal base mound
            BuildSteppedCylinder(stoneMb, cx, chamberBase, cz, radius * 0.68f, 18f, 10, stoneUnder, stoneUnder);
            // Tall central tiered crystal obelisk
            crystalMb.AddBox(Src(cx, chamberBase + glassH * 0.38f, cz), Sz(radius * 0.40f, glassH * 0.72f, radius * 0.40f), crystalMain);
            crystalMb.AddBoxRot(Src(cx, chamberBase + glassH * 0.46f, cz), Sz(radius * 0.28f, glassH * 0.86f, radius * 0.28f), Quaternion.Euler(0f, 45f, 0f), crystalBright);
            crystalMb.AddBox(Src(cx, chamberBase + glassH * 0.88f, cz), Sz(radius * 0.16f, glassH * 0.14f, radius * 0.16f), Color.Lerp(crystalBright, Color.white, 0.35f));

            // 22 angled radiating crystal prongs (inner tall ring + outer flared shard ring)
            for (int c = 0; c < 22; c++)
            {
                bool outer = c >= 10;
                float a = ((outer ? (c - 10) / 12f : c / 10f)) * Mathf.PI * 2f + seed * 0.37f + (outer ? 0.26f : 0f);
                float tilt = outer ? (28f + (c % 4) * 9f) : (12f + (c % 3) * 7f);
                float shardH = glassH * (outer ? (0.28f + ((c * 5 + seed) % 5) * 0.065f) : (0.50f + ((c * 3 + seed) % 5) * 0.068f));
                float shardW = radius * (outer ? (0.14f + (c % 3) * 0.04f) : (0.18f + (c % 3) * 0.04f));
                float dist = radius * (outer ? 0.36f : 0.20f);
                Vector3 dir = new Vector3(-Mathf.Cos(a), 0f, -Mathf.Sin(a));
                Quaternion q = Quaternion.AngleAxis(tilt, Vector3.Cross(Vector3.up, dir)) * Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                Vector3 pos = Src(cx + Mathf.Cos(a) * dist, chamberBase + 10f + shardH * 0.46f, cz + Mathf.Sin(a) * dist);
                crystalMb.AddBoxRot(pos, Sz(shardW, shardH, shardW), q, c % 2 == 0 ? crystalMain : crystalBright);
                // Tapered glowing crystal tip
                Vector3 tipDir = q * Vector3.up;
                crystalMb.AddBoxRot(pos + tipDir * (shardH * 0.52f * S), Sz(shardW * 0.60f, shardH * 0.20f, shardW * 0.60f), q, Color.Lerp(crystalBright, Color.white, 0.28f));
            }

            // 3. Faceted 24-Sided Cylindrical Clear Glass Chamber + 8 slender bronze vertical mullions
            Color vatTint = new Color(0.80f, 0.90f, 0.97f, 1f);
            BuildRingWall(glassMb, cx, chamberBase, cz, radius * 0.98f, 6f, glassH, 24, vatTint);
            for (int m = 0; m < 8; m++)
            {
                float a = (m / 8f) * Mathf.PI * 2f;
                Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                brassMb.AddBoxRot(Src(cx + Mathf.Cos(a) * radius * 1.01f, chamberBase + glassH * 0.5f, cz + Mathf.Sin(a) * radius * 1.01f),
                    Sz(6f, glassH, 6f), rot, brassCol);
            }

            // 4. Stepped Circular Ivory & Bronze Domed Cap with Rim Vent Louvers
            float capBase = chamberBase + glassH;
            BuildSteppedCylinder(stoneMb, cx, capBase, cz, radius * 1.15f, 20f, 16, ivoryLight, ivoryMid);
            BuildRingWall(brassMb, cx, capBase + 4f, cz, radius * 1.19f, 8f, 10f, 16, brassCol);
            BuildCrenellations(stoneMb, cx, capBase + 22f, cz, radius * 1.12f, 16, 10f, 8f, 12f, ivoryLight);
            BuildSteppedCylinder(stoneMb, cx, capBase + 20f, cz, radius * 0.90f, 18f, 16, ivoryLight, ivoryMid);
            BuildSteppedCylinder(brassMb, cx, capBase + 38f, cz, radius * 0.62f, 12f, 12, brassCol, brassCol);
            BuildSteppedCylinder(stoneMb, cx, capBase + 50f, cz, radius * 0.36f, 8f, 8, ivoryLight, ivoryMid);
        }

        static void AddVoxelTree(Mb leafMb, float x, float y, float z, float scale, Color trunkCol, Color leafDark, Color leafBright, Color leafSun)
        {
            float th = 22f * scale;
            leafMb.AddBox(Src(x, y + th * 0.5f, z), Sz(6.5f * scale, th, 6.5f * scale), trunkCol);
            leafMb.AddBox(Src(x, y + th + 8f * scale, z), Sz(28f * scale, 16f * scale, 28f * scale), leafDark);
            leafMb.AddBox(Src(x + 4f * scale, y + th + 18f * scale, z - 3f * scale), Sz(21f * scale, 13f * scale, 21f * scale), leafBright);
            leafMb.AddBox(Src(x - 3f * scale, y + th + 26f * scale, z + 2f * scale), Sz(13f * scale, 9f * scale, 13f * scale), leafSun);
        }

        static void AddVoxelCottage(
            Mb stoneMb, Mb glowMb, float x, float baseY, float z,
            float w, float h, float d, float yawDeg,
            Color wallCol, Color baseCol, Color roofCol, Color roofDark, Color winCol)
        {
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 c = Src(x, baseY + h * 0.5f, z);
            // Stone foundation plinth + main wall
            stoneMb.AddBoxRot(Src(x, baseY + 5f, z), Sz(w + 6f, 10f, d + 6f), rot, baseCol);
            stoneMb.AddBoxRot(c, Sz(w, h, d), rot, wallCol);
            // 5-tier stepped pitched voxel shingle gable roof
            stoneMb.AddBoxRot(Src(x, baseY + h + 4f, z), Sz(w + 12f, 8f, d + 10f), rot, roofCol);
            stoneMb.AddBoxRot(Src(x, baseY + h + 11f, z), Sz(w * 0.86f, 7f, d + 8f), rot, roofDark);
            stoneMb.AddBoxRot(Src(x, baseY + h + 18f, z), Sz(w * 0.66f, 7f, d + 5f), rot, roofCol);
            stoneMb.AddBoxRot(Src(x, baseY + h + 25f, z), Sz(w * 0.44f, 7f, d + 2f), rot, roofDark);
            stoneMb.AddBoxRot(Src(x, baseY + h + 31f, z), Sz(w * 0.22f, 6f, d), rot, roofCol);
            // Stone chimney
            stoneMb.AddBoxRot(c + rot * Sz(w * 0.28f, h * 0.5f + 22f, d * 0.18f), Sz(9f, 22f, 9f), rot, baseCol);
            // Warm glowing multi-pane windows + arched doorway
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 w1 = c + rot * Sz(-w * 0.24f, 1f, side * (d * 0.51f));
                Vector3 w2 = c + rot * Sz( w * 0.24f, 1f, side * (d * 0.51f));
                Vector3 door = c + rot * Sz(0f, -h * 0.22f, side * (d * 0.51f));
                glowMb.AddBoxRot(w1, Sz(11f, 12f, 4f), rot, winCol);
                glowMb.AddBoxRot(w2, Sz(11f, 12f, 4f), rot, winCol);
                glowMb.AddBoxRot(door, Sz(10f, 18f, 4f), rot, winCol);
            }
        }

        static void AddVoxelOreAsteroid(Mb stoneMb, Mb oreMb, float x, float y, float z, float r, Color stoneA, Color stoneB, Color oreCol, int seed)
        {
            Vector3 center = Src(x, y, z);
            int half = 4;
            float vox = (r * S) / 4.0f;
            for (int ix = -half; ix <= half; ix++)
            for (int iy = -half; iy <= half; iy++)
            for (int iz = -half; iz <= half; iz++)
            {
                float d2 = ix * ix + iy * iy + iz * iz;
                int h = ((ix * 73856093) ^ (iy * 19349663) ^ (iz * 83492791) ^ (seed * 2654435)) & 15;
                float thresh = 14.5f + (h - 7.5f) * 0.30f;
                if (d2 > thresh || d2 < 7.5f) continue;
                Vector3 vp = center + new Vector3(ix * vox, iy * vox, iz * vox);
                stoneMb.AddBox(vp, new Vector3(vox * 1.02f, vox * 1.02f, vox * 1.02f), ((ix + iy + iz) & 1) == 0 ? stoneA : stoneB);
            }
            Vector3[] dirs = {
                new Vector3(0f, 1f, 0f), new Vector3(0.82f, 0.45f, 0.22f), new Vector3(-0.78f, 0.35f, 0.52f),
                new Vector3(0.45f, -0.58f, 0.68f), new Vector3(-0.62f, -0.45f, -0.64f),
                new Vector3(0.18f, 0.22f, 0.95f), new Vector3(-0.25f, -0.88f, 0.35f)
            };
            for (int i = 0; i < dirs.Length; i++)
            {
                Vector3 d = dirs[i].normalized;
                Vector3 p = center + d * (r * S * 0.96f);
                Quaternion q = Quaternion.LookRotation(d, Vector3.up);
                oreMb.AddBoxRot(p, Sz(r * 0.17f, r * 0.17f, r * 0.48f), q, oreCol);
                oreMb.AddBoxRot(p + d * (r * S * 0.12f), Sz(r * 0.10f, r * 0.10f, r * 0.34f), q, Color.Lerp(oreCol, Color.white, 0.35f));
            }
        }

        public void Tick(float dt)
        {
            if (root == null) return;
            elapsed += Mathf.Clamp(dt, 0f, 0.1f);
            if (outerRing != null) outerRing.localRotation = Quaternion.Euler(6f, elapsed * 0.85f, -4f);
            if (innerRing != null) innerRing.localRotation = Quaternion.Euler(19f, -elapsed * 1.4f, -15f);
            if (asteroidBelt != null) asteroidBelt.localRotation = Quaternion.Euler(0f, elapsed * 0.25f, 0f);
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
            ownedMeshes.Clear();
            ownedMaterials.Clear();
            if (root != null) { root.SetActive(false); SafeDestroy(root); root = null; }
        }

        void Spawn(Transform parent, string name, Mb mb, Material mat)
        {
            Mesh mesh = mb.Build(name);
            ownedMeshes.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        Material MakeLit(string name, float metal, float rough)
        {
            var sh = Shader.Find("QUB3/OriginalVertexLit") ?? Shader.Find("Standard");
            var m = new Material(sh) { name = name };
            if (m.HasProperty("_Standard")) m.SetFloat("_Standard", 1f);
            if (m.HasProperty("_Metalness")) m.SetFloat("_Metalness", metal);
            if (m.HasProperty("_Roughness")) m.SetFloat("_Roughness", rough);
            if (m.HasProperty("_FogScale")) m.SetFloat("_FogScale", 0.25f); ownedMaterials.Add(m);
            return m;
        }

        Material MakeGlow(string name, Color col)
        {
            var sh = Shader.Find("QUB3/OriginalVertexGlow") ?? Shader.Find("Unlit/Color");
            var m = new Material(sh) { name = name };
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            if (m.HasProperty("_FogScale")) m.SetFloat("_FogScale", 0.25f); ownedMaterials.Add(m);
            return m;
        }

        Material MakeGlass(string name, Color col)
        {
            var sh = Shader.Find("QUB3/CreatureTransparent") ?? Shader.Find("Unlit/Color");
            var m = new Material(sh) { name = name };
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            if (m.HasProperty("_Unlit")) m.SetFloat("_Unlit", 0f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 2f);
            m.renderQueue = 3000;
            if (m.HasProperty("_FogScale")) m.SetFloat("_FogScale", 0.25f); ownedMaterials.Add(m);
            return m;
        }

        static Color Hex(string h)
        {
            Color c;
            return ColorUtility.TryParseHtmlString(h, out c) ? c : Color.white;
        }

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
                    int b = verts.Count;
                    Vector3 n = r * FaceN[f];
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 lv = FaceV[f, k];
                        verts.Add(c + r * new Vector3(lv.x * s.x, lv.y * s.y, lv.z * s.z));
                        norms.Add(n);
                        cols.Add(col);
                    }
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                    tris.Add(b); tris.Add(b + 3); tris.Add(b + 2);
                }
            }

            public Mesh Build(string name)
            {
                var m = new Mesh { name = name };
                if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
                m.SetVertices(verts);
                m.SetNormals(norms);
                m.SetColors(cols);
                m.SetTriangles(tris, 0);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
