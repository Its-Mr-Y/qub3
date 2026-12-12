using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Qub3.Native;

namespace Qub3.UnityClient
{
    /// <summary>
    /// Source-derived asteroid presentation only: public/_partA.js rockCell/quads/astCoarse.
    /// Inputs are authoritative packed cells, never regenerated shape or collision proxies.
    /// Fine quads intentionally have no AO: the older voxGeo AO path is not used by astChunk.
    /// Every returned Mesh is unique and must be released by the caller's resource owner.
    /// </summary>
    public static class SectorVoxelMeshBuilder
    {
        public const int MaxPackedIntegers = 2000000;
        public const int MaxVerticesPerMesh = 65532;

        public sealed class MeshPart
        {
            public Mesh Mesh { get; }
            public bool IsGlow { get; }

            internal MeshPart(Mesh mesh, bool isGlow)
            {
                Mesh = mesh;
                IsGlow = isGlow;
            }
        }

        // The source FACES order and u/w basis are significant for corner/triangle parity.
        static readonly Vector3Int[] Normals =
        {
            new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0),
            new Vector3Int(0, 1, 0), new Vector3Int(0, -1, 0),
            new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1),
        };
        static readonly int[] CornerA = { -1, 1, 1, -1 };
        static readonly int[] CornerB = { -1, -1, 1, 1 };
        static readonly double[,] BaseColors =
        {
            { .46, .43, .40 }, { .50, .44, .38 },
            { .40, .42, .45 }, { .47, .47, .43 },
        };
        static readonly double[,] OreColors =
        {
            { 0, 0, 0 }, { .25, .95, .88 }, { 1, .55, .20 }, { .72, .35, 1 },
        };

        struct Cell
        {
            public Vector3Int Position;
            public int Ore;
            public int Count;
        }

        /// <summary>Exact fine asteroid quads. Removed values are original cell ordinals.</summary>
        public static IReadOnlyList<MeshPart> Build(
            IReadOnlyList<int> cells, int tint, float size = 1.5f, IReadOnlyCollection<int> removed = null, bool arena = false)
        {
            var gone = Snapshot(removed);
            var occupied = Validate(cells, tint, size, gone);
            if (arena)
                for (int i = 3; i < cells.Count; i += 4)
                    if (cells[i] != 0) throw new ArgumentException("Original arena cover has no ore");
            var live = new List<Cell>(cells.Count / 4);
            for (int i = 0; i < cells.Count / 4; i++)
            {
                var p = Position(cells, i);
                if (gone != null && gone.Contains(i))
                    occupied.Remove(SourceKey(p));
                else
                    live.Add(new Cell { Position = p, Ore = cells[i * 4 + 3] });
            }
            return Generate(live, occupied, tint, size, 0, arena);
        }

        /// <summary>
        /// Exact browser far-LOD astCoarse: >=3 live cells per 2x2x2 block,
        /// glow only with >=4 cells, maximum ore, source XYZ offset size/2.
        /// This mesh must never be used as a collision approximation.
        /// </summary>
        public static IReadOnlyList<MeshPart> BuildCoarse(
            IReadOnlyList<int> cells, int tint, float size = 1.5f, IReadOnlyCollection<int> removed = null)
        {
            var gone = Snapshot(removed);
            Validate(cells, tint, size, gone);
            var blocks = new List<Cell>();
            var indices = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < cells.Count / 4; i++)
            {
                if (gone != null && gone.Contains(i))
                    continue;
                var p = Position(cells, i);
                // C# signed >> has the same negative-coordinate floor behavior as JS >>.
                p = new Vector3Int(p.x >> 1, p.y >> 1, p.z >> 1);
                int ore = cells[i * 4 + 3];
                if (indices.TryGetValue(p, out int index))
                {
                    var c = blocks[index];
                    c.Count++;
                    c.Ore = Math.Max(c.Ore, ore);
                    blocks[index] = c;
                }
                else
                {
                    indices.Add(p, blocks.Count);
                    blocks.Add(new Cell { Position = p, Count = 1, Ore = ore });
                }
            }
            var live = new List<Cell>();
            var occupied = new HashSet<int>();
            foreach (var block in blocks)
            {
                if (block.Count < 3)
                    continue;
                var c = block;
                if (c.Count < 4)
                    c.Ore = 0;
                live.Add(c);
                occupied.Add(SourceKey(c.Position));
            }
            return Generate(live, occupied, tint, (double)size * 2, (double)size / 2);
        }

        // One per-build snapshot permits Core's read-only collection seam without assuming
        // ISet/mutable World state. The snapshot is local and is never retained by meshes.
        static HashSet<int> Snapshot(IReadOnlyCollection<int> removed) =>
            removed == null ? null : new HashSet<int>(removed);

        static Vector3Int Position(IReadOnlyList<int> cells, int index) =>
            new Vector3Int(cells[index * 4], cells[index * 4 + 1], cells[index * 4 + 2]);

        // Match S.vkey exactly, including its packed-key behavior for neighbor queries
        // just outside Int8 bounds. A tuple key subtly changes source edge face culling.
        static int SourceKey(Vector3Int p) =>
            unchecked(((p.x + 128) << 16) | ((p.y + 128) << 8) | (p.z + 128));

        static HashSet<int> Validate(
            IReadOnlyList<int> cells, int tint, float size, HashSet<int> removed)
        {
            if (cells == null)
                throw new ArgumentNullException(nameof(cells));
            if (cells.Count > MaxPackedIntegers || cells.Count % 4 != 0)
                throw new ArgumentException("Asteroid cells must be bounded packed quadruples.", nameof(cells));
            if (tint < 0 || tint > 3)
                throw new ArgumentOutOfRangeException(nameof(tint), "Asteroid tint must be 0..3.");
            // Keep every emitted position finite (including coarse scale and offset).
            if (float.IsNaN(size) || float.IsInfinity(size) || size <= 0 || size > float.MaxValue / 256f)
                throw new ArgumentOutOfRangeException(nameof(size));
            int count = cells.Count / 4;
            if (removed != null)
                foreach (int index in removed)
                    if (index < 0 || index >= count)
                        throw new ArgumentOutOfRangeException(nameof(removed), "Removed value must be a cell ordinal.");
            var occupied = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                var p = Position(cells, i);
                // genField/packVox uses Int8Array coordinates, not arbitrary world positions.
                if (p.x < -128 || p.x > 127 || p.y < -128 || p.y > 127 || p.z < -128 || p.z > 127)
                    throw new ArgumentException("Asteroid coordinates must fit the original Int8 cell format.", nameof(cells));
                if (cells[i * 4 + 3] < 0 || cells[i * 4 + 3] > 3)
                    throw new ArgumentException("Asteroid ore must be 0..3 (not hulk material indices).", nameof(cells));
                if (!occupied.Add(SourceKey(p)))
                    throw new ArgumentException("Asteroid coordinates must be unique.", nameof(cells));
            }
            return occupied;
        }

        static Color CellColor(Cell cell, int tint, bool arena)
        {
            if (cell.Ore != 0)
                return new Color((float)OreColors[cell.Ore, 0], (float)OreColors[cell.Ore, 1], (float)OreColors[cell.Ore, 2], 1);
            var p = cell.Position;
            uint hash;
            unchecked
            {
                hash = (uint)((p.x * 73856093) ^ (p.y * 19349663) ^ (p.z * 83492791));
            }
            // Source arithmetic is double until Float32BufferAttribute conversion.
            if (arena)
            {
                // _partA.js buildRocks: TINT, j=.8+(hsh%9)*.045,
                // dk=.72 only when hsh(x+3,y-5,z)%23==0.
                var color = ArenaPresentation.RockColor(tint, p.x, p.y, p.z);
                return new Color((float)color.Item1, (float)color.Item2, (float)color.Item3, 1);
            }
            double noise = .78 + (hash % 9) * .05;
            return new Color((float)(BaseColors[tint, 0] * noise), (float)(BaseColors[tint, 1] * noise), (float)(BaseColors[tint, 2] * noise), 1);
        }

        static IReadOnlyList<MeshPart> Generate(
            List<Cell> cells, HashSet<int> occupied, int tint, double size, double offset, bool arena = false)
        {
            var result = new List<MeshPart>();
            var body = new Buffer(false, result);
            var glow = new Buffer(true, result);
            try
            {
                foreach (var cell in cells)
                {
                    Color color = CellColor(cell, tint, arena);
                    var target = cell.Ore == 0 ? body : glow;
                    foreach (var n in Normals)
                    {
                        if (occupied.Contains(SourceKey(cell.Position + n)))
                            continue;
                        target.Face(cell.Position, n, color, size, offset);
                    }
                }
                body.Flush();
                glow.Flush();
                return result;
            }
            catch
            {
                foreach (var part in result)
                    Release(part.Mesh);
                throw;
            }
        }

        static void Release(Mesh mesh)
        {
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(mesh);
            else
                UnityEngine.Object.DestroyImmediate(mesh);
        }

        sealed class Buffer
        {
            readonly bool glow;
            readonly List<MeshPart> output;
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<Color> colors = new List<Color>();
            readonly List<int> triangles = new List<int>();

            public Buffer(bool glow, List<MeshPart> output)
            {
                this.glow = glow;
                this.output = output;
            }

            public void Face(Vector3Int p, Vector3Int n, Color color, double size, double offset)
            {
                if (vertices.Count + 4 > MaxVerticesPerMesh)
                    Flush();
                int start = vertices.Count;
                var u = n.x != 0 ? new Vector3Int(0, 1, 0) : new Vector3Int(1, 0, 0);
                var w = new Vector3Int(n.y * u.z - n.z * u.y, n.z * u.x - n.x * u.z, n.x * u.y - n.y * u.x);
                for (int corner = 0; corner < 4; corner++)
                {
                    int a = CornerA[corner], b = CornerB[corner];
                    double x = (p.x + n.x * .5 + (u.x * a + w.x * b) * .5) * size + offset;
                    double y = (p.y + n.y * .5 + (u.y * a + w.y * b) * .5) * size + offset;
                    double z = (p.z + n.z * .5 + (u.z * a + w.z * b) * .5) * size + offset;
                    vertices.Add(new Vector3((float)x, (float)y, -(float)z));
                    normals.Add(new Vector3(n.x, n.y, -n.z));
                    colors.Add(color);
                }
                // Reflect source Z, then reverse each source triangle (0,1,2 / 0,2,3).
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
                triangles.Add(start); triangles.Add(start + 3); triangles.Add(start + 2);
            }

            public void Flush()
            {
                if (vertices.Count == 0)
                    return;
                var mesh = new Mesh { name = glow ? "Original asteroid ore quads" : "Original asteroid body quads", indexFormat = IndexFormat.UInt16 };
                try
                {
                    mesh.SetVertices(vertices);
                    mesh.SetNormals(normals);
                    mesh.SetColors(colors);
                    mesh.SetTriangles(triangles, 0);
                    mesh.RecalculateBounds();
                    output.Add(new MeshPart(mesh, glow));
                }
                catch
                {
                    Release(mesh);
                    throw;
                }
                vertices.Clear(); normals.Clear(); colors.Clear(); triangles.Clear();
            }
        }
    }
}
