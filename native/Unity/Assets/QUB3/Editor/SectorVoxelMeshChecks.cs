using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient.Editor
{
    /// <summary>
    /// Actual Unity Mesh checks against independently executed original JavaScript geometry.
    /// Run -executeMethod Qub3.UnityClient.Editor.SectorVoxelMeshChecks.Run with
    /// the checked-in native/fixtures/sector-mesh-reference.json (optional path override: QUB3_ASTEROID_REFERENCES).
    /// No fixture generation or golden refresh occurs here.
    /// </summary>
    public static class SectorVoxelMeshChecks
    {
        static void Require(bool condition, string message)
        {
            if (!condition)
                throw new Exception("Asteroid mesh checks: " + message);
        }

        static string Hash(Action<BinaryWriter> write)
        {
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
                    write(writer);
                using (var sha = SHA256.Create())
                    return BitConverter.ToString(sha.ComputeHash(stream.ToArray())).Replace("-", "").ToLowerInvariant();
            }
        }

        static void Float(BinaryWriter writer, float value) => writer.Write(value == 0 ? 0f : value);

        static void Match(JToken reference, List<Mesh> meshes, string context)
        {
            Require(meshes.Sum(m => m.vertexCount) == (int)reference["vertices"], context + " vertex count");
            Require(meshes.Sum(m => m.triangles.Length) == (int)reference["indices"], context + " index count");
            foreach (string channel in new[] { "position", "normal", "color", "index" })
            {
                string actual = Hash(writer =>
                {
                    int vertexOffset = 0;
                    foreach (var mesh in meshes)
                    {
                        if (channel == "index")
                        {
                            foreach (int index in mesh.triangles)
                                writer.Write(index + vertexOffset);
                        }
                        else if (channel == "color")
                        {
                            foreach (Color color in mesh.colors)
                            {
                                Float(writer, color.r); Float(writer, color.g); Float(writer, color.b);
                                Require(color.a == 1, context + " unexpected alpha/AO");
                            }
                        }
                        else
                        {
                            var vectors = channel == "position" ? mesh.vertices : mesh.normals;
                            foreach (var value in vectors)
                            {
                                Float(writer, value.x); Float(writer, value.y); Float(writer, value.z);
                            }
                        }
                        vertexOffset += mesh.vertexCount;
                    }
                });
                Require(actual == (string)reference[channel + "Sha256"], context + " complete " + channel + " buffer mismatch: " + actual);
            }
        }

        static void Case(JObject sample)
        {
            string name = (string)sample["name"];
            var cells = sample["cells"].ToObject<int[]>();
            var before = (int[])cells.Clone();
            IReadOnlyCollection<int> removed = Array.AsReadOnly(sample["removed"].ToObject<int[]>());
            var removedBefore = new HashSet<int>(removed);
            bool coarse = (bool)sample["coarse"];
            var parts = coarse
                ? SectorVoxelMeshBuilder.BuildCoarse(cells, (int)sample["tint"], (float)sample["size"], removed)
                : SectorVoxelMeshBuilder.Build(cells, (int)sample["tint"], (float)sample["size"], removed);
            try
            {
                Require(cells.SequenceEqual(before) && removedBefore.SetEquals(removed), name + " mutated authoritative inputs");
                Require(parts.Select(p => p.Mesh).Distinct().Count() == parts.Count, name + " shared mesh instance");
                foreach (var part in parts)
                {
                    var mesh = part.Mesh;
                    Require(mesh && mesh.vertexCount > 0, name + " empty/dead output mesh");
                    Require(mesh.vertexCount <= SectorVoxelMeshBuilder.MaxVerticesPerMesh, name + " mesh exceeded bounded size");
                    Require(mesh.indexFormat == IndexFormat.UInt16, name + " unexpected index format");
                    Require(mesh.subMeshCount == 1, name + " unexpected submeshes");
                    Require(mesh.normals.Length == mesh.vertexCount && mesh.colors.Length == mesh.vertexCount, name + " incomplete vertex attributes");
                    Require(!mesh.HasVertexAttribute(VertexAttribute.TexCoord0) && !mesh.HasVertexAttribute(VertexAttribute.TexCoord1), name + " invented AO/UV channels");
                    foreach (int index in mesh.triangles)
                        Require(index >= 0 && index < mesh.vertexCount, name + " out-of-range triangle index");
                    foreach (var vertex in mesh.vertices)
                    {
                        Require(!float.IsNaN(vertex.x) && !float.IsInfinity(vertex.x)
                            && !float.IsNaN(vertex.y) && !float.IsInfinity(vertex.y)
                            && !float.IsNaN(vertex.z) && !float.IsInfinity(vertex.z), name + " nonfinite position");
                    }
                }
                Match(sample["expected"]["body"], parts.Where(p => !p.IsGlow).Select(p => p.Mesh).ToList(), name + " body");
                Match(sample["expected"]["glow"], parts.Where(p => p.IsGlow).Select(p => p.Mesh).ToList(), name + " glow");
                if (name == "bounded-multiple-meshes")
                    Require(parts.Count(p => !p.IsGlow) > 1, "large case did not exercise chunk split");
            }
            finally
            {
                foreach (var part in parts)
                    UnityEngine.Object.DestroyImmediate(part.Mesh);
            }
        }

        static void Invalid(Action action, string context)
        {
            int meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length;
            bool rejected = false;
            try { action(); }
            catch (ArgumentException) { rejected = true; }
            Require(rejected, "accepted malformed " + context);
            Require(Resources.FindObjectsOfTypeAll<Mesh>().Length == meshes, "allocated mesh before rejecting " + context);
        }

        static void Malformed()
        {
            var valid = new[] { 0, 0, 0, 0 };
            Invalid(() => SectorVoxelMeshBuilder.Build(null, 0), "null cells");
            Invalid(() => SectorVoxelMeshBuilder.Build(new[] { 0, 0, 0 }, 0), "truncated cells");
            Invalid(() => SectorVoxelMeshBuilder.Build(new int[SectorVoxelMeshBuilder.MaxPackedIntegers + 4], 0), "oversized cells");
            Invalid(() => SectorVoxelMeshBuilder.Build(valid, -1), "negative tint");
            Invalid(() => SectorVoxelMeshBuilder.Build(valid, 4), "hulk palette tint");
            foreach (float size in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.MaxValue })
                Invalid(() => SectorVoxelMeshBuilder.Build(valid, 0, size), "size " + size);
            Invalid(() => SectorVoxelMeshBuilder.Build(new[] { 128, 0, 0, 0 }, 0), "positive coordinate overflow");
            Invalid(() => SectorVoxelMeshBuilder.Build(new[] { 0, -129, 0, 0 }, 0), "negative coordinate overflow");
            Invalid(() => SectorVoxelMeshBuilder.Build(new[] { 0, 0, 0, 4 }, 0), "hulk ore/material");
            Invalid(() => SectorVoxelMeshBuilder.Build(new[] { 0, 0, 0, -1 }, 0), "negative ore");
            Invalid(() => SectorVoxelMeshBuilder.Build(new[] { 0, 0, 0, 0, 0, 0, 0, 1 }, 0), "duplicate occupancy");
            Invalid(() => SectorVoxelMeshBuilder.Build(valid, 0, 1.5f, new HashSet<int> { -1 }), "negative removed ordinal");
            Invalid(() => SectorVoxelMeshBuilder.Build(valid, 0, 1.5f, new HashSet<int> { 3 }), "packed-int offset as removed ordinal");
            Invalid(() => SectorVoxelMeshBuilder.BuildCoarse(new[] { 128, 0, 0, 0 }, 0, 1.5f, new HashSet<int> { 0 }), "coarse invalid mined cell");
        }

        public static void Run()
        {
            string file = Environment.GetEnvironmentVariable("QUB3_ASTEROID_REFERENCES");
            if (string.IsNullOrEmpty(file))
                file = Path.GetFullPath(Path.Combine(Application.dataPath, "../../fixtures/sector-mesh-reference.json"));
            Require(File.Exists(file), "missing reviewed source-executed reference JSON: " + file);
            byte[] referenceBytes = File.ReadAllBytes(file);
            using (var sha = SHA256.Create())
                Require(BitConverter.ToString(sha.ComputeHash(referenceBytes)).Replace("-", "").ToLowerInvariant()
                    == "d77d84a68c6883c87693f4014817b5d4fea53c37f099891f20ad2e75d578da06", "reviewed mesh fixture drift");
            var fixture = JObject.Parse(System.Text.Encoding.UTF8.GetString(referenceBytes));
            Require((string)fixture["format"] == "QUB3-asteroid-mesh-checks-1", "reference version");
            Require((string)fixture["sourceSha256"]["public/_partA.js"] == "cc485f4a25172857217afe51dfe6128cb166851c00c098d5e9b97967c9223ece", "partA source receipt");
            Require((string)fixture["sourceSha256"]["shared.js"] == "5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa", "generator source receipt");
            int count = 0;
            foreach (JObject sample in fixture["cases"])
            {
                Case(sample);
                count++;
            }
            Require(count >= 34, "missing original-source cases");
            Malformed();
            Debug.Log("PASS asteroid meshes: " + count + " complete source buffer comparisons, bounded chunks, mined occupancy, palette/noise and malformed inputs.");
        }
    }
}
