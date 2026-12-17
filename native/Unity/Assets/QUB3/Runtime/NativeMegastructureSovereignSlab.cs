using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // QUB3 v32.5 PvE Megastructure 06 — Black Rim (`rim`, Lv 50-60):
    // "Obliterated Prototype Vault / Sovereign Slab" (LARGEST MEGASTRUCTURE BY FAR)
    // Colossal ~2,100m rectangular fortress-slab built in the original Hub's dark ribbed
    // obsidian-slate + translucent voxel block architectural language (NOT a Hub cube copy),
    // violently gutted down its center around a crooked ruined octahedron prototype skeleton,
    // crowned with jagged sheared pylons silhouetted against an eclipsing blood-red sun sliver,
    // cracked translucent magenta/violet/cyan containment walls, and electric-violet Qubite tethers.
    //
    // Coordinates authored in right-handed SOURCE space and converted via Src(x, y, z) = (x, y, -z).
    public sealed class NativeMegastructureSovereignSlab : IDisposable
    {
        public const string SectorId = "rim";
        public const string LandmarkName = "Obliterated Prototype Vault / Sovereign Slab";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 140f, -320f);

        // Original Hub QUB3 dark armored palette, weathered/charred for Black Rim
        static readonly Color ColObsidian = ParseHex("#11141c");
        static readonly Color ColHullRecess = ParseHex("#161b24");
        static readonly Color ColHullDark = ParseHex("#1e2430");
        static readonly Color ColHullBase = ParseHex("#2a3240");
        static readonly Color ColHullLight = ParseHex("#384354");
        static readonly Color ColScorched = ParseHex("#24181c");
        static readonly Color ColTetherViolet = ParseHex("#9a5cff");
        static readonly Color ColShortCrimson = ParseHex("#ff3050");
        static readonly Color ColDeadCyan = ParseHex("#4cc8e0");
        static readonly Color ColEclipseCorona = ParseHex("#ff5424");

        readonly GameObject root;
        readonly Transform prototypeNode;
        readonly Material tetherMat;
        readonly Material shortCrimsonMat;
        readonly Material shortVioletMat;
        readonly Material coronaMat;
        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        float animTime;
        bool disposed;

        public GameObject Root { get { return root; } }

        public NativeMegastructureSovereignSlab(Transform parent)
        {
            root = new GameObject("Megastructure_rim_SovereignSlab");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = Src(SourceOrigin.x, SourceOrigin.y, SourceOrigin.z);

            try
            {
                Material hullMat = MakeLitMaterial(0.62f, 0.44f);
                Material obsidianMat = MakeLitMaterial(0.76f, 0.34f);
                Material horizonMat = MakeGlowMaterial(ParseHex("#180408"));
                coronaMat = MakeGlowMaterial(ColEclipseCorona);
                tetherMat = MakeGlowMaterial(ColTetherViolet);
                shortCrimsonMat = MakeGlowMaterial(ColShortCrimson);
                shortVioletMat = MakeGlowMaterial(ParseHex("#a05cff"));
                Material deadCyanMat = MakeGlowMaterial(ColDeadCyan);

                // Cracked, blackened Hub-style translucent voxel glass blocks lining the gutted vault bays
                Material transMagenta = MakeTranslucentMaterial(WithAlpha(ParseHex("#c43898"), 0.44f), false, false);
                Material transViolet = MakeTranslucentMaterial(WithAlpha(ParseHex("#783cc8"), 0.40f), true, false);
                Material transDeadCyan = MakeTranslucentMaterial(WithAlpha(ParseHex("#44b8d0"), 0.36f), false, false);

                var hullMb = new VoxelMeshBuilder();
                var darkMb = new VoxelMeshBuilder();
                var crimsonMb = new VoxelMeshBuilder();
                var violetMb = new VoxelMeshBuilder();
                var cyanMb = new VoxelMeshBuilder();
                var tetherMb = new VoxelMeshBuilder();
                var magGlassMb = new VoxelMeshBuilder();
                var vioGlassMb = new VoxelMeshBuilder();
                var cyanGlassMb = new VoxelMeshBuilder();

                BuildColossalRectangularSlab(hullMb, darkMb, crimsonMb, violetMb, cyanMb, magGlassMb, vioGlassMb, cyanGlassMb);
                BuildJaggedCrownPylons(hullMb, darkMb, crimsonMb);
                BuildVioletQubiteTethers(tetherMb);
                BuildEclipsingRedSun(horizonMat, coronaMat);

                SpawnMesh(root.transform, "Sovereign_HullArmor", hullMb, hullMat);
                SpawnMesh(root.transform, "Sovereign_ObsidianRibs", darkMb, obsidianMat);
                SpawnMesh(root.transform, "Sovereign_CrimsonShorts", crimsonMb, shortCrimsonMat);
                SpawnMesh(root.transform, "Sovereign_VioletBevelRemnants", violetMb, shortVioletMat);
                SpawnMesh(root.transform, "Sovereign_DeadCyanTrim", cyanMb, deadCyanMat);
                SpawnMesh(root.transform, "Sovereign_VioletTethers", tetherMb, tetherMat);
                SpawnMesh(root.transform, "Sovereign_TranslucentMagentaVault", magGlassMb, transMagenta);
                SpawnMesh(root.transform, "Sovereign_TranslucentVioletShards", vioGlassMb, transViolet);
                SpawnMesh(root.transform, "Sovereign_TranslucentCyanGlazing", cyanGlassMb, transDeadCyan);

                // Crooked ruined Octahedron QUB3 Prototype Skeleton wedged inside the gutted central cavity!
                var protoGo = new GameObject("Sovereign_OctahedronPrototype");
                protoGo.transform.SetParent(root.transform, false);
                protoGo.transform.localPosition = new Vector3(-18f, -12f, -10f);
                protoGo.transform.localRotation = Quaternion.Euler(14f, 26f, -18f);
                prototypeNode = protoGo.transform;
                BuildRuinedOctahedronPrototype(prototypeNode, obsidianMat, shortCrimsonMat, transViolet);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void BuildColossalRectangularSlab(
            VoxelMeshBuilder hull,
            VoxelMeshBuilder dark,
            VoxelMeshBuilder crimson,
            VoxelMeshBuilder violet,
            VoxelMeshBuilder cyan,
            VoxelMeshBuilder magGlass,
            VoxelMeshBuilder vioGlass,
            VoxelMeshBuilder cyanGlass)
        {
            // Colossal ~2,060m-wide double-deck rectangular containment vault split violently down its center!
            // Left Wing: x = -1030 .. -230m (800m wide intact->shattered wing)
            // Right Wing: x = +250 .. +1030m (780m wide shattered->intact wing)
            // Gutted Central Cavern: x = -230 .. +250m (480m wide blown-out interior bridged by ragged lower keel!)

            for (int sx = -1; sx <= 1; sx += 2)
            {
                // Outer intact monumental Hub-style double-deck rectangular monolith wing (x = 460..1030)
                float outerMidX = sx * 745f;
                float outerLen = 570f;
                // Upper armored slab deck
                hull.AddBox(new Vector3(outerMidX, 96f, 0f), new Vector3(outerLen, 164f, 360f), Quaternion.identity, ColHullBase);
                // Lower armored slab deck separated by deep horizontal shadow trench
                hull.AddBox(new Vector3(outerMidX, -104f, 0f), new Vector3(outerLen, 168f, 360f), Quaternion.identity, ColHullDark);
                // Central dark recessed mid-trench spine
                dark.AddBox(new Vector3(outerMidX, -2f, 0f), new Vector3(outerLen - 14f, 44f, 330f), Quaternion.identity, ColObsidian);

                // Heavy Hub-style vertical structural armor collar ribs along the outer wing
                for (int r = 0; r < 6; r++)
                {
                    float rx = sx * (500f + r * 98f);
                    dark.AddBox(new Vector3(rx, -4f, 0f), new Vector3(24f, 368f, 368f), Quaternion.identity, ColHullRecess);
                    hull.AddBox(new Vector3(rx, -4f, 0f), new Vector3(14f, 372f, 372f), Quaternion.identity, ColHullLight);

                    // Dying/broken Hub double-band bevel light strips on alternating ribs
                    if (r % 2 == 0)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                            violet.AddBox(new Vector3(rx, 184f, sz * 184f), new Vector3(10f, 16f, 4f), Quaternion.identity, Color.white);
                    }
                    if (r == 1 || r == 4)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                            crimson.AddBox(new Vector3(rx, -4f, sz * 187f), new Vector3(8f, 46f, 4f), Quaternion.identity, Color.white);
                    }
                }

                // Hundreds of tiny dark/sputtering deck windows across the outer monolith flanks (scale!)
                for (int bay = 0; bay < 5; bay++)
                {
                    float bx = sx * (549f + bay * 98f);
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        float zf = sz * 181f;
                        // Dark recessed viewport bands
                        dark.AddBox(new Vector3(bx, 118f, zf), new Vector3(68f, 18f, 4f), Quaternion.identity, ColObsidian);
                        dark.AddBox(new Vector3(bx, 72f, zf), new Vector3(68f, 18f, 4f), Quaternion.identity, ColObsidian);
                        dark.AddBox(new Vector3(bx, -82f, zf), new Vector3(68f, 18f, 4f), Quaternion.identity, ColObsidian);
                        dark.AddBox(new Vector3(bx, -128f, zf), new Vector3(68f, 18f, 4f), Quaternion.identity, ColObsidian);

                        // Scattered sickly dying red/violet/cyan power strips inside dead window bays
                        if ((bay + (sx > 0 ? 1 : 0)) % 2 == 0)
                            crimson.AddBox(new Vector3(bx - 16f, 118f, zf + sz * 1.5f), new Vector3(16f, 3.5f, 1.5f), Quaternion.identity, Color.white);
                        if (bay % 3 == 1)
                            cyan.AddBox(new Vector3(bx + 14f, -82f, zf + sz * 1.5f), new Vector3(18f, 3.5f, 1.5f), Quaternion.identity, Color.white);
                    }
                }

                // =========================================================================
                // INNER SHATTERED CONTAINMENT BAY (x = 220..465) — EXPOSED TRANSLUCENT HUB BLOCKS!
                // =========================================================================
                float innerMidX = sx * 345f;
                // Blown-open ceiling & floor slabs with jagged blast chunks missing
                hull.AddBox(new Vector3(innerMidX, 166f, 0f), new Vector3(250f, 34f, 348f), Quaternion.identity, ColHullDark);
                hull.AddBox(new Vector3(innerMidX, -172f, 0f), new Vector3(260f, 38f, 352f), Quaternion.identity, ColScorched);
                // Inner back wall partially intact with huge jagged scorched blast craters
                dark.AddBox(new Vector3(innerMidX, -4f, 130f), new Vector3(240f, 300f, 48f), Quaternion.identity, ColObsidian);

                // Exposed multi-deck steel skeletal grid inside the blown-out hangar bay
                for (int deck = -2; deck <= 2; deck++)
                {
                    float dy = deck * 62f;
                    dark.AddBox(new Vector3(innerMidX, dy, -20f), new Vector3(245f, 7f, 260f), Quaternion.identity, ColHullRecess);
                }
                for (int col = 0; col < 5; col++)
                {
                    float cx = sx * (235f + col * 54f);
                    for (int sz = -1; sz <= 1; sz += 2)
                        dark.AddBox(new Vector3(cx, -4f, sz * 155f), new Vector3(9f, 325f, 10f), Quaternion.identity, ColHullLight);
                }

                // MASSIVE SHATTERED HUB-STYLE TRANSLUCENT VOXEL GLASS WALLS lining the blown-out bay!
                // Irregular broken clusters of magenta, violet, and dead-cyan translucent blocks
                for (int deck = -2; deck <= 1; deck++)
                {
                    float dy = deck * 62f + 31f;
                    for (int seg = 0; seg < 4; seg++)
                    {
                        // Leave ugly ragged blown-out holes in the glass curtain wall!
                        if ((deck == 1 && seg == 0) || (deck == 0 && seg == 1 && sx > 0) || (deck == -1 && seg == 2 && sx < 0))
                            continue;

                        float gx = sx * (262f + seg * 54f);
                        Vector3 paneSize = new Vector3(46f, 52f, 10f);
                        VoxelMeshBuilder targetGlass = ((deck + seg) % 3 == 0) ? cyanGlass : (((deck + seg) % 2 == 0) ? magGlass : vioGlass);

                        // Front (-Z arrival face) & interior translucent containment blocks
                        targetGlass.AddBox(new Vector3(gx, dy, -152f), paneSize, Quaternion.identity, Color.white);
                        if (seg % 2 == 0)
                            magGlass.AddBox(new Vector3(gx, dy, -40f), new Vector3(42f, 48f, 42f), Quaternion.identity, Color.white);
                        targetGlass.AddBox(new Vector3(gx, dy, 152f), paneSize, Quaternion.identity, Color.white);
                    }
                }

                // Ugly charred blast-crater patch plates & bent dangling girder trusses jutting into the void
                dark.AddBox(new Vector3(sx * 430f, 30f, -180f), new Vector3(72f, 66f, 16f), Quaternion.Euler(0f, 0f, sx * 12f), ColScorched);
                dark.AddBox(new Vector3(sx * 215f, 128f, -90f), new Vector3(95f, 12f, 12f), Quaternion.Euler(4f, 8f, -sx * 24f), ColHullDark);
                dark.AddBox(new Vector3(sx * 205f, -124f, -110f), new Vector3(110f, 12f, 14f), Quaternion.Euler(-5f, -6f, sx * 18f), ColHullBase);
                crimson.AddBox(new Vector3(sx * 238f, 152f, -156f), new Vector3(24f, 5f, 5f), Quaternion.identity, Color.white);
                violet.AddBox(new Vector3(sx * 395f, 184f, -160f), new Vector3(52f, 6f, 6f), Quaternion.identity, Color.white);
            }

            // Ragged obliterated lower keel bridge spanning across the bottom of the gutted central cavity!
            dark.AddBox(new Vector3(0f, -178f, 20f), new Vector3(520f, 36f, 260f), Quaternion.identity, ColScorched);
            hull.AddBox(new Vector3(-70f, -162f, -65f), new Vector3(290f, 26f, 130f), Quaternion.Euler(0f, 4f, -2f), ColHullDark);
            hull.AddBox(new Vector3(95f, -166f, 45f), new Vector3(260f, 28f, 145f), Quaternion.Euler(0f, -5f, 3f), ColHullBase);

            // Shattered translucent magenta/violet rubble shards jutting crookedly from the blasted cavity floor
            magGlass.AddBox(new Vector3(-165f, -138f, -95f), new Vector3(44f, 34f, 36f), Quaternion.Euler(12f, 18f, -15f), Color.white);
            vioGlass.AddBox(new Vector3(155f, -132f, -75f), new Vector3(48f, 38f, 34f), Quaternion.Euler(-14f, -22f, 18f), Color.white);

            // Drifting jagged wreckage chunks torn loose around the blown-out blast zone
            Vector3[] debris =
            {
                new Vector3(-110f, 215f, -140f), new Vector3(85f, 235f, -120f),
                new Vector3(-40f, -245f, -160f), new Vector3(165f, -230f, -135f),
                new Vector3(-280f, 255f, 90f),   new Vector3(310f, 240f, 110f)
            };
            for (int d = 0; d < debris.Length; d++)
            {
                float s = 18f + (d % 3) * 14f;
                dark.AddBox(debris[d], new Vector3(s * 1.4f, s * 0.7f, s), Quaternion.Euler(d * 27f, d * 41f, d * 19f), ColHullDark);
            }
        }

        void BuildJaggedCrownPylons(VoxelMeshBuilder hull, VoxelMeshBuilder dark, VoxelMeshBuilder crimson)
        {
            // Severe, jagged, ugly crown-like broken pylons jutting skyward along the sheared central roof tear!
            float[] pylonXs = { -355f, -295f, -230f, -170f, 175f, 235f, 298f, 360f };
            float[] pylonHs = { 165f, 245f, 310f, 195f, 210f, 330f, 255f, 175f };
            float[] tiltZs = { -16f, -20f, -24f, -14f, 15f, 22f, 19f, 14f };

            for (int i = 0; i < pylonXs.Length; i++)
            {
                float px = pylonXs[i];
                float ph = pylonHs[i];
                float pz = (i % 2 == 0) ? -75f : 55f;
                Quaternion rot = Quaternion.Euler((i % 3 - 1) * 6f, 0f, tiltZs[i]);
                Vector3 basePos = new Vector3(px, 182f + ph * 0.45f, pz);

                dark.AddBox(basePos, new Vector3(36f, ph, 44f), rot, ColObsidian);
                hull.AddBox(basePos + rot * new Vector3(0f, -ph * 0.15f, 0f), new Vector3(44f, ph * 0.55f, 34f), rot, ColHullDark);
                // Jagged stepped broken rebar tips at pylon summit
                dark.AddBox(basePos + rot * new Vector3(-8f, ph * 0.56f, 0f), new Vector3(11f, 52f, 12f), rot, ColHullLight);
                dark.AddBox(basePos + rot * new Vector3(9f, ph * 0.50f, -6f), new Vector3(8f, 36f, 9f), rot, ColScorched);
                // Dying crimson warning strip near broken pylon throat
                if (i == 2 || i == 5)
                    crimson.AddBox(basePos + rot * new Vector3(0f, ph * 0.25f, -23f), new Vector3(8f, 44f, 3f), rot, Color.white);
            }
        }

        void BuildRuinedOctahedronPrototype(
            Transform parent,
            Material obsidianMat,
            Material crimsonMat,
            Material transViolet)
        {
            // Colossal ~320m ruined non-cubic geometric QUB3 prototype (fractured octahedron lattice)
            // wedged crookedly inside the blown-out central containment cavern!
            var frameMb = new VoxelMeshBuilder();
            var coreMb = new VoxelMeshBuilder();
            var glassMb = new VoxelMeshBuilder();

            const float R = 152f;
            Vector3[] verts =
            {
                new Vector3(0f,  R, 0f), // 0 top
                new Vector3(0f, -R, 0f), // 1 bottom
                new Vector3( R, 0f, 0f), // 2 +X
                new Vector3(-R, 0f, 0f), // 3 -X
                new Vector3(0f, 0f,  R), // 4 +Z
                new Vector3(0f, 0f, -R), // 5 -Z
            };
            int[,] edges =
            {
                {0,2},{0,3},{0,4},{0,5},
                {1,2},{1,3},{1,4},{1,5},
                {2,4},{4,3},{3,5},{5,2}
            };

            for (int e = 0; e < edges.GetLength(0); e++)
            {
                Vector3 a = verts[edges[e, 0]];
                Vector3 b = verts[edges[e, 1]];
                Vector3 delta = b - a;
                float len = delta.magnitude;
                Quaternion rot = Quaternion.LookRotation(delta.normalized, Vector3.up);
                Vector3 mid = (a + b) * 0.5f;

                // Leave 1 edge visibly snapped in half so it reads as an obliterated prototype!
                if (e == 3)
                {
                    frameMb.AddBox(Vector3.Lerp(a, b, 0.22f), new Vector3(18f, 18f, len * 0.42f), rot, ColHullLight);
                    frameMb.AddBox(Vector3.Lerp(a, b, 0.80f), new Vector3(16f, 16f, len * 0.34f), rot, ColScorched);
                    continue;
                }
                frameMb.AddBox(mid, new Vector3(20f, 20f, len), rot, (e % 2 == 0) ? ColHullBase : ColObsidian);
                // Inner stepped rib collars along each octahedron strut
                frameMb.AddBox(Vector3.Lerp(a, b, 0.33f), new Vector3(28f, 28f, 18f), rot, ColHullRecess);
                frameMb.AddBox(Vector3.Lerp(a, b, 0.67f), new Vector3(28f, 28f, 18f), rot, ColHullRecess);
            }

            // Heavy chamfered vertex hubs on all 6 octahedron apexes
            for (int v = 0; v < verts.Length; v++)
                frameMb.AddBox(verts[v], new Vector3(34f, 34f, 34f), Quaternion.identity, ColHullLight);

            // Inner broken prototype core & jagged translucent violet containment blocks suspended inside
            frameMb.AddBox(Vector3.zero, new Vector3(68f, 68f, 68f), Quaternion.Euler(22f, 35f, 18f), ColScorched);
            coreMb.AddBox(new Vector3(10f, -8f, -12f), new Vector3(34f, 34f, 34f), Quaternion.Euler(18f, 45f, 12f), Color.white);
            glassMb.AddBox(Vector3.zero, new Vector3(106f, 106f, 106f), Quaternion.Euler(45f, 0f, 45f), Color.white);

            SpawnMesh(parent, "Prototype_OctahedronFrame", frameMb, obsidianMat);
            SpawnMesh(parent, "Prototype_DyingCore", coreMb, crimsonMat);
            SpawnMesh(parent, "Prototype_TranslucentHeart", glassMb, transViolet);
        }

        void BuildVioletQubiteTethers(VoxelMeshBuilder tether)
        {
            // Fine electric-violet Qubite energy tethers stretching from the dark void into the obliterated slab face!
            Vector3[,] lines =
            {
                { new Vector3(-760f, 260f, -520f), new Vector3(-480f, 120f, -180f) },
                { new Vector3(-680f, -260f, -540f), new Vector3(-520f, -95f, -180f) },
                { new Vector3(780f, -240f, -520f), new Vector3(540f, -65f, -180f) },
                { new Vector3(880f, 180f, -460f), new Vector3(640f, 80f, -180f) },
                { new Vector3(-220f, 120f, -150f), new Vector3(230f, -95f, -145f) }
            };

            for (int i = 0; i < lines.GetLength(0); i++)
            {
                Vector3 a = lines[i, 0];
                Vector3 b = lines[i, 1];
                const int segs = 10;
                Vector3 prev = a;
                for (int s = 1; s <= segs; s++)
                {
                    float u = (float)s / segs;
                    Vector3 next = Vector3.Lerp(a, b, u);
                    if (s < segs)
                    {
                        float jitter = Mathf.Sin(u * Mathf.PI * 4f + i * 2.1f) * 18f;
                        next.y += jitter;
                        next.x += Mathf.Cos(u * Mathf.PI * 3f + i) * 10f;
                    }
                    Vector3 segDelta = next - prev;
                    float segLen = segDelta.magnitude;
                    if (segLen > 1f)
                    {
                        Quaternion rot = Quaternion.LookRotation(segDelta.normalized, Vector3.up);
                        tether.AddBox((prev + next) * 0.5f, new Vector3(4.2f, 4.2f, segLen + 2f), rot, Color.white);
                    }
                    prev = next;
                }
            }
        }

        void BuildEclipsingRedSun(Material horizonMat, Material coronaGlowMat)
        {
            // Colossal eclipsed blood-red star perched directly behind the upper-right roofline (+Z in Unity)
            // leaving a razor-sharp fiery red crescent sliver above the dark slab so the scale hits immediately!
            Vector3 sunPos = new Vector3(360f, 330f, 340f);
            var darkDiscMb = new VoxelMeshBuilder();
            var coronaMb = new VoxelMeshBuilder();

            const float sunR = 235f;
            const int segs = 36;
            // Thin glowing crimson-orange eclipse corona ring (36-segment voxel ring)
            for (int i = 0; i < segs; i++)
            {
                float a = i * (Mathf.PI * 2f / segs);
                float segLen = (Mathf.PI * 2f * sunR) / segs + 4f;
                Vector3 pos = sunPos + new Vector3(Mathf.Cos(a) * sunR, Mathf.Sin(a) * sunR, 0f);
                Quaternion rot = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
                coronaMb.AddBox(pos, new Vector3(14f, segLen, 10f), rot, Color.white);
            }
            // Dark blood-obsidian eclipsed sun body sitting cleanly inside the fiery corona ring
            for (int i = 0; i < 18; i++)
            {
                float a = i * (Mathf.PI / 18f);
                Vector3 pos = sunPos + new Vector3(0f, 0f, -6f);
                Quaternion rot = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
                darkDiscMb.AddBox(pos, new Vector3(sunR * 1.92f, 42f, 8f), rot, Color.white);
            }

            SpawnMesh(root.transform, "Sovereign_EclipseCore", darkDiscMb, horizonMat);
            SpawnMesh(root.transform, "Sovereign_EclipseCorona", coronaMb, coronaGlowMat);
        }

        public void Tick(float dt)
        {
            if (disposed) return;
            float step = Mathf.Clamp(dt, 0f, 0.1f);
            animTime += step;

            // Slow, eerie unstable drift of the ruined octahedron prototype inside the blown-out vault
            if (prototypeNode != null)
            {
                float sway = Mathf.Sin(animTime * 0.45f) * 6f;
                prototypeNode.localPosition = new Vector3(-18f, -12f + sway, -10f);
            }

            // Crackling violet Qubite tethers & dying crimson electrical short-circuits
            if (tetherMat != null)
            {
                float crackle = 0.55f + 0.45f * Mathf.Sin(animTime * 5.2f) * Mathf.Cos(animTime * 2.3f);
                tetherMat.color = Color.Lerp(ParseHex("#5a28b8"), ParseHex("#c496ff"), crackle);
            }
            if (shortCrimsonMat != null)
            {
                float flick = Mathf.Sin(animTime * 8.4f) > -0.25f ? 1f : 0.22f;
                shortCrimsonMat.color = ColShortCrimson * flick;
            }
            if (shortVioletMat != null)
            {
                float p = 0.5f + 0.5f * Mathf.Sin(animTime * 1.6f + 0.8f);
                shortVioletMat.color = Color.Lerp(ParseHex("#4a2088"), ParseHex("#b67cff"), p);
            }
            if (coronaMat != null)
            {
                float p = 0.5f + 0.5f * Mathf.Sin(animTime * 1.1f);
                coronaMat.color = Color.Lerp(ParseHex("#d63210"), ParseHex("#ff7a38"), p);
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
