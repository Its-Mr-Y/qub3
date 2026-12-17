using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // QUB3 v32.5 Special Megastructure — Haven (`quarry`, Peaceful Mining Sanctuary):
    // "Haven Ore-Terrace & Sunlit Conservatory"
    // Warm cream-white, sandstone, and brushed-brass terraced orbital guild sanctuary
    // encircled by slowly counter-rotating golden mineral-sifter rings, crowned with
    // Hub-style translucent aqua-teal & honey-amber botanical conservatory domes (green
    // voxel trees inside), four giant translucent crystal ore-sorting silos (Lumen blue,
    // Pyrene amber, Qubite violet), and cozy warm-lit dockside porches. Zero weapons/menace.
    //
    // Coordinates authored in right-handed SOURCE space and converted via Src(x, y, z) = (x, y, -z).
    public sealed class NativeMegastructureHavenSanctuary : IDisposable
    {
        public const string SectorId = "quarry";
        public const string LandmarkName = "Haven Ore-Terrace & Sunlit Conservatory";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 90f, -260f);

        static readonly Color ColCreamStone = ParseHex("#e6dcc8");
        static readonly Color ColSandstone = ParseHex("#c9b694");
        static readonly Color ColWarmSlate = ParseHex("#635b52");
        static readonly Color ColBrushedBrass = ParseHex("#d4a448");
        static readonly Color ColDarkWood = ParseHex("#6b4c35");
        static readonly Color ColFoliageDark = ParseHex("#2f7044");
        static readonly Color ColFoliageBright = ParseHex("#54a85a");
        static readonly Color ColHearthWarm = ParseHex("#ffdb88");
        static readonly Color ColLumenBlue = ParseHex("#48d8ff");
        static readonly Color ColPyreneAmber = ParseHex("#ffb842");
        static readonly Color ColQubiteViolet = ParseHex("#b85cff");

        readonly GameObject root;
        readonly Transform outerRingPivot;
        readonly Transform tiltedRingPivot;
        readonly Material lumenGlowMat;
        readonly Material pyreneGlowMat;
        readonly Material qubiteGlowMat;
        readonly Material hearthGlowMat;
        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        float animTime;
        bool disposed;

        public GameObject Root { get { return root; } }

        public NativeMegastructureHavenSanctuary(Transform parent)
        {
            root = new GameObject("Megastructure_quarry_HavenSanctuary");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = Src(SourceOrigin.x, SourceOrigin.y, SourceOrigin.z);

            try
            {
                Material stoneMat = MakeLitMaterial(0.18f, 0.72f);
                Material brassMat = MakeLitMaterial(0.76f, 0.34f);
                Material foliageMat = MakeLitMaterial(0.08f, 0.88f);
                hearthGlowMat = MakeGlowMaterial(ColHearthWarm);
                lumenGlowMat = MakeGlowMaterial(ColLumenBlue);
                pyreneGlowMat = MakeGlowMaterial(ColPyreneAmber);
                qubiteGlowMat = MakeGlowMaterial(ColQubiteViolet);

                // Hub-style translucent sunlit aqua-teal conservatory domes, honey-amber dome & clear crystal silos
                Material transAquaDome = MakeTranslucentMaterial(WithAlpha(ParseHex("#62e2dc"), 0.38f), false, false);
                Material transHoneyDome = MakeTranslucentMaterial(WithAlpha(ParseHex("#f2b44c"), 0.42f), false, false);
                Material transSiloGlass = MakeTranslucentMaterial(WithAlpha(ParseHex("#c8f4ff"), 0.32f), true, false);

                var stoneMb = new VoxelMeshBuilder();
                var brassMb = new VoxelMeshBuilder();
                var foliageMb = new VoxelMeshBuilder();
                var hearthMb = new VoxelMeshBuilder();
                var lumenMb = new VoxelMeshBuilder();
                var pyreneMb = new VoxelMeshBuilder();
                var qubiteMb = new VoxelMeshBuilder();
                var aquaGlassMb = new VoxelMeshBuilder();
                var honeyGlassMb = new VoxelMeshBuilder();
                var siloGlassMb = new VoxelMeshBuilder();

                BuildTerracedSanctuaryIsland(stoneMb, brassMb, foliageMb, hearthMb);
                BuildCentralGazeboPavilion(stoneMb, brassMb, hearthMb);
                BuildTranslucentConservatoryDomes(stoneMb, brassMb, foliageMb, hearthMb, aquaGlassMb, honeyGlassMb);
                BuildCrystalOreSortingSilos(stoneMb, brassMb, lumenMb, pyreneMb, qubiteMb, siloGlassMb);
                BuildCozyGuildVillageAndDocks(stoneMb, brassMb, foliageMb, hearthMb);

                SpawnMesh(root.transform, "Haven_TerraceStone", stoneMb, stoneMat);
                SpawnMesh(root.transform, "Haven_BrushedBrass", brassMb, brassMat);
                SpawnMesh(root.transform, "Haven_ConservatoryFoliage", foliageMb, foliageMat);
                SpawnMesh(root.transform, "Haven_WarmHearthLights", hearthMb, hearthGlowMat);
                SpawnMesh(root.transform, "Haven_LumenCrystals", lumenMb, lumenGlowMat);
                SpawnMesh(root.transform, "Haven_PyreneCrystals", pyreneMb, pyreneGlowMat);
                SpawnMesh(root.transform, "Haven_QubiteCrystals", qubiteMb, qubiteGlowMat);
                SpawnMesh(root.transform, "Haven_TranslucentAquaDomes", aquaGlassMb, transAquaDome);
                SpawnMesh(root.transform, "Haven_TranslucentHoneyDome", honeyGlassMb, transHoneyDome);
                SpawnMesh(root.transform, "Haven_TranslucentOreSilos", siloGlassMb, transSiloGlass);

                // Two graceful slowly counter-rotating golden voxel mineral-sifter rings!
                var outerGo = new GameObject("Haven_OuterSifterRing");
                outerGo.transform.SetParent(root.transform, false);
                outerGo.transform.localPosition = new Vector3(0f, -6f, 0f);
                outerRingPivot = outerGo.transform;
                BuildGoldenSifterRing(outerRingPivot, 315f, 16f, brassMat);

                var tiltGo = new GameObject("Haven_TiltedSifterRing");
                tiltGo.transform.SetParent(root.transform, false);
                tiltGo.transform.localPosition = new Vector3(0f, 34f, 0f);
                tiltGo.transform.localRotation = Quaternion.Euler(24f, 18f, -14f);
                tiltedRingPivot = tiltGo.transform;
                BuildGoldenSifterRing(tiltedRingPivot, 255f, 11f, brassMat);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void BuildTerracedSanctuaryIsland(
            VoxelMeshBuilder stone,
            VoxelMeshBuilder brass,
            VoxelMeshBuilder foliage,
            VoxelMeshBuilder hearth)
        {
            // Sculpted octagonal stepped cream-and-sandstone orbital sanctuary island (diameter ~480m)
            const int sides = 16;
            float[] tierRs = { 232f, 205f, 168f, 116f };
            float[] tierYs = { -16f, 14f, 40f, 64f };
            float[] tierHs = { 30f, 26f, 24f, 16f };

            for (int t = 0; t < tierRs.Length; t++)
            {
                float r = tierRs[t];
                float y = tierYs[t];
                float h = tierHs[t];
                // Main stepped cylindrical-voxel terrace slab (approximated via rotated overlapping slabs)
                for (int i = 0; i < 4; i++)
                {
                    Quaternion rot = Quaternion.Euler(0f, i * 45f, 0f);
                    stone.AddBox(new Vector3(0f, y, 0f), new Vector3(r * 1.92f, h, r * 0.80f), rot, (t % 2 == 0) ? ColCreamStone : ColSandstone);
                }
                // Warm brass trim band + perimeter parapet around each terrace step
                for (int i = 0; i < sides; i++)
                {
                    float a = i * (Mathf.PI * 2f / sides);
                    float segW = (Mathf.PI * 2f * r) / sides + 2f;
                    Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    Quaternion rot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                    brass.AddBox(dir * (r + 1f) + new Vector3(0f, y + h * 0.5f - 2f, 0f), new Vector3(segW, 4.5f, 6f), rot, ColBrushedBrass);
                    if (t == 0 && i % 2 == 0)
                        hearth.AddBox(dir * (r + 4.5f) + new Vector3(0f, y, 0f), new Vector3(12f, 5f, 2f), rot, Color.white);
                }
            }

            // Tapered stone-and-slate sculpted underside hull keel (y = -32..-108m)
            for (int k = 0; k < 4; k++)
            {
                float r = 190f - k * 42f;
                float y = -40f - k * 20f;
                for (int i = 0; i < 4; i++)
                    stone.AddBox(new Vector3(0f, y, 0f), new Vector3(r * 1.8f, 20f, r * 0.78f), Quaternion.Euler(0f, i * 45f, 0f), (k % 2 == 0) ? ColWarmSlate : ColSandstone);
            }

            // Lush little garden hedges & sunlit terrace trees around the middle courtyard
            for (int i = 0; i < 12; i++)
            {
                float a = i * (Mathf.PI * 2f / 12f) + 0.2f;
                float r = 82f + (i % 2) * 28f;
                Vector3 tp = new Vector3(Mathf.Sin(a) * r, 58f + (i % 2 == 0 ? 14f : 0f), Mathf.Cos(a) * r);
                stone.AddBox(tp + new Vector3(0f, 5f, 0f), new Vector3(4.5f, 12f, 4.5f), Quaternion.identity, ColDarkWood);
                foliage.AddBox(tp + new Vector3(0f, 15f, 0f), new Vector3(16f, 14f, 16f), Quaternion.identity, (i % 2 == 0) ? ColFoliageBright : ColFoliageDark);
            }
        }

        void BuildCentralGazeboPavilion(VoxelMeshBuilder stone, VoxelMeshBuilder brass, VoxelMeshBuilder hearth)
        {
            // Welcoming sunlit guild gazebo temple at the peak center (y = 72..140m)
            Vector3 p = new Vector3(0f, 72f, 0f);
            stone.AddBox(p + new Vector3(0f, 4f, 0f), new Vector3(62f, 8f, 62f), Quaternion.identity, ColCreamStone);
            // 8 cream columns around the open gazebo
            for (int i = 0; i < 8; i++)
            {
                float a = i * (Mathf.PI * 2f / 8f);
                Vector3 cp = p + new Vector3(Mathf.Sin(a) * 24f, 22f, Mathf.Cos(a) * 24f);
                stone.AddBox(cp, new Vector3(5.5f, 30f, 5.5f), Quaternion.identity, ColCreamStone);
                brass.AddBox(cp + new Vector3(0f, 16f, 0f), new Vector3(7.5f, 3.5f, 7.5f), Quaternion.identity, ColBrushedBrass);
            }
            // Stepped pagoda-like golden-cream voxel roof + warm central hearth lantern
            stone.AddBox(p + new Vector3(0f, 41f, 0f), new Vector3(64f, 8f, 64f), Quaternion.identity, ColSandstone);
            brass.AddBox(p + new Vector3(0f, 49f, 0f), new Vector3(48f, 8f, 48f), Quaternion.identity, ColBrushedBrass);
            stone.AddBox(p + new Vector3(0f, 57f, 0f), new Vector3(30f, 8f, 30f), Quaternion.identity, ColCreamStone);
            brass.AddBox(p + new Vector3(0f, 69f, 0f), new Vector3(7f, 18f, 7f), Quaternion.identity, ColBrushedBrass);
            hearth.AddBox(p + new Vector3(0f, 22f, 0f), new Vector3(16f, 16f, 16f), Quaternion.identity, Color.white);
        }

        void BuildTranslucentConservatoryDomes(
            VoxelMeshBuilder stone,
            VoxelMeshBuilder brass,
            VoxelMeshBuilder foliage,
            VoxelMeshBuilder hearth,
            VoxelMeshBuilder aquaGlass,
            VoxelMeshBuilder honeyGlass)
        {
            // Four large sunlit Hub-style translucent botanical conservatory domes filled with lush voxel greenery!
            // Grand rear aqua dome
            AddBotanicalDome(stone, brass, foliage, hearth, aquaGlass, new Vector3(-24f, 48f, 96f), 78f, 82f);
            // Front-left aqua dome
            AddBotanicalDome(stone, brass, foliage, hearth, aquaGlass, new Vector3(-118f, 26f, -68f), 64f, 66f);
            // Right-rear aqua dome
            AddBotanicalDome(stone, brass, foliage, hearth, aquaGlass, new Vector3(114f, 36f, 58f), 60f, 62f);
            // Cozy front-center warm honey-amber botanical dome
            AddBotanicalDome(stone, brass, foliage, hearth, honeyGlass, new Vector3(-48f, 22f, -148f), 46f, 48f);
        }

        void AddBotanicalDome(
            VoxelMeshBuilder stone,
            VoxelMeshBuilder brass,
            VoxelMeshBuilder foliage,
            VoxelMeshBuilder hearth,
            VoxelMeshBuilder domeGlass,
            Vector3 basePos,
            float radius,
            float height)
        {
            // Cream-and-brass stepped ring base
            stone.AddBox(basePos + new Vector3(0f, 8f, 0f), new Vector3(radius * 1.95f, 16f, radius * 1.95f), Quaternion.identity, ColCreamStone);
            brass.AddBox(basePos + new Vector3(0f, 16f, 0f), new Vector3(radius * 2.02f, 4f, radius * 2.02f), Quaternion.identity, ColBrushedBrass);

            // Lush multi-tiered sunlit emerald trees & warm garden lanterns VISIBLE THROUGH the translucent dome!
            foliage.AddBox(basePos + new Vector3(0f, 24f, 0f), new Vector3(radius * 1.25f, 14f, radius * 1.25f), Quaternion.identity, ColFoliageDark);
            foliage.AddBox(basePos + new Vector3(-radius * 0.15f, 40f, 0f), new Vector3(radius * 0.88f, 22f, radius * 0.88f), Quaternion.identity, ColFoliageBright);
            foliage.AddBox(basePos + new Vector3(radius * 0.15f, 54f, -radius * 0.12f), new Vector3(radius * 0.48f, 18f, radius * 0.48f), Quaternion.identity, ColFoliageBright);
            hearth.AddBox(basePos + new Vector3(0f, 22f, -radius * 0.65f), new Vector3(10f, 12f, 6f), Quaternion.identity, Color.white);

            // 6 stepped concentric translucent voxel glass dome layers (matching the concept art's crisp voxel dome!)
            for (int k = 0; k < 6; k++)
            {
                float t = (float)k / 6f;
                float r = radius * Mathf.Sqrt(1f - t * t * 0.88f);
                float tierH = height / 6f;
                float y = basePos.y + 16f + (k + 0.5f) * tierH;
                domeGlass.AddBox(new Vector3(basePos.x, y, basePos.z), new Vector3(r * 1.92f, tierH - 0.8f, r * 1.92f), Quaternion.identity, Color.white);
                if (k == 0 || k == 3)
                    brass.AddBox(new Vector3(basePos.x, y - tierH * 0.5f, basePos.z), new Vector3(r * 1.98f, 2.2f, r * 1.98f), Quaternion.identity, ColBrushedBrass);
            }
        }

        void BuildCrystalOreSortingSilos(
            VoxelMeshBuilder stone,
            VoxelMeshBuilder brass,
            VoxelMeshBuilder lumen,
            VoxelMeshBuilder pyrene,
            VoxelMeshBuilder qubite,
            VoxelMeshBuilder siloGlass)
        {
            // Four giant translucent crystal ore-sorting silos framing the left & right sanctuary flanks!
            // Left pair: Blue Lumen silo & Amber Pyrene silo
            AddCrystalOreSilo(stone, brass, lumen, siloGlass, new Vector3(-188f, 10f, 12f), 34f, 118f);
            AddCrystalOreSilo(stone, brass, pyrene, siloGlass, new Vector3(-156f, 24f, 78f), 32f, 112f);
            // Right pair: Amber Pyrene silo & Violet Qubite silo
            AddCrystalOreSilo(stone, brass, pyrene, siloGlass, new Vector3(158f, 10f, -66f), 34f, 114f);
            AddCrystalOreSilo(stone, brass, qubite, siloGlass, new Vector3(192f, 18f, -4f), 34f, 122f);
        }

        void AddCrystalOreSilo(
            VoxelMeshBuilder stone,
            VoxelMeshBuilder brass,
            VoxelMeshBuilder crystalGlow,
            VoxelMeshBuilder siloGlass,
            Vector3 basePos,
            float radius,
            float height)
        {
            // Heavy cream-stone base plinth & ornate brass-trimmed cap
            stone.AddBox(basePos + new Vector3(0f, 10f, 0f), new Vector3(radius * 2.2f, 20f, radius * 2.2f), Quaternion.identity, ColCreamStone);
            brass.AddBox(basePos + new Vector3(0f, 21f, 0f), new Vector3(radius * 2.3f, 4f, radius * 2.3f), Quaternion.identity, ColBrushedBrass);
            stone.AddBox(basePos + new Vector3(0f, height + 8f, 0f), new Vector3(radius * 2.15f, 16f, radius * 2.15f), Quaternion.identity, ColSandstone);
            brass.AddBox(basePos + new Vector3(0f, height + 18f, 0f), new Vector3(radius * 1.55f, 6f, radius * 1.55f), Quaternion.identity, ColBrushedBrass);

            // Towering glowing crystal spire cluster gleaming INSIDE the translucent glass cylinder!
            float innerH = height - 24f;
            crystalGlow.AddBox(basePos + new Vector3(0f, 22f + innerH * 0.42f, 0f), new Vector3(radius * 0.65f, innerH * 0.82f, radius * 0.65f), Quaternion.Euler(0f, 22f, 4f), Color.white);
            crystalGlow.AddBox(basePos + new Vector3(-radius * 0.42f, 22f + innerH * 0.30f, radius * 0.22f), new Vector3(radius * 0.46f, innerH * 0.56f, radius * 0.46f), Quaternion.Euler(6f, -15f, 14f), Color.white);
            crystalGlow.AddBox(basePos + new Vector3(radius * 0.40f, 22f + innerH * 0.28f, -radius * 0.25f), new Vector3(radius * 0.44f, innerH * 0.52f, radius * 0.44f), Quaternion.Euler(-8f, 30f, -12f), Color.white);

            // Hub-style clear translucent voxel glass silo enclosure + 4 vertical brass frame struts
            siloGlass.AddBox(basePos + new Vector3(0f, 22f + innerH * 0.5f, 0f), new Vector3(radius * 1.92f, innerH, radius * 1.92f), Quaternion.identity, Color.white);
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                brass.AddBox(basePos + new Vector3(sx * radius * 0.96f, 22f + innerH * 0.5f, sz * radius * 0.96f), new Vector3(4.5f, innerH + 4f, 4.5f), Quaternion.identity, ColBrushedBrass);
        }

        void BuildCozyGuildVillageAndDocks(
            VoxelMeshBuilder stone,
            VoxelMeshBuilder brass,
            VoxelMeshBuilder foliage,
            VoxelMeshBuilder hearth)
        {
            // Cozy front-right terraced guild houses & three welcoming mining ship piers facing Hub gate (+Z Unity)!
            Vector3[] houses =
            {
                new Vector3(24f, 18f, 148f), new Vector3(68f, 18f, 142f), new Vector3(110f, 18f, 128f),
                new Vector3(44f, 38f, 104f), new Vector3(88f, 38f, 96f)
            };
            for (int i = 0; i < houses.Length; i++)
            {
                Vector3 hp = houses[i];
                stone.AddBox(hp + new Vector3(0f, 10f, 0f), new Vector3(28f, 20f, 24f), Quaternion.identity, ColCreamStone);
                stone.AddBox(hp + new Vector3(0f, 23f, 0f), new Vector3(32f, 8f, 28f), Quaternion.identity, ColDarkWood);
                hearth.AddBox(hp + new Vector3(-6f, 10f, 12.6f), new Vector3(5f, 6f, 1.2f), Quaternion.identity, Color.white);
                hearth.AddBox(hp + new Vector3(6f, 10f, 12.6f), new Vector3(5f, 6f, 1.2f), Quaternion.identity, Color.white);
            }

            // Three calm welcoming ore-docking slips jutting out from the front terrace
            for (int d = 0; d < 3; d++)
            {
                float dx = 28f + d * 42f;
                stone.AddBox(new Vector3(dx, 2f, 218f), new Vector3(16f, 8f, 68f), Quaternion.identity, ColSandstone);
                brass.AddBox(new Vector3(dx, 7f, 248f), new Vector3(18f, 4f, 8f), Quaternion.identity, ColBrushedBrass);
                hearth.AddBox(new Vector3(dx, 10f, 250f), new Vector3(5f, 5f, 5f), Quaternion.identity, Color.white);
            }
        }

        void BuildGoldenSifterRing(Transform parent, float radius, float thickness, Material brassMat)
        {
            var mb = new VoxelMeshBuilder();
            const int segs = 48;
            for (int i = 0; i < segs; i++)
            {
                float a = i * (Mathf.PI * 2f / segs);
                float segLen = (Mathf.PI * 2f * radius) / segs + 2.5f;
                Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Quaternion rot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                mb.AddBox(dir * radius, new Vector3(segLen, thickness, thickness * 1.15f), rot, (i % 2 == 0) ? ColBrushedBrass : ColSandstone);
                if (i % 4 == 0)
                    mb.AddBox(dir * (radius + thickness * 0.45f), new Vector3(6f, thickness + 5f, 7f), rot, ColCreamStone);
            }
            SpawnMesh(parent, "Haven_GoldenSifterRing", mb, brassMat);
        }

        public void Tick(float dt)
        {
            if (disposed) return;
            float step = Mathf.Clamp(dt, 0f, 0.1f);
            animTime += step;

            if (outerRingPivot != null) outerRingPivot.Rotate(Vector3.up, 3.2f * step, Space.Self);
            if (tiltedRingPivot != null) tiltedRingPivot.Rotate(Vector3.up, -4.4f * step, Space.Self);

            float calm = 0.5f + 0.5f * Mathf.Sin(animTime * 1.25f);
            if (lumenGlowMat != null) lumenGlowMat.color = Color.Lerp(ParseHex("#2cb8e8"), ParseHex("#8cf0ff"), calm);
            if (pyreneGlowMat != null) pyreneGlowMat.color = Color.Lerp(ParseHex("#e89228"), ParseHex("#ffd678"), 1f - calm * 0.5f);
            if (qubiteGlowMat != null) qubiteGlowMat.color = Color.Lerp(ParseHex("#8c3be0"), ParseHex("#d89eff"), calm);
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
