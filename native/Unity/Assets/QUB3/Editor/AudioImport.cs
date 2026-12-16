using System;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
#endif

namespace Qub3.UnityClient.Editor
{
#if UNITY_EDITOR
    // Scoped to the five explicitly reviewed files. Does not change any SFX or other AudioImporter.
    public sealed class AudioImport : AssetPostprocessor
    {
        private const string Folder = "Assets/Resources/OriginalAudio/";
        private static readonly string[] Names =
        {
            "enigma.wav",
            "stalled.wav",
            "fling.mp3",
            "adrift.mp3",
            "docked.mp3",
        };
        private static readonly string[] Hashes =
        {
            "7656270e0d6fd63fea3cf07f87561501c804add97d7675236045e03e4b2f67d0",
            "18a178ef437e6e1c46891e4268fb6774bdbef54cfe9bcb9172a2923c6ceebe02",
            "37d0c8778069d0ae284ac8093376b619aa76a6b477875067fdf85552d050c911",
            "7121164b7acc0ed30733bfaf96dbb7a61b20804376060777f91fb02349287a42",
            "1abfca2db07135b77d13e7cd163f39262bc29ba154af100e01c924fcbf0a27f4",
        };
        private static readonly long[] Sizes = { 36530390, 29587406, 2732243, 2554819, 2664533 };
        private static readonly string[] Titles =
        {
            "Enigma",
            "Stalled",
            "Fling",
            "Adrift",
            "Docked",
        };

        private void OnPreprocessAudio()
        {
            bool owned = false;
            foreach (string name in Names)
                if (assetPath == Folder + name)
                    owned = true;
            if (!owned)
                return;

            var audio = (AudioImporter)assetImporter;
            var sample = audio.defaultSampleSettings;
            sample.loadType = AudioClipLoadType.Streaming;
            // PCM avoids another lossy encoding of the original MP3s and the decoded WAVs.
            // Unity may convert source 24-bit integer samples internally; PCM is not bit-exact
            // source-format retention. Streaming decoded PCM increases player build size.
            sample.compressionFormat = AudioCompressionFormat.PCM;
            sample.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            sample.preloadAudioData = false;
            audio.defaultSampleSettings = sample;
            audio.forceToMono = false;
            audio.loadInBackground = true;
        }

        private static string Sha256(string file)
        {
            using (var stream = File.OpenRead(file))
            using (var sha = SHA256.Create())
                return BitConverter
                    .ToString(sha.ComputeHash(stream))
                    .Replace("-", "")
                    .ToLowerInvariant();
        }

        // Invoke explicitly BEFORE building, e.g. -executeMethod Qub3.UnityClient.Editor.AudioImport.Validate.
        // The receipt is editor-only, under Builds (not inside Resources or the player).
        [MenuItem("QUB3/Validate original soundtrack imports")]
        public static void Validate()
        {
            const string catalogPath = Folder + "catalog.json";
            if (!File.Exists(catalogPath))
                throw new Exception("OriginalAudio catalog missing");
            var catalog = JObject.Parse(File.ReadAllText(catalogPath));
            var tracks = catalog["tracks"] as JArray;
            if (tracks == null || tracks.Count != Names.Length)
                throw new Exception("OriginalAudio catalog must contain five tracks");
            var aliases = catalog["aliases"] as JObject;
            if (
                aliases == null
                || (string)aliases["/qub3menumusic.wav"] != "/music/enigma.wav"
                || (string)aliases["/qub3spacemusic.wav"] != "/music/stalled.wav"
                || aliases.Count != 2
            )
                throw new Exception("OriginalAudio aliases changed");
            var receipt = new JObject
            {
                ["checkedUtc"] = DateTime.UtcNow.ToString("O"),
                ["unityVersion"] = Application.unityVersion,
                ["buildTarget"] = EditorUserBuildSettings.activeBuildTarget.ToString(),
                ["sourceSha256"] =
                    catalog["sourceSha256"] == null ? null : catalog["sourceSha256"].DeepClone(),
            };
            if (receipt["sourceSha256"] == null)
                throw new Exception("OriginalAudio source hashes missing");
            var verified = new JArray();
            for (int i = 0; i < Names.Length; i++)
            {
                string name = Names[i],
                    path = Folder + name;
                var entry = tracks[i] as JObject;
                if (
                    entry == null
                    || (string)entry["title"] != Titles[i]
                    || (string)entry["resourceName"] != Path.GetFileNameWithoutExtension(name)
                    || (string)entry["route"] != "/music/" + name
                    || (bool?)entry["docked"] != (i == 4)
                    || (long?)entry["bytes"] != Sizes[i]
                    || (string)entry["sha256"] != Hashes[i]
                )
                    throw new Exception("OriginalAudio catalog drift: " + name);
                if (
                    !File.Exists(path)
                    || new FileInfo(path).Length != Sizes[i]
                    || Sha256(path) != Hashes[i]
                )
                    throw new Exception("OriginalAudio source bytes missing or changed: " + name);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (importer == null || clip == null)
                    throw new Exception("OriginalAudio import missing: " + name);
                var sample = importer.defaultSampleSettings;
                if (
                    sample.loadType != AudioClipLoadType.Streaming
                    || clip.loadType != AudioClipLoadType.Streaming
                    || sample.compressionFormat != AudioCompressionFormat.PCM
                    || sample.sampleRateSetting != AudioSampleRateSetting.PreserveSampleRate
                    || importer.forceToMono
                    || sample.preloadAudioData
                    || !importer.loadInBackground
                )
                    throw new Exception("OriginalAudio import settings changed: " + name);
                if (
                    clip.channels != 2
                    || clip.frequency != 44100
                    || clip.samples <= 0
                    || clip.length <= 0
                )
                    throw new Exception("OriginalAudio decoded clip metadata changed: " + name);
                verified.Add(
                    new JObject
                    {
                        ["title"] = Titles[i],
                        ["resourceName"] = (string)entry["resourceName"],
                        ["route"] = (string)entry["route"],
                        ["docked"] = i == 4,
                        ["sourceBytes"] = Sizes[i],
                        ["sourceSha256"] = Hashes[i],
                        ["durationSeconds"] = clip.length,
                        ["samplesPerChannel"] = clip.samples,
                        ["channels"] = clip.channels,
                        ["sampleRateHz"] = clip.frequency,
                        ["loadType"] = clip.loadType.ToString(),
                        ["compressionFormat"] = sample.compressionFormat.ToString(),
                    }
                );
            }
            string currentMetadata = OriginalAudioResourceValidation.Validate(Folder, catalog, Names);
            if (currentMetadata != null)
                receipt["currentCatalogSha256"] = currentMetadata;
            receipt["tracks"] = verified;
            Directory.CreateDirectory("Builds");
            string outPath = Path.GetFullPath("Builds/OriginalAudio-import-receipt.json");
            File.WriteAllText(
                outPath,
                receipt.ToString(Newtonsoft.Json.Formatting.Indented) + "\n"
            );
            Debug.Log("Validated five original streaming AudioClips; import receipt: " + outPath);
        }
    }
#endif

    // Pure C# packaging guard shared by the Editor build gate and offline tests.
    // No Unity importer stand-ins: existing media/import checks above stay intact.
    internal static class OriginalAudioResourceValidation
    {
        internal const string CurrentCatalogName = "catalog-current-v325.json";
        internal const string CurrentCatalogSha256 =
            "30f08888cde55379f145de4932b24c6d9b3b97c350015b552fdc2a5d81c14ec8";

        internal static string Validate(string folder, JObject historical, string[] mediaNames)
        {
            if (historical == null || !File.Exists(Path.Combine(folder, "catalog.json")))
                throw new Exception("OriginalAudio catalog missing");
            string currentPath = Path.Combine(folder, CurrentCatalogName);
            string currentHash = null;
            if (File.Exists(currentPath))
            {
                using (var stream = File.OpenRead(currentPath))
                using (var sha = SHA256.Create())
                    currentHash = BitConverter.ToString(sha.ComputeHash(stream))
                        .Replace("-", "").ToLowerInvariant();
                if (currentHash != CurrentCatalogSha256)
                    throw new Exception("OriginalAudio current metadata receipt changed");
                var current = JObject.Parse(File.ReadAllText(currentPath));
                if (!(current["tracks"] is JArray) || !(current["aliases"] is JObject)
                    || !JToken.DeepEquals(current["tracks"], historical["tracks"])
                    || !JToken.DeepEquals(current["aliases"], historical["aliases"]))
                    throw new Exception("OriginalAudio current tracks/aliases differ from historical catalog");
            }
            bool Known(string name) => name == "catalog.json" || name == CurrentCatalogName
                || Array.IndexOf(mediaNames, name) >= 0;
            foreach (string entry in Directory.GetFileSystemEntries(folder))
            {
                string name = Path.GetFileName(entry);
                // Only exact resource names and their own Unity sidecars; no JSON,
                // metadata-extension or nested-resource wildcard is admitted.
                if (File.Exists(entry) && (Known(name)
                    || name.EndsWith(".meta", StringComparison.Ordinal)
                        && Known(name.Substring(0, name.Length - ".meta".Length))))
                    continue;
                throw new Exception("Unexpected OriginalAudio resource: " + name);
            }
            return currentHash;
        }
    }

}
