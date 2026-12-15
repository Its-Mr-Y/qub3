using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Option 3 Colossal Hollow Cube Hub Megastructure + 6 Moving Floating Circular Docking Discs
    // + Pure Floating Holographic Neon Advertisements + Massive Rotating QUB3 Hologram Sign.
    // All source geometry is authored in right-handed SOURCE space (x, y, z) and converted
    // to Unity left-handed space via Src(x, y, z) = (x, y, -z) matching WorldView.Position().
    internal sealed class NativeHubMegastructure : IDisposable
    {
        const int DiscCount = 6;

        const float CubeHalfExtent = 520f;
        const float BeamThick = 190f;
        const float BeamHalf = BeamThick * 0.5f;   // 95m
        const float BeamCenter = CubeHalfExtent - BeamHalf; // 425m
        const float OpeningHalf = CubeHalfExtent - BeamThick; // 330m -> 660 x 660 x 660 hollow fly-through window

        const float DiscRadius = 185f;
        const float DiscThickness = 26f;
        const float SpireHeight = 85f;

        const float Qub3SignY = 690f;
        const float Qub3SignWidth = 560f;
        const float Qub3SignHeight = 150f;
        const int Qub3TexW = 1024;
        const int Qub3TexH = 256;

        // Palette matching Option 3 concept art
        static readonly Color HullLight = OriginalArt.ColorOf("#364154");
        static readonly Color HullBase = OriginalArt.ColorOf("#2a3240");
        static readonly Color HullDark = OriginalArt.ColorOf("#1e2430");
        static readonly Color HullRecess = OriginalArt.ColorOf("#161b24");
        static readonly Color RibMetal = OriginalArt.ColorOf("#232b38");
        static readonly Color DeckSurface = OriginalArt.ColorOf("#1b212c");
        static readonly Color DeckDark = OriginalArt.ColorOf("#141922");

        static readonly Color DeckMarkCyan = OriginalArt.ColorOf("#2a8c99");
        static readonly Color DeckMarkViolet = OriginalArt.ColorOf("#5d4299");
        static readonly Color DeckMarkMagenta = OriginalArt.ColorOf("#993878");
        static readonly Color DeckMarkAmber = OriginalArt.ColorOf("#a8782c");

        static readonly Color GlowCyan = OriginalArt.ColorOf("#38f2ff");
        static readonly Color GlowViolet = OriginalArt.ColorOf("#8c52ff");
        static readonly Color GlowMagenta = OriginalArt.ColorOf("#ff3be8");
        static readonly Color GlowAmber = OriginalArt.ColorOf("#ffb82e");
        static readonly Color GlowWindowWarm = OriginalArt.ColorOf("#ffd880");
        static readonly Color GlowWindowCool = OriginalArt.ColorOf("#7ce8ff");
        static readonly Color GlowChevron = OriginalArt.ColorOf("#ff962e");

        enum IconKind
        {
            FuelDrop,
            Bolt,
            Cross,
            Mug,
            Wrench,
            Battery,
            Can,
            Crystal,
            Gear,
            Spark
        }

        struct BillboardSpec
        {
            public string Headline;
            public string Tagline;
            public string PrimaryHex;
            public string AccentHex;
            public IconKind Icon;
            public Vector3 SrcCenter;
            public Vector3 SrcOutNormal;
            public Vector3 SrcUp;
            public float Width;
            public float Height;
            public int HaloBank;
            public float FlickerSeed;
        }

        struct SignRuntime
        {
            public Transform Transform;
            public Vector3 BaseLocalPos;
            public Material FaceMaterial;
            public float Phase;
            public float Seed;
        }

        enum BeaconPattern
        {
            DoubleStrobe,
            SlowWarning,
            ApproachPulse
        }

        struct BeaconPoint
        {
            public Vector3 UnityPos;
            public float HaloSize;
        }

        sealed class BeaconMeshGroup
        {
            public int BankIndex;
            public readonly MeshBuilder CoreBuilder = new MeshBuilder();
            public readonly List<BeaconPoint> Points = new List<BeaconPoint>();
            public Mesh CoreMesh;
            public Mesh HaloMesh;
            public Vector3[] HaloVerts;
        }

        sealed class BeaconBank
        {
            public string Name;
            public Color LitColor;
            public Color DimColor;
            public float Rate;
            public float Phase;
            public BeaconPattern Pattern;
            public Material CoreMaterial;
            public Material HaloMaterial;
            public readonly BeaconMeshGroup CubeGroup = new BeaconMeshGroup();
            public readonly BeaconMeshGroup[] DiscParityGroups = { new BeaconMeshGroup(), new BeaconMeshGroup() };
        }

        struct SdfSegment
        {
            public float Ax, Ay, Bx, By, HalfW;
            public SdfSegment(float ax, float ay, float bx, float by, float halfW)
            {
                Ax = ax; Ay = ay; Bx = bx; By = by; HalfW = halfW;
            }
        }

        struct LetterGroup
        {
            public float MinX, MaxX;
            public SdfSegment[] Segments;
        }

        const int TexW = 256, TexH = 112;
        const float HoloSurfaceDist = CubeHalfExtent + 18f; // 538m (floating ~18m off the 520m cube face)

        static readonly BillboardSpec[] Billboards =
        {
            // Upper horizontal ribs (4 faces)
            new BillboardSpec
            {
                Headline = "ION FUEL", Tagline = "HIGH OCTANE",
                PrimaryHex = "#22f4ff", AccentHex = "#5c9cff", Icon = IconKind.FuelDrop,
                SrcCenter = new Vector3(0f, BeamCenter, HoloSurfaceDist), SrcOutNormal = new Vector3(0f, 0f, 1f), SrcUp = Vector3.up,
                Width = 124f, Height = 52f, HaloBank = 0, FlickerSeed = 1.1f
            },
            new BillboardSpec
            {
                Headline = "VOLT COLA", Tagline = "ZERO-G FIZZ",
                PrimaryHex = "#ff2bd6", AccentHex = "#3cf2ff", Icon = IconKind.Bolt,
                SrcCenter = new Vector3(HoloSurfaceDist, BeamCenter, 0f), SrcOutNormal = new Vector3(1f, 0f, 0f), SrcUp = Vector3.up,
                Width = 124f, Height = 52f, HaloBank = 1, FlickerSeed = 2.7f
            },
            new BillboardSpec
            {
                Headline = "HULL PATCH", Tagline = "FAST SEAL",
                PrimaryHex = "#ffb82e", AccentHex = "#ff6842", Icon = IconKind.Cross,
                SrcCenter = new Vector3(0f, BeamCenter, -HoloSurfaceDist), SrcOutNormal = new Vector3(0f, 0f, -1f), SrcUp = Vector3.up,
                Width = 124f, Height = 52f, HaloBank = 2, FlickerSeed = 3.9f
            },
            new BillboardSpec
            {
                Headline = "NITRO BREW", Tagline = "STAY AWAKE",
                PrimaryHex = "#52ff6a", AccentHex = "#d8ff4a", Icon = IconKind.Mug,
                SrcCenter = new Vector3(-HoloSurfaceDist, BeamCenter, 0f), SrcOutNormal = new Vector3(-1f, 0f, 0f), SrcUp = Vector3.up,
                Width = 124f, Height = 52f, HaloBank = 3, FlickerSeed = 5.3f
            },
            // Lower horizontal ribs (4 faces)
            new BillboardSpec
            {
                Headline = "FIX-IT KIT", Tagline = "DOCK REPAIR",
                PrimaryHex = "#ff6238", AccentHex = "#ffd24c", Icon = IconKind.Wrench,
                SrcCenter = new Vector3(0f, -BeamCenter, HoloSurfaceDist), SrcOutNormal = new Vector3(0f, 0f, 1f), SrcUp = Vector3.up,
                Width = 124f, Height = 52f, HaloBank = 2, FlickerSeed = 6.8f
            },
            new BillboardSpec
            {
                Headline = "HYPER CELL", Tagline = "MAX CHARGE",
                PrimaryHex = "#b55cff", AccentHex = "#4ce8ff", Icon = IconKind.Battery,
                SrcCenter = new Vector3(HoloSurfaceDist, -BeamCenter, 0f), SrcOutNormal = new Vector3(1f, 0f, 0f), SrcUp = Vector3.up,
                Width = 124f, Height = 52f, HaloBank = 4, FlickerSeed = 8.4f
            },
            new BillboardSpec
            {
                Headline = "FLUX DRINK", Tagline = "ICE COLD",
                PrimaryHex = "#00ffbf", AccentHex = "#ff4cd2", Icon = IconKind.Can,
                SrcCenter = new Vector3(0f, -BeamCenter, -HoloSurfaceDist), SrcOutNormal = new Vector3(0f, 0f, -1f), SrcUp = Vector3.up,
                Width = 124f, Height = 52f, HaloBank = 3, FlickerSeed = 9.7f
            },
            new BillboardSpec
            {
                Headline = "CRYO FUEL", Tagline = "DEEP RANGE",
                PrimaryHex = "#4ce0ff", AccentHex = "#e0fbff", Icon = IconKind.Crystal,
                SrcCenter = new Vector3(-HoloSurfaceDist, -BeamCenter, 0f), SrcOutNormal = new Vector3(-1f, 0f, 0f), SrcUp = Vector3.up,
                Width = 124f, Height = 52f, HaloBank = 0, FlickerSeed = 11.2f
            },
            // Vertical corner columns (4 iconic side holograms)
            new BillboardSpec
            {
                Headline = "AUTO REPAIR", Tagline = "BAY SERVICE",
                PrimaryHex = "#ffd23f", AccentHex = "#ff7c38", Icon = IconKind.Gear,
                SrcCenter = new Vector3(BeamCenter, 140f, HoloSurfaceDist), SrcOutNormal = new Vector3(0f, 0f, 1f), SrcUp = Vector3.up,
                Width = 112f, Height = 48f, HaloBank = 2, FlickerSeed = 12.9f
            },
            new BillboardSpec
            {
                Headline = "SPARK SODA", Tagline = "PURE STATIC",
                PrimaryHex = "#ff3e8a", AccentHex = "#78ff62", Icon = IconKind.Spark,
                SrcCenter = new Vector3(-BeamCenter, -140f, HoloSurfaceDist), SrcOutNormal = new Vector3(0f, 0f, 1f), SrcUp = Vector3.up,
                Width = 112f, Height = 48f, HaloBank = 5, FlickerSeed = 14.5f
            },
            new BillboardSpec
            {
                Headline = "WARP CORE", Tagline = "MAX THRUST",
                PrimaryHex = "#38f2ff", AccentHex = "#8c52ff", Icon = IconKind.Bolt,
                SrcCenter = new Vector3(BeamCenter, -140f, -HoloSurfaceDist), SrcOutNormal = new Vector3(0f, 0f, -1f), SrcUp = Vector3.up,
                Width = 112f, Height = 48f, HaloBank = 0, FlickerSeed = 16.1f
            },
            new BillboardSpec
            {
                Headline = "QUB3 DOCK", Tagline = "SAFE HARBOR",
                PrimaryHex = "#ff3be8", AccentHex = "#38f2ff", Icon = IconKind.Spark,
                SrcCenter = new Vector3(-BeamCenter, 140f, -HoloSurfaceDist), SrcOutNormal = new Vector3(0f, 0f, -1f), SrcUp = Vector3.up,
                Width = 112f, Height = 48f, HaloBank = 1, FlickerSeed = 17.6f
            }
        };

        static readonly string[] HaloBankColors =
        {
            "#38f2ff", // 0 cyan
            "#ff2bd6", // 1 magenta
            "#ffb82e", // 2 amber
            "#42ff9a", // 3 neon green/mint
            "#b55cff", // 4 violet
            "#ff3e8a"  // 5 hot pink
        };

        readonly GameObject owner;
        readonly GameObject[] discRoots = new GameObject[DiscCount];
        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        readonly List<Texture2D> ownedTextures = new List<Texture2D>();
        readonly List<SignRuntime> signRuntimes = new List<SignRuntime>();
        readonly BeaconBank[] beaconBanks;
        GameObject qub3SignRoot;
        Material qub3SignMat;
        Material qub3HaloMat;
        bool disposed;

        // Convert right-handed SOURCE coordinate to Unity left-handed coordinate.
        static Vector3 Src(float x, float y, float z) => new Vector3(x, y, -z);
        static Vector3 Src(Vector3 p) => new Vector3(p.x, p.y, -p.z);

        public NativeHubMegastructure(Transform hubRoot)
        {
            owner = new GameObject("hub");
            owner.transform.SetParent(hubRoot, false);

            beaconBanks = new[]
            {
                CreateBeaconBank(0, "RedStrobeA", "#ff2438", 0.48f, 0.00f, BeaconPattern.DoubleStrobe),
                CreateBeaconBank(1, "RedStrobeB", "#ff2438", 0.48f, 0.50f, BeaconPattern.DoubleStrobe),
                CreateBeaconBank(2, "RedWarn",    "#ff2438", 0.42f, 0.25f, BeaconPattern.SlowWarning),
                CreateBeaconBank(3, "CyanPulseA", "#38f2ff", 0.68f, 0.00f, BeaconPattern.ApproachPulse),
                CreateBeaconBank(4, "CyanPulseB", "#38f2ff", 0.68f, 0.50f, BeaconPattern.ApproachPulse),
                CreateBeaconBank(5, "AmberStrobe","#ffaa1d", 0.55f, 0.33f, BeaconPattern.DoubleStrobe)
            };

            try
            {
                var cubeLitHull = new MeshBuilder();
                var cubeLitDark = new MeshBuilder();
                var cubeGlowStatic = new MeshBuilder();

                // 1. Build the colossal 1040m hollow cube megastructure (190m thick walls, 660m hollow openings)
                BuildHollowCube(cubeLitHull, cubeLitDark, cubeGlowStatic);

                // Shared materials & textures
                var hullMat = MakeLitMaterial(0.56f, 0.44f);
                var darkMat = MakeLitMaterial(0.72f, 0.34f);
                var deckMat = MakeLitMaterial(0.14f, 0.86f);
                var discTrimMat = MakeLitMaterial(0.22f, 0.78f);
                var glowMat = new Material(OriginalArt.Glow) { color = Color.white };
                ownedMaterials.Add(glowMat);

                var spriteShader = Shader.Find("Sprites/Default");
                var haloShader = Shader.Find("QUB3/CreatureHalo");
                var beaconCoreShader = Shader.Find("QUB3/FishingBasic");
                var radialHaloTex = BuildRadialHaloTexture(64);
                ownedTextures.Add(radialHaloTex);

                // Commit static cube meshes
                SpawnBatchedMesh(owner.transform, "HubStaticLit_Hull", cubeLitHull, hullMat, true);
                SpawnBatchedMesh(owner.transform, "HubStaticLit_DarkMetal", cubeLitDark, darkMat, true);
                SpawnBatchedMesh(owner.transform, "HubStaticGlow", cubeGlowStatic, glowMat, false);

                // 2. Build the 6 independently moving floating circular docking discs (each in its own child root)
                BuildMovingDockingDiscs(deckMat, discTrimMat, glowMat);

                // 3. Build the 12 pure floating holographic neon advertisement signs (no sticks, no frames, no hitboxes)
                BuildFloatingHoloBillboards(spriteShader, haloShader, radialHaloTex);

                // 4. Build the massive rotating holographic QUB3 sign above the cube
                BuildRotatingQub3Sign(darkMat, glowMat, spriteShader, haloShader, radialHaloTex);

                // 5. Commit blinking beacon banks (cube beacons in cube space, disc beacons parented to each discRoots[i])
                BuildBeaconBankObjects(beaconCoreShader, haloShader, radialHaloTex);

                // Place moving discs at deterministic initial positions (t = 0)
                UpdateDiscPositions(0.0);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        static BeaconBank CreateBeaconBank(int index, string name, string hex, float rate, float phase, BeaconPattern pattern)
        {
            Color lit = OriginalArt.ColorOf(hex);
            Color dim = lit * 0.14f;
            dim.a = 1f;
            var bank = new BeaconBank
            {
                Name = name,
                LitColor = lit,
                DimColor = dim,
                Rate = rate,
                Phase = phase,
                Pattern = pattern
            };
            bank.CubeGroup.BankIndex = index;
            bank.DiscParityGroups[0].BankIndex = index;
            bank.DiscParityGroups[1].BankIndex = index;
            return bank;
        }

        void AddCubeBeacon(int bankIndex, Vector3 srcPos, float coreRadius, float haloSize)
        {
            AddBeaconToGroup(beaconBanks[bankIndex].CubeGroup, srcPos, coreRadius, haloSize);
        }

        void AddDiscParityBeacon(int bankIndex, int parity, Vector3 localSrcPos, float coreRadius, float haloSize)
        {
            AddBeaconToGroup(beaconBanks[bankIndex].DiscParityGroups[parity], localSrcPos, coreRadius, haloSize);
        }

        static void AddBeaconToGroup(BeaconMeshGroup group, Vector3 srcPos, float coreRadius, float haloSize)
        {
            group.CoreBuilder.AddOctaSphere(srcPos, coreRadius, Color.white);
            group.Points.Add(new BeaconPoint
            {
                UnityPos = Src(srcPos),
                HaloSize = haloSize
            });
        }

        // =====================================================================
        // 1. COLOSSAL 3D HOLLOW CUBE MEGASTRUCTURE (1040 x 1040 x 1040m, 190m walls)
        // =====================================================================

        void BuildHollowCube(MeshBuilder litHull, MeshBuilder litDark, MeshBuilder glow)
        {
            // 12 structural edge beams (each 660m span between corners, 190x190m cross-section)
            for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    BuildCubeBeam(0, sy, sz, litHull, litDark, glow); // X-beams at (0, +-425, +-425)

            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    BuildCubeBeam(1, sx, sz, litHull, litDark, glow); // Y-beams at (+-425, 0, +-425)

            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    BuildCubeBeam(2, sx, sy, litHull, litDark, glow); // Z-beams at (+-425, +-425, 0)

            // 8 heavy corner chamfer hubs at (+-425, +-425, +-425) with cyan triangles + red aviation spires
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                        BuildCornerHub(sx, sy, sz, litHull, litDark, glow);
        }

        // axis: 0 = X-beam (sA=sy, sB=sz), 1 = Y-beam (sA=sx, sB=sz), 2 = Z-beam (sA=sx, sB=sy)
        void BuildCubeBeam(int axis, int sA, int sB, MeshBuilder litHull, MeshBuilder litDark, MeshBuilder glow)
        {
            Vector3 axisDir, dirA, dirB;
            if (axis == 0) { axisDir = Vector3.right; dirA = Vector3.up; dirB = Vector3.forward; }
            else if (axis == 1) { axisDir = Vector3.up; dirA = Vector3.right; dirB = Vector3.forward; }
            else { axisDir = Vector3.forward; dirA = Vector3.right; dirB = Vector3.up; }

            Vector3 outA = dirA * sA;
            Vector3 outB = dirB * sB;
            Vector3 beamCenter = outA * BeamCenter + outB * BeamCenter;
            float span = OpeningHalf * 2f; // 660m

            // Core armored beam body (660m span between corner hubs, 188x188 cross-section)
            AddAlignedBox(litHull, beamCenter, axisDir, outA, outB,
                new Vector3(span, BeamThick - 2f, BeamThick - 2f), HullBase);

            // Stepped outer armor fascia bands along the two outer faces (at +-94.5, width 124m)
            AddAlignedBox(litHull, beamCenter + outA * (BeamHalf - 0.5f), axisDir, outA, outB,
                new Vector3(span - 8f, 3f, 124f), HullLight);
            AddAlignedBox(litHull, beamCenter + outB * (BeamHalf - 0.5f), axisDir, outA, outB,
                new Vector3(span - 8f, 124f, 3f), HullLight);

            // Longitudinal dark structural conduit rails on outer faces (flanking fascia at +-72m)
            for (int side = -1; side <= 1; side += 2)
            {
                AddAlignedBox(litDark, beamCenter + outA * (BeamHalf + 1.5f) + outB * (side * 72f), axisDir, outA, outB,
                    new Vector3(span - 4f, 4f, 12f), HullDark);
                AddAlignedBox(litDark, beamCenter + outB * (BeamHalf + 1.5f) + outA * (side * 72f), axisDir, outA, outB,
                    new Vector3(span - 4f, 12f, 4f), HullDark);
            }

            // 7 heavy raised armor collar ribs spaced cleanly across the 660m span
            const int ribCount = 7;
            const float ribSpanHalf = 285f;
            for (int i = 0; i < ribCount; i++)
            {
                float u = (i / (float)(ribCount - 1)) * 2f - 1f; // -1..+1
                float along = u * ribSpanHalf;
                Vector3 ribPos = beamCenter + axisDir * along;
                AddAlignedBox(litDark, ribPos, axisDir, outA, outB,
                    new Vector3(20f, BeamThick + 8f, BeamThick + 8f), RibMetal);
                // Brighter chamfered rib cap on outer edges
                AddAlignedBox(litHull, ribPos + outA * (BeamHalf + 4.5f), axisDir, outA, outB,
                    new Vector3(12f, 3f, 140f), HullLight);
                AddAlignedBox(litHull, ribPos + outB * (BeamHalf + 4.5f), axisDir, outA, outB,
                    new Vector3(12f, 140f, 3f), HullLight);
            }

            // Industrial greeble pods & glowing deck window strips in the 6 bays between ribs
            for (int bay = 0; bay < ribCount - 1; bay++)
            {
                float a0 = ((bay / (float)(ribCount - 1)) * 2f - 1f) * ribSpanHalf;
                float a1 = (((bay + 1) / (float)(ribCount - 1)) * 2f - 1f) * ribSpanHalf;
                float mid = (a0 + a1) * 0.5f;
                Vector3 bayPos = beamCenter + axisDir * mid;

                // Subtle machinery housing block on alternating bays
                float offset = ((bay & 1) == 0 ? 22f : -22f);
                AddAlignedBox(litDark, bayPos + outA * (BeamHalf + 3.5f) + outB * offset, axisDir, outA, outB,
                    new Vector3(44f, 6f, 34f), HullRecess);
                AddAlignedBox(litDark, bayPos + outB * (BeamHalf + 3.5f) - outA * offset, axisDir, outA, outB,
                    new Vector3(44f, 34f, 6f), HullRecess);

                // Glowing deck window strips inlaid along outer faces
                Color winCol = (bay % 3 == 0) ? GlowWindowCool : GlowWindowWarm;
                AddAlignedBox(glow, bayPos + outA * (BeamHalf + 1.2f) + outB * 46f, axisDir, outA, outB,
                    new Vector3(48f, 1.6f, 5.5f), winCol);
                AddAlignedBox(glow, bayPos + outA * (BeamHalf + 1.2f) - outB * 46f, axisDir, outA, outB,
                    new Vector3(36f, 1.6f, 4.8f), GlowWindowWarm);
                AddAlignedBox(glow, bayPos + outB * (BeamHalf + 1.2f) + outA * 46f, axisDir, outA, outB,
                    new Vector3(48f, 5.5f, 1.6f), winCol);
                AddAlignedBox(glow, bayPos + outB * (BeamHalf + 1.2f) - outA * 46f, axisDir, outA, outB,
                    new Vector3(36f, 4.8f, 1.6f), GlowWindowWarm);

                // Inner wall structural accent dashes
                AddAlignedBox(glow, bayPos - outA * (BeamHalf + 0.2f), axisDir, outA, outB,
                    new Vector3(50f, 1.8f, 8f), GlowCyan * 0.72f);
                AddAlignedBox(glow, bayPos - outB * (BeamHalf + 0.2f), axisDir, outA, outB,
                    new Vector3(50f, 8f, 1.8f), GlowViolet * 0.85f);
            }

            // =================================================================
            // ICONIC DOUBLE-BAND INNER BEVEL LIGHT STRIPS (CYAN + ULTRAVIOLET)
            // Lining all 6 giant 660x660m hollow cube openings!
            // =================================================================
            // Face B opening perimeter (sits on the -outA inner edge at +-330, near +outB outer face)
            AddAlignedBox(litDark, beamCenter - outA * (BeamHalf + 0.5f) + outB * 64f, axisDir, outA, outB,
                new Vector3(span + 12f, 5f, 48f), HullRecess);
            AddAlignedBox(glow, beamCenter - outA * (BeamHalf + 2.0f) + outB * 76f, axisDir, outA, outB,
                new Vector3(span + 14f, 5.0f, 15f), GlowCyan);
            AddAlignedBox(glow, beamCenter - outA * (BeamHalf + 2.0f) + outB * 52f, axisDir, outA, outB,
                new Vector3(span + 14f, 4.5f, 13f), GlowViolet);

            // Face A opening perimeter (sits on the -outB inner edge at +-330, near +outA outer face)
            AddAlignedBox(litDark, beamCenter - outB * (BeamHalf + 0.5f) + outA * 64f, axisDir, outA, outB,
                new Vector3(span + 12f, 48f, 5f), HullRecess);
            AddAlignedBox(glow, beamCenter - outB * (BeamHalf + 2.0f) + outA * 76f, axisDir, outA, outB,
                new Vector3(span + 14f, 15f, 5.0f), GlowCyan);
            AddAlignedBox(glow, beamCenter - outB * (BeamHalf + 2.0f) + outA * 52f, axisDir, outA, outB,
                new Vector3(span + 14f, 13f, 4.5f), GlowViolet);

            // Inner-most corner bevel glowing cyan spine running along the hollow interior edge
            AddAlignedBox(glow, beamCenter - outA * (BeamHalf - 0.5f) - outB * (BeamHalf - 0.5f), axisDir, outA, outB,
                new Vector3(span, 10f, 10f), GlowCyan);
        }

        void BuildCornerHub(int sx, int sy, int sz, MeshBuilder litHull, MeshBuilder litDark, MeshBuilder glow)
        {
            Vector3 c = new Vector3(sx * BeamCenter, sy * BeamCenter, sz * BeamCenter);
            float cornerSize = BeamThick + 6f;  // 196m (half = 98m, cleanly overlaps 660m beam ends at +-330)
            float cornerHalf = cornerSize * 0.5f; // 98m
            float collarWide = BeamThick + 14f; // 204m (half = 102m)
            float collarNarrow = BeamThick - 22f; // 168m

            // Reinforced heavy corner block (196x196x196m)
            litHull.AddBox(c, new Vector3(cornerSize, cornerSize, cornerSize), HullBase);

            // 3 orthogonal dark armored corner collar bands
            litDark.AddBox(c, new Vector3(collarWide, collarNarrow, collarNarrow), RibMetal);
            litDark.AddBox(c, new Vector3(collarNarrow, collarWide, collarNarrow), RibMetal);
            litDark.AddBox(c, new Vector3(collarNarrow, collarNarrow, collarWide), RibMetal);

            // Glowing electric cyan triangular corner accent sitting proudly on the outward diagonal chamfer
            Vector3 diag = new Vector3(sx, sy, sz).normalized;
            Vector3 vX = c + new Vector3(sx * 118f, sy * 92f, sz * 92f);
            Vector3 vY = c + new Vector3(sx * 92f, sy * 118f, sz * 92f);
            Vector3 vZ = c + new Vector3(sx * 92f, sy * 92f, sz * 118f);
            Vector3 triCenter = (vX + vY + vZ) / 3f;

            // Dark metallic recessed triangle backing
            litDark.AddTrianglePlate(
                Vector3.Lerp(triCenter, vX, 1.18f) - diag * 2f,
                Vector3.Lerp(triCenter, vY, 1.18f) - diag * 2f,
                Vector3.Lerp(triCenter, vZ, 1.18f) - diag * 2f,
                6f, diag, HullRecess);

            // Bright glowing electric cyan corner triangle
            glow.AddTrianglePlate(
                Vector3.Lerp(triCenter, vX, 0.92f) + diag * 3f,
                Vector3.Lerp(triCenter, vY, 0.92f) + diag * 3f,
                Vector3.Lerp(triCenter, vZ, 0.92f) + diag * 3f,
                4f, diag, GlowCyan);

            // Glowing amber directional chevrons on upper corners
            if (sy > 0)
            {
                float chevronY = collarWide * 0.5f + 1.0f;
                for (int k = 0; k < 3; k++)
                {
                    float step = k * 18f;
                    glow.AddBox(c + new Vector3(sx * (74f - step), chevronY, sz * 56f),
                        new Vector3(8f, 2.4f, 22f), GlowChevron);
                }
            }

            // Tall blinking red aviation corner spire (+110m on top corners, -110m on bottom corners)
            float spireBaseY = c.y + sy * cornerHalf;
            float spireLen = 110f;
            if (sy > 0)
            {
                litDark.AddCylinder(new Vector3(c.x, spireBaseY, c.z), 14f, 8f, 24f, 8, RibMetal, true, false);
                litHull.AddCylinder(new Vector3(c.x, spireBaseY + 24f, c.z), 6.5f, 3.2f, 48f, 8, HullLight, true, false);
                litDark.AddCylinder(new Vector3(c.x, spireBaseY + 72f, c.z), 2.8f, 1.0f, 38f, 6, HullDark, true, false);
                glow.AddCylinder(new Vector3(c.x, spireBaseY + 38f, c.z), 6.4f, 6.0f, 5f, 8, GlowCyan, false, false);
                glow.AddCylinder(new Vector3(c.x, spireBaseY + 68f, c.z), 4.0f, 3.6f, 4f, 8, GlowViolet, false, false);

                AddCubeBeacon(0, new Vector3(c.x, spireBaseY + spireLen + 3f, c.z), 4.8f, 58f);
            }
            else
            {
                litDark.AddCylinder(new Vector3(c.x, spireBaseY - 24f, c.z), 8f, 14f, 24f, 8, RibMetal, false, true);
                litHull.AddCylinder(new Vector3(c.x, spireBaseY - 72f, c.z), 3.2f, 6.5f, 48f, 8, HullLight, false, true);
                litDark.AddCylinder(new Vector3(c.x, spireBaseY - 110f, c.z), 1.0f, 2.8f, 38f, 6, HullDark, false, true);
                glow.AddCylinder(new Vector3(c.x, spireBaseY - 43f, c.z), 6.0f, 6.4f, 5f, 8, GlowCyan, false, false);
                glow.AddCylinder(new Vector3(c.x, spireBaseY - 72f, c.z), 3.6f, 4.0f, 4f, 8, GlowViolet, false, false);

                AddCubeBeacon(1, new Vector3(c.x, spireBaseY - spireLen - 3f, c.z), 4.8f, 58f);
            }
        }

        // =====================================================================
        // 2. 6 INDEPENDENTLY MOVING FLOATING CIRCULAR DOCKING DISCS (r = 185m)
        // =====================================================================

        void BuildMovingDockingDiscs(Material hullMat, Material darkMat, Material glowMat)
        {
            // Build local disc geometry once at local origin (0,0,0) and share meshes across all 6 discRoots
            var discHullBuilder = new MeshBuilder();
            var discDarkBuilder = new MeshBuilder();
            var discGlowBuilder = new MeshBuilder();
            BuildLocalDockingDiscGeometry(discHullBuilder, discDarkBuilder, discGlowBuilder);

            var discHullMesh = discHullBuilder.ToMesh("HubDiscLit_Hull");
            var discDarkMesh = discDarkBuilder.ToMesh("HubDiscLit_DarkMetal");
            var discGlowMesh = discGlowBuilder.ToMesh("HubDiscGlow");
            ownedMeshes.Add(discHullMesh);
            ownedMeshes.Add(discDarkMesh);
            ownedMeshes.Add(discGlowMesh);

            // Populate local disc beacon points for even (0) and odd (1) disc parities
            for (int parity = 0; parity < 2; parity++)
                BuildLocalDiscBeacons(parity);

            for (int i = 0; i < DiscCount; i++)
            {
                var root = new GameObject("HubDockDisc_" + i);
                root.transform.SetParent(owner.transform, false);
                discRoots[i] = root;

                SpawnMeshObject(root.transform, "DiscLit_Hull", discHullMesh, hullMat, true);
                SpawnMeshObject(root.transform, "DiscLit_DarkMetal", discDarkMesh, darkMat, true);
                SpawnMeshObject(root.transform, "DiscGlow", discGlowMesh, glowMat, false);
            }
        }

        void BuildLocalDockingDiscGeometry(MeshBuilder litHull, MeshBuilder litDark, MeshBuilder glow)
        {
            const int sides = 32;
            const float topY = 0f;
            const float botY = -DiscThickness;

            // Main circular matte industrial slate deck (r = 185, top cap at exact local y=0, 22m upper tier + 4m tapered lower hull)
            litHull.AddCylinder(new Vector3(0f, topY - 22f, 0f), DiscRadius, DiscRadius, 22f, sides, DeckSurface, true, false);
            litDark.AddCylinder(new Vector3(0f, botY, 0f), DiscRadius - 9f, DiscRadius, 4f, sides, DeckDark, false, true);

            // Stepped outer armored rim lip (clean +0.45m clearance above topY=0 to prevent distant Z-fighting)
            litDark.AddFlatRing(new Vector3(0f, topY + 0.45f, 0f), DiscRadius - 4.5f, DiscRadius + 1.5f, 1.6f, sides, RibMetal);
            litDark.AddFlatRing(new Vector3(0f, botY + 2f, 0f), DiscRadius - 7f, DiscRadius + 2f, 4f, sides, HullDark);

            // 24 armored perimeter buttress ribs around the disc side wall
            const int buttressCount = 24;
            for (int i = 0; i < buttressCount; i++)
            {
                float a = i * (Mathf.PI * 2f / buttressCount);
                Vector3 radDir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Vector3 tanDir = new Vector3(Mathf.Cos(a), 0f, -Mathf.Sin(a));
                Vector3 bPos = new Vector3(0f, topY - 12f, 0f) + radDir * (DiscRadius + 1.2f);
                AddAlignedBox(litDark, bPos, radDir, Vector3.up, tanDir, new Vector3(5f, 22f, 6.5f), RibMetal);
            }

            // 12 muted illuminated rim panels around the disc vertical side wall
            for (int i = 0; i < 12; i++)
            {
                float a = (i + 0.5f) * (Mathf.PI * 2f / 12f);
                Vector3 radDir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Vector3 tanDir = new Vector3(Mathf.Cos(a), 0f, -Mathf.Sin(a));
                Vector3 pPos = new Vector3(0f, topY - 11.5f, 0f) + radDir * (DiscRadius + 0.8f);
                Color panelCol = (i % 3 == 0) ? DeckMarkCyan : (i % 3 == 1) ? DeckMarkViolet : DeckMarkMagenta;
                AddAlignedBox(glow, pPos, radDir, Vector3.up, tanDir, new Vector3(2.2f, 6.5f, 26f), panelCol);
            }

            // Clean, understated concentric deck markings raised to y=+0.45m (zero Z-fighting/moiré at 500-1500m)
            const float deckMarkY = topY + 0.45f;
            glow.AddFlatRing(new Vector3(0f, deckMarkY, 0f), 23.2f, 25.8f, 0.38f, sides, DeckMarkViolet);
            glow.AddFlatRing(new Vector3(0f, deckMarkY, 0f), 53.6f, 56.4f, 0.38f, sides, DeckMarkCyan);
            glow.AddFlatRing(new Vector3(0f, deckMarkY, 0f), 113.6f, 116.4f, 0.38f, sides, DeckMarkMagenta);
            glow.AddFlatRing(new Vector3(0f, deckMarkY, 0f), 173.0f, 176.5f, 0.42f, sides, DeckMarkCyan);

            // 4 radial berth dividers & calm amber landing pad brackets (all raised >= +0.45m above y=0)
            const float bracketCenterY = deckMarkY + 0.20f;
            for (int q = 0; q < 4; q++)
            {
                float divAngle = (45f + q * 90f) * Mathf.Deg2Rad;
                Vector3 divRad = new Vector3(Mathf.Sin(divAngle), 0f, Mathf.Cos(divAngle));
                Vector3 divTan = new Vector3(Mathf.Cos(divAngle), 0f, -Mathf.Sin(divAngle));
                Vector3 divCenter = new Vector3(0f, deckMarkY + 0.35f, 0f) + divRad * 114f;
                AddAlignedBox(litDark, divCenter, divRad, Vector3.up, divTan, new Vector3(110f, 0.70f, 5.0f), DeckDark);
                AddAlignedBox(glow, divCenter + Vector3.up * 0.50f, divRad, Vector3.up, divTan, new Vector3(106f, 0.24f, 1.2f), DeckMarkAmber);

                Vector3 bayPos = new Vector3(0f, topY + 3.0f, 0f) + divRad * 160f;
                AddAlignedBox(litHull, bayPos, divRad, Vector3.up, divTan, new Vector3(16f, 7f, 18f), HullBase);
                AddAlignedBox(glow, bayPos + Vector3.up * 3.95f, divRad, Vector3.up, divTan, new Vector3(12f, 0.6f, 2.8f), DeckMarkCyan);

                float padAngle = (q * 90f) * Mathf.Deg2Rad;
                Vector3 padRad = new Vector3(Mathf.Sin(padAngle), 0f, Mathf.Cos(padAngle));
                Vector3 padTan = new Vector3(Mathf.Cos(padAngle), 0f, -Mathf.Sin(padAngle));
                Vector3 padMid = new Vector3(0f, bracketCenterY, 0f) + padRad * 144f;

                AddAlignedBox(glow, padMid + padRad * 17f, padRad, Vector3.up, padTan, new Vector3(2.0f, 0.40f, 44f), DeckMarkAmber);
                AddAlignedBox(glow, padMid - padRad * 17f, padRad, Vector3.up, padTan, new Vector3(2.0f, 0.40f, 34f), DeckMarkAmber);
                for (int s = -1; s <= 1; s += 2)
                {
                    AddAlignedBox(glow, padMid + padRad * 10f + padTan * (s * 21f), padRad, Vector3.up, padTan, new Vector3(14f, 0.40f, 2.0f), DeckMarkAmber);
                    AddAlignedBox(glow, padMid - padRad * 10f + padTan * (s * 16f), padRad, Vector3.up, padTan, new Vector3(14f, 0.40f, 2.0f), DeckMarkAmber);
                }

                Vector3 innerPad = new Vector3(0f, bracketCenterY, 0f) + padRad * 85f;
                AddAlignedBox(glow, innerPad + padRad * 10f, padRad, Vector3.up, padTan, new Vector3(1.8f, 0.40f, 22f), DeckMarkAmber);
                AddAlignedBox(glow, innerPad - padRad * 10f, padRad, Vector3.up, padTan, new Vector3(1.8f, 0.40f, 16f), DeckMarkAmber);
            }

            // Central communications spire (r = 18 base sunk 0.5m into deck so bottom never coplanar with y=0, height 85m)
            litDark.AddCylinder(new Vector3(0f, topY - 0.5f, 0f), 18f, 14f, 16.5f, 12, RibMetal, true, false);
            litHull.AddCylinder(new Vector3(0f, topY + 16f, 0f), 12f, 8f, 26f, 12, HullBase, true, false);
            litDark.AddCylinder(new Vector3(0f, topY + 42f, 0f), 6.5f, 3.4f, 24f, 10, HullDark, true, false);
            litHull.AddCylinder(new Vector3(0f, topY + 66f, 0f), 2.4f, 0.8f, 19f, 8, HullBase, true, false);

            for (int f = 0; f < 4; f++)
            {
                float a = (f * 90f) * Mathf.Deg2Rad;
                Vector3 rad = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Vector3 tan = new Vector3(Mathf.Cos(a), 0f, -Mathf.Sin(a));
                AddAlignedBox(litDark, new Vector3(0f, topY + 11.5f, 0f) + rad * 15f,
                    rad, Vector3.up, tan, new Vector3(10f, 24f, 3.2f), HullDark);
            }

            glow.AddCylinder(new Vector3(0f, topY + 15f, 0f), 14.4f, 14.0f, 3.2f, 12, DeckMarkCyan, false, false);
            glow.AddCylinder(new Vector3(0f, topY + 31f, 0f), 10.2f, 9.8f, 2.8f, 12, DeckMarkMagenta, false, false);
            glow.AddCylinder(new Vector3(0f, topY + 48f, 0f), 6.0f, 5.7f, 2.6f, 10, DeckMarkCyan, false, false);
            glow.AddCylinder(new Vector3(0f, topY + 63f, 0f), 4.0f, 3.8f, 2.4f, 10, DeckMarkMagenta, false, false);

            // Underside tapered reactor / thruster pylon (~65m below disc)
            litDark.AddCylinder(new Vector3(0f, botY - 20f, 0f), 56f, 96f, 20f, 16, HullDark, false, true);
            litHull.AddCylinder(new Vector3(0f, botY - 44f, 0f), 28f, 52f, 24f, 12, HullBase, false, true);
            litDark.AddCylinder(new Vector3(0f, botY - 65f, 0f), 9f, 24f, 21f, 10, RibMetal, false, true);

            for (int f = 0; f < 4; f++)
            {
                float a = (45f + f * 90f) * Mathf.Deg2Rad;
                Vector3 rad = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Vector3 tan = new Vector3(Mathf.Cos(a), 0f, -Mathf.Sin(a));
                AddAlignedBox(litDark, new Vector3(0f, botY - 26f, 0f) + rad * 52f,
                    rad, Vector3.up, tan, new Vector3(36f, 34f, 4.5f), HullRecess);
            }

            glow.AddCylinder(new Vector3(0f, botY - 28f, 0f), 46f, 50f, 5.5f, 12, GlowCyan, false, false);
            glow.AddCylinder(new Vector3(0f, botY - 50f, 0f), 21f, 25f, 4.5f, 10, GlowViolet, false, false);

            // 6 short perimeter rim masts
            for (int b = 0; b < 6; b++)
            {
                float a = (30f + b * 60f) * Mathf.Deg2Rad;
                Vector3 rimPos = new Vector3(
                    Mathf.Sin(a) * (DiscRadius + 0.5f),
                    topY,
                    Mathf.Cos(a) * (DiscRadius + 0.5f));
                litDark.AddBox(rimPos + Vector3.up * 3.0f, new Vector3(1.6f, 7f, 1.6f), RibMetal);
            }
        }

        void BuildLocalDiscBeacons(int parity)
        {
            const float topY = 0f;
            const float botY = -DiscThickness;

            // Spire tip aviation strobe
            AddDiscParityBeacon(parity == 0 ? 0 : 1, parity, new Vector3(0f, topY + SpireHeight + 2.5f, 0f), 3.6f, 44f);

            // Underside reactor warning beacon
            AddDiscParityBeacon(2, parity, new Vector3(0f, botY - 68.5f, 0f), 3.8f, 46f);

            // 6 perimeter rim blinking beacons
            for (int b = 0; b < 6; b++)
            {
                float a = (30f + b * 60f) * Mathf.Deg2Rad;
                Vector3 rimPos = new Vector3(
                    Mathf.Sin(a) * (DiscRadius + 0.5f),
                    topY + 8.2f,
                    Mathf.Cos(a) * (DiscRadius + 0.5f));

                int bank;
                if (b % 3 == 0) bank = 2; // Red SlowWarning
                else if (b % 3 == 1) bank = parity == 0 ? 3 : 4; // Cyan ApproachPulse
                else bank = 5; // Amber DoubleStrobe

                AddDiscParityBeacon(bank, parity, rimPos, 2.5f, 28f);
            }
        }

        void UpdateDiscPositions(double t)
        {
            for (int i = 0; i < DiscCount; i++)
            {
                var root = discRoots[i];
                if (!root) continue;
                double angle = i * (Math.PI / 3.0) + t * 0.016;
                double r = 1080.0 + 140.0 * Math.Sin(t * 0.042 + i * 1.0471975512);
                double y = 140.0 * Math.Sin(t * 0.036 + i * 2.0943951024);
                // SOURCE coords: (Math.Sin(angle) * r, y, Math.Cos(angle) * r)
                // Convert to Unity local coords via Src(x, y, z) => new Vector3(x, y, -z):
                root.transform.localPosition = new Vector3(
                    (float)(Math.Sin(angle) * r),
                    (float)y,
                    (float)(-Math.Cos(angle) * r));
            }
        }

        // =====================================================================
        // 3. 12 PURE FLOATING HOLOGRAPHIC NEON ADVERTISEMENTS
        // (NO sticks, NO mounting struts, NO solid backing boxes, NO hitboxes)
        // =====================================================================

        void BuildFloatingHoloBillboards(
            Shader spriteShader,
            Shader haloShader,
            Texture2D radialHaloTex)
        {
            var haloBuilders = new UvMeshBuilder[HaloBankColors.Length];
            for (int i = 0; i < haloBuilders.Length; i++)
                haloBuilders[i] = new UvMeshBuilder();

            for (int i = 0; i < Billboards.Length; i++)
            {
                var spec = Billboards[i];
                Color primary = OriginalArt.ColorOf(spec.PrimaryHex);
                Color accent = OriginalArt.ColorOf(spec.AccentHex);

                Vector3 outN = spec.SrcOutNormal.normalized;
                Vector3 up = spec.SrcUp.normalized;
                Vector3 right = Vector3.Cross(up, outN).normalized;

                // Procedural translucent holographic signboard texture (double-sided pure projection)
                var tex = BuildHoloSignTexture(spec.Headline, spec.Tagline, primary, accent, spec.Icon);
                ownedTextures.Add(tex);
                Material faceMat = null;
                Transform signTransform = null;
                Vector3 baseLocalPos = Src(spec.SrcCenter);

                if (spriteShader)
                {
                    faceMat = new Material(spriteShader) { mainTexture = tex, color = Color.white };
                    ownedMaterials.Add(faceMat);

                    // Build double-sided quad centered at local (0,0,0) so transform can gently bob/hover
                    var faceBuilder = new UvMeshBuilder();
                    faceBuilder.AddQuad(outN * 0.12f, right, up, spec.Width, spec.Height);
                    faceBuilder.AddQuad(-outN * 0.12f, -right, up, spec.Width, spec.Height);

                    var faceMesh = faceBuilder.ToMesh("HubHoloSignFace_" + spec.Headline);
                    ownedMeshes.Add(faceMesh);
                    var go = SpawnMeshObject(owner.transform, "Billboard_" + spec.Headline, faceMesh, faceMat, false);
                    go.transform.localPosition = baseLocalPos;
                    signTransform = go.transform;
                }

                // Soft additive halo batched by color bank (double-sided for floating holographic glow)
                haloBuilders[spec.HaloBank].AddQuad(
                    spec.SrcCenter + outN * 0.6f, right, up, spec.Width * 1.42f, spec.Height * 1.62f);
                haloBuilders[spec.HaloBank].AddQuad(
                    spec.SrcCenter - outN * 0.6f, -right, up, spec.Width * 1.42f, spec.Height * 1.62f);

                signRuntimes.Add(new SignRuntime
                {
                    Transform = signTransform,
                    BaseLocalPos = baseLocalPos,
                    FaceMaterial = faceMat,
                    Phase = spec.FlickerSeed * 1.3f,
                    Seed = spec.FlickerSeed
                });
            }

            if (haloShader)
            {
                for (int i = 0; i < haloBuilders.Length; i++)
                {
                    if (haloBuilders[i].VertexCount == 0) continue;
                    Color c = OriginalArt.ColorOf(HaloBankColors[i]);
                    var mat = new Material(haloShader)
                    {
                        mainTexture = radialHaloTex,
                        color = new Color(c.r, c.g, c.b, 0.20f)
                    };
                    ownedMaterials.Add(mat);
                    var mesh = haloBuilders[i].ToMesh("HubBillboardHaloBank_" + i);
                    ownedMeshes.Add(mesh);
                    SpawnMeshObject(owner.transform, "BillboardHalos_" + i, mesh, mat, false);
                }
            }
        }

        // =====================================================================
        // 4. MASSIVE ROTATING HOLOGRAPHIC "QUB3" SIGN ABOVE THE CUBE
        // =====================================================================

        void BuildRotatingQub3Sign(Material darkMat, Material glowMat, Shader spriteShader, Shader haloShader, Texture2D radialHaloTex)
        {
            qub3SignRoot = new GameObject("HubQub3HoloSign");
            qub3SignRoot.transform.SetParent(owner.transform, false);
            qub3SignRoot.transform.localPosition = Src(0f, Qub3SignY, 0f);

            // Solid opaque obsidian divider slab between the front & back QUB3 faces so the
            // far-side letters never bleed through and overlap into unreadable double-text.
            var coreBuilder = new MeshBuilder();
            const float coreThick = 10f;
            coreBuilder.AddBox(Vector3.zero, new Vector3(Qub3SignWidth + 10f, Qub3SignHeight + 10f, coreThick), HullDark);
            var coreMesh = coreBuilder.ToMesh("HubQub3SignCoreMesh");
            ownedMeshes.Add(coreMesh);
            if (darkMat)
                SpawnMeshObject(qub3SignRoot.transform, "Qub3SignCore", coreMesh, darkMat, false);

            // Sleek neon border frame around the divider slab
            var frameBuilder = new MeshBuilder();
            float fw = Qub3SignWidth + 14f;
            float fh = Qub3SignHeight + 14f;
            frameBuilder.AddBox(new Vector3(0f, fh * 0.5f, 0f), new Vector3(fw, 4.5f, coreThick + 1.5f), GlowCyan);
            frameBuilder.AddBox(new Vector3(0f, -fh * 0.5f, 0f), new Vector3(fw, 4.5f, coreThick + 1.5f), GlowMagenta);
            frameBuilder.AddBox(new Vector3(-fw * 0.5f, 0f, 0f), new Vector3(4.5f, fh, coreThick + 1.5f), GlowCyan);
            frameBuilder.AddBox(new Vector3(fw * 0.5f, 0f, 0f), new Vector3(4.5f, fh, coreThick + 1.5f), GlowMagenta);
            var frameMesh = frameBuilder.ToMesh("HubQub3SignFrameMesh");
            ownedMeshes.Add(frameMesh);
            if (glowMat)
                SpawnMeshObject(qub3SignRoot.transform, "Qub3SignFrame", frameMesh, glowMat, false);

            var qub3Tex = BuildQub3LogoTexture();
            ownedTextures.Add(qub3Tex);

            if (spriteShader)
            {
                qub3SignMat = new Material(spriteShader) { mainTexture = qub3Tex, color = Color.white };
                if (qub3SignMat.HasProperty("_Cull"))
                    qub3SignMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Back);
                ownedMaterials.Add(qub3SignMat);

                var signBuilder = new UvMeshBuilder();
                // Front (+Z) and back (-Z) faces mounted cleanly outside the opaque 10m core
                signBuilder.AddQuad(new Vector3(0f, 0f, coreThick * 0.5f + 1.4f), Vector3.right, Vector3.up, Qub3SignWidth, Qub3SignHeight);
                signBuilder.AddQuad(new Vector3(0f, 0f, -(coreThick * 0.5f + 1.4f)), -Vector3.right, Vector3.up, Qub3SignWidth, Qub3SignHeight);

                var signMesh = signBuilder.ToMesh("HubQub3HoloSignMesh");
                ownedMeshes.Add(signMesh);
                SpawnMeshObject(qub3SignRoot.transform, "Qub3HoloLogo", signMesh, qub3SignMat, false);
            }

            if (haloShader && radialHaloTex)
            {
                qub3HaloMat = new Material(haloShader)
                {
                    mainTexture = radialHaloTex,
                    color = new Color(0.32f, 0.82f, 1.0f, 0.24f)
                };
                ownedMaterials.Add(qub3HaloMat);

                var haloBuilder = new UvMeshBuilder();
                haloBuilder.AddQuad(new Vector3(0f, 0f, coreThick * 0.5f + 2.6f), Vector3.right, Vector3.up, Qub3SignWidth * 1.24f, Qub3SignHeight * 1.65f);
                haloBuilder.AddQuad(new Vector3(0f, 0f, -(coreThick * 0.5f + 2.6f)), -Vector3.right, Vector3.up, Qub3SignWidth * 1.24f, Qub3SignHeight * 1.65f);

                var haloMesh = haloBuilder.ToMesh("HubQub3HoloHaloMesh");
                ownedMeshes.Add(haloMesh);
                SpawnMeshObject(qub3SignRoot.transform, "Qub3HoloHalo", haloMesh, qub3HaloMat, false);
            }
        }

        // =====================================================================
        // 5. BATCHED BLINKING AVIATION BEACONS (CUBE SPACE + DISC-LOCAL SPACE)
        // =====================================================================

        void BuildBeaconBankObjects(Shader coreShader, Shader haloShader, Texture2D radialHaloTex)
        {
            for (int i = 0; i < beaconBanks.Length; i++)
            {
                var bank = beaconBanks[i];
                bool hasAny = bank.CubeGroup.Points.Count > 0
                    || bank.DiscParityGroups[0].Points.Count > 0
                    || bank.DiscParityGroups[1].Points.Count > 0;
                if (!hasAny) continue;

                if (coreShader)
                {
                    bank.CoreMaterial = new Material(coreShader) { color = bank.LitColor };
                    ownedMaterials.Add(bank.CoreMaterial);
                }

                if (haloShader)
                {
                    bank.HaloMaterial = new Material(haloShader)
                    {
                        mainTexture = radialHaloTex,
                        color = new Color(bank.LitColor.r, bank.LitColor.g, bank.LitColor.b, 0.5f)
                    };
                    ownedMaterials.Add(bank.HaloMaterial);
                }

                // Cube corner beacons in cube space
                if (bank.CubeGroup.Points.Count > 0)
                {
                    CommitBeaconGroupMeshes(
                        bank.CubeGroup,
                        "HubCubeBeacon_" + bank.Name,
                        new Bounds(Vector3.zero, new Vector3(1400f, 1500f, 1400f)),
                        bank.CoreMaterial != null,
                        bank.HaloMaterial != null);
                    AttachBeaconGroupObjects(owner.transform, "CubeBeacon_" + bank.Name, bank.CubeGroup, bank.CoreMaterial, bank.HaloMaterial);
                }

                // Disc local beacons (shared meshes per parity, parented directly to each discRoots[d])
                for (int parity = 0; parity < 2; parity++)
                {
                    var group = bank.DiscParityGroups[parity];
                    if (group.Points.Count == 0) continue;

                    CommitBeaconGroupMeshes(
                        group,
                        "HubDiscBeaconP" + parity + "_" + bank.Name,
                        new Bounds(Vector3.zero, new Vector3(460f, 300f, 460f)),
                        bank.CoreMaterial != null,
                        bank.HaloMaterial != null);

                    for (int d = parity; d < DiscCount; d += 2)
                    {
                        if (discRoots[d])
                            AttachBeaconGroupObjects(discRoots[d].transform, "DiscBeacon_" + bank.Name, group, bank.CoreMaterial, bank.HaloMaterial);
                    }
                }
            }
        }

        void CommitBeaconGroupMeshes(BeaconMeshGroup group, string meshPrefix, Bounds haloBounds, bool makeCore, bool makeHalo)
        {
            if (makeCore && group.CoreBuilder.VertexCount > 0)
            {
                group.CoreMesh = group.CoreBuilder.ToMesh(meshPrefix + "_Cores");
                ownedMeshes.Add(group.CoreMesh);
            }

            if (makeHalo && group.Points.Count > 0)
            {
                int count = group.Points.Count;
                group.HaloVerts = new Vector3[count * 4];
                var uvs = new Vector2[count * 4];
                var tris = new int[count * 6];
                for (int p = 0; p < count; p++)
                {
                    int v = p * 4;
                    int t = p * 6;
                    Vector3 pos = group.Points[p].UnityPos;
                    group.HaloVerts[v + 0] = pos;
                    group.HaloVerts[v + 1] = pos;
                    group.HaloVerts[v + 2] = pos;
                    group.HaloVerts[v + 3] = pos;
                    uvs[v + 0] = new Vector2(0f, 0f);
                    uvs[v + 1] = new Vector2(1f, 0f);
                    uvs[v + 2] = new Vector2(1f, 1f);
                    uvs[v + 3] = new Vector2(0f, 1f);
                    tris[t + 0] = v + 0; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
                    tris[t + 3] = v + 0; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
                }

                var haloMesh = new Mesh { name = meshPrefix + "_Halos" };
                haloMesh.MarkDynamic();
                haloMesh.vertices = group.HaloVerts;
                haloMesh.uv = uvs;
                haloMesh.triangles = tris;
                haloMesh.bounds = haloBounds;
                group.HaloMesh = haloMesh;
                ownedMeshes.Add(haloMesh);
            }
        }

        void AttachBeaconGroupObjects(Transform parent, string namePrefix, BeaconMeshGroup group, Material coreMat, Material haloMat)
        {
            if (group.CoreMesh && coreMat)
                SpawnMeshObject(parent, namePrefix + "_Cores", group.CoreMesh, coreMat, false);
            if (group.HaloMesh && haloMat)
                SpawnMeshObject(parent, namePrefix + "_Halos", group.HaloMesh, haloMat, false);
        }

        // =====================================================================
        // PER-FRAME TICK
        // =====================================================================

        public void Tick(double serverSeconds, Camera camera)
        {
            if (disposed || !owner) return;

            double t = ((serverSeconds % 86400.0) + 86400.0) % 86400.0;
            float tf = (float)t;

            // 1. Deterministic moving orbits for all 6 floating circular docking discs
            UpdateDiscPositions(t);

            // 2. Massive rotating holographic QUB3 sign above the cube
            if (qub3SignRoot)
                qub3SignRoot.transform.localRotation = Quaternion.Euler(0f, (float)(t * 14.0), 0f);
            if (qub3SignMat)
            {
                float shimmer = 0.94f + 0.06f * Mathf.Sin(tf * 2.4f);
                qub3SignMat.color = new Color(shimmer, shimmer, shimmer, 0.96f + 0.04f * Mathf.Sin(tf * 1.7f));
            }
            if (qub3HaloMat)
            {
                float glowPulse = 0.25f + 0.08f * Mathf.Sin(tf * 1.8f);
                qub3HaloMat.color = new Color(0.32f, 0.82f, 1.0f, glowPulse);
            }

            // 3. Subtle holographic hover/bob, wave & micro-flicker on floating ad holograms
            for (int i = 0; i < signRuntimes.Count; i++)
            {
                var s = signRuntimes[i];
                if (s.Transform)
                {
                    float bob = Mathf.Sin(tf * 1.15f + s.Phase) * 2.2f;
                    s.Transform.localPosition = s.BaseLocalPos + new Vector3(0f, bob, 0f);
                }
                if (!s.FaceMaterial) continue;
                float wave = 0.95f + 0.05f * Mathf.Sin(tf * 2.1f + s.Phase);
                float flicker = 1f;
                float slot = Mathf.Floor(tf * 14f + s.Seed * 7f);
                float h = Mathf.Abs(Mathf.Sin(slot * 12.9898f + s.Seed * 78.233f) * 43758.5453f);
                h -= Mathf.Floor(h);
                if (h > 0.986f) flicker = 0.62f;
                float intensity = wave * flicker;
                s.FaceMaterial.color = new Color(intensity, intensity, intensity, 0.92f * flicker + 0.08f);
            }

            // 4. Camera basis in owner/disc local space for billboarded blinking beacon halos
            Vector3 camRight = camera ? camera.transform.right : Vector3.right;
            Vector3 camUp = camera ? camera.transform.up : Vector3.up;

            for (int i = 0; i < beaconBanks.Length; i++)
            {
                var bank = beaconBanks[i];
                float pulse = EvaluateBeacon(tf, bank.Rate, bank.Phase, bank.Pattern);
                if (bank.CoreMaterial)
                    bank.CoreMaterial.color = Color.Lerp(bank.DimColor, bank.LitColor, pulse);
                if (bank.HaloMaterial)
                    bank.HaloMaterial.color = new Color(
                        bank.LitColor.r, bank.LitColor.g, bank.LitColor.b,
                        Mathf.Lerp(0.06f, 0.88f, pulse));

                float scaleFactor = Mathf.Lerp(0.45f, 1.35f, pulse) * 0.5f;
                UpdateBeaconHaloGroup(bank.CubeGroup, camRight, camUp, scaleFactor);
                UpdateBeaconHaloGroup(bank.DiscParityGroups[0], camRight, camUp, scaleFactor);
                UpdateBeaconHaloGroup(bank.DiscParityGroups[1], camRight, camUp, scaleFactor);
            }
        }

        static void UpdateBeaconHaloGroup(BeaconMeshGroup group, Vector3 camRight, Vector3 camUp, float scaleFactor)
        {
            if (!group.HaloMesh || group.HaloVerts == null || group.Points.Count == 0) return;
            var pts = group.Points;
            var verts = group.HaloVerts;
            for (int p = 0; p < pts.Count; p++)
            {
                float half = pts[p].HaloSize * scaleFactor;
                Vector3 c = pts[p].UnityPos;
                Vector3 rx = camRight * half;
                Vector3 uy = camUp * half;
                int v = p * 4;
                verts[v + 0] = c - rx - uy;
                verts[v + 1] = c + rx - uy;
                verts[v + 2] = c + rx + uy;
                verts[v + 3] = c - rx + uy;
            }
            group.HaloMesh.vertices = verts;
        }

        static float EvaluateBeacon(float seconds, float rate, float phase, BeaconPattern pattern)
        {
            float t = (seconds * rate + phase) % 1f;
            if (t < 0f) t += 1f;
            switch (pattern)
            {
                case BeaconPattern.DoubleStrobe:
                    if (t < 0.08f) return Mathf.Sin(t / 0.08f * Mathf.PI);
                    if (t >= 0.15f && t < 0.23f) return Mathf.Sin((t - 0.15f) / 0.08f * Mathf.PI);
                    return 0.04f;
                case BeaconPattern.SlowWarning:
                    if (t < 0.22f) return Mathf.Sin(t / 0.22f * Mathf.PI);
                    return 0.05f;
                default: // ApproachPulse
                    float s = 0.5f + 0.5f * Mathf.Sin(t * Mathf.PI * 2f);
                    return 0.12f + 0.88f * s * s;
            }
        }

        // =====================================================================
        // MESH & MATERIAL HELPERS
        // =====================================================================

        Material MakeLitMaterial(float metal, float rough)
        {
            var m = new Material(OriginalArt.Lit) { color = Color.white };
            m.SetFloat("_Standard", 1f);
            m.SetFloat("_Metalness", metal);
            m.SetFloat("_Roughness", rough);
            ownedMaterials.Add(m);
            return m;
        }

        void SpawnBatchedMesh(Transform parent, string name, MeshBuilder builder, Material material, bool shadows)
        {
            if (builder.VertexCount == 0) return;
            var mesh = builder.ToMesh(name);
            ownedMeshes.Add(mesh);
            SpawnMeshObject(parent, name, mesh, material, shadows);
        }

        static GameObject SpawnMeshObject(Transform parent, string name, Mesh mesh, Material material, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = shadows;
            return go;
        }

        // Builds a box in SOURCE space along arbitrary orthonormal basis (srcX, srcY, srcZ)
        static void AddAlignedBox(
            MeshBuilder b,
            Vector3 srcCenter,
            Vector3 srcX,
            Vector3 srcY,
            Vector3 srcZ,
            Vector3 size,
            Color color)
        {
            b.AddBasisBox(srcCenter, srcX, srcY, srcZ, size, color);
        }

        // =====================================================================
        // PROCEDURAL BATCHED MESH BUILDERS
        // =====================================================================

        sealed class MeshBuilder
        {
            readonly List<Vector3> verts = new List<Vector3>(4096);
            readonly List<Vector3> norms = new List<Vector3>(4096);
            readonly List<Color> cols = new List<Color>(4096);
            readonly List<int> tris = new List<int>(8192);

            public int VertexCount => verts.Count;

            void AddQuadUnity(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 desiredOutNormal, Color col)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(n, desiredOutNormal) < 0f)
                {
                    var tmp = b; b = d; d = tmp;
                    n = -n;
                }
                float mag = n.magnitude;
                Vector3 normal = mag > 1e-6f ? n / mag : desiredOutNormal.normalized;

                int idx = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                norms.Add(normal); norms.Add(normal); norms.Add(normal); norms.Add(normal);
                cols.Add(col); cols.Add(col); cols.Add(col); cols.Add(col);
                tris.Add(idx + 0); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx + 0); tris.Add(idx + 2); tris.Add(idx + 3);
            }

            void AddTriUnity(Vector3 a, Vector3 b, Vector3 c, Vector3 desiredOutNormal, Color col)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(n, desiredOutNormal) < 0f)
                {
                    var tmp = b; b = c; c = tmp;
                    n = -n;
                }
                float mag = n.magnitude;
                Vector3 normal = mag > 1e-6f ? n / mag : desiredOutNormal.normalized;

                int idx = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                norms.Add(normal); norms.Add(normal); norms.Add(normal);
                cols.Add(col); cols.Add(col); cols.Add(col);
                tris.Add(idx + 0); tris.Add(idx + 1); tris.Add(idx + 2);
            }

            public void AddBox(Vector3 srcCenter, Vector3 size, Color col)
            {
                AddBasisBox(srcCenter, Vector3.right, Vector3.up, Vector3.forward, size, col);
            }

            public void AddBasisBox(Vector3 srcCenter, Vector3 srcX, Vector3 srcY, Vector3 srcZ, Vector3 size, Color col)
            {
                Vector3 hx = srcX * (size.x * 0.5f);
                Vector3 hy = srcY * (size.y * 0.5f);
                Vector3 hz = srcZ * (size.z * 0.5f);

                Vector3 p000 = Src(srcCenter - hx - hy - hz);
                Vector3 p100 = Src(srcCenter + hx - hy - hz);
                Vector3 p110 = Src(srcCenter + hx + hy - hz);
                Vector3 p010 = Src(srcCenter - hx + hy - hz);
                Vector3 p001 = Src(srcCenter - hx - hy + hz);
                Vector3 p101 = Src(srcCenter + hx - hy + hz);
                Vector3 p111 = Src(srcCenter + hx + hy + hz);
                Vector3 p011 = Src(srcCenter - hx + hy + hz);

                Vector3 uX = Src(srcX);
                Vector3 uY = Src(srcY);
                Vector3 uZ = Src(srcZ);

                AddQuadUnity(p100, p110, p111, p101, uX, col);   // +X
                AddQuadUnity(p001, p011, p010, p000, -uX, col);  // -X
                AddQuadUnity(p010, p011, p111, p110, uY, col);   // +Y
                AddQuadUnity(p001, p000, p100, p101, -uY, col);  // -Y
                AddQuadUnity(p001, p101, p111, p011, uZ, col);   // +Z
                AddQuadUnity(p100, p000, p010, p110, -uZ, col);  // -Z
            }

            public void AddTrianglePlate(Vector3 srcA, Vector3 srcB, Vector3 srcC, float thickness, Vector3 srcOutNormal, Color col)
            {
                Vector3 off = srcOutNormal.normalized * (thickness * 0.5f);
                Vector3 fA = Src(srcA + off), fB = Src(srcB + off), fC = Src(srcC + off);
                Vector3 bA = Src(srcA - off), bB = Src(srcB - off), bC = Src(srcC - off);
                Vector3 uOut = Src(srcOutNormal).normalized;

                AddTriUnity(fA, fB, fC, uOut, col);
                AddTriUnity(bA, bC, bB, -uOut, col);
                Vector3 mid = (fA + fB + fC + bA + bB + bC) / 6f;
                AddQuadUnity(fA, fB, bB, bA, ((fA + fB) * 0.5f - mid), col);
                AddQuadUnity(fB, fC, bC, bB, ((fB + fC) * 0.5f - mid), col);
                AddQuadUnity(fC, fA, bA, bC, ((fC + fA) * 0.5f - mid), col);
            }

            public void AddCylinder(Vector3 srcBottomCenter, float rBottom, float rTop, float height, int sides, Color col, bool capTop, bool capBottom)
            {
                Vector3 uBotCenter = Src(srcBottomCenter);
                Vector3 uTopCenter = Src(srcBottomCenter + new Vector3(0f, height, 0f));

                for (int i = 0; i < sides; i++)
                {
                    float a0 = i * (Mathf.PI * 2f / sides);
                    float a1 = (i + 1) * (Mathf.PI * 2f / sides);
                    float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
                    float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);

                    Vector3 b0 = Src(srcBottomCenter + new Vector3(s0 * rBottom, 0f, c0 * rBottom));
                    Vector3 b1 = Src(srcBottomCenter + new Vector3(s1 * rBottom, 0f, c1 * rBottom));
                    Vector3 t0 = Src(srcBottomCenter + new Vector3(s0 * rTop, height, c0 * rTop));
                    Vector3 t1 = Src(srcBottomCenter + new Vector3(s1 * rTop, height, c1 * rTop));

                    float am = (a0 + a1) * 0.5f;
                    Vector3 outHint = Src(new Vector3(Mathf.Sin(am), 0f, Mathf.Cos(am)));
                    AddQuadUnity(b0, b1, t1, t0, outHint, col);

                    if (capTop && rTop > 0.01f)
                        AddTriUnity(uTopCenter, t0, t1, Vector3.up, col);
                    if (capBottom && rBottom > 0.01f)
                        AddTriUnity(uBotCenter, b1, b0, Vector3.down, col);
                }
            }

            public void AddFlatRing(Vector3 srcBottomCenter, float rInner, float rOuter, float thickness, int sides, Color col)
            {
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i * (Mathf.PI * 2f / sides);
                    float a1 = (i + 1) * (Mathf.PI * 2f / sides);
                    float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
                    float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);

                    Vector3 bi0 = Src(srcBottomCenter + new Vector3(s0 * rInner, 0f, c0 * rInner));
                    Vector3 bi1 = Src(srcBottomCenter + new Vector3(s1 * rInner, 0f, c1 * rInner));
                    Vector3 bo0 = Src(srcBottomCenter + new Vector3(s0 * rOuter, 0f, c0 * rOuter));
                    Vector3 bo1 = Src(srcBottomCenter + new Vector3(s1 * rOuter, 0f, c1 * rOuter));

                    Vector3 ti0 = bi0 + Vector3.up * thickness;
                    Vector3 ti1 = bi1 + Vector3.up * thickness;
                    Vector3 to0 = bo0 + Vector3.up * thickness;
                    Vector3 to1 = bo1 + Vector3.up * thickness;

                    float am = (a0 + a1) * 0.5f;
                    Vector3 outHint = Src(new Vector3(Mathf.Sin(am), 0f, Mathf.Cos(am)));

                    AddQuadUnity(ti0, to0, to1, ti1, Vector3.up, col);
                    AddQuadUnity(bo0, bo1, to1, to0, outHint, col);
                    AddQuadUnity(bi1, bi0, ti0, ti1, -outHint, col);
                }
            }

            public void AddOctaSphere(Vector3 srcCenter, float radius, Color col)
            {
                Vector3 c = Src(srcCenter);
                Vector3 px = c + Vector3.right * radius;
                Vector3 nx = c - Vector3.right * radius;
                Vector3 py = c + Vector3.up * radius;
                Vector3 ny = c - Vector3.up * radius;
                Vector3 pz = c + Vector3.forward * radius;
                Vector3 nz = c - Vector3.forward * radius;

                AddTriUnity(py, pz, px, (Vector3.up + Vector3.forward + Vector3.right), col);
                AddTriUnity(py, px, nz, (Vector3.up + Vector3.right - Vector3.forward), col);
                AddTriUnity(py, nz, nx, (Vector3.up - Vector3.forward - Vector3.right), col);
                AddTriUnity(py, nx, pz, (Vector3.up - Vector3.right + Vector3.forward), col);

                AddTriUnity(ny, px, pz, (-Vector3.up + Vector3.forward + Vector3.right), col);
                AddTriUnity(ny, nz, px, (-Vector3.up + Vector3.right - Vector3.forward), col);
                AddTriUnity(ny, nx, nz, (-Vector3.up - Vector3.forward - Vector3.right), col);
                AddTriUnity(ny, pz, nx, (-Vector3.up - Vector3.right + Vector3.forward), col);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh
                {
                    name = name,
                    indexFormat = IndexFormat.UInt32
                };
                mesh.SetVertices(verts);
                mesh.SetNormals(norms);
                mesh.SetColors(cols);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        sealed class UvMeshBuilder
        {
            readonly List<Vector3> verts = new List<Vector3>(64);
            readonly List<Vector2> uvs = new List<Vector2>(64);
            readonly List<int> tris = new List<int>(96);

            public int VertexCount => verts.Count;

            public void AddQuad(Vector3 srcCenter, Vector3 srcRight, Vector3 srcUp, float width, float height)
            {
                Vector3 hr = srcRight.normalized * (width * 0.5f);
                Vector3 hu = srcUp.normalized * (height * 0.5f);

                Vector3 bl = Src(srcCenter - hr - hu);
                Vector3 br = Src(srcCenter + hr - hu);
                Vector3 tr = Src(srcCenter + hr + hu);
                Vector3 tl = Src(srcCenter - hr + hu);

                Vector3 outN = Src(Vector3.Cross(srcRight, srcUp));
                Vector3 triN = Vector3.Cross(br - bl, tr - bl);
                int idx = verts.Count;
                verts.Add(bl); verts.Add(br); verts.Add(tr); verts.Add(tl);
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(1f, 1f));
                uvs.Add(new Vector2(0f, 1f));

                if (Vector3.Dot(triN, outN) >= 0f)
                {
                    tris.Add(idx + 0); tris.Add(idx + 1); tris.Add(idx + 2);
                    tris.Add(idx + 0); tris.Add(idx + 2); tris.Add(idx + 3);
                }
                else
                {
                    tris.Add(idx + 0); tris.Add(idx + 2); tris.Add(idx + 1);
                    tris.Add(idx + 0); tris.Add(idx + 3); tris.Add(idx + 2);
                }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(verts);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        // =====================================================================
        // PROCEDURAL TEXTURE GENERATORS
        // =====================================================================

        static Texture2D BuildRadialHaloTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "HubMegastructureRadialHalo",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float dy = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    float glow = Mathf.Pow(a, 2.2f) * 0.85f + Mathf.Pow(a, 6f) * 0.55f;
                    byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt(glow * 255f), 0, 255);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        // Massive high-res 1024x256 procedural SDF holographic "QUB3" logo
        static Texture2D BuildQub3LogoTexture()
        {
            var tex = new Texture2D(Qub3TexW, Qub3TexH, TextureFormat.RGBA32, true)
            {
                name = "HubQub3HoloLogoTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
                mipMapBias = -0.5f
            };

            const float yBot = 52f;
            const float yTop = 204f;
            const float yMid = 130f;
            const float hw = 13.5f;
            const float ch = 24f;
            const float chB = 20f;
            const float ch3 = 22f;
            const float waist = 18f;

            // Bold chamfered geometric Oxanium ExtraBold letter strokes
            const float q0 = 91f, q1 = 267f;
            const float u0 = 313f, u1 = 489f;
            const float b0 = 535f, b1 = 711f;
            const float n0 = 757f, n1 = 933f;

            var letters = new[]
            {
                new LetterGroup
                {
                    MinX = q0 - 44f, MaxX = q1 + 52f,
                    Segments = new[]
                    {
                        new SdfSegment(q0 + ch, yTop, q1 - ch, yTop, hw),
                        new SdfSegment(q1 - ch, yTop, q1, yTop - ch, hw),
                        new SdfSegment(q1, yTop - ch, q1, yBot + ch, hw),
                        new SdfSegment(q1, yBot + ch, q1 - ch, yBot, hw),
                        new SdfSegment(q1 - ch, yBot, q0 + ch, yBot, hw),
                        new SdfSegment(q0 + ch, yBot, q0, yBot + ch, hw),
                        new SdfSegment(q0, yBot + ch, q0, yTop - ch, hw),
                        new SdfSegment(q0, yTop - ch, q0 + ch, yTop, hw),
                        // Bold diagonal Q tail
                        new SdfSegment(q1 - 54f, yBot + 52f, q1 + 14f, yBot - 22f, 13f)
                    }
                },
                new LetterGroup
                {
                    MinX = u0 - 44f, MaxX = u1 + 44f,
                    Segments = new[]
                    {
                        new SdfSegment(u0, yTop, u0, yBot + ch, hw),
                        new SdfSegment(u0, yBot + ch, u0 + ch, yBot, hw),
                        new SdfSegment(u0 + ch, yBot, u1 - ch, yBot, hw),
                        new SdfSegment(u1 - ch, yBot, u1, yBot + ch, hw),
                        new SdfSegment(u1, yBot + ch, u1, yTop, hw)
                    }
                },
                new LetterGroup
                {
                    MinX = b0 - 44f, MaxX = b1 + 44f,
                    Segments = new[]
                    {
                        new SdfSegment(b0, yBot, b0, yTop, hw),
                        new SdfSegment(b0, yTop, b1 - chB - 6f, yTop, hw),
                        new SdfSegment(b1 - chB - 6f, yTop, b1 - 6f, yTop - chB, hw),
                        new SdfSegment(b1 - 6f, yTop - chB, b1 - 6f, yMid + waist, hw),
                        new SdfSegment(b1 - 6f, yMid + waist, b1 - 6f - waist, yMid, hw),
                        new SdfSegment(b0, yMid, b1 - 6f - waist, yMid, hw),
                        new SdfSegment(b1 - 6f - waist, yMid, b1, yMid - waist, hw),
                        new SdfSegment(b1, yMid - waist, b1, yBot + chB, hw),
                        new SdfSegment(b1, yBot + chB, b1 - chB, yBot, hw),
                        new SdfSegment(b0, yBot, b1 - chB, yBot, hw)
                    }
                },
                new LetterGroup
                {
                    MinX = n0 - 44f, MaxX = n1 + 44f,
                    Segments = new[]
                    {
                        new SdfSegment(n0, yTop - 14f, n0 + 8f, yTop, hw * 0.9f),
                        new SdfSegment(n0 + 8f, yTop, n1 - ch3, yTop, hw),
                        new SdfSegment(n1 - ch3, yTop, n1, yTop - ch3, hw),
                        new SdfSegment(n1, yTop - ch3, n1, yMid + waist, hw),
                        new SdfSegment(n1, yMid + waist, n1 - waist, yMid, hw),
                        new SdfSegment(n0 + 46f, yMid, n1 - waist, yMid, hw),
                        new SdfSegment(n1 - waist, yMid, n1, yMid - waist, hw),
                        new SdfSegment(n1, yMid - waist, n1, yBot + ch3, hw),
                        new SdfSegment(n1, yBot + ch3, n1 - ch3, yBot, hw),
                        new SdfSegment(n0 + 8f, yBot, n1 - ch3, yBot, hw),
                        new SdfSegment(n0 + 8f, yBot, n0, yBot + 14f, hw * 0.9f)
                    }
                }
            };

            Color colCyan = new Color(0.15f, 0.96f, 1.00f, 1f);
            Color colViolet = new Color(0.58f, 0.34f, 1.00f, 1f);
            Color colMagenta = new Color(1.00f, 0.22f, 0.90f, 1f);
            Color colCoreWhite = new Color(0.92f, 0.99f, 1.00f, 1f);

            var pixels = new Color32[Qub3TexW * Qub3TexH];
            for (int y = 0; y < Qub3TexH; y++)
            {
                float py = y + 0.5f;
                float ny = py / Qub3TexH;
                // Crisp subtle horizontal holographic scanlines
                int scanMod = y & 3;
                float scan = scanMod == 0 ? 0.78f : (scanMod == 2 ? 0.92f : 1.0f);
                // Smooth edge fade near top/bottom borders so bloom never clips hard
                float edgeFadeY = Mathf.Clamp01(Mathf.Min(py, Qub3TexH - py) / 14f);
                int rowOff = y * Qub3TexW;

                for (int x = 0; x < Qub3TexW; x++)
                {
                    float px = x + 0.5f;
                    float d = 1000f;
                    for (int li = 0; li < letters.Length; li++)
                    {
                        var lg = letters[li];
                        if (px < lg.MinX || px > lg.MaxX) continue;
                        var segs = lg.Segments;
                        for (int si = 0; si < segs.Length; si++)
                        {
                            var s = segs[si];
                            float sd = DistToSegment(px, py, s.Ax, s.Ay, s.Bx, s.By) - s.HalfW;
                            if (sd < d) d = sd;
                        }
                    }

                    if (d > 46f)
                    {
                        pixels[rowOff + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    float edgeFadeX = Mathf.Clamp01(Mathf.Min(px, Qub3TexW - px) / 16f);
                    float edgeFade = edgeFadeX * edgeFadeY;

                    // Synthwave electric cyan -> violet -> magenta gradient across QUB3
                    float gx = Mathf.Clamp01((px - 80f) / 864f);
                    Color grad = gx < 0.55f
                        ? Color.Lerp(colCyan, colViolet, gx / 0.55f)
                        : Color.Lerp(colViolet, colMagenta, (gx - 0.55f) / 0.45f);
                    // Slight vertical cool-top highlight
                    grad = Color.Lerp(grad, colCyan, ny * 0.20f);

                    // Anti-aliased core + glowing white-cyan inner spine
                    float coreMask = 1f - SmoothStep(-1.35f, 1.35f, d);
                    float innerSpine = Mathf.Clamp01((-d - 2.5f) / 7.5f);

                    // Tight hot neon rim + wide soft bloom halo
                    float posD = Mathf.Max(0f, d);
                    float tightGlow = Mathf.Exp(-posD * 0.145f) * 0.85f;
                    float wideGlow = Mathf.Exp(-posD * 0.055f) * 0.42f;
                    float halo = (tightGlow + wideGlow) * edgeFade;

                    float alpha = Mathf.Clamp01(Mathf.Max(coreMask, halo)) * (0.86f + 0.14f * scan);
                    Color coreCol = Color.Lerp(grad, colCoreWhite, 0.36f + 0.52f * innerSpine);
                    Color finalCol = Color.Lerp(grad * 1.08f, coreCol, coreMask) * scan;

                    pixels[rowOff + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(finalCol.r * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(finalCol.g * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(finalCol.b * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            return tex;
        }

        static float DistToSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax;
            float vy = by - ay;
            float wx = px - ax;
            float wy = py - ay;
            float lenSq = vx * vx + vy * vy;
            float t = lenSq > 1e-6f ? Mathf.Clamp01((wx * vx + wy * vy) / lenSq) : 0f;
            float dx = wx - t * vx;
            float dy = wy - t * vy;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        static float SmoothStep(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        // Pure floating translucent holographic advertisement texture
        static Texture2D BuildHoloSignTexture(string headline, string tagline, Color primary, Color accent, IconKind icon)
        {
            var tex = new Texture2D(TexW, TexH, TextureFormat.RGBA32, true)
            {
                name = "HubHoloNeonSign_" + headline,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
                mipMapBias = -0.6f
            };
            var buf = new Color[TexW * TexH];

            // Translucent holographic glass field (alpha 0.18..0.28 with crisp horizontal scanlines)
            Color tintTop = Color.Lerp(new Color(0.06f, 0.14f, 0.24f, 1f), primary, 0.22f);
            Color tintBot = Color.Lerp(new Color(0.04f, 0.07f, 0.16f, 1f), accent, 0.18f);
            for (int y = 0; y < TexH; y++)
            {
                float t = y / (float)(TexH - 1);
                Color rowCol = Color.Lerp(tintBot, tintTop, t);
                bool scanDark = (y & 3) == 0;
                bool scanBright = (y & 3) == 2;
                float baseAlpha = scanDark ? 0.18f : (scanBright ? 0.28f : 0.22f);
                if (scanDark) rowCol *= 0.72f;
                int rowOff = y * TexW;
                for (int x = 0; x < TexW; x++)
                {
                    // Transparent margin outside the outer neon border so it floats cleanly
                    bool outside = x < 3 || x >= TexW - 3 || y < 3 || y >= TexH - 3;
                    buf[rowOff + x] = outside
                        ? new Color(0f, 0f, 0f, 0f)
                        : new Color(rowCol.r, rowCol.g, rowCol.b, baseAlpha);
                }
            }

            DrawGlowRect(buf, 5, 5, TexW - 10, TexH - 10, 3, primary, 5);
            FillRectAdd(buf, 12, TexH - 15, 18, 2, accent * 0.85f, 0.85f);
            FillRectAdd(buf, TexW - 30, 13, 18, 2, accent * 0.85f, 0.85f);

            DrawGlowRect(buf, 16, 22, 46, 68, 2, accent, 3);
            DrawIcon(buf, icon, 21, 30, 36, 52, primary, accent);

            int textLeft = 72;
            int availW = TexW - textLeft - 14;
            int headScale = headline.Length <= 9 ? 4 : 3;
            int headW = MeasureText(headline, headScale);
            int headX = textLeft + Mathf.Max(0, (availW - headW) / 2);
            int headTopY = TexH - 22;
            DrawNeonText(buf, headline, headX, headTopY, headScale, primary, true);

            int divY = 44;
            FillRectAdd(buf, textLeft + 4, divY, availW - 8, 2, accent * 0.90f, 0.95f);
            FillRectAdd(buf, textLeft + 4, divY - 1, availW - 8, 4, accent * 0.30f, 0.32f);

            int tagScale = 2;
            int tagW = MeasureText(tagline, tagScale);
            int tagX = textLeft + Mathf.Max(0, (availW - tagW) / 2);
            int tagTopY = 35;
            DrawNeonText(buf, tagline, tagX, tagTopY, tagScale, accent, false);

            var outPixels = new Color32[buf.Length];
            for (int i = 0; i < buf.Length; i++)
            {
                var c = buf[i];
                outPixels[i] = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.a * 255f), 0, 255));
            }
            tex.SetPixels32(outPixels);
            tex.Apply(true, false);
            return tex;
        }

        static void FillRectAdd(Color[] buf, int x, int y, int w, int h, Color add, float addAlpha = 1f)
        {
            int x0 = Mathf.Max(0, x), y0 = Mathf.Max(0, y);
            int x1 = Mathf.Min(TexW, x + w), y1 = Mathf.Min(TexH, y + h);
            for (int py = y0; py < y1; py++)
            {
                int row = py * TexW;
                for (int px = x0; px < x1; px++)
                {
                    var c = buf[row + px];
                    buf[row + px] = new Color(
                        Mathf.Min(1f, c.r + add.r),
                        Mathf.Min(1f, c.g + add.g),
                        Mathf.Min(1f, c.b + add.b),
                        Mathf.Min(1f, c.a + addAlpha));
                }
            }
        }

        static void DrawGlowRect(Color[] buf, int x, int y, int w, int h, int thickness, Color col, int glowRadius)
        {
            for (int r = glowRadius; r >= 1; r--)
            {
                float falloff = (1f - r / (float)(glowRadius + 1)) * 0.24f;
                Color g = col * falloff;
                float ga = falloff * 1.15f;
                FillRectAdd(buf, x - r, y - r, w + r * 2, thickness + r * 2, g, ga);
                FillRectAdd(buf, x - r, y + h - thickness - r, w + r * 2, thickness + r * 2, g, ga);
                FillRectAdd(buf, x - r, y, thickness + r * 2, h, g, ga);
                FillRectAdd(buf, x + w - thickness - r, y, thickness + r * 2, h, g, ga);
            }
            Color core = Color.Lerp(col, Color.white, 0.38f);
            FillRectAdd(buf, x, y, w, thickness, core, 1f);
            FillRectAdd(buf, x, y + h - thickness, w, thickness, core, 1f);
            FillRectAdd(buf, x, y, thickness, h, core, 1f);
            FillRectAdd(buf, x + w - thickness, y, thickness, h, core, 1f);
        }

        static void DrawIcon(Color[] buf, IconKind icon, int x, int y, int w, int h, Color primary, Color accent)
        {
            Color hot = Color.Lerp(primary, Color.white, 0.35f);
            Color glow = primary * 0.38f;
            int cx = x + w / 2;
            int cy = y + h / 2;
            switch (icon)
            {
                case IconKind.FuelDrop:
                    for (int dy = -16; dy <= 18; dy++)
                    {
                        float t = (dy + 16f) / 34f;
                        int halfW = t < 0.45f
                            ? Mathf.RoundToInt(11f * Mathf.Sin(t / 0.45f * Mathf.PI * 0.5f))
                            : Mathf.RoundToInt(11f * (1f - (t - 0.45f) / 0.55f));
                        FillRectAdd(buf, cx - halfW - 2, cy + dy, (halfW + 2) * 2, 1, glow, 0.42f);
                        FillRectAdd(buf, cx - halfW, cy + dy, halfW * 2, 1, hot, 1f);
                    }
                    break;
                case IconKind.Bolt:
                    for (int i = 0; i < 16; i++)
                        FillRectAdd(buf, cx - 2 + (15 - i) / 2, cy + 2 + i, 8, 2, hot, 1f);
                    FillRectAdd(buf, cx - 8, cy, 18, 4, accent, 1f);
                    for (int i = 0; i < 16; i++)
                        FillRectAdd(buf, cx - 6 + (15 - i) / 2, cy - 16 + i, 8, 2, hot, 1f);
                    break;
                case IconKind.Cross:
                    FillRectAdd(buf, cx - 14, cy - 6, 28, 12, glow, 0.42f);
                    FillRectAdd(buf, cx - 6, cy - 14, 12, 28, glow, 0.42f);
                    FillRectAdd(buf, cx - 12, cy - 4, 24, 8, hot, 1f);
                    FillRectAdd(buf, cx - 4, cy - 12, 8, 24, hot, 1f);
                    break;
                case IconKind.Mug:
                    FillRectAdd(buf, cx - 10, cy - 14, 18, 22, hot, 1f);
                    FillRectAdd(buf, cx + 8, cy - 8, 5, 10, accent, 1f);
                    FillRectAdd(buf, cx - 6, cy + 11, 3, 7, accent, 1f);
                    FillRectAdd(buf, cx + 1, cy + 12, 3, 8, accent, 1f);
                    break;
                case IconKind.Wrench:
                    for (int i = -14; i <= 14; i++)
                        FillRectAdd(buf, cx + i - 3, cy + i - 3, 6, 6, hot, 1f);
                    FillRectAdd(buf, cx + 6, cy + 8, 10, 10, accent, 1f);
                    FillRectAdd(buf, cx - 14, cy - 16, 10, 10, accent, 1f);
                    break;
                case IconKind.Battery:
                    DrawGlowRect(buf, cx - 11, cy - 16, 22, 30, 2, primary, 2);
                    FillRectAdd(buf, cx - 5, cy + 14, 10, 4, primary, 1f);
                    FillRectAdd(buf, cx - 7, cy - 11, 14, 5, accent, 1f);
                    FillRectAdd(buf, cx - 7, cy - 3, 14, 5, accent, 1f);
                    FillRectAdd(buf, cx - 7, cy + 5, 14, 5, hot, 1f);
                    break;
                case IconKind.Can:
                    DrawGlowRect(buf, cx - 10, cy - 16, 20, 32, 2, primary, 2);
                    FillRectAdd(buf, cx - 8, cy - 4, 16, 8, accent, 1f);
                    FillRectAdd(buf, cx - 6, cy + 16, 12, 2, hot, 1f);
                    break;
                case IconKind.Crystal:
                    for (int dy = -16; dy <= 16; dy++)
                    {
                        int hw = 13 - Mathf.Abs(dy) * 13 / 17;
                        FillRectAdd(buf, cx - hw, cy + dy, hw * 2 + 1, 1, Mathf.Abs(dy) < 5 ? accent : hot, 1f);
                    }
                    break;
                case IconKind.Gear:
                    DrawGlowRect(buf, cx - 10, cy - 10, 20, 20, 4, hot, 2);
                    FillRectAdd(buf, cx - 3, cy - 16, 6, 32, accent, 1f);
                    FillRectAdd(buf, cx - 16, cy - 3, 32, 6, accent, 1f);
                    break;
                case IconKind.Spark:
                    for (int d = -16; d <= 16; d++)
                    {
                        int t = Mathf.Max(1, (16 - Mathf.Abs(d)) / 3);
                        FillRectAdd(buf, cx - t, cy + d, t * 2, 1, hot, 1f);
                        FillRectAdd(buf, cx + d, cy - t, 1, t * 2, hot, 1f);
                    }
                    FillRectAdd(buf, cx - 4, cy - 4, 8, 8, accent, 1f);
                    break;
            }
        }

        static int MeasureText(string text, int scale)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return text.Length * 6 * scale - scale;
        }

        static void DrawNeonText(Color[] buf, string text, int startX, int topY, int scale, Color col, bool strongGlow)
        {
            Color core = Color.Lerp(col, Color.white, strongGlow ? 0.44f : 0.30f);
            Color glow = col * (strongGlow ? 0.32f : 0.22f);
            float glowAlpha = strongGlow ? 0.38f : 0.28f;
            int pad = strongGlow ? 2 : 1;
            int cursorX = startX;
            for (int i = 0; i < text.Length; i++)
            {
                byte[] rows = Glyph(text[i]);
                if (rows != null)
                {
                    for (int r = 0; r < 7; r++)
                    {
                        byte bits = rows[r];
                        int py = topY - (r + 1) * scale;
                        for (int c = 0; c < 5; c++)
                        {
                            if ((bits & (1 << (4 - c))) == 0) continue;
                            int px = cursorX + c * scale;
                            FillRectAdd(buf, px - pad, py - pad, scale + pad * 2, scale + pad * 2, glow, glowAlpha);
                            FillRectAdd(buf, px, py, scale, scale, core, 1f);
                        }
                    }
                }
                cursorX += 6 * scale;
            }
        }

        static byte[] Glyph(char ch)
        {
            switch (char.ToUpperInvariant(ch))
            {
                case 'A': return new byte[] { 0x0E, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'B': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x11, 0x11, 0x1E };
                case 'C': return new byte[] { 0x0E, 0x11, 0x10, 0x10, 0x10, 0x11, 0x0E };
                case 'D': return new byte[] { 0x1C, 0x12, 0x11, 0x11, 0x11, 0x12, 0x1C };
                case 'E': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F };
                case 'F': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10 };
                case 'G': return new byte[] { 0x0E, 0x11, 0x10, 0x17, 0x11, 0x11, 0x0F };
                case 'H': return new byte[] { 0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'I': return new byte[] { 0x0E, 0x04, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case 'J': return new byte[] { 0x07, 0x02, 0x02, 0x02, 0x12, 0x12, 0x0C };
                case 'K': return new byte[] { 0x11, 0x12, 0x14, 0x18, 0x14, 0x12, 0x11 };
                case 'L': return new byte[] { 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x1F };
                case 'M': return new byte[] { 0x11, 0x1B, 0x15, 0x15, 0x11, 0x11, 0x11 };
                case 'N': return new byte[] { 0x11, 0x19, 0x15, 0x13, 0x11, 0x11, 0x11 };
                case 'O': return new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E };
                case 'P': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x10, 0x10, 0x10 };
                case 'Q': return new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x15, 0x12, 0x0D };
                case 'R': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11 };
                case 'S': return new byte[] { 0x0F, 0x10, 0x10, 0x0E, 0x01, 0x01, 0x1E };
                case 'T': return new byte[] { 0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04 };
                case 'U': return new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E };
                case 'V': return new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x0A, 0x04 };
                case 'W': return new byte[] { 0x11, 0x11, 0x11, 0x15, 0x15, 0x1B, 0x11 };
                case 'X': return new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x0A, 0x11, 0x11 };
                case 'Y': return new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x04, 0x04, 0x04 };
                case 'Z': return new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x10, 0x1F };
                case '0': return new byte[] { 0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E };
                case '1': return new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case '2': return new byte[] { 0x0E, 0x11, 0x01, 0x06, 0x08, 0x10, 0x1F };
                case '3': return new byte[] { 0x1E, 0x01, 0x01, 0x0E, 0x01, 0x01, 0x1E };
                case '4': return new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 };
                case '5': return new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E };
                case '6': return new byte[] { 0x0E, 0x10, 0x1E, 0x11, 0x11, 0x11, 0x0E };
                case '7': return new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08 };
                case '8': return new byte[] { 0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E };
                case '9': return new byte[] { 0x0E, 0x11, 0x11, 0x0F, 0x01, 0x01, 0x0E };
                case '-': return new byte[] { 0x00, 0x00, 0x00, 0x1F, 0x00, 0x00, 0x00 };
                case '&': return new byte[] { 0x0C, 0x12, 0x14, 0x08, 0x15, 0x12, 0x0D };
                case '+': return new byte[] { 0x00, 0x04, 0x04, 0x1F, 0x04, 0x04, 0x00 };
                case '!': return new byte[] { 0x04, 0x04, 0x04, 0x04, 0x04, 0x00, 0x04 };
                default: return null;
            }
        }

        static void ClearBeaconGroup(BeaconMeshGroup group)
        {
            if (group == null) return;
            group.Points.Clear();
            group.CoreMesh = null;
            group.HaloMesh = null;
            group.HaloVerts = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (owner)
            {
                owner.SetActive(false);
                OwnedUnityResources.Release(owner);
            }
            for (int i = 0; i < discRoots.Length; i++)
                discRoots[i] = null;
            qub3SignRoot = null;
            qub3SignMat = null;
            qub3HaloMat = null;
            for (int i = 0; i < ownedMeshes.Count; i++)
                if (ownedMeshes[i]) OwnedUnityResources.Release(ownedMeshes[i]);
            ownedMeshes.Clear();
            for (int i = 0; i < ownedMaterials.Count; i++)
                if (ownedMaterials[i]) OwnedUnityResources.Release(ownedMaterials[i]);
            ownedMaterials.Clear();
            for (int i = 0; i < ownedTextures.Count; i++)
                if (ownedTextures[i]) OwnedUnityResources.Release(ownedTextures[i]);
            ownedTextures.Clear();
            signRuntimes.Clear();
            if (beaconBanks != null)
            {
                for (int i = 0; i < beaconBanks.Length; i++)
                {
                    ClearBeaconGroup(beaconBanks[i].CubeGroup);
                    ClearBeaconGroup(beaconBanks[i].DiscParityGroups[0]);
                    ClearBeaconGroup(beaconBanks[i].DiscParityGroups[1]);
                    beaconBanks[i].CoreMaterial = null;
                    beaconBanks[i].HaloMaterial = null;
                }
            }
        }
    }
}
