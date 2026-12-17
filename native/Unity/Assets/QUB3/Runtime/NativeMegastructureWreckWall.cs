using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // QUB3 v32.5 PvE Megastructure 03 — The Drift (`drift`, Lv 20-30): "Wreck-Wall"
    // Kitbashed asymmetric scavenger barricade of welded capital-ship bows, gantry cranes,
    // catwalks, and stacked salvaged Hub-style translucent amber/sea-cyan/yellow glass freight
    // cubes framing one generous off-center fly-through opening, with warm occupied cabin lights.
    //
    // Coordinates authored in right-handed SOURCE space and converted via Src(x, y, z) = (x, y, -z).
    public sealed class NativeMegastructureWreckWall : IDisposable
    {
        public const string SectorId = "drift";
        public const string LandmarkName = "Wreck-Wall";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 75f, 220f);

        static readonly Color ColSteelDark = ParseHex("#242930");
        static readonly Color ColSteelMid = ParseHex("#3f4752");
        static readonly Color ColRustDark = ParseHex("#4a2d22");
        static readonly Color ColRustOrange = ParseHex("#7c4328");
        static readonly Color ColOchrePlate = ParseHex("#9a6536");
        static readonly Color ColTruss = ParseHex("#2e3238");
        static readonly Color ColCabinWarm = ParseHex("#ffcf70");
        static readonly Color ColBeaconAmber = ParseHex("#ff9e38");
        static readonly Color ColBeaconCyan = ParseHex("#5ce4e8");

        readonly GameObject root;
        readonly Material beaconMatA;
        readonly Material beaconMatB;
        readonly Material cabinGlowMat;
        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        float animTime;
        bool disposed;

        public GameObject Root { get { return root; } }

        public NativeMegastructureWreckWall(Transform parent)
        {
            root = new GameObject("Megastructure_drift_WreckWall");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = Src(SourceOrigin.x, SourceOrigin.y, SourceOrigin.z);

            try
            {
                Material hullMat = MakeLitMaterial(0.58f, 0.56f);
                Material rustMat = MakeLitMaterial(0.42f, 0.72f);
                cabinGlowMat = MakeGlowMaterial(Color.white);
                beaconMatA = MakeGlowMaterial(ColBeaconAmber);
                beaconMatB = MakeGlowMaterial(ColBeaconAmber);

                // Salvaged Hub-style translucent voxel glass blocks bolted into steel freight cages
                Material transAmber = MakeTranslucentMaterial(WithAlpha(ParseHex("#f08d2e"), 0.46f), false, false);
                Material transCyan = MakeTranslucentMaterial(WithAlpha(ParseHex("#58d6dc"), 0.42f), false, false);
                Material transYellow = MakeTranslucentMaterial(WithAlpha(ParseHex("#e8c848"), 0.42f), true, false);

                var steelMb = new VoxelMeshBuilder();
                var rustMb = new VoxelMeshBuilder();
                var cabinMb = new VoxelMeshBuilder();
                var beaconAMb = new VoxelMeshBuilder();
                var beaconBMb = new VoxelMeshBuilder();
                var amberGlassMb = new VoxelMeshBuilder();
                var cyanGlassMb = new VoxelMeshBuilder();
                var yellowGlassMb = new VoxelMeshBuilder();

                // Left Bastion Wing (x = -460 .. -55) & Right Bastion Wing (x = +125 .. +490)
                // Leaving a generous ~180m off-center fly-through opening at x = -55 .. +125!
                BuildLeftBastion(steelMb, rustMb, cabinMb, beaconAMb, beaconBMb, amberGlassMb, cyanGlassMb, yellowGlassMb);
                BuildRightBastion(steelMb, rustMb, cabinMb, beaconAMb, beaconBMb, amberGlassMb, cyanGlassMb, yellowGlassMb);

                SpawnMesh(root.transform, "WreckWall_SteelStructure", steelMb, hullMat);
                SpawnMesh(root.transform, "WreckWall_RustedPlating", rustMb, rustMat);
                SpawnMesh(root.transform, "WreckWall_OccupiedCabins", cabinMb, cabinGlowMat);
                SpawnMesh(root.transform, "WreckWall_BeaconsA", beaconAMb, beaconMatA);
                SpawnMesh(root.transform, "WreckWall_BeaconsB", beaconBMb, beaconMatB);
                SpawnMesh(root.transform, "WreckWall_TranslucentAmberCages", amberGlassMb, transAmber);
                SpawnMesh(root.transform, "WreckWall_TranslucentCyanCages", cyanGlassMb, transCyan);
                SpawnMesh(root.transform, "WreckWall_TranslucentYellowCages", yellowGlassMb, transYellow);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void BuildLeftBastion(
            VoxelMeshBuilder steel,
            VoxelMeshBuilder rust,
            VoxelMeshBuilder cabin,
            VoxelMeshBuilder beaconA,
            VoxelMeshBuilder beaconB,
            VoxelMeshBuilder amberGlass,
            VoxelMeshBuilder cyanGlass,
            VoxelMeshBuilder yellowGlass)
        {
            // 1. Massive upright salvage bulkhead core (x = -450..-170)
            steel.AddBox(new Vector3(-310f, -18f, 0f), new Vector3(260f, 220f, 88f), Quaternion.identity, ColSteelDark);
            rust.AddBox(new Vector3(-360f, -10f, 22f), new Vector3(145f, 180f, 64f), Quaternion.identity, ColRustDark);
            steel.AddBox(new Vector3(-235f, -45f, -12f), new Vector3(140f, 195f, 76f), Quaternion.identity, ColSteelMid);

            // External heavy industrial ribs & welding strips (snug armor ribs)
            for (int i = 0; i < 6; i++)
            {
                float rx = -430f + i * 48f;
                rust.AddBox(new Vector3(rx, -12f, 0f), new Vector3(10f, 224f, 90f), Quaternion.identity, (i % 2 == 0) ? ColRustOrange : ColSteelDark);
            }

            // 2. Giant tilted severed capital-ship bow angled upward over the off-center gap!
            Quaternion leftBowRot = Quaternion.Euler(4f, -6f, 21f);
            Vector3 leftBowPos = new Vector3(-165f, 52f, -6f);
            AddSeveredShipHull(steel, rust, cabin, leftBowPos, leftBowRot, 235f, 68f, 66f, true);

            // Lower torn keel protrusion jutting toward the gap
            Quaternion lowerKeelRot = Quaternion.Euler(-3f, 5f, -6f);
            AddSeveredShipHull(steel, rust, cabin, new Vector3(-150f, -92f, 6f), lowerKeelRot, 180f, 52f, 58f, true);

            // 3. Stacked salvaged Hub-style translucent freight & lookout cubes on BOTH sides (prominent on -Z arrival face!)
            for (int face = -1; face <= 1; face += 2)
            {
                float zf = face * 46f;
                AddTranslucentFreightCube(steel, cabin, amberGlass, new Vector3(-415f, 66f, zf), new Vector3(54f, 54f, 44f));
                AddTranslucentFreightCube(steel, cabin, amberGlass, new Vector3(-357f, 66f, zf), new Vector3(54f, 54f, 44f));
                AddTranslucentFreightCube(steel, cabin, cyanGlass, new Vector3(-415f, 8f, zf), new Vector3(54f, 54f, 44f));
                AddTranslucentFreightCube(steel, cabin, yellowGlass, new Vector3(-357f, 8f, zf), new Vector3(54f, 54f, 44f));
                AddTranslucentFreightCube(steel, cabin, cyanGlass, new Vector3(-410f, -52f, zf), new Vector3(64f, 36f, 40f));

                AddTranslucentFreightCube(steel, cabin, amberGlass, new Vector3(-228f, -68f, zf), new Vector3(52f, 50f, 42f));
                AddTranslucentFreightCube(steel, cabin, cyanGlass, new Vector3(-172f, -68f, zf), new Vector3(50f, 50f, 42f));
                AddTranslucentFreightCube(steel, cabin, yellowGlass, new Vector3(-145f, -6f, zf), new Vector3(44f, 44f, 38f));
            }

            // 4. Exterior scaffolding catwalks & lattice girders facing arrival (-Z)
            for (int c = 0; c < 3; c++)
            {
                float cy = -112f + c * 48f;
                steel.AddBox(new Vector3(-285f, cy, -54f), new Vector3(175f, 4f, 18f), Quaternion.identity, ColSteelMid);
                steel.AddBox(new Vector3(-285f, cy + 7f, -62f), new Vector3(175f, 1.8f, 1.8f), Quaternion.identity, ColOchrePlate);
            }
            AddLatticePillar(steel, new Vector3(-320f, -65f, -56f), 190f, 18f);

            // 5. Two towering scavenger cranes perched on the top ridge
            AddScavengerCrane(steel, rust, beaconA, new Vector3(-275f, 102f, 10f), 125f, 95f, 1f);
            AddScavengerCrane(steel, rust, beaconB, new Vector3(-195f, 92f, -18f), 92f, 75f, 1f);

            // Gap-framing hazard beacons on broken bow tips
            beaconA.AddBox(new Vector3(-56f, 94f, 18f), new Vector3(8f, 8f, 8f), Quaternion.identity, Color.white);
            beaconB.AddBox(new Vector3(-62f, -96f, 12f), new Vector3(8f, 8f, 8f), Quaternion.identity, Color.white);
        }

        void BuildRightBastion(
            VoxelMeshBuilder steel,
            VoxelMeshBuilder rust,
            VoxelMeshBuilder cabin,
            VoxelMeshBuilder beaconA,
            VoxelMeshBuilder beaconB,
            VoxelMeshBuilder amberGlass,
            VoxelMeshBuilder cyanGlass,
            VoxelMeshBuilder yellowGlass)
        {
            // 1. Massive stepped right-side salvage fortress (x = +195..+490)
            steel.AddBox(new Vector3(340f, -8f, 0f), new Vector3(265f, 215f, 86f), Quaternion.identity, ColSteelDark);
            rust.AddBox(new Vector3(395f, 16f, -14f), new Vector3(155f, 175f, 72f), Quaternion.identity, ColRustDark);
            steel.AddBox(new Vector3(255f, -34f, 12f), new Vector3(135f, 190f, 74f), Quaternion.identity, ColSteelMid);

            for (int i = 0; i < 6; i++)
            {
                float rx = 215f + i * 50f;
                rust.AddBox(new Vector3(rx, -6f, 0f), new Vector3(10f, 218f, 88f), Quaternion.identity, (i % 2 == 0) ? ColRustOrange : ColSteelDark);
            }

            // 2. Upper & lower counter-tilted severed ship hulls framing the right edge of the fly-through gap!
            Quaternion rightTopRot = Quaternion.Euler(-3f, 8f, -16f);
            AddSeveredShipHull(steel, rust, cabin, new Vector3(222f, 68f, -6f), rightTopRot, 210f, 62f, 64f, false);

            Quaternion rightBotRot = Quaternion.Euler(4f, -6f, 12f);
            AddSeveredShipHull(steel, rust, cabin, new Vector3(205f, -96f, 6f), rightBotRot, 195f, 54f, 60f, false);

            // 3. Stacked translucent cargo/lookout cubes bolted onto BOTH sides of the right bastion
            for (int face = -1; face <= 1; face += 2)
            {
                float zf = face * 46f;
                AddTranslucentFreightCube(steel, cabin, yellowGlass, new Vector3(268f, -44f, zf), new Vector3(58f, 44f, 42f));
                AddTranslucentFreightCube(steel, cabin, amberGlass, new Vector3(322f, -44f, zf), new Vector3(42f, 44f, 42f));
                AddTranslucentFreightCube(steel, cabin, cyanGlass, new Vector3(368f, -44f, zf), new Vector3(44f, 38f, 40f));

                AddTranslucentFreightCube(steel, cabin, cyanGlass, new Vector3(435f, 78f, zf), new Vector3(52f, 46f, 42f));
                AddTranslucentFreightCube(steel, cabin, amberGlass, new Vector3(435f, 26f, zf), new Vector3(52f, 46f, 42f));
                AddTranslucentFreightCube(steel, cabin, cyanGlass, new Vector3(435f, -26f, zf), new Vector3(52f, 46f, 42f));
                AddTranslucentFreightCube(steel, cabin, yellowGlass, new Vector3(378f, 36f, zf), new Vector3(46f, 42f, 38f));
            }

            // 4. Catwalks & vertical docking shaft along the gap wall
            steel.AddBox(new Vector3(202f, -14f, 28f), new Vector3(22f, 155f, 26f), Quaternion.identity, ColSteelDark);
            for (int w = 0; w < 9; w++)
            {
                float wy = -72f + w * 16f;
                cabin.AddBox(new Vector3(190f, wy, 28f), new Vector3(2f, 4f, 8f), Quaternion.identity, ColCabinWarm);
            }

            // 5. Tall raider crane overlooking the right bastion
            AddScavengerCrane(steel, rust, beaconB, new Vector3(310f, 104f, -8f), 118f, 88f, -1f);

            // Gap-framing hazard beacons on right bow tips
            beaconB.AddBox(new Vector3(122f, 92f, 14f), new Vector3(8f, 8f, 8f), Quaternion.identity, Color.white);
            beaconA.AddBox(new Vector3(114f, -108f, 18f), new Vector3(8f, 8f, 8f), Quaternion.identity, Color.white);
        }

        void AddSeveredShipHull(
            VoxelMeshBuilder steel,
            VoxelMeshBuilder rust,
            VoxelMeshBuilder cabin,
            Vector3 center,
            Quaternion rot,
            float length,
            float height,
            float depth,
            bool tipOnPlusX)
        {
            // Main battered capital-ship hull body
            steel.AddBox(center, new Vector3(length, height, depth), rot, ColSteelMid);
            // Striped rusted armor ribs wrapped around the salvaged ship hull
            int ribs = 6;
            for (int i = 0; i < ribs; i++)
            {
                float u = (i / (float)(ribs - 1)) - 0.5f;
                Vector3 localOff = new Vector3(u * (length - 22f), 0f, 0f);
                rust.AddBox(center + rot * localOff, new Vector3(14f, height + 7f, depth + 7f), rot,
                    (i % 2 == 0) ? ColRustOrange : ColRustDark);
            }

            // Exposed jagged torn-open bow girders protruding into the fly-through gap
            float dir = tipOnPlusX ? 1f : -1f;
            float[] girderYs = { -height * 0.32f, 0f, height * 0.30f };
            float[] girderZs = { -depth * 0.28f, depth * 0.24f, -depth * 0.12f };
            float[] girderLens = { 48f, 34f, 56f };
            for (int g = 0; g < 3; g++)
            {
                Vector3 gOff = new Vector3(dir * (length * 0.5f + girderLens[g] * 0.45f), girderYs[g], girderZs[g]);
                steel.AddBox(center + rot * gOff, new Vector3(girderLens[g], 5.5f, 5.5f), rot, ColTruss);
            }

            // Warm occupied cabin window rows along both sides of the torn hull (tells pilots someone lives here!)
            for (int w = 0; w < 8; w++)
            {
                if (w == 3 || w == 6) continue; // irregular occupied pattern
                float wx = (-0.38f + w * 0.105f) * length;
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 wPos = center + rot * new Vector3(wx, -4f, sz * (depth * 0.5f + 1.2f));
                    cabin.AddBox(wPos, new Vector3(7.5f, 3.2f, 1.2f), rot, ColCabinWarm);
                    if (w % 2 == 0)
                    {
                        Vector3 wPos2 = center + rot * new Vector3(wx + 4f, 11f, sz * (depth * 0.5f + 1.2f));
                        cabin.AddBox(wPos2, new Vector3(5.0f, 2.6f, 1.2f), rot, ColCabinWarm);
                    }
                }
            }
        }

        void AddTranslucentFreightCube(
            VoxelMeshBuilder steel,
            VoxelMeshBuilder cabin,
            VoxelMeshBuilder glass,
            Vector3 center,
            Vector3 size)
        {
            // Outer industrial steel freight-cage frame (12 perimeter edges!)
            float t = 3.8f;
            float hx = size.x * 0.5f;
            float hy = size.y * 0.5f;
            float hz = size.z * 0.5f;

            for (int sy = -1; sy <= 1; sy += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                steel.AddBox(center + new Vector3(0f, sy * hy, sz * hz), new Vector3(size.x + t, t, t), Quaternion.identity, ColSteelMid);

            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                steel.AddBox(center + new Vector3(sx * hx, 0f, sz * hz), new Vector3(t, size.y + t, t), Quaternion.identity, ColSteelMid);

            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
                steel.AddBox(center + new Vector3(sx * hx, sy * hy, 0f), new Vector3(t, t, size.z + t), Quaternion.identity, ColSteelMid);

            // Inner glowing/lit crates visible THROUGH the salvaged translucent Hub glass block!
            steel.AddBox(center + new Vector3(-hx * 0.25f, -hy * 0.35f, 0f), new Vector3(size.x * 0.32f, size.y * 0.26f, size.z * 0.38f), Quaternion.identity, ColSteelDark);
            cabin.AddBox(center + new Vector3(hx * 0.20f, hy * 0.12f, 0f), new Vector3(size.x * 0.16f, size.y * 0.16f, size.z * 0.16f), Quaternion.identity, ColCabinWarm);

            // Main translucent Hub-style voxel glass enclosure block
            glass.AddBox(center, new Vector3(size.x - 3f, size.y - 3f, size.z - 3f), Quaternion.identity, Color.white);
        }

        void AddLatticePillar(VoxelMeshBuilder steel, Vector3 basePos, float height, float width)
        {
            float hw = width * 0.5f;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                steel.AddBox(basePos + new Vector3(sx * hw, height * 0.5f, sz * hw), new Vector3(2.4f, height, 2.4f), Quaternion.identity, ColTruss);

            int rungs = (int)(height / 24f);
            for (int r = 0; r <= rungs; r++)
            {
                float ry = basePos.y + r * 24f;
                steel.AddBox(new Vector3(basePos.x, ry, basePos.z), new Vector3(width + 2f, 2.2f, width + 2f), Quaternion.identity, ColSteelMid);
            }
        }

        void AddScavengerCrane(VoxelMeshBuilder steel, VoxelMeshBuilder rust, VoxelMeshBuilder beacon, Vector3 basePos, float mastH, float jibLen, float jibDirX)
        {
            AddLatticePillar(steel, basePos, mastH, 12f);
            Vector3 top = basePos + new Vector3(0f, mastH, 0f);
            // Operator cab
            rust.AddBox(top + new Vector3(jibDirX * 8f, -10f, 0f), new Vector3(14f, 14f, 14f), Quaternion.identity, ColOchrePlate);
            // Horizontal crane boom jib + counterweight
            steel.AddBox(top + new Vector3(jibDirX * (jibLen * 0.35f), 2f, 0f), new Vector3(jibLen, 7f, 7f), Quaternion.identity, ColTruss);
            rust.AddBox(top + new Vector3(-jibDirX * (jibLen * 0.25f), 0f, 0f), new Vector3(18f, 12f, 12f), Quaternion.identity, ColRustDark);
            // Hanging grapple cable
            steel.AddBox(top + new Vector3(jibDirX * (jibLen * 0.72f), -26f, 0f), new Vector3(2.2f, 52f, 2.2f), Quaternion.identity, ColSteelMid);
            beacon.AddBox(top + new Vector3(0f, 12f, 0f), new Vector3(5.5f, 5.5f, 5.5f), Quaternion.identity, Color.white);
        }

        public void Tick(float dt)
        {
            if (disposed) return;
            float step = Mathf.Clamp(dt, 0f, 0.1f);
            animTime += step;

            bool phaseA = Mathf.Sin(animTime * 3.1f) > 0.15f;
            if (beaconMatA != null)
                beaconMatA.color = phaseA ? ColBeaconAmber : ParseHex("#3a1e08");
            if (beaconMatB != null)
                beaconMatB.color = !phaseA ? ColBeaconAmber : ParseHex("#3a1e08");
            if (cabinGlowMat != null)
            {
                float warm = 0.90f + 0.10f * Mathf.Sin(animTime * 1.4f);
                cabinGlowMat.color = new Color(warm, warm, warm, 1f);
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
