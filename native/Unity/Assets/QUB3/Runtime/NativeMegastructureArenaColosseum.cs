using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // QUB3 v32.5 Special Megastructure — PvP Arena (`arena`, Ranked 1v1 / TDM / Domination):
    // "Zero-G Orbital Colosseum"
    // Colossal ~2.45km diameter futuristic orbital cyber-sports colosseum encircling the
    // entire 1,000m playable PvP arena sphere (strictly outside r >= 1,060m so zero flight
    // lanes, spawns, beacons, turrets, or asteroids are ever obstructed!). Features twin
    // tiered voxel spectator halo rings, four cantilevered stadium floodlight grandstands
    // pouring translucent light beams into the bowl, and Hub-style translucent cyan, gold,
    // and hot-magenta spectator skybox & scoreboard glass panels.
    //
    // Coordinates authored in right-handed SOURCE space and converted via Src(x, y, z) = (x, y, -z).
    public sealed class NativeMegastructureArenaColosseum : IDisposable
    {
        public const string SectorId = "arena";
        public const string LandmarkName = "Zero-G Orbital Colosseum";
        public static readonly Vector3 SourceOrigin = Vector3.zero;
        public const float PlayableClearRadius = 1000f;

        static readonly Color ColStadiumDark = ParseHex("#181c26");
        static readonly Color ColStadiumMid = ParseHex("#2b3242");
        static readonly Color ColStadiumLight = ParseHex("#414c62");
        static readonly Color ColSeatTier = ParseHex("#3a3e4d");
        static readonly Color ColCyan = ParseHex("#3cf0ff");
        static readonly Color ColGold = ParseHex("#ffd24c");
        static readonly Color ColMagenta = ParseHex("#ff42d8");
        static readonly Color ColFloodWhite = ParseHex("#eefaff");
        static readonly Color ColSuiteWarm = ParseHex("#ffdf98");

        readonly GameObject root;
        readonly Material cyanGlowMat;
        readonly Material goldGlowMat;
        readonly Material magentaGlowMat;
        readonly Material floodBeamMat;
        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        float animTime;
        bool disposed;

        public GameObject Root { get { return root; } }

        public NativeMegastructureArenaColosseum(Transform parent)
        {
            root = new GameObject("Megastructure_arena_OrbitalColosseum");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = Src(SourceOrigin.x, SourceOrigin.y, SourceOrigin.z);

            try
            {
                Material hullMat = MakeLitMaterial(0.62f, 0.42f);
                Material deckMat = MakeLitMaterial(0.32f, 0.68f);
                Material floodLampMat = MakeGlowMaterial(ColFloodWhite);
                Material suiteWinMat = MakeGlowMaterial(ColSuiteWarm);
                cyanGlowMat = MakeGlowMaterial(ColCyan);
                goldGlowMat = MakeGlowMaterial(ColGold);
                magentaGlowMat = MakeGlowMaterial(ColMagenta);

                // Hub-style translucent cyber-sports spectator skybox & scoreboard glass blocks
                Material transCyan = MakeTranslucentMaterial(WithAlpha(ColCyan, 0.42f), true, false);
                Material transGold = MakeTranslucentMaterial(WithAlpha(ColGold, 0.42f), true, false);
                Material transMagenta = MakeTranslucentMaterial(WithAlpha(ColMagenta, 0.42f), true, false);
                floodBeamMat = MakeTranslucentMaterial(WithAlpha(ParseHex("#ccf6ff"), 0.14f), true, true);

                var hullMb = new VoxelMeshBuilder();
                var seatMb = new VoxelMeshBuilder();
                var floodLampMb = new VoxelMeshBuilder();
                var suiteWinMb = new VoxelMeshBuilder();
                var cyanGlowMb = new VoxelMeshBuilder();
                var goldGlowMb = new VoxelMeshBuilder();
                var magGlowMb = new VoxelMeshBuilder();
                var cyanGlassMb = new VoxelMeshBuilder();
                var goldGlassMb = new VoxelMeshBuilder();
                var magGlassMb = new VoxelMeshBuilder();
                var beamMb = new VoxelMeshBuilder();

                BuildStadiumHaloRings(hullMb, seatMb, suiteWinMb, cyanGlowMb, goldGlowMb, magGlowMb, cyanGlassMb, goldGlassMb, magGlassMb);
                BuildFourCantileveredGrandstands(hullMb, seatMb, floodLampMb, suiteWinMb, cyanGlassMb, goldGlassMb, magGlassMb, beamMb);

                SpawnMesh(root.transform, "Colosseum_OuterFrame", hullMb, hullMat);
                SpawnMesh(root.transform, "Colosseum_SeatingTiers", seatMb, deckMat);
                SpawnMesh(root.transform, "Colosseum_FloodlightBanks", floodLampMb, floodLampMat);
                SpawnMesh(root.transform, "Colosseum_SpectatorSuites", suiteWinMb, suiteWinMat);
                SpawnMesh(root.transform, "Colosseum_CyanAccents", cyanGlowMb, cyanGlowMat);
                SpawnMesh(root.transform, "Colosseum_GoldAccents", goldGlowMb, goldGlowMat);
                SpawnMesh(root.transform, "Colosseum_MagentaAccents", magGlowMb, magentaGlowMat);
                SpawnMesh(root.transform, "Colosseum_TranslucentCyanPanels", cyanGlassMb, transCyan);
                SpawnMesh(root.transform, "Colosseum_TranslucentGoldPanels", goldGlassMb, transGold);
                SpawnMesh(root.transform, "Colosseum_TranslucentMagentaPanels", magGlassMb, transMagenta);
                SpawnMesh(root.transform, "Colosseum_FloodlightBeams", beamMb, floodBeamMat);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void BuildStadiumHaloRings(
            VoxelMeshBuilder hull,
            VoxelMeshBuilder seat,
            VoxelMeshBuilder suiteWin,
            VoxelMeshBuilder cyanGlow,
            VoxelMeshBuilder goldGlow,
            VoxelMeshBuilder magGlow,
            VoxelMeshBuilder cyanGlass,
            VoxelMeshBuilder goldGlass,
            VoxelMeshBuilder magGlass)
        {
            // Colossal 36-segment orbital colosseum ring strictly OUTSIDE r = 1,070m (zero arena overlap!)
            const int segs = 36;
            const float innerR = 1095f;
            const float midR = 1155f;
            const float outerR = 1215f;

            for (int i = 0; i < segs; i++)
            {
                float a = i * (Mathf.PI * 2f / segs);
                float segLen = (Mathf.PI * 2f * midR) / segs + 6f;
                Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Quaternion rot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);

                // Heavy lower stadium bowl hull + outer structural keel
                hull.AddBox(dir * midR + new Vector3(0f, -68f, 0f), new Vector3(segLen, 54f, 128f), rot, ColStadiumDark);
                hull.AddBox(dir * outerR + new Vector3(0f, 38f, 0f), new Vector3(segLen, 168f, 32f), rot, ColStadiumMid);

                // Three rising stepped spectator seating tiers sloping up and out from r=1095 to r=1185!
                for (int tier = 0; tier < 3; tier++)
                {
                    float tr = innerR + 18f + tier * 34f;
                    float ty = -24f + tier * 42f;
                    seat.AddBox(dir * tr + new Vector3(0f, ty, 0f), new Vector3(segLen - 4f, 16f, 36f), rot, (tier % 2 == 0) ? ColSeatTier : ColStadiumMid);
                    // Tiny warm illuminated spectator gallery rows along every tier!
                    suiteWin.AddBox(dir * (tr - 18.5f) + new Vector3(0f, ty + 3f, 0f), new Vector3(segLen * 0.72f, 4.5f, 2f), rot, Color.white);
                }

                // Upper stadium crown halo ring (y = +164m)
                hull.AddBox(dir * (midR + 28f) + new Vector3(0f, 164f, 0f), new Vector3(segLen, 36f, 76f), rot, ColStadiumLight);

                // Alternating Hub-style translucent cyan, gold, and magenta spectator skybox & scoreboard panels
                // facing BOTH inward into the combat bowl AND outward around the stadium hull!
                int colKind = i % 3;
                VoxelMeshBuilder targetGlass = (colKind == 0) ? cyanGlass : (colKind == 1 ? goldGlass : magGlass);
                VoxelMeshBuilder targetGlow = (colKind == 0) ? cyanGlow : (colKind == 1 ? goldGlow : magGlow);

                // Inner skybox / scoreboard translucent glass block
                targetGlass.AddBox(dir * (midR + 2f) + new Vector3(0f, 132f, 0f), new Vector3(segLen - 16f, 44f, 18f), rot, Color.white);
                // Outer hull glowing translucent stadium banner block
                targetGlass.AddBox(dir * (outerR + 18f) + new Vector3(0f, 44f, 0f), new Vector3(segLen - 18f, 78f, 14f), rot, Color.white);
                // Crisp glowing neon rim edge along the lower inner arena boundary ring (helps pilots judge arena edge!)
                targetGlow.AddBox(dir * (innerR - 4f) + new Vector3(0f, -38f, 0f), new Vector3(segLen - 6f, 6.5f, 6.5f), rot, Color.white);

                // Vertical dark stadium buttress ribs every 3 segments
                if (i % 3 == 0)
                {
                    hull.AddBox(dir * (outerR + 8f) + new Vector3(0f, 44f, 0f), new Vector3(22f, 240f, 68f), rot, ColStadiumDark);
                    targetGlow.AddBox(dir * (outerR + 34f) + new Vector3(0f, 44f, 0f), new Vector3(7f, 210f, 6f), rot, Color.white);
                }

                // 8 glowing launch-tunnel entry portals spaced around the lower inner stadium rim
                if (i % 9 == 0)
                {
                    hull.AddBox(dir * (innerR - 18f) + new Vector3(0f, -44f, 0f), new Vector3(74f, 44f, 46f), rot, ColStadiumLight);
                    targetGlow.AddBox(dir * (innerR - 42f) + new Vector3(0f, -44f, 0f), new Vector3(52f, 22f, 4f), rot, Color.white);
                }
            }
        }

        void BuildFourCantileveredGrandstands(
            VoxelMeshBuilder hull,
            VoxelMeshBuilder seat,
            VoxelMeshBuilder floodLamp,
            VoxelMeshBuilder suiteWin,
            VoxelMeshBuilder cyanGlass,
            VoxelMeshBuilder goldGlass,
            VoxelMeshBuilder magGlass,
            VoxelMeshBuilder beam)
        {
            // Four monumental inward-leaning stadium floodlight & VIP skybox towers at 45, 135, 225, 315 deg
            for (int c = 0; c < 4; c++)
            {
                float a = (45f + c * 90f) * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Quaternion rot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);

                // Massive twin angled steel support legs rising from outer rim up to y = +340m
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 tan = new Vector3(Mathf.Cos(a), 0f, -Mathf.Sin(a));
                    Vector3 legBase = dir * 1205f + tan * (side * 125f) + new Vector3(0f, 165f, 0f);
                    Quaternion leanRot = rot * Quaternion.Euler(-24f, 0f, 0f);
                    hull.AddBox(legBase, new Vector3(36f, 340f, 52f), leanRot, ColStadiumDark);
                    // Glowing translucent skybox glass stair-spine climbing each cantilevered pylon!
                    (c % 2 == 0 ? cyanGlass : magGlass).AddBox(legBase + dir * 24f, new Vector3(18f, 290f, 22f), leanRot, Color.white);
                }

                // Overhead cantilevered stadium floodlight gantry bridge spanning between the twin legs (y = +315m)
                Vector3 bridgePos = dir * 1125f + new Vector3(0f, 315f, 0f);
                hull.AddBox(bridgePos, new Vector3(310f, 44f, 68f), rot, ColStadiumLight);
                goldGlass.AddBox(bridgePos + dir * 32f, new Vector3(260f, 26f, 14f), rot, Color.white);

                // Blazing white stadium floodlight arrays aimed down into the zero-G arena bowl!
                for (int f = -1; f <= 1; f += 2)
                {
                    Vector3 tan = new Vector3(Mathf.Cos(a), 0f, -Mathf.Sin(a));
                    Vector3 bankPos = bridgePos - dir * 36f + tan * (f * 78f) + new Vector3(0f, -6f, 0f);
                    Quaternion aimRot = rot * Quaternion.Euler(34f, 0f, 0f);
                    floodLamp.AddBox(bankPos, new Vector3(92f, 26f, 8f), aimRot, Color.white);
                    // Subtle translucent volumetric floodlight beam cone pouring toward the arena bowl (stays outside r > 860m!)
                    beam.AddBox(bankPos - dir * 115f + new Vector3(0f, -88f, 0f), new Vector3(120f, 22f, 270f), aimRot, Color.white);
                }

                // VIP skybox suite tier tucked beneath the cantilevered arch
                Vector3 vipPos = dir * 1150f + new Vector3(0f, 215f, 0f);
                seat.AddBox(vipPos, new Vector3(240f, 48f, 54f), rot, ColStadiumMid);
                suiteWin.AddBox(vipPos - dir * 28f, new Vector3(210f, 16f, 2f), rot, Color.white);
            }
        }

        public void Tick(float dt)
        {
            if (disposed) return;
            float step = Mathf.Clamp(dt, 0f, 0.1f);
            animTime += step;

            float wave = 0.5f + 0.5f * Mathf.Sin(animTime * 2.2f);
            if (cyanGlowMat != null) cyanGlowMat.color = Color.Lerp(ParseHex("#1ac8e0"), ParseHex("#8cfaff"), wave);
            if (goldGlowMat != null) goldGlowMat.color = Color.Lerp(ParseHex("#d89c24"), ParseHex("#ffea88"), 0.5f + 0.5f * Mathf.Sin(animTime * 1.8f + 1.1f));
            if (magentaGlowMat != null) magentaGlowMat.color = Color.Lerp(ParseHex("#c824a8"), ParseHex("#ff80ec"), 1f - wave);
            if (floodBeamMat != null) floodBeamMat.color = WithAlpha(ParseHex("#ccf6ff"), 0.11f + 0.04f * wave);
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
