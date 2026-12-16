using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.UnityClient.Editor;

static class Program
{
    static int checks;
    static readonly string[] Names = { "enigma.wav", "stalled.wav", "fling.mp3", "adrift.mp3", "docked.mp3" };
    static void Check(bool ok, string why)
    {
        if (!ok) throw new Exception(why);
        checks++;
    }
    static int Main(string[] args)
    {
        string repo = args.Length == 1 ? args[0] : Directory.GetCurrentDirectory();
        string source = Path.Combine(repo, "native/Unity/Assets/Resources/OriginalAudio");
        byte[] historicalBytes = File.ReadAllBytes(Path.Combine(source, "catalog.json"));
        byte[] currentBytes = File.ReadAllBytes(Path.Combine(source, OriginalAudioResourceValidation.CurrentCatalogName));
        var historical = JObject.Parse(System.Text.Encoding.UTF8.GetString(historicalBytes));
        string dir = Path.Combine(Path.GetTempPath(), "qub3-audio-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string catalog = Path.Combine(dir, "catalog.json");
        string current = Path.Combine(dir, OriginalAudioResourceValidation.CurrentCatalogName);
        void Reset()
        {
            foreach (string entry in Directory.GetFileSystemEntries(dir))
                if (Directory.Exists(entry)) Directory.Delete(entry, true); else File.Delete(entry);
            File.WriteAllBytes(catalog, historicalBytes);
            File.WriteAllText(catalog + ".meta", "synthetic-sidecar");
            foreach (string name in Names)
            {
                // The helper checks metadata/packaging only. Actual media hashes,
                // sizes and Unity importer settings remain in AudioImport.Validate.
                File.WriteAllBytes(Path.Combine(dir, name), Array.Empty<byte>());
                File.WriteAllText(Path.Combine(dir, name + ".meta"), "synthetic-sidecar");
            }
        }
        void Reject(Action mutation, string why, JObject prior = null)
        {
            Reset(); File.WriteAllBytes(current, currentBytes); mutation();
            bool rejected = false;
            try { OriginalAudioResourceValidation.Validate(dir, prior ?? historical, Names); }
            catch (Exception) { rejected = true; }
            Check(rejected, "accepted " + why);
        }
        try
        {
            Reset();
            Check(OriginalAudioResourceValidation.Validate(dir, historical, Names) == null,
                "historical-only packaging remains admitted");
            File.WriteAllBytes(current, currentBytes);
            File.WriteAllText(current + ".meta", "synthetic-sidecar");
            Check(OriginalAudioResourceValidation.Validate(dir, historical, Names)
                == OriginalAudioResourceValidation.CurrentCatalogSha256,
                "exact reviewed current metadata is admitted");
            Check(File.ReadAllBytes(catalog).AsSpan().SequenceEqual(historicalBytes)
                && File.ReadAllBytes(current).AsSpan().SequenceEqual(currentBytes), "validation never writes catalogs");
            Reject(() => File.WriteAllText(current, "{broken"), "malformed current JSON");
            Reject(() => File.AppendAllText(current, "\n"), "unreviewed current bytes");
            foreach (string name in new[] { "unexpected.json", "catalog-current-v325.json.bak", "unexpected.mp3",
                "catalog-current-v326.json", "unexpected.json.meta", "ENIGMA.wav", "nested" })
            {
                string unexpected = name;
                Reject(() => { if (unexpected == "nested") Directory.CreateDirectory(Path.Combine(dir, unexpected));
                    else File.WriteAllText(Path.Combine(dir, unexpected), "synthetic"); }, unexpected);
            }
            foreach (string key in new[] { "title", "resourceName", "route", "docked", "bytes", "sha256" })
                for (int i = 0; i < Names.Length; i++)
                {
                    var changed = JObject.Parse(System.Text.Encoding.UTF8.GetString(currentBytes));
                    changed["tracks"][i][key] = "tampered";
                    Reject(() => File.WriteAllText(current, changed.ToString()), "current track " + i + " " + key);
                    var changedHistorical = (JObject)historical.DeepClone();
                    changedHistorical["tracks"][i][key] = "tampered";
                    Reject(() => {}, "cross-catalog track " + i + " " + key, changedHistorical);
                }
            var alias = JObject.Parse(System.Text.Encoding.UTF8.GetString(currentBytes));
            alias["aliases"]["/qub3menumusic.wav"] = "/music/docked.mp3";
            Reject(() => File.WriteAllText(current, alias.ToString()), "tampered current alias");
            var changedAliases = (JObject)historical.DeepClone(); changedAliases["aliases"] = new JObject();
            Reject(() => {}, "cross-catalog aliases", changedAliases);
            var sourceHash = JObject.Parse(System.Text.Encoding.UTF8.GetString(currentBytes));
            sourceHash["sourceSha256"]["public/_partB.js"] = new string('0', 64);
            Reject(() => File.WriteAllText(current, sourceHash.ToString()), "unreviewed current source receipt");
            Reject(() => File.Delete(catalog), "missing historical catalog");
            Check(File.ReadAllBytes(Path.Combine(source, "catalog.json")).AsSpan().SequenceEqual(historicalBytes)
                && File.ReadAllBytes(Path.Combine(source, OriginalAudioResourceValidation.CurrentCatalogName)).AsSpan().SequenceEqual(currentBytes),
                "candidate catalogs remain byte-for-byte unchanged");
            Console.WriteLine("PASS " + checks + " actual AudioImport packaging-helper checks; no Unity stubs, media playback or importer emulation");
            return 0;
        }
        finally { Directory.Delete(dir, true); }
    }
}
