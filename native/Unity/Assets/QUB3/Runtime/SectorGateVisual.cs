using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Presentation only. The server's 42m trigger is NOT the visual radius (26 grid units,
    // tube 3.2, cells 1.5m). Source _partA.js sets position only, never gate rotation.
    // Cleanup-only lifecycle callbacks must also run for owned Edit-mode resources.
    [ExecuteAlways]
    public sealed class SectorGateVisual : MonoBehaviour
    {
        public const int MaxGates = SectorNavigation.MaxGates;
        public static readonly Color GreenhouseBeacon = new Color(.48f, 1f, .52f, 1f);
        public static readonly Color GravityBeacon = new Color(.79f, .62f, 1f, 1f);
        readonly List<Transform> gates = new List<Transform>();
        readonly List<V3> positions = new List<V3>();
        readonly List<Mesh> meshes = new List<Mesh>();
        int greenhouseIndex = -1;
        public int GateCount => gates.Count;
        public int OwnedMeshCount => meshes.Count;

        public static SectorGateVisual Build(Transform parent, JArray entries, V3 origin)
        {
            SectorGateGeometry.ValidatePosition(origin);
            var catalog = CurrentSectorResources.LoadCatalog();
            var destinations = new List<string>();
            var sourcePositions = new List<V3>();
            if (entries != null)
            {
                if (entries.Count > MaxGates)
                    throw new InvalidDataException("Too many original sector gates");
                foreach (var entry in entries)
                {
                    if (!(entry is JObject item) || !(item["p"] is JArray p) || p.Count != 3)
                        throw new InvalidDataException("Invalid authoritative gate position");
                    string to = item["to"]?.Type == JTokenType.String ? (string)item["to"] : null;
                    CurrentSectorResources.Sector(catalog, to); // fail closed for missing/unknown current destinations
                    var pos = new V3(SectorGateGeometry.Number(p[0]),
                        SectorGateGeometry.Number(p[1]), SectorGateGeometry.Number(p[2]));
                    SectorGateGeometry.ValidatePosition(pos);
                    sourcePositions.Add(pos);
                    destinations.Add(to);
                }
            }

            // Validate the export before creating Unity objects. No alternate local ring generator.
            JObject geometry = null;
            var buffers = new Dictionary<string, SectorGateGeometry.Buffers[]>();
            if (destinations.Count != 0)
            {
                geometry = CurrentSectorResources.LoadJson((string)catalog["gateGeometry"]);
                foreach (string to in destinations)
                {
                    string variant = CurrentSectorResources.GateVariant(catalog, to);
                    if (!buffers.ContainsKey(variant))
                        buffers.Add(variant, SectorGateGeometry.Create(geometry, variant));
                }
            }

            var root = new GameObject("Original standing voxel gates");
            root.SetActive(false);
            var result = root.AddComponent<SectorGateVisual>();
            try
            {
                root.transform.SetParent(parent, false);
                var variantMeshes = new Dictionary<string, Mesh[]>();
                foreach (var pair in buffers)
                {
                    var parts = new Mesh[2];
                    for (int part = 0; part < 2; part++)
                    {
                        var mesh = new Mesh { name = "Original gate " + pair.Key + (part == 0 ? " body" : " glow") };
                        // Register immediately: a later Unity allocation failure must release this too.
                        result.meshes.Add(mesh);
                        parts[part] = mesh;
                        var data = pair.Value[part];
                        var vertices = new Vector3[data.Positions.Length / 3];
                        var normals = new Vector3[vertices.Length];
                        var colors = new Color[vertices.Length];
                        for (int i = 0; i < vertices.Length; i++)
                        {
                            int j = i * 3;
                            vertices[i] = new Vector3(data.Positions[j], data.Positions[j + 1], data.Positions[j + 2]);
                            normals[i] = new Vector3(data.Normals[j], data.Normals[j + 1], data.Normals[j + 2]);
                            colors[i] = new Color(data.Colors[j], data.Colors[j + 1], data.Colors[j + 2]);
                        }
                        mesh.vertices = vertices;
                        mesh.normals = normals;
                        mesh.colors = colors;
                        mesh.triangles = data.Indices;
                        mesh.RecalculateBounds();
                    }
                    variantMeshes.Add(pair.Key, parts);
                }
                for (int i = 0; i < destinations.Count; i++)
                {
                    string to = destinations[i];
                    var gate = new GameObject("Gate to " + to).transform;
                    gate.SetParent(root.transform, false);
                    if (to == "quarry")
                        gate.localScale = Vector3.one * 2.2f;
                    if (to == "greenhouse") result.greenhouseIndex = i;
                    result.gates.Add(gate);
                    result.positions.Add(sourcePositions[i]);
                    var parts = variantMeshes[CurrentSectorResources.GateVariant(catalog, to)];
                    for (int part = 0; part < 2; part++)
                    {
                        var obj = new GameObject(part == 0 ? "Body and pods" : "Inner edge and pod lights");
                        obj.transform.SetParent(gate, false);
                        obj.AddComponent<MeshFilter>().sharedMesh = parts[part];
                        var renderer = obj.AddComponent<MeshRenderer>();
                        renderer.sharedMaterial = part == 0 ? OriginalArt.Lit : OriginalArt.Glow;
                        if (part == 1 && (to == "gravlab" || to == "greenhouse"))
                        {
                            // Tint only this gate's cyan vertex lights. Keep the normal ring
                            // mesh and borrowed glow material shared by every other gate.
                            Color beacon = to == "greenhouse" ? GreenhouseBeacon : GravityBeacon;
                            var tint = new MaterialPropertyBlock();
                            tint.SetVector("_Color", new Vector4(beacon.r / .35f, beacon.g / .9f, beacon.b, 1f));
                            renderer.SetPropertyBlock(tint);
                        }
                        // Source gates use default Three Mesh castShadow=false, receiveShadow=false.
                        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        renderer.receiveShadows = false;
                    }
                }
                result.Rebase(origin);
                root.SetActive(true);
                return result;
            }
            catch
            {
                result.Clear();
                OwnedUnityResources.Release(root);
                throw;
            }
        }

        public void Rebase(V3 origin)
        {
            SectorGateGeometry.ValidatePosition(origin);
            for (int i = 0; i < gates.Count; i++)
            {
                V3 relative = positions[i] - origin;
                gates[i].localPosition = new Vector3((float)relative.X, (float)relative.Y, (float)-relative.Z);
            }
        }

        public void MoveGreenhouse(World world, V3 origin)
        {
            if (greenhouseIndex < 0 || !world.HasGateOrbit) return;
            int i = greenhouseIndex;
            positions[i] = world.GardenGatePosition;
            gates[i].localPosition = WorldView.Position(positions[i] - origin);
            gates[i].localRotation = Quaternion.Euler(0, (float)(-world.GardenGateYaw * Mathf.Rad2Deg), 0);
        }

        public void Clear()
        {
            foreach (var gate in gates)
            {
                if (!gate) continue;
                gate.gameObject.SetActive(false); // Destroy is deferred in a player.
                gate.SetParent(null, false);
                OwnedUnityResources.Release(gate.gameObject);
            }
            gates.Clear();
            positions.Clear();
            greenhouseIndex = -1;
            foreach (var mesh in meshes)
                OwnedUnityResources.Release(mesh);
            meshes.Clear();
        }

        void OnDestroy() => Clear();
    }

    // Pure buffer construction can be checked against executed JS without launching Unity.
    // This only meshes the exported cells: it does NOT regenerate the ring/pod source generator.
    internal static class SectorGateGeometry
    {
        internal const int MaxCells = 8192;
        static readonly int[,] Directions = { { 1, 0, 0 }, { -1, 0, 0 }, { 0, 1, 0 },
            { 0, -1, 0 }, { 0, 0, 1 }, { 0, 0, -1 } };
        static readonly int[] Triangle = { 0, 1, 2, 0, 2, 3 };
        static readonly int[,] Corners = { { -1, -1 }, { 1, -1 }, { 1, 1 }, { -1, 1 } };

        internal sealed class Buffers
        {
            internal float[] Positions, Normals, Colors;
            internal int[] Indices;
        }

        internal static double Number(JToken token)
        {
            if (token == null || (token.Type != JTokenType.Float && token.Type != JTokenType.Integer))
                throw new InvalidDataException("Expected finite gate number");
            double value = (double)token;
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new InvalidDataException("Nonfinite gate number");
            return value;
        }

        internal static void ValidatePosition(V3 p)
        {
            if (double.IsNaN(p.X) || double.IsNaN(p.Y) || double.IsNaN(p.Z)
                || Math.Abs(p.X) > 1e12 || Math.Abs(p.Y) > 1e12 || Math.Abs(p.Z) > 1e12)
                throw new InvalidDataException("Invalid gate/origin coordinate");
        }

        internal static Buffers[] Create(JObject geometry, string variant)
        {
            if (variant != "normal" && variant != "red")
                throw new InvalidDataException("Unknown original gate variant");
            if (geometry == null || (string)geometry["plane"] != "XY"
                || Number(geometry["voxelMeters"]) != 1.5
                || Number(geometry["radiusGridUnits"]) != 26
                || Number(geometry["tubeGridUnits"]) != 3.2
                || geometry["exposedFaces"]?.Type != JTokenType.Boolean || !(bool)geometry["exposedFaces"])
                throw new InvalidDataException("Unknown original gate geometry format");
            var data = geometry["variants"]?[variant] as JObject;
            if (data == null || !(data["body"] is JArray body) || !(data["glow"] is JArray glow)
                || body.Count == 0 || glow.Count == 0 || body.Count + glow.Count > MaxCells)
                throw new InvalidDataException("Invalid original gate cells");
            var occupied = new HashSet<(int, int, int)>();
            var cells = new[] { body, glow };
            foreach (var group in cells)
            foreach (var token in group)
            {
                if (!(token is JArray c) || c.Count != 6)
                    throw new InvalidDataException("Invalid original gate cell");
                int x = Coordinate(c[0], 31), y = Coordinate(c[1], 31), z = Coordinate(c[2], 4);
                for (int i = 3; i < 6; i++)
                {
                    double color = Number(c[i]);
                    if (color < 0 || color > 1)
                        throw new InvalidDataException("Invalid linear gate color");
                }
                if (!occupied.Add((x, y, z)))
                    throw new InvalidDataException("Duplicate original gate cell");
            }
            if (Number(data["occupied"]) != occupied.Count)
                throw new InvalidDataException("Original gate occupancy mismatch");
            return new[] { MeshCells(body, occupied), MeshCells(glow, occupied) };
        }

        static int Coordinate(JToken token, int limit)
        {
            double n = Number(token);
            if (n != Math.Truncate(n) || Math.Abs(n) > limit)
                throw new InvalidDataException("Invalid original gate grid coordinate");
            return (int)n;
        }

        static Buffers MeshCells(JArray cells, HashSet<(int, int, int)> occupied)
        {
            int faces = 0;
            foreach (JArray c in cells)
            for (int f = 0; f < 6; f++)
                if (!occupied.Contains(((int)c[0] + Directions[f, 0], (int)c[1] + Directions[f, 1],
                    (int)c[2] + Directions[f, 2]))) faces++;
            int count = faces * 6;
            if (count > 65535)
                throw new InvalidDataException("Original gate mesh exceeds bounded vertex budget");
            var output = new Buffers { Positions = new float[count * 3], Normals = new float[count * 3],
                Colors = new float[count * 3], Indices = new int[count] };
            int cursor = 0;
            foreach (JArray c in cells)
            for (int f = 0; f < 6; f++)
            {
                int x = (int)c[0], y = (int)c[1], z = (int)c[2];
                int nx = Directions[f, 0], ny = Directions[f, 1], nz = Directions[f, 2];
                if (occupied.Contains((x + nx, y + ny, z + nz))) continue;
                // Source FACES: u=(0,1,0) on X faces, otherwise (1,0,0); w=cross(n,u).
                int ux = nx == 0 ? 1 : 0, uy = nx == 0 ? 0 : 1;
                int wx = -nz * uy, wy = nz * ux, wz = nx * uy - ny * ux;
                for (int t = 0; t < 6; t++)
                {
                    double a = Corners[Triangle[t], 0] * .5, b = Corners[Triangle[t], 1] * .5;
                    int i = cursor * 3;
                    output.Positions[i] = (float)((x + nx * .5 + ux * a + wx * b) * 1.5);
                    output.Positions[i + 1] = (float)((y + ny * .5 + uy * a + wy * b) * 1.5);
                    output.Positions[i + 2] = (float)(-(z + nz * .5 + wz * b) * 1.5);
                    output.Normals[i] = nx;
                    output.Normals[i + 1] = ny;
                    output.Normals[i + 2] = -nz;
                    for (int k = 0; k < 3; k++) output.Colors[i + k] = (float)(double)c[3 + k];
                    // Reflecting source Z changes handedness; reverse each native triangle.
                    output.Indices[cursor] = cursor + (t % 3 == 1 ? 1 : t % 3 == 2 ? -1 : 0);
                    cursor++;
                }
            }
            return output;
        }
    }
}
