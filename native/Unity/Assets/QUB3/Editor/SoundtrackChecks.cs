using System;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    /// <summary>Actual imported media preflight, then opt-in Play Mode AudioSource smoke.</summary>
    public static class SoundtrackChecks
    {
        static readonly string[] Names = { "enigma", "stalled", "fling", "adrift", "docked" };
        static readonly string[] Extensions = { ".wav", ".wav", ".mp3", ".mp3", ".mp3" };
        static readonly long[] Bytes = { 36530390, 29587406, 2732243, 2554819, 2664533 };

        // Independent reviewed source-byte hashes, not generated from the imported assets under test.
        static readonly string[] Digests =
        {
            "7656270e0d6fd63fea3cf07f87561501c804add97d7675236045e03e4b2f67d0",
            "18a178ef437e6e1c46891e4268fb6774bdbef54cfe9bcb9172a2923c6ceebe02",
            "37d0c8778069d0ae284ac8093376b619aa76a6b477875067fdf85552d050c911",
            "7121164b7acc0ed30733bfaf96dbb7a61b20804376060777f91fb02349287a42",
            "1abfca2db07135b77d13e7cd163f39262bc29ba154af100e01c924fcbf0a27f4",
        };

        static string ReportDirectory
        {
            get
            {
                string path = Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR");
                return string.IsNullOrEmpty(path)
                    ? Path.Combine(Application.persistentDataPath, "native-audio-smoke")
                    : path;
            }
        }

        /// <summary>
        /// Run from a standalone graphical Unity Editor WITHOUT -quit, with --native-audio-smoke.
        /// This method verifies exact real imported files/settings and enters Play Mode; the
        /// NativeSoundtrackSmoke component finishes the playback checks and exits 0/1.
        /// Editor batch -quit/-nographics cannot prove playback or decoded output.
        /// </summary>
        public static void Run()
        {
            string dir = ReportDirectory;
            Directory.CreateDirectory(dir);
            var receipt = new JObject
            {
                ["unity"] = Application.unityVersion,
                ["phase"] = "import-preflight",
                ["passed"] = false,
                ["importedClips"] = new JArray(),
                ["playbackPassed"] = JValue.CreateNull(),
            };
            try
            {
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "--native-audio-smoke") < 0)
                    throw new InvalidOperationException(
                        "Explicit --native-audio-smoke required for live audio check"
                    );
                if (EditorApplication.isPlaying)
                    throw new InvalidOperationException(
                        "Start soundtrack preflight outside Play Mode"
                    );
                var clips = (JArray)receipt["importedClips"];
                for (int i = 0; i < Names.Length; i++)
                {
                    string path = "Assets/Resources/OriginalAudio/" + Names[i] + Extensions[i];
                    string disk = Path.GetFullPath(path);
                    if (!File.Exists(disk))
                        throw new Exception("Missing original media: " + path);
                    if (new FileInfo(disk).Length != Bytes[i])
                        throw new Exception("Original media byte length differs: " + path);
                    string hash;
                    using (var file = File.OpenRead(disk))
                    using (var sha = SHA256.Create())
                        hash = BitConverter
                            .ToString(sha.ComputeHash(file))
                            .Replace("-", "")
                            .ToLowerInvariant();
                    if (!string.Equals(hash, Digests[i], StringComparison.Ordinal))
                        throw new Exception("Original media SHA-256 differs: " + path);
                    var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                    if (importer == null)
                        throw new Exception("No AudioImporter for " + path);
                    var settings = importer.defaultSampleSettings;
                    if (
                        settings.loadType != AudioClipLoadType.Streaming
                        || settings.preloadAudioData
                        || !importer.loadInBackground
                    )
                        throw new Exception(
                            "Media must import as streaming, without preload, in background: "
                                + path
                        );
                    AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    if (
                        clip == null
                        || clip.loadType != AudioClipLoadType.Streaming
                        || clip.samples <= 0
                        || clip.channels < 1
                        || clip.frequency <= 0
                        || clip.length <= 1
                    )
                        throw new Exception(
                            "AudioClip import/decode metadata unavailable: " + path
                        );
                    clips.Add(
                        new JObject
                        {
                            ["resourceName"] = Names[i],
                            ["path"] = path,
                            ["bytes"] = Bytes[i],
                            ["sha256"] = hash,
                            ["loadType"] = clip.loadType.ToString(),
                            ["preloadAudioData"] = settings.preloadAudioData,
                            ["loadInBackground"] = importer.loadInBackground,
                            ["frequencyHz"] = clip.frequency,
                            ["channels"] = clip.channels,
                            ["samplesPerChannel"] = clip.samples,
                            ["durationSeconds"] = clip.length,
                        }
                    );
                }
                receipt["phase"] = "awaiting-live-playback";
                receipt["importPreflightPassed"] = true;
                receipt["passed"] = true; // Import preflight only; final playback result is in native-audio-smoke.json.
                File.WriteAllText(
                    Path.Combine(dir, "native-audio-import-check.json"),
                    receipt.ToString()
                );
                Debug.Log(
                    "QUB3 soundtrack: five original streaming clips byte-verified; entering Play Mode for real audio test"
                );
                // Smoke starts only on explicit CLI flag; native app auto boots but no sign-in/server is needed.
                EditorApplication.EnterPlaymode();
            }
            catch (Exception e)
            {
                receipt["phase"] = "import-preflight-failed";
                receipt["error"] = e.ToString();
                File.WriteAllText(
                    Path.Combine(dir, "native-audio-import-check.json"),
                    receipt.ToString()
                );
                Debug.LogError("QUB3 soundtrack imported audio FAIL: " + e);
                // Fail the executable Editor check rather than leaving an ambiguous zero exit.
                EditorApplication.Exit(1);
                throw;
            }
        }
    }
}
