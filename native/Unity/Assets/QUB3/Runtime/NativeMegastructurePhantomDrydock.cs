using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // QUB3 v32.5 PvE Megastructure 05 — Shattered Reach (`reach`, Lv 40-50):
    // "Forgotten Fleet-City & Phantom Drydock"
    // Two flanking clusters of defunct voxel skyscrapers, translucent icy-teal conservatory
    // domes, and elevated glass skybridges heavily overgrown with cold-emerald space moss
    // and hanging vines, split by a carrier-sized empty central drydock with snapped ribs
    // and exactly three isolated glowing green berth beacons.
    //
    // Coordinates authored in right-handed SOURCE space and converted via Src(x, y, z) = (x, y, -z).
    public sealed class NativeMegastructurePhantomDrydock : IDisposable
    {
        public const string SectorId = "reach";
        public const string LandmarkName = "Forgotten Fleet-City & Phantom Drydock";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 40f, -120f);

        static readonly Color ColSlateDark = ParseHex("#1d262c");
        static readonly Color ColSlateMid = ParseHex("#303e47");
        static readonly Color ColSlateLight = ParseHex("#465863");
        static readonly Color ColDeadWindow = ParseHex("#121a20");
        static readonly Color ColMossDark = ParseHex("#23543e");
        static readonly Color ColMossMid = ParseHex("#3d855f");
        static readonly Color ColMossBright = ParseHex("#64b882");
        static readonly Color ColBeaconEmerald = ParseHex("#48ffaa");
        static readonly Color ColBioMossGlow = ParseHex("#2ed99a");

        readonly GameObject root;
        readonly Material[] beaconMats;
        readonly Material bioMossMat;
        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        float animTime;
        bool disposed;

        public GameObject Root { get { return root; } }

        public NativeMegastructurePhantomDrydock(Transform parent)
        {
            root = new GameObject("Megastructure_reach_PhantomDrydock");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = Src(SourceOrigin.x, SourceOrigin.y, SourceOrigin.z);

            beaconMats = new Material[3];

            try
            {
                Material cityMat = MakeLitMaterial(0.46f, 0.62f);
                Material mossMat = MakeLitMaterial(0.10f, 0.88f);
                bioMossMat = MakeGlowMaterial(ColBioMossGlow);
                for (int i = 0; i < 3; i++)
                    beaconMats[i] = MakeGlowMaterial(ColBeaconEmerald);

                // Hub-style translucent icy-teal & seafoam-emerald glass curtain walls, domes, and skybridges
                Material transTealGlass = MakeTranslucentMaterial(WithAlpha(ParseHex("#56d6c4"), 0.42f), false, false);
                Material transEmeraldGlass = MakeTranslucentMaterial(WithAlpha(ParseHex("#42f0b4"), 0.34f), true, false);

                var cityMb = new VoxelMeshBuilder();
                var mossMb = new VoxelMeshBuilder();
                var bioMossMb = new VoxelMeshBuilder();
                var tealGlassMb = new VoxelMeshBuilder();
                var emeraldGlassMb = new VoxelMeshBuilder();

                BuildOrbitalCityDecksAndSnappedRibs(cityMb, mossMb, bioMossMb);
                BuildForgottenSkyscrapersAndDomes(cityMb, mossMb, bioMossMb, tealGlassMb, emeraldGlassMb);
                BuildThreeIsolatedBerthBeacons(cityMb);

                SpawnMesh(root.transform, "Reach_CityAndDrydock", cityMb, cityMat);
                SpawnMesh(root.transform, "Reach_SpaceMossAndVines", mossMb, mossMat);
                SpawnMesh(root.transform, "Reach_BiolumeMossPatches", bioMossMb, bioMossMat);
                SpawnMesh(root.transform, "Reach_TranslucentTealGlass", tealGlassMb, transTealGlass);
                SpawnMesh(root.transform, "Reach_TranslucentEmeraldDomes", emeraldGlassMb, transEmeraldGlass);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void BuildOrbitalCityDecksAndSnappedRibs(
            VoxelMeshBuilder city,
            VoxelMeshBuilder moss,
            VoxelMeshBuilder bioMoss)
        {
            // Two colossal terraced orbital city-deck slabs flanking the empty 220m-wide carrier drydock channel!
            for (int sx = -1; sx <= 1; sx += 2)
            {
                float deckCenterX = sx * 242f;
                // Main upper civic deck platform (length 820m along Z, width 244m along X)
                city.AddBox(new Vector3(deckCenterX, -28f, 0f), new Vector3(244f, 52f, 820f), Quaternion.identity, ColSlateMid);
                // Stepped industrial underbelly trusses
                city.AddBox(new Vector3(deckCenterX + sx * 12f, -76f, 0f), new Vector3(195f, 48f, 750f), Quaternion.identity, ColSlateDark);
                city.AddBox(new Vector3(deckCenterX + sx * 24f, -112f, 0f), new Vector3(130f, 30f, 640f), Quaternion.identity, ColSlateDark);

                // Heavy drydock promenade parapet wall along the inner berth cliff (x = +-120m)
                city.AddBox(new Vector3(sx * 124f, 2f, 0f), new Vector3(14f, 16f, 824f), Quaternion.identity, ColSlateLight);

                // Thick carpets of voxel space moss + hanging cosmic vines cascading over the inner berth cliff!
                for (int k = 0; k < 16; k++)
                {
                    float mz = -375f + k * 50f;
                    float mLen = 28f + (k % 3) * 14f;
                    moss.AddBox(new Vector3(sx * 128f, 4f, mz), new Vector3(26f, 7f, mLen), Quaternion.identity, (k % 2 == 0) ? ColMossMid : ColMossDark);
                    // Hanging space-moss vine tendrils draping down into the empty berth
                    float vineH = 26f + ((k * 17) % 48);
                    moss.AddBox(new Vector3(sx * 116f, -vineH * 0.5f, mz + 6f), new Vector3(5.5f, vineH, 6.5f), Quaternion.identity, (k % 3 == 0) ? ColMossBright : ColMossMid);
                    if (k % 4 == 0)
                        bioMoss.AddBox(new Vector3(sx * 118f, -12f, mz - 4f), new Vector3(6f, 6f, 14f), Quaternion.identity, Color.white);
                }

                // 9 SNAPPED DRYDOCK RIBS jutting into the empty central carrier void (snapped at ragged lengths!)
                float[] ribZs = { -340f, -255f, -170f, -85f, 0f, 85f, 170f, 255f, 340f };
                float[] leftSpans = { 62f, 44f, 82f, 52f, 74f, 38f, 68f, 50f, 58f };
                float[] rightSpans = { 48f, 76f, 42f, 84f, 56f, 72f, 40f, 66f, 52f };

                for (int r = 0; r < ribZs.Length; r++)
                {
                    float rz = ribZs[r];
                    float span = (sx < 0) ? leftSpans[r] : rightSpans[r];
                    float innerX = sx * (120f - span * 0.5f);

                    // Upper snapped gantry arm jutting horizontally into the void
                    city.AddBox(new Vector3(innerX, -8f, rz), new Vector3(span, 11f, 12f), Quaternion.identity, ColSlateLight);
                    // Diagonal lower cradle rib curving underneath the missing carrier keel
                    Vector3 cradlePos = new Vector3(sx * (120f - span * 0.42f), -58f, rz);
                    Quaternion cradleRot = Quaternion.Euler(0f, 0f, sx * 34f);
                    city.AddBox(cradlePos, new Vector3(span * 1.1f, 10f, 11f), cradleRot, ColSlateMid);
                    // Jagged snapped rib tip girders
                    city.AddBox(new Vector3(sx * (120f - span - 8f), -6f, rz + 3f), new Vector3(16f, 3.5f, 3.5f), Quaternion.identity, ColSlateDark);

                    // Moss patches clinging to snapped drydock ribs
                    moss.AddBox(new Vector3(innerX, 0f, rz), new Vector3(span * 0.55f, 4.5f, 13f), Quaternion.identity, (r % 2 == 0) ? ColMossMid : ColMossBright);
                    moss.AddBox(new Vector3(sx * (120f - span * 0.7f), -26f, rz), new Vector3(4.5f, 28f, 4.5f), Quaternion.identity, ColMossDark);
                }
            }
        }

        void BuildForgottenSkyscrapersAndDomes(
            VoxelMeshBuilder city,
            VoxelMeshBuilder moss,
            VoxelMeshBuilder bioMoss,
            VoxelMeshBuilder tealGlass,
            VoxelMeshBuilder emeraldGlass)
        {
            // Left City District: defunct voxel skyscrapers, translucent glass dome, elevated skybridge tubes
            AddDefunctSkyscraper(city, moss, tealGlass, new Vector3(-210f, 0f, -240f), 64f, 245f, 64f, 0);
            AddDefunctSkyscraper(city, moss, tealGlass, new Vector3(-285f, 0f, -155f), 72f, 295f, 68f, 1);
            AddDefunctSkyscraper(city, moss, tealGlass, new Vector3(-195f, 0f, -45f), 58f, 190f, 58f, 2);
            AddDefunctSkyscraper(city, moss, tealGlass, new Vector3(-290f, 0f, 75f), 68f, 225f, 66f, 3);
            AddDefunctSkyscraper(city, moss, tealGlass, new Vector3(-200f, 0f, 285f), 62f, 165f, 60f, 4);
            AddDefunctSkyscraper(city, moss, tealGlass, new Vector3(-305f, 0f, 240f), 56f, 205f, 56f, 5);

            // Prominent Moss-Draped Translucent Conservatory Dome on Left Promenade (z = +155m)
            AddTranslucentDome(city, moss, emeraldGlass, new Vector3(-192f, 0f, 155f), 54f, 52f);

            // Right City District: defunct skyscrapers, conservatory dome, collapsed mid-rise blocks
            AddDefunctSkyscraper(city, moss, tealGlass, new Vector3(205f, 0f, -275f), 60f, 185f, 60f, 6);
            AddDefunctSkyscraper(city, moss, tealGlass, new Vector3(290f, 0f, -170f), 74f, 310f, 70f, 7);
            AddDefunctSkyscraper(city, moss, tealGlass, new Vector3(192f, 0f, -85f), 56f, 155f, 56f, 8);
            AddDefunctSkyscraper(city, moss, tealGlass, new Vector3(295f, 0f, 45f), 66f, 255f, 64f, 9);
            AddDefunctSkyscraper(city, moss, tealGlass, new Vector3(198f, 0f, 235f), 64f, 175f, 62f, 10);
            AddDefunctSkyscraper(city, moss, tealGlass, new Vector3(300f, 0f, 290f), 60f, 215f, 60f, 11);

            // Second Translucent Conservatory Dome on Right Promenade (z = +110m)
            AddTranslucentDome(city, moss, emeraldGlass, new Vector3(196f, 0f, 110f), 48f, 46f);

            // Dense defunct low-rise city blocks & moss-choked plazas filling the orbital decks
            Vector3[] lowRiseBlocks =
            {
                new Vector3(-168f, 0f, -335f), new Vector3(-288f, 0f, -310f), new Vector3(-315f, 0f, -40f),
                new Vector3(-165f, 0f, 45f),   new Vector3(-310f, 0f, 165f),  new Vector3(-255f, 0f, 345f),
                new Vector3(168f, 0f, -350f),  new Vector3(295f, 0f, -295f),  new Vector3(312f, 0f, -65f),
                new Vector3(166f, 0f, 20f),    new Vector3(308f, 0f, 170f),   new Vector3(248f, 0f, 345f),
            };
            for (int b = 0; b < lowRiseBlocks.Length; b++)
            {
                Vector3 bp = lowRiseBlocks[b];
                float bw = 44f + (b % 3) * 14f;
                float bh = 36f + ((b * 19) % 54);
                float bd = 46f + ((b + 1) % 3) * 14f;
                city.AddBox(bp + new Vector3(0f, bh * 0.5f, 0f), new Vector3(bw, bh, bd), Quaternion.identity, (b % 2 == 0) ? ColSlateDark : ColSlateMid);
                tealGlass.AddBox(bp + new Vector3(0f, bh * 0.52f, 0f), new Vector3(bw + 2f, bh * 0.52f, bd + 2f), Quaternion.identity, Color.white);
                // Thick overgrown space moss blanket & draping vines
                moss.AddBox(bp + new Vector3(0f, bh + 3.5f, 0f), new Vector3(bw * 1.06f, 7.5f, bd * 1.06f), Quaternion.identity, (b % 2 == 0) ? ColMossMid : ColMossBright);
                moss.AddBox(bp + new Vector3((b % 2 == 0 ? 1f : -1f) * bw * 0.52f, bh * 0.55f, 0f), new Vector3(5f, bh * 0.72f, bd * 0.45f), Quaternion.identity, ColMossDark);
            }

            // Elevated Translucent Glass Skybridge Tubes linking neighboring defunct skyscrapers!
            AddTranslucentSkybridge(city, moss, tealGlass, new Vector3(-248f, 105f, -198f), new Vector3(-210f, 105f, -240f), new Vector3(-285f, 105f, -155f));
            AddTranslucentSkybridge(city, moss, tealGlass, new Vector3(-242f, 82f, 15f), new Vector3(-195f, 82f, -45f), new Vector3(-290f, 82f, 75f));
            AddTranslucentSkybridge(city, moss, tealGlass, new Vector3(248f, 92f, -128f), new Vector3(290f, 92f, -170f), new Vector3(192f, 92f, -85f));
            AddTranslucentSkybridge(city, moss, tealGlass, new Vector3(246f, 76f, 140f), new Vector3(295f, 76f, 45f), new Vector3(198f, 76f, 235f));

            // Faint bioluminescent emerald moss patches glowing quietly on dead conservatory roofs
            bioMoss.AddBox(new Vector3(-192f, 52f, 155f), new Vector3(16f, 5f, 16f), Quaternion.identity, Color.white);
            bioMoss.AddBox(new Vector3(196f, 46f, 110f), new Vector3(14f, 5f, 14f), Quaternion.identity, Color.white);
            bioMoss.AddBox(new Vector3(-285f, 210f, -155f), new Vector3(24f, 8f, 12f), Quaternion.identity, Color.white);
            bioMoss.AddBox(new Vector3(290f, 225f, -170f), new Vector3(22f, 8f, 12f), Quaternion.identity, Color.white);
        }

        void AddDefunctSkyscraper(
            VoxelMeshBuilder city,
            VoxelMeshBuilder moss,
            VoxelMeshBuilder tealGlass,
            Vector3 basePos,
            float w,
            float h,
            float d,
            int seed)
        {
            // Base podium + main shaft + stepped ruined upper crown (all dead & silent!)
            float podiumH = h * 0.24f;
            float midH = h * 0.50f;
            float topH = h * 0.26f;

            // Core solid dark-slate structural tower skeleton
            city.AddBox(basePos + new Vector3(0f, podiumH * 0.5f, 0f), new Vector3(w, podiumH, d), Quaternion.identity, ColSlateDark);
            city.AddBox(basePos + new Vector3(0f, podiumH + midH * 0.5f, 0f), new Vector3(w * 0.84f, midH, d * 0.84f), Quaternion.identity, ColSlateMid);

            // Asymmetric broken/ruined upper tower crown (one corner collapsed!)
            float offX = ((seed % 2 == 0) ? -1f : 1f) * w * 0.08f;
            city.AddBox(basePos + new Vector3(offX, podiumH + midH + topH * 0.45f, 0f), new Vector3(w * 0.58f, topH * 0.9f, d * 0.62f), Quaternion.identity, ColSlateLight);
            // Spire mast
            city.AddBox(basePos + new Vector3(offX, podiumH + midH + topH + 14f, 0f), new Vector3(4.5f, 32f, 4.5f), Quaternion.identity, ColSlateDark);

            // Hub-style translucent icy-teal skyscraper glass curtain walls wrapping the mid-tower!
            float glassY = basePos.y + podiumH + midH * 0.5f;
            tealGlass.AddBox(new Vector3(basePos.x, glassY, basePos.z), new Vector3(w * 0.88f, midH - 8f, d * 0.88f), Quaternion.identity, Color.white);

            // Vertical dark slate corner pilasters + horizontal floor slabs framing the translucent curtain wall (scale!)
            float hw = w * 0.44f;
            float hd = d * 0.44f;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                city.AddBox(new Vector3(basePos.x + sx * hw, glassY, basePos.z + sz * hd), new Vector3(7f, midH + 4f, 7f), Quaternion.identity, ColSlateDark);

            int floors = Mathf.Max(3, (int)(midH / 24f));
            for (int f = 0; f <= floors; f++)
            {
                float fy = basePos.y + podiumH + f * (midH / floors);
                city.AddBox(new Vector3(basePos.x, fy, basePos.z), new Vector3(w * 0.91f, 3.8f, d * 0.91f), Quaternion.identity, ColDeadWindow);
            }

            // Heavy space-moss carpets & creeping vines overtaking roof ledges and climbing the dead facades!
            moss.AddBox(basePos + new Vector3(0f, podiumH + 3f, 0f), new Vector3(w * 1.04f, 7f, d * 1.04f), Quaternion.identity, ColMossDark);
            moss.AddBox(basePos + new Vector3(offX, podiumH + midH + 3f, 0f), new Vector3(w * 0.88f, 6.5f, d * 0.88f), Quaternion.identity, ColMossMid);
            // Vertical creeping moss strips climbing two faces
            float vineX = ((seed % 3 == 0) ? 1f : -1f) * (w * 0.45f);
            float vineZ = ((seed % 2 == 0) ? 1f : -1f) * (d * 0.45f);
            moss.AddBox(basePos + new Vector3(vineX, h * 0.46f, 0f), new Vector3(5.5f, h * 0.62f, w * 0.34f), Quaternion.identity, ColMossMid);
            moss.AddBox(basePos + new Vector3(0f, h * 0.56f, vineZ), new Vector3(w * 0.30f, h * 0.54f, 5.5f), Quaternion.identity, ColMossBright);
        }

        void AddTranslucentDome(
            VoxelMeshBuilder city,
            VoxelMeshBuilder moss,
            VoxelMeshBuilder emeraldGlass,
            Vector3 basePos,
            float radius,
            float height)
        {
            // Heavy circular-voxel stone/slate podium base
            city.AddBox(basePos + new Vector3(0f, 8f, 0f), new Vector3(radius * 2.15f, 16f, radius * 2.15f), Quaternion.identity, ColSlateMid);
            // Stepped translucent seafoam-emerald voxel dome tiers (5 concentric stacked glass tiers!)
            for (int k = 0; k < 5; k++)
            {
                float t = (float)k / 5f;
                float r = radius * Mathf.Sqrt(1f - t * t * 0.85f);
                float tierH = height / 5f;
                float y = basePos.y + 16f + (k + 0.5f) * tierH;
                emeraldGlass.AddBox(new Vector3(basePos.x, y, basePos.z), new Vector3(r * 1.95f, tierH - 1f, r * 1.95f), Quaternion.identity, Color.white);
                // Crisp dark slate dome rib bands
                city.AddBox(new Vector3(basePos.x, y, basePos.z), new Vector3(r * 2.02f, 2.8f, 6f), Quaternion.identity, ColSlateDark);
                city.AddBox(new Vector3(basePos.x, y, basePos.z), new Vector3(6f, 2.8f, r * 2.02f), Quaternion.identity, ColSlateDark);
            }
            // Space moss encroaching onto the dome skirt and crown
            moss.AddBox(basePos + new Vector3(radius * 0.45f, 20f, -radius * 0.45f), new Vector3(radius * 0.9f, 9f, radius * 0.9f), Quaternion.identity, ColMossMid);
            moss.AddBox(basePos + new Vector3(-radius * 0.35f, 36f, radius * 0.35f), new Vector3(radius * 0.65f, 7f, radius * 0.65f), Quaternion.identity, ColMossBright);
        }

        void AddTranslucentSkybridge(
            VoxelMeshBuilder city,
            VoxelMeshBuilder moss,
            VoxelMeshBuilder tealGlass,
            Vector3 mid,
            Vector3 p0,
            Vector3 p1)
        {
            Vector3 delta = p1 - p0;
            float len = delta.magnitude;
            if (len < 10f) return;
            Quaternion rot = Quaternion.LookRotation(delta.normalized, Vector3.up);
            // Translucent teal tube core + dark top/bottom floor trusses + draped moss
            tealGlass.AddBox(mid, new Vector3(14f, 14f, len), rot, Color.white);
            city.AddBox(mid + new Vector3(0f, -8.5f, 0f), new Vector3(18f, 4f, len), rot, ColSlateDark);
            city.AddBox(mid + new Vector3(0f, 8.5f, 0f), new Vector3(16f, 3f, len), rot, ColSlateMid);
            moss.AddBox(mid + new Vector3(0f, 11f, 0f), new Vector3(15f, 4.5f, len * 0.55f), rot, ColMossMid);
        }

        void BuildThreeIsolatedBerthBeacons(VoxelMeshBuilder city)
        {
            // EXACTLY THREE isolated green berth beacons lining up down the empty central carrier void
            // marking the berth of the ship that never came home!
            float[] beaconZs = { -255f, 0f, 255f };
            for (int i = 0; i < 3; i++)
            {
                Vector3 pos = new Vector3(114f, 14f, beaconZs[i]);
                // Slender dark mast
                city.AddBox(pos + new Vector3(0f, 12f, 0f), new Vector3(5f, 28f, 5f), Quaternion.identity, ColSlateDark);
                // Isolated glowing emerald beacon lantern
                var bMb = new VoxelMeshBuilder();
                bMb.AddBox(pos + new Vector3(0f, 31f, 0f), new Vector3(11f, 14f, 11f), Quaternion.identity, Color.white);
                bMb.AddBox(pos + new Vector3(0f, 44f, 0f), new Vector3(5f, 12f, 5f), Quaternion.identity, Color.white);
                SpawnMesh(root.transform, "Reach_BerthBeacon_" + i, bMb, beaconMats[i]);
            }
        }

        public void Tick(float dt)
        {
            if (disposed) return;
            float step = Mathf.Clamp(dt, 0f, 0.1f);
            animTime += step;

            // Slow haunting asynchronous pulse across the three lonely green berth beacons
            for (int i = 0; i < beaconMats.Length; i++)
            {
                if (beaconMats[i] == null) continue;
                float p = 0.5f + 0.5f * Mathf.Sin(animTime * 1.45f - i * 1.15f);
                beaconMats[i].color = Color.Lerp(ParseHex("#146e48"), ParseHex("#8cffcc"), p);
            }
            if (bioMossMat != null)
            {
                float m = 0.5f + 0.5f * Mathf.Sin(animTime * 0.85f);
                bioMossMat.color = Color.Lerp(ParseHex("#1a7858"), ParseHex("#48f0b4"), m);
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
