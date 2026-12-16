using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Qub3.UnityClient.Editor
{
    // Explicit coordinator entry point; does not launch an Editor/player on its own.
    public static class SectorArtChecks
    {
        private const string Folder = "Assets/Resources/CurrentSectorsV325/";
        private static readonly IReadOnlyList<string> Names = CurrentSectorResources.Names;
        private static readonly int[,] Normals =
        {
            { 1, 0, 0 }, { -1, 0, 0 }, { 0, 1, 0 },
            { 0, -1, 0 }, { 0, 0, 1 }, { 0, 0, -1 },
        };
        private static readonly int[,] Corners = { { -1, -1 }, { 1, -1 }, { 1, 1 }, { -1, 1 } };
        private static readonly int[] Tri = { 0, 1, 2, 0, 2, 3 };

        private static string Sha(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        private static JObject LoadJson(string resource)
        {
            var asset = Resources.Load<TextAsset>(CurrentSectorResources.Path(resource));
            if (!asset)
                throw new InvalidDataException("Missing sector resource: " + resource);
            return JObject.Parse(asset.text);
        }

        private static void Require(bool condition, string error)
        {
            if (!condition) throw new InvalidDataException("OriginalSectors: " + error);
        }

        private static string Key(int x, int y, int z) => x + "," + y + "," + z;

        private static int CountFaces(JArray cells, HashSet<string> occupied, JToken reference, string label)
        {
            int faces = 0;
            float[] firstPositions = new float[18], firstColors = new float[18];
            bool first = false;
            foreach (var cell in cells)
            {
                int x = (int)cell[0], y = (int)cell[1], z = (int)cell[2];
                for (int f = 0; f < 6; f++)
                {
                    int nx = Normals[f, 0], ny = Normals[f, 1], nz = Normals[f, 2];
                    if (occupied.Contains(Key(x + nx, y + ny, z + nz))) continue;
                    faces++;
                    if (first) continue;
                    first = true;
                    int ux = nx != 0 ? 0 : 1, uy = nx != 0 ? 1 : 0, uz = 0;
                    // FACES source: w = cross(n, u).
                    int wx = ny * uz - nz * uy, wy = nz * ux - nx * uz,
                        wz = nx * uy - ny * ux;
                    for (int v = 0; v < 6; v++)
                    {
                        int k = Tri[v], a = Corners[k, 0], b = Corners[k, 1];
                        firstPositions[v * 3] = (x + nx * 0.5f + ux * a * 0.5f + wx * b * 0.5f) * 1.5f;
                        firstPositions[v * 3 + 1] = (y + ny * 0.5f + uy * a * 0.5f + wy * b * 0.5f) * 1.5f;
                        firstPositions[v * 3 + 2] = (z + nz * 0.5f + uz * a * 0.5f + wz * b * 0.5f) * 1.5f;
                        for (int c = 0; c < 3; c++) firstColors[v * 3 + c] = (float)cell[3 + c];
                    }
                }
            }
            Require(first, label + " has no exposed faces");
            var positions = (JArray)reference[label + "FirstPositions"];
            var colors = (JArray)reference[label + "FirstColors"];
            Require(positions.Count == 18 && colors.Count == 18, label + " reference length");
            for (int i = 0; i < 18; i++)
            {
                Require(Math.Abs(firstPositions[i] - (float)positions[i]) < 1e-5f,
                    label + " source face position " + i);
                Require(Math.Abs(firstColors[i] - (float)colors[i]) < 1e-5f,
                    label + " source face color " + i);
            }
            return faces * 6; // original voxGeo emits two unindexed triangles per face
        }

        [MenuItem("QUB3/Validate original sectors imports and gates")]
        public static void Run()
        {
            var catalog = LoadJson("catalog");
            CurrentSectorResources.ValidateCatalog(catalog);
            var cloudData = LoadJson("clouds");
            var gateData = LoadJson("gate");
            var refs = LoadJson("references");
            Require((string)catalog["format"] == CurrentSectorResources.Format, "catalog format");
            Require((double)catalog["voxelMeters"] == 1.5 && (double)catalog["gateTriggerMeters"] == 42,
                "voxel size and server-only gate trigger");
            Require((int)gateData["radiusGridUnits"] == 26 && (double)gateData["tubeGridUnits"] == 3.2,
                "gate visual shape");
            var sectors = (JObject)catalog["sectors"];
            Require(sectors.Count == Names.Count, "sector count");
            int totalClouds = 0;
            foreach (var name in Names)
            {
                var s = sectors[name];
                Require(s != null, "sector " + name);
                string file = (string)s["panoramaFile"], resource = (string)s["panoramaResource"];
                Require(file == resource + ".jpg" && file.IndexOf('/') < 0, "panorama name " + name);
                string path = Folder + file;
                Require(File.Exists(path) &&
                    Sha(path) == (string)catalog["sourceSha256"]["public/media/" + file],
                    "original panorama bytes " + name);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                var imported = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                var loaded = Resources.Load<Texture2D>(CurrentSectorResources.Path(resource));
                Require(importer != null && imported && loaded, "texture import/load " + name);
                Require(importer.sRGBTexture == false && importer.textureType == TextureImporterType.Default
                    && importer.textureShape == TextureImporterShape.Texture2D &&
                    importer.textureCompression == TextureImporterCompression.Uncompressed &&
                    importer.maxTextureSize >= 4096 && !GraphicsFormatUtility.IsSRGBFormat(loaded.graphicsFormat),
                    "panorama must retain unmanaged NoColorSpace source color " + name);
                Require(imported == loaded && loaded.width == 4096 && loaded.height == 2458,
                    "full-resolution source panorama import " + name);
                var groups = (JArray)cloudData[name];
                Require(groups != null && groups.Count == (int)s["cloudCount"], "gas cloud count " + name);
                foreach (var cloud in groups)
                {
                    Require(((JArray)cloud["puffs"]).Count == 18 && (double)cloud["radius"] >= 220 &&
                        (double)cloud["radius"] < 320, "source gas sprite count/radius " + name);
                    totalClouds++;
                }
            }
            var variants = (JObject)gateData["variants"];
            foreach (var label in new[] { "normal", "red" })
            {
                var v = variants[label];
                var r = refs["gates"][label];
                Require(v != null && r != null, "missing gate variant " + label);
                var occupied = new HashSet<string>();
                foreach (var type in new[] { "body", "glow" })
                    foreach (var cell in (JArray)v[type])
                        Require(occupied.Add(Key((int)cell[0], (int)cell[1], (int)cell[2])),
                            label + " duplicate gate voxel");
                Require(occupied.Count == (int)v["occupied"] && occupied.Count == (int)r["cells"],
                    label + " source gate cell count");
                foreach (var type in new[] { "body", "glow" })
                    Require(CountFaces((JArray)v[type], occupied, r, type) == (int)r[type + "Vertices"],
                        label + " source-executed gate mesh vertex count " + type);
                // The red variant is selected by destination PvP metadata (Crucible, not PvE Rim).
                Require(Math.Abs((double)v["glow"][0][3] - (label == "red" ? 1 : 0.35)) < 1e-6,
                    label + " warning gate color");
            }
            Require(totalClouds == 144, "current source gas count");
            Debug.Log("PASS current sectors: 11 sectors, unmanaged JPEG imports, 144 clouds, two source voxel gate meshes");
        }
    }
}
