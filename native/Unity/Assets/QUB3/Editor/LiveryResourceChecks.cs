using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    // Fail a client build when a Fleet livery cannot be found by the same Resources paths used in play.
    internal static class LiveryResourceChecks
    {
        const string Folder = "Assets/QUB3/Runtime/Resources/OriginalLiveries";
        static void Require(bool ready, string detail)
        {
            if (!ready) throw new InvalidOperationException("Fleet livery resource: " + detail);
        }

        static string Sha256(string file)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(file)))
                    .Replace("-", "").ToLowerInvariant();
        }

        public static void Run()
        {
            string sourceFolder = Path.Combine(Application.dataPath,
                "QUB3/Runtime/Resources/OriginalLiveries");
            var manifest = JObject.Parse(File.ReadAllText(Path.Combine(sourceFolder, "manifest.json")));
            var files = manifest["files"] as JObject;
            Require(files != null, "missing raster manifest");
            var expected = new HashSet<string>(StringComparer.Ordinal)
            {
                "sounding-line.png", "redshift.png", "night-survey.png", "event-horizon.png",
                "flight-recorder--garden.png",
            };
            foreach (var hull in ((JObject)OriginalArt.Catalog["ships"]).Properties())
                expected.Add("flight-recorder--" + hull.Name + ".png");
            Require(files.Count == expected.Count, "raster manifest count");
            foreach (var file in files.Properties())
                Require(expected.Contains(file.Name), "unexpected raster " + file.Name);

            var folderTextures = Resources.LoadAll<Texture2D>("OriginalLiveries");
            var folderSprites = Resources.LoadAll<Sprite>("OriginalLiveries");
            foreach (string filename in expected)
            {
                string assetPath = Folder + "/" + filename;
                string file = Path.Combine(sourceFolder, filename);
                Require(File.Exists(file), "missing source raster " + filename);
                Require(string.Equals(Sha256(file), (string)files[filename], StringComparison.Ordinal),
                    "stale or damaged raster " + filename);
                var imported = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
                var importedSprite = imported ? null : AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                Require(imported || importedSprite, "PNG did not import as a texture " + filename);

                string key = Path.GetFileNameWithoutExtension(filename);
                var loaded = Resources.Load<Texture2D>("OriginalLiveries/" + key);
                if (!loaded)
                {
                    var sprite = Resources.Load<Sprite>("OriginalLiveries/" + key);
                    if (sprite) loaded = sprite.texture;
                }
                if (!loaded)
                    foreach (var candidate in folderTextures)
                        if (candidate && string.Equals(candidate.name, key, StringComparison.Ordinal))
                        { loaded = candidate; break; }
                if (!loaded)
                    foreach (var candidate in folderSprites)
                        if (candidate && string.Equals(candidate.name, key, StringComparison.Ordinal))
                        { loaded = candidate.texture; break; }
                Require(loaded, "Resources lookup failed for " + key);
            }

            string liverySource = Path.GetFullPath(Path.Combine(Application.dataPath,
                "../../../public/_liveries.js"));
            Require(File.Exists(liverySource)
                && string.Equals(Sha256(liverySource), (string)manifest["sourceSha256"], StringComparison.Ordinal),
                "canvas rasters do not match current livery source");
        }
    }
}
