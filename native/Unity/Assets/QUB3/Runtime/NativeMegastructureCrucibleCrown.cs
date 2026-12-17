using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // QUB3 v32.5 Special Megastructure — The Crucible (`crucible`, Persistent 2-Team Warfront):
    // "The Warfront Crown"
    // Symmetrical cyber-gothic dark-obsidian twin-blade citadels arching overhead around the
    // Central Spire combat bowl (leaving r < 250m completely open for active Warfront dogfights!).
    // Left blade blazes Solaris Vanguard electric cyan (#3cf0ff); right blade blazes Obsidian
    // Syndicate hot crimson-magenta (#ff3b9a), framing a hovering split cyan/magenta octagonal
    // War-Crown Ring crackling with opposing faction energy arcs and Hub-style translucent fins.
    //
    // Coordinates authored in right-handed SOURCE space and converted via Src(x, y, z) = (x, y, -z).
    public sealed class NativeMegastructureCrucibleCrown : IDisposable
    {
        public const string SectorId = "crucible";
        public const string LandmarkName = "The Warfront Crown";
        public static readonly Vector3 SourceOrigin = new Vector3(0f, 60f, 0f);

        static readonly Color ColObsidian = ParseHex("#13151e");
        static readonly Color ColArmorDark = ParseHex("#1e2230");
        static readonly Color ColArmorMid = ParseHex("#2d3346");
        static readonly Color ColSolarisCyan = ParseHex("#3cf0ff");
        static readonly Color ColObsidianCrimson = ParseHex("#ff3b9a");
        static readonly Color ColWindowWarm = ParseHex("#ffe0a8");

        readonly GameObject root;
        readonly Transform warCrownPivot;
        readonly Material solarisGlowMat;
        readonly Material obsidianGlowMat;
        readonly Material sparkCyanMat;
        readonly Material sparkCrimsonMat;
        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        readonly List<Material> ownedMaterials = new List<Material>();
        float animTime;
        bool disposed;

        public GameObject Root { get { return root; } }

        public NativeMegastructureCrucibleCrown(Transform parent)
        {
            root = new GameObject("Megastructure_crucible_WarfrontCrown");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = Src(SourceOrigin.x, SourceOrigin.y, SourceOrigin.z);

            try
            {
                Material armorMat = MakeLitMaterial(0.72f, 0.34f);
                Material darkMat = MakeLitMaterial(0.80f, 0.28f);
                solarisGlowMat = MakeGlowMaterial(ColSolarisCyan);
                obsidianGlowMat = MakeGlowMaterial(ColObsidianCrimson);
                sparkCyanMat = MakeGlowMaterial(ParseHex("#8cfaff"));
                sparkCrimsonMat = MakeGlowMaterial(ParseHex("#ff78c4"));
                Material winMat = MakeGlowMaterial(ColWindowWarm);

                // Hub-style translucent faction shield fins, gothic prism galleries, and translucent banners
                Material transCyanFin = MakeTranslucentMaterial(WithAlpha(ColSolarisCyan, 0.42f), true, false);
                Material transCrimsonFin = MakeTranslucentMaterial(WithAlpha(ColObsidianCrimson, 0.42f), true, false);

                var armorMb = new VoxelMeshBuilder();
                var darkMb = new VoxelMeshBuilder();
                var cyanGlowMb = new VoxelMeshBuilder();
                var crimsonGlowMb = new VoxelMeshBuilder();
                var winMb = new VoxelMeshBuilder();
                var cyanGlassMb = new VoxelMeshBuilder();
                var crimsonGlassMb = new VoxelMeshBuilder();

                // Left Solaris Vanguard Blade (-X) and Right Obsidian Syndicate Blade (+X)
                BuildFactionBladeCitadel(-1, armorMb, darkMb, cyanGlowMb, winMb, cyanGlassMb);
                BuildFactionBladeCitadel( 1, armorMb, darkMb, crimsonGlowMb, winMb, crimsonGlassMb);

                SpawnMesh(root.transform, "Crucible_BladeArmor", armorMb, armorMat);
                SpawnMesh(root.transform, "Crucible_ObsidianSpine", darkMb, darkMat);
                SpawnMesh(root.transform, "Crucible_SolarisCyanGlow", cyanGlowMb, solarisGlowMat);
                SpawnMesh(root.transform, "Crucible_ObsidianCrimsonGlow", crimsonGlowMb, obsidianGlowMat);
                SpawnMesh(root.transform, "Crucible_TacticalWindows", winMb, winMat);
                SpawnMesh(root.transform, "Crucible_TranslucentCyanFins", cyanGlassMb, transCyanFin);
                SpawnMesh(root.transform, "Crucible_TranslucentCrimsonFins", crimsonGlassMb, transCrimsonFin);

                // Hovering Contested Octagonal War-Crown Ring suspended overhead at y = 290m
                var crownGo = new GameObject("Crucible_ContestedWarCrown");
                crownGo.transform.SetParent(root.transform, false);
                crownGo.transform.localPosition = new Vector3(0f, 290f, 0f);
                warCrownPivot = crownGo.transform;
                BuildContestedWarCrown(warCrownPivot, darkMat, solarisGlowMat, obsidianGlowMat, sparkCyanMat, sparkCrimsonMat, transCyanFin, transCrimsonFin);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void BuildFactionBladeCitadel(
            int side,
            VoxelMeshBuilder armor,
            VoxelMeshBuilder dark,
            VoxelMeshBuilder factionGlow,
            VoxelMeshBuilder winGlow,
            VoxelMeshBuilder factionGlass)
        {
            // Base bastion citadel standing cleanly at x = side * 340m, y = -220..+155m
            float bx = side * 340f;
            dark.AddBox(new Vector3(bx, -32f, 0f), new Vector3(110f, 360f, 150f), Quaternion.identity, ColObsidian);
            armor.AddBox(new Vector3(bx + side * 26f, -68f, 0f), new Vector3(74f, 290f, 196f), Quaternion.identity, ColArmorDark);

            // Cyber-gothic lower fortress prow jutting outward toward +-Z & +-X with translucent arched glass bays
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 prowPos = new Vector3(bx + side * 36f, -125f, sz * 96f);
                armor.AddBox(prowPos, new Vector3(84f, 175f, 72f), Quaternion.identity, ColArmorMid);
                // Stepped gothic pointed-arch translucent voxel glass cathedral window!
                factionGlass.AddBox(prowPos + new Vector3(0f, 10f, sz * 32f), new Vector3(54f, 118f, 14f), Quaternion.identity, Color.white);
                factionGlass.AddBox(prowPos + new Vector3(0f, 78f, sz * 32f), new Vector3(34f, 32f, 14f), Quaternion.identity, Color.white);
                factionGlow.AddBox(prowPos + new Vector3(0f, 10f, sz * 26f), new Vector3(14f, 110f, 8f), Quaternion.identity, Color.white);
                // Vertical neon trim bars framing the prow
                factionGlow.AddBox(prowPos + new Vector3(-36f, -10f, sz * 37f), new Vector3(4.5f, 145f, 3f), Quaternion.identity, Color.white);
                factionGlow.AddBox(prowPos + new Vector3(36f, -10f, sz * 37f), new Vector3(4.5f, 145f, 3f), Quaternion.identity, Color.white);
            }

            // Faceted glowing translucent prism core embedded on the INNER face facing the Central Spire!
            Vector3 prismPos = new Vector3(bx - side * 56f, 24f, 0f);
            dark.AddBox(prismPos, new Vector3(24f, 128f, 88f), Quaternion.identity, ColObsidian);
            factionGlass.AddBox(prismPos - new Vector3(side * 12f, 0f, 0f), new Vector3(22f, 110f, 70f), Quaternion.identity, Color.white);
            factionGlow.AddBox(prismPos - new Vector3(side * 6f, 0f, 0f), new Vector3(10f, 78f, 38f), Quaternion.identity, Color.white);
            // X-cross obsidian lattice framing the glowing prism
            dark.AddBox(prismPos - new Vector3(side * 22f, 0f, 0f), new Vector3(5f, 108f, 10f), Quaternion.Euler(40f, 0f, 0f), ColArmorDark);
            dark.AddBox(prismPos - new Vector3(side * 22f, 0f, 0f), new Vector3(5f, 108f, 10f), Quaternion.Euler(-40f, 0f, 0f), ColArmorDark);

            // Sweeping stepped translucent outer wing-blade energy fins soaring behind each bastion!
            for (int f = 0; f < 5; f++)
            {
                float fx = bx + side * (74f + f * 18f);
                float fh = 320f - f * 48f;
                float fy = -18f + f * 12f;
                factionGlass.AddBox(new Vector3(fx, fy, 0f), new Vector3(12f, fh, 54f - f * 6f), Quaternion.identity, Color.white);
                if (f == 0 || f == 2)
                    factionGlow.AddBox(new Vector3(fx, fy, 0f), new Vector3(4f, fh - 16f, 10f), Quaternion.identity, Color.white);
            }

            // Sweeping Cyber-Gothic Crescent Blade Arch curving inward high over the battlefield (y = 140..515m)!
            const int bladeSegs = 14;
            for (int k = 0; k < bladeSegs; k++)
            {
                float t = (float)k / (bladeSegs - 1);
                // Parametric inward-curving crescent blade stopping short of x=0 to leave a dramatic razor gap at apex!
                float x = side * Mathf.Lerp(335f, 68f, Mathf.Pow(t, 1.35f));
                float y = 145f + Mathf.Sin(t * Mathf.PI * 0.54f) * 365f;
                float nextT = Mathf.Min(1f, t + 0.08f);
                float nx = side * Mathf.Lerp(335f, 68f, Mathf.Pow(nextT, 1.35f));
                float ny = 145f + Mathf.Sin(nextT * Mathf.PI * 0.54f) * 365f;
                float angZ = Mathf.Atan2(ny - y, nx - x) * Mathf.Rad2Deg - 90f;
                Quaternion segRot = Quaternion.Euler(0f, 0f, angZ);

                float thickX = Mathf.Lerp(78f, 14f, t);
                float thickZ = Mathf.Lerp(116f, 22f, t);
                dark.AddBox(new Vector3(x, y, 0f), new Vector3(thickX, 34f, thickZ), segRot, (k % 2 == 0) ? ColObsidian : ColArmorDark);

                // Glowing horizontal faction neon ribs stepping up the crescent blade!
                if (k % 2 == 0 && k < bladeSegs - 1)
                {
                    factionGlow.AddBox(new Vector3(x, y, 0f), new Vector3(thickX + 4f, 4.5f, thickZ + 4f), segRot, Color.white);
                }
                // Tiny tactical window rows on lower blade decks
                if (k < 6)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                        winGlow.AddBox(new Vector3(x, y, sz * (thickZ * 0.5f + 1.5f)), new Vector3(thickX * 0.45f, 2.8f, 1.2f), segRot, Color.white);
                }
            }

            // Horizontal suspension strut linking the crescent arch to the hovering central War-Crown Ring (y = 290m)
            armor.AddBox(new Vector3(side * 206f, 290f, 0f), new Vector3(165f, 12f, 16f), Quaternion.identity, ColArmorMid);
            factionGlow.AddBox(new Vector3(side * 206f, 290f, 0f), new Vector3(155f, 3.5f, 19f), Quaternion.identity, Color.white);
        }

        void BuildContestedWarCrown(
            Transform parent,
            Material darkMat,
            Material cyanMat,
            Material crimsonMat,
            Material sparkCyan,
            Material sparkCrimson,
            Material transCyan,
            Material transCrimson)
        {
            // Hovering Octagonal Contested War-Crown Ring (r = 124m): left half Solaris Cyan, right half Obsidian Crimson!
            var frameMb = new VoxelMeshBuilder();
            var cyanMb = new VoxelMeshBuilder();
            var crimsonMb = new VoxelMeshBuilder();
            var cGlassMb = new VoxelMeshBuilder();
            var rGlassMb = new VoxelMeshBuilder();
            var sCyanMb = new VoxelMeshBuilder();
            var sCrimMb = new VoxelMeshBuilder();

            const int segs = 16;
            const float ringR = 124f;
            for (int i = 0; i < segs; i++)
            {
                float a = i * (Mathf.PI * 2f / segs);
                float segLen = (Mathf.PI * 2f * ringR) / segs + 3f;
                Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Quaternion rot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                bool isLeftSolaris = dir.x < 0f;

                frameMb.AddBox(dir * ringR, new Vector3(segLen, 22f, 26f), rot, ColArmorDark);
                if (i % 2 == 0)
                    frameMb.AddBox(dir * (ringR + 4f), new Vector3(16f, 30f, 34f), rot, ColObsidian);

                (isLeftSolaris ? cyanMb : crimsonMb).AddBox(dir * (ringR - 12f), new Vector3(segLen - 4f, 9f, 6f), rot, Color.white);
                (isLeftSolaris ? cGlassMb : rGlassMb).AddBox(dir * ringR, new Vector3(segLen - 6f, 32f, 16f), rot, Color.white);
            }

            // Jagged clashing cyan vs crimson energy lightning arcs meeting at the center of the War-Crown!
            for (int ray = 0; ray < 6; ray++)
            {
                float a = (ray * 60f + 15f) * Mathf.Deg2Rad;
                Vector3 edgePt = new Vector3(Mathf.Sin(a) * 112f, 0f, Mathf.Cos(a) * 112f);
                bool isLeftSolaris = edgePt.x < 0f;
                var target = isLeftSolaris ? sCyanMb : sCrimMb;
                Vector3 prev = edgePt;
                for (int s = 1; s <= 5; s++)
                {
                    float u = (float)s / 5f;
                    Vector3 next = Vector3.Lerp(edgePt, Vector3.zero, u);
                    if (s < 5)
                    {
                        next.y += Mathf.Sin(u * Mathf.PI * 3f + ray) * 14f;
                        next.z += Mathf.Cos(u * Mathf.PI * 2f + ray) * 10f;
                    }
                    Vector3 d = next - prev;
                    if (d.magnitude > 1f)
                        target.AddBox((prev + next) * 0.5f, new Vector3(3.8f, 3.8f, d.magnitude + 2f), Quaternion.LookRotation(d.normalized, Vector3.up), Color.white);
                    prev = next;
                }
            }

            SpawnMesh(parent, "Crown_Frame", frameMb, darkMat);
            SpawnMesh(parent, "Crown_CyanBand", cyanMb, cyanMat);
            SpawnMesh(parent, "Crown_CrimsonBand", crimsonMb, crimsonMat);
            SpawnMesh(parent, "Crown_TranslucentCyan", cGlassMb, transCyan);
            SpawnMesh(parent, "Crown_TranslucentCrimson", rGlassMb, transCrimson);
            SpawnMesh(parent, "Crown_CyanArcs", sCyanMb, sparkCyan);
            SpawnMesh(parent, "Crown_CrimsonArcs", sCrimMb, sparkCrimson);
        }

        public void Tick(float dt)
        {
            if (disposed) return;
            float step = Mathf.Clamp(dt, 0f, 0.1f);
            animTime += step;

            if (warCrownPivot != null)
            {
                warCrownPivot.localPosition = new Vector3(0f, 290f + Mathf.Sin(animTime * 0.9f) * 8f, 0f);
            }
            float p = 0.5f + 0.5f * Mathf.Sin(animTime * 2.8f);
            if (solarisGlowMat != null) solarisGlowMat.color = Color.Lerp(ParseHex("#18b8d8"), ParseHex("#8cfaff"), p);
            if (obsidianGlowMat != null) obsidianGlowMat.color = Color.Lerp(ParseHex("#c8186c"), ParseHex("#ff78bc"), 1f - p);
            if (sparkCyanMat != null) sparkCyanMat.color = ParseHex("#8cfaff") * (0.65f + 0.35f * Mathf.Abs(Mathf.Sin(animTime * 7.2f)));
            if (sparkCrimsonMat != null) sparkCrimsonMat.color = ParseHex("#ff78c4") * (0.65f + 0.35f * Mathf.Abs(Mathf.Cos(animTime * 6.8f)));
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
