using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Offline conversion of the reviewed browser's real generators. No JavaScript/browser runs in the player.
    public static class OriginalArt
    {
        public static readonly Dictionary<string, GameObject> Templates =
            new Dictionary<string, GameObject>();
        static JObject catalog;
        public static JObject Catalog =>
            catalog
            ?? (catalog = JObject.Parse(Resources.Load<TextAsset>("OriginalArt/catalog").text));
        static Material lit,
            glow;
        public static Material Lit =>
            lit ? lit : (lit = new Material(Shader.Find("QUB3/OriginalVertexLit")));
        public static Material Glow =>
            glow ? glow : (glow = new Material(Shader.Find("QUB3/OriginalVertexGlow")));

        public static Color ColorOf(string hex)
        {
            Color c;
            if (uint.TryParse(hex, out uint number))
                return new Color(
                    ((number >> 16) & 255) / 255f,
                    ((number >> 8) & 255) / 255f,
                    (number & 255) / 255f
                );
            if (!ColorUtility.TryParseHtmlString(hex, out c))
                throw new InvalidDataException("Invalid source palette");
            return c;
        }

        static string Text(BinaryReader r)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > 4096)
                throw new InvalidDataException("Invalid art string");
            return System.Text.Encoding.UTF8.GetString(r.ReadBytes(n));
        }

        static float[] Floats(BinaryReader r)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > 12000000)
                throw new InvalidDataException("Invalid art buffer");
            var a = new float[n];
            for (int i = 0; i < n; i++)
                a[i] = r.ReadSingle();
            return a;
        }

        public static GameObject Spawn(string name, Transform parent)
        {
            if (!Templates.TryGetValue(name, out var template))
            {
                template = Load(name);
                template.SetActive(false);
                if (Application.isPlaying)
                    UnityEngine.Object.DontDestroyOnLoad(template);
                Templates[name] = template;
            }
            var obj = UnityEngine.Object.Instantiate(template, parent, false);
            obj.name = name;
            obj.SetActive(true);
            return obj;
        }

        static GameObject Load(string name)
        {
            var asset = Resources.Load<TextAsset>("OriginalArt/" + name);
            if (!asset)
                throw new InvalidDataException("Missing original model " + name);
            var root = new GameObject("Original template " + name);
            using (var r = new BinaryReader(new MemoryStream(asset.bytes)))
            {
                if (Text(r) != "QUB3-ART-2")
                    throw new InvalidDataException("Unknown art format");
                int count = r.ReadInt32();
                var mats = new Material[count];
                for (int i = 0; i < count; i++)
                {
                    Text(r);
                    var color = Floats(r);
                    int kind = r.ReadInt32();
                    bool vertex = r.ReadInt32() != 0;
                    var parameters = Floats(r);
                    r.ReadInt32();
                    var m = new Material(kind == 1 ? Glow : Lit);
                    if (kind != 1)
                    {
                        m.SetFloat("_Standard", kind == 2 ? 1 : 0);
                        m.SetFloat("_Metalness", parameters[0]);
                        m.SetFloat("_Roughness", parameters[1]);
                        m.SetColor(
                            "_EmissionColor",
                            new Color(parameters[2], parameters[3], parameters[4])
                        );
                    }
                    m.color = new Color(color[0], color[1], color[2], color[3]);
                    mats[i] = m;
                }
                count = r.ReadInt32();
                var geometries = new Mesh[count];
                for (int i = 0; i < count; i++)
                {
                    var p = Floats(r);
                    var n = Floats(r);
                    var col = Floats(r);
                    var vertices = new Vector3[p.Length / 3];
                    var normals = new Vector3[vertices.Length];
                    var colors = new Color[vertices.Length];
                    for (int j = 0; j < vertices.Length; j++)
                    {
                        vertices[j] = new Vector3(p[j * 3], p[j * 3 + 1], -p[j * 3 + 2]);
                        normals[j] =
                            n.Length == p.Length
                                ? new Vector3(n[j * 3], n[j * 3 + 1], -n[j * 3 + 2])
                                : Vector3.up;
                        colors[j] =
                            col.Length == p.Length
                                ? new Color(col[j * 3], col[j * 3 + 1], col[j * 3 + 2])
                                : Color.white;
                    }
                    int ni = r.ReadInt32();
                    var indices = new int[ni == 0 ? vertices.Length : ni];
                    for (int j = 0; j < indices.Length; j++)
                        indices[j] = ni == 0 ? j : r.ReadInt32();
                    for (int j = 0; j < indices.Length; j += 3)
                    {
                        int t = indices[j + 1];
                        indices[j + 1] = indices[j + 2];
                        indices[j + 2] = t;
                    }
                    var mesh = new Mesh
                    {
                        indexFormat = IndexFormat.UInt32,
                        name = name + " source mesh " + i,
                    };
                    mesh.vertices = vertices;
                    mesh.normals = normals;
                    mesh.colors = colors;
                    mesh.triangles = indices;
                    mesh.RecalculateBounds();
                    geometries[i] = mesh;
                }
                count = r.ReadInt32();
                var groups = new List<CombineInstance>[mats.Length];
                for (int i = 0; i < count; i++)
                {
                    Text(r);
                    int geo = r.ReadInt32(),
                        mat = r.ReadInt32();
                    var a = Floats(r);
                    var matrix = new Matrix4x4();
                    for (int j = 0; j < 16; j++)
                        matrix[j] = a[j];
                    var reflect = Matrix4x4.Scale(new Vector3(1, 1, -1));
                    matrix = reflect * matrix * reflect;
                    if (groups[mat] == null)
                        groups[mat] = new List<CombineInstance>();
                    groups[mat]
                        .Add(new CombineInstance { mesh = geometries[geo], transform = matrix });
                }
                for (int i = 0; i < groups.Length; i++)
                {
                    if (groups[i] == null)
                        continue;
                    var combined = new Mesh
                    {
                        indexFormat = IndexFormat.UInt32,
                        name = name + " material batch " + i,
                    };
                    combined.CombineMeshes(groups[i].ToArray(), true, true);
                    var child = new GameObject("Original material " + i);
                    child.transform.SetParent(root.transform, false);
                    child.AddComponent<MeshFilter>().sharedMesh = combined;
                    child.AddComponent<MeshRenderer>().sharedMaterial = mats[i];
                }
                foreach (var m in geometries)
                    if (Application.isPlaying)
                        UnityEngine.Object.Destroy(m);
                    else
                        UnityEngine.Object.DestroyImmediate(m);
                if (r.BaseStream.Position != r.BaseStream.Length)
                    throw new InvalidDataException("Trailing original art bytes");
            }
            return root;
        }

        public static uint Hash(int x, int y, int z) =>
            unchecked((uint)((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)));

        public struct Cell
        {
            public int X,
                Y,
                Z;
            public Color Color;
            public bool Glow;
        }

        public static GameObject Voxels(
            string name,
            List<Cell> cells,
            float size,
            Vector3 offset,
            Transform parent
        )
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            var solid = new HashSet<(int, int, int)>();
            foreach (var cell in cells)
                solid.Add((cell.X, cell.Y, cell.Z));
            var positions = new[] { new List<Vector3>(), new List<Vector3>() };
            var colors = new[] { new List<Color>(), new List<Color>() };
            var normals = new[] { new List<Vector3>(), new List<Vector3>() };
            var dirs = new[]
            {
                Vector3.right,
                Vector3.left,
                Vector3.up,
                Vector3.down,
                Vector3.forward,
                Vector3.back,
            };
            var triangles = new[] { 0, 1, 2, 0, 2, 3 };
            var corners = new[]
            {
                new Vector2(-1, -1),
                new Vector2(1, -1),
                new Vector2(1, 1),
                new Vector2(-1, 1),
            };
            foreach (var cell in cells)
            foreach (var normal in dirs)
            {
                if (
                    solid.Contains(
                        (cell.X + (int)normal.x, cell.Y + (int)normal.y, cell.Z + (int)normal.z)
                    )
                )
                    continue;
                var u = normal.x != 0 ? Vector3.up : Vector3.right;
                var w = Vector3.Cross(normal, u);
                var center = new Vector3(cell.X, cell.Y, cell.Z) + normal * .5f;
                int group = cell.Glow ? 1 : 0;
                for (int t = 0; t < 6; t++)
                {
                    int index = triangles[t];
                    if (t % 3 == 1)
                        index = triangles[t + 1];
                    else if (t % 3 == 2)
                        index = triangles[t - 1];
                    var corner = corners[index];
                    var p = (center + u * corner.x * .5f + w * corner.y * .5f) * size + offset;
                    positions[group].Add(new Vector3(p.x, p.y, -p.z));
                    normals[group].Add(new Vector3(normal.x, normal.y, -normal.z));
                    colors[group].Add(cell.Color);
                }
            }
            for (int g = 0; g < 2; g++)
            {
                if (positions[g].Count == 0)
                    continue;
                var mesh = new Mesh
                {
                    indexFormat = IndexFormat.UInt32,
                    name = name + (g == 0 ? " body" : " glow"),
                };
                mesh.SetVertices(positions[g]);
                mesh.SetNormals(normals[g]);
                mesh.SetColors(colors[g]);
                var indices = new int[positions[g].Count];
                for (int i = 0; i < indices.Length; i++)
                    indices[i] = i;
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateBounds();
                var part = new GameObject(mesh.name);
                part.transform.SetParent(root.transform, false);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().sharedMaterial = g == 0 ? Lit : Glow;
            }
            return root;
        }

        public static GameObject Ship(JObject loadout, int stage, Transform parent) =>
            Ship(loadout, stage, parent, ColorOf("#3ee8d2"));

        // Browser teamCol(s), supplied from authoritative actor/viewer teams.
        public static string WeaponColorHex(string weapon)
        {
            var col = !string.IsNullOrEmpty(weapon) ? (string)Catalog?["weapons"]?[weapon]?["col"] : null;
            if (!string.IsNullOrEmpty(col)) return col;
            switch (weapon)
            {
                case "flak": return "#ff9a3c";
                case "plasma": return "#c45cff";
                case "arc": return "#5cf2ff";
                case "gatling": return "#ffd24a";
                case "medbeam": return "#47f59e";
                default: return "#5cf2ff";
            }
        }

        public static GameObject Ship(JObject loadout, int stage, Transform parent, Color teamColor)
        {
            string hull = (string)loadout["hull"];
            JObject keyLoadout = loadout;
            if (!string.IsNullOrEmpty((string)loadout["skin"]))
            {
                // Ignore any legacy hull skin field from older saved profiles so ships render as standard hulls.
                keyLoadout = (JObject)loadout.DeepClone();
                keyLoadout["skin"] = "";
            }
            string key = "voxel/" + keyLoadout.ToString(Newtonsoft.Json.Formatting.None) + "/" + stage
                + "/" + teamColor.r.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + "/" + teamColor.g.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + "/" + teamColor.b.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            if (Templates.TryGetValue(key, out var cached))
            {
                var clone = UnityEngine.Object.Instantiate(cached, parent, false);
                clone.SetActive(true);
                return clone;
            }
            var data = Catalog["ships"][hull];
            var cuts = (JArray)data["cuts"];
            var cut = new HashSet<string>();
            for (int i = 0; i < Math.Floor(cuts.Count * .1 * stage); i++)
                cut.Add((string)cuts[i]);
            var cells = new List<Cell>();
            int paint = (int?)loadout["paint"] ?? 0,
                trim = (int?)loadout["trim"] ?? 6,
                engine = (int?)loadout["eng"] ?? 0;
            string weapon = (string)loadout["wep"] ?? "laser";
            Color pc = ColorOf((string)Catalog["paints"][paint][1]),
                dc = ColorOf((string)Catalog["paints"][trim][1]),
                team = teamColor;
            foreach (JArray v in (JArray)data["vox"])
            {
                int x = (int)v[0],
                    y = (int)v[1],
                    z = (int)v[2];
                if (cut.Contains(x + "," + y + "," + z))
                    continue;
                string shade = (string)v[3];
                Color color = pc;
                switch (shade)
                {
                    case "d":
                        color = dc;
                        break;
                    case "g":
                    case "s":
                        color = team;
                        break;
                    case "e":
                        color = ColorOf((string)Catalog["engines"][engine][1]);
                        break;
                    case "w":
                        color = ColorOf(WeaponColorHex(weapon));
                        break;
                    case "l":
                        color = pc * .68f;
                        break;
                    case "m":
                        color = Color.LerpUnclamped(dc, ColorOf("#9aa3ad"), .45f);
                        break;
                    case "k":
                        color = Color.LerpUnclamped(dc, ColorOf("#06080b"), .55f);
                        break;
                }
                int pi =
                    shade == "p" || shade == "l" ? paint
                    : shade == "d" || shade == "m" ? trim
                    : -1;
                var paintEntry = pi < 0 ? null : (JArray)Catalog["paints"][pi];
                string finishId =
                    paintEntry != null && paintEntry.Count > 2 ? (string)paintEntry[2] : null;
                var finish = finishId == null ? null : Catalog["finishes"][finishId];
                if ((bool?)finish?["patterned"] == true)
                {
                    double vein = Math.Sin(z * .7 + Math.Abs(x) * .85 + y * .28);
                    bool stencil = finishId == "squadStencil";
                    int tier = (int)finish["tier"];
                    string accent =
                        stencil ? "#ffc278"
                        : (string)finish["family"] == "pearlCase" ? "#b8ffed"
                        : tier == 4 ? "#ffb24e"
                        : "#a5d6ff";
                    float blend =
                        stencil ? (vein > .55 ? .85f : 0)
                        : tier == 4 ? (float)Math.Max(0, vein - .62) * 2.3f
                        : (float)((1 + vein) * .09 * (tier - 1));
                    color = Color.LerpUnclamped(color, ColorOf(accent), blend);
                }
                color *= 1 + ((int)(Hash(x, y, z) % 7) - 3) * .015f;
                color.a = 1;
                cells.Add(
                    new Cell
                    {
                        X = x,
                        Y = y,
                        Z = z,
                        Color = color,
                        Glow = "ges".Contains(shade),
                    }
                );
            }
            float voxel = (float)Catalog["voxelSize"];
            var model = Voxels(hull, cells, voxel, Vector3.one * (-voxel / 2), null);
            model.transform.localScale = Vector3.one * (float)Catalog["hulls"][hull]["size"];
            model.SetActive(false);
            if (Application.isPlaying)
                UnityEngine.Object.DontDestroyOnLoad(model);
            Templates[key] = model;
            var result = UnityEngine.Object.Instantiate(model, parent, false);
            result.SetActive(true);
            return result;
        }
    }
}
