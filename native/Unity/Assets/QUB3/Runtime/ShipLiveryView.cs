using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // A per-clone liveryBody, never the shared OriginalArt.Ship template body.
    // The cached voxel geometry, body/glow two-batch layout, cockpit and gear are untouched.
    public sealed class OwnedShipLiveryMesh : MonoBehaviour
    {
        public Mesh Mesh;
        void OnDestroy() { OwnedUnityResources.Release(Mesh); Mesh = null; }
    }

    public sealed class ShipLiveryView : IDisposable
    {
        readonly Shader shader;
        readonly Dictionary<string, Material> materials = new Dictionary<string, Material>(StringComparer.Ordinal);
        bool disposed;
        static readonly Dictionary<string, int> patterns = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            { "skill-mining", 1 }, { "skill-fishing", 2 }, { "skill-salvage", 3 },
            { "skill-engineering", 4 }, { "skill-hacking", 5 }, { "skill-hauling", 6 },
            { "skill-piloting", 7 },
            { "flight-recorder", 0 }, { "sounding-line", 0 }, { "redshift", 0 },
            { "night-survey", 0 }, { "event-horizon", 0 },
        };

        public ShipLiveryView()
        {
            shader = Resources.Load<Shader>("ShipLiveryFinish");
            if (!shader) throw new InvalidOperationException("Missing original livery finish shader");
        }

        static V3 Source(Vector3 unity) => new V3(unity.x, unity.y, -unity.z);
        static V3 Source(Color c) => new V3(c.r, c.g, c.b);

        static bool Body(GameObject model, out MeshFilter filter, out MeshRenderer renderer)
        {
            filter = null; renderer = null;
            if (!model) return false;
            foreach (Transform child in model.transform)
                if (child.name.EndsWith(" body", StringComparison.Ordinal) || child.name == "Original material 0")
                {
                    filter = child.GetComponent<MeshFilter>();
                    renderer = child.GetComponent<MeshRenderer>();
                    return filter && renderer && filter.sharedMesh;
                }
            return false;
        }

        static bool TryLayout(JObject loadout, Mesh body, out ShipLiveryBox box,
            out Dictionary<(int, int, int), char> shades, out bool garden)
        {
            box = default;
            shades = new Dictionary<(int, int, int), char>();
            garden = false;
            string hull = (string)loadout?["hull"], skin = (string)loadout?["skin"];
            if (string.IsNullOrEmpty(hull) || OriginalArt.Catalog["ships"]?[hull] == null) return false;
            if (!string.IsNullOrEmpty(skin))
            {
                if (OriginalArt.Catalog["garden"]?[skin] == null) return false;
                garden = true;
                // _liveries.js garden uses sg.body's own boundingBox, not shipVox.
                var bounds = body.bounds;
                box.Min = new V3(bounds.min.x, bounds.min.y, -bounds.max.z);
                box.Max = new V3(bounds.max.x, bounds.max.y, -bounds.min.z);
                return true;
            }
            double voxel = (double)OriginalArt.Catalog["voxelSize"];
            if (voxel <= 0 || double.IsNaN(voxel) || double.IsInfinity(voxel)) return false;
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            foreach (JArray row in (JArray)OriginalArt.Catalog["ships"][hull]["vox"])
            {
                int x = (int)row[0], y = (int)row[1], z = (int)row[2];
                string shade = (string)row[3];
                if (shade == null || shade.Length != 1) return false;
                shades[(x, y, z)] = shade[0];
                minX = Math.Min(minX, (x - 1) * voxel); maxX = Math.Max(maxX, x * voxel);
                minY = Math.Min(minY, (y - 1) * voxel); maxY = Math.Max(maxY, y * voxel);
                minZ = Math.Min(minZ, (z - 1) * voxel); maxZ = Math.Max(maxZ, z * voxel);
            }
            box = new ShipLiveryBox(new V3(minX,minY,minZ), new V3(maxX,maxY,maxZ));
            return shades.Count > 0;
        }

        static Mesh LiveryBody(Mesh original, ShipLiveryBox box,
            Dictionary<(int,int,int), char> shades, bool garden, double voxel)
        {
            var sourceVertices = original.vertices;
            var sourceNormals = original.normals;
            var sourceColors = original.colors;
            var triangles = original.triangles;
            if (triangles.Length == 0 || sourceNormals.Length != sourceVertices.Length
                || (!garden && (sourceVertices.Length % 6 != 0
                    || triangles.Length != sourceVertices.Length))) return null;
            var vertices = new List<Vector3>(sourceVertices.Length);
            var normals = new List<Vector3>(sourceVertices.Length);
            var colors = new List<Color>(sourceVertices.Length);
            var uvs = new List<Vector2>(sourceVertices.Length);
            var coords = new List<Vector4>(sourceVertices.Length);
            for (int f = 0; f < sourceVertices.Length; f += garden ? 1 : 6)
            {
                char shade = '\0';
                if (!garden)
                {
                    // OriginalArt.Voxels stores six SOURCE vertices per face. Its
                    // Unity index buffer reverses winding, but liveryBody reads
                    // position[f] and position[f+2], never index[f+2].
                    if (!ShipLiveryCoordinates.TryCell(Source(sourceVertices[f]),
                        Source(sourceVertices[f+2]), Source(sourceNormals[f]),
                        voxel, out int x, out int y, out int z)
                        || !shades.TryGetValue((x,y,z), out shade)) return null;
                }
                for (int j = f; j < f + (garden ? 1 : 6); j++)
                {
                    Color color = sourceColors.Length == sourceVertices.Length ? sourceColors[j] : Color.white;
                    if (!ShipLiveryCoordinates.TryVertex(Source(sourceVertices[j]), Source(color),
                        shade, box, out var face)) return null;
                    vertices.Add(sourceVertices[j]);
                    normals.Add(sourceNormals[j]);
                    colors.Add(new Color((float)face.Color.X,(float)face.Color.Y,(float)face.Color.Z,1));
                    uvs.Add(new Vector2((float)face.U,(float)face.V));
                    coords.Add(new Vector4((float)face.X,(float)face.Y,(float)face.Z,(float)face.Bare));
                }
            }
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32, name = "Source livery body (owned)" };
            try
            {
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetColors(colors);
                mesh.SetUVs(0, uvs);
                mesh.SetUVs(1, coords);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
            catch { OwnedUnityResources.Release(mesh); throw; }
        }

        public bool Apply(GameObject model, JObject loadout, string id)
        {
            if (disposed || string.IsNullOrEmpty(id) || !patterns.TryGetValue(id, out int pattern)
                || !Body(model, out var filter, out var renderer)) return false;
            Mesh original = filter.sharedMesh;
            if (!TryLayout(loadout, original, out var box, out var shades, out bool garden)) return false;
            string hull = (string)loadout["hull"];
            string materialKey = pattern != 0 ? id : id == "flight-recorder"
                ? id + "--" + (garden ? "garden" : hull) : id;
            if (!materials.TryGetValue(materialKey, out var material))
            {
                var texture = pattern == 0 ? Resources.Load<Texture2D>("OriginalLiveries/" + materialKey) : null;
                if (pattern == 0 && !texture)
                    throw new InvalidOperationException("Missing original canvas livery " + materialKey);
                material = new Material(shader) { name = "Original livery " + materialKey };
                material.SetFloat("_Pattern", pattern);
                material.SetFloat("_EventHorizon", id == "event-horizon" ? 1 : 0);
                if (texture) material.SetTexture("_MainTex", texture); // Resources owns raster, not clone
                materials.Add(materialKey, material);
            }
            var mesh = LiveryBody(original, box, shades, garden,
                (double)OriginalArt.Catalog["voxelSize"]);
            if (!mesh) return false; // malformed/unsupported art: leave original body and gear
            try
            {
                // Only the new mesh is owned by this actor; never capture original template meshes.
                var owned = model.AddComponent<OwnedShipLiveryMesh>();
                owned.Mesh = mesh;
                filter.sharedMesh = mesh;
                renderer.sharedMaterial = material;
                return true;
            }
            catch { OwnedUnityResources.Release(mesh); throw; }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (var material in materials.Values) OwnedUnityResources.Release(material);
            materials.Clear();
        }
    }
}
