using System;
using System.IO;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.UnityClient;

// Only the Resources API and fixed mesh budgets are stubbed. The complete actual
// runtime catalog/cloud validation source is linked, never translated into a test oracle.
namespace UnityEngine {
    public sealed class TextAsset {
        public string text;
        public static implicit operator bool(TextAsset asset) => asset != null;
    }
    public static class Resources {
        public static readonly Dictionary<string, string> Files = new Dictionary<string, string>();
        public static readonly List<string> Requested = new List<string>();
        public static T Load<T>(string path) where T : class {
            Requested.Add(path);
            return Files.TryGetValue(path, out string text) ? new TextAsset { text = text } as T : null;
        }
    }
}
namespace Qub3.UnityClient {
    public static class SectorGateVisual { public const int MaxGates = 9; }
    public static class SectorClouds { public const int MaxClouds = 16; }
}
static class Program {
    static int checks;
    static void Require(bool pass, string label) {
        checks++; if (!pass) throw new Exception(label);
    }
    static void Reject(Action action, string label) {
        bool rejected = false;
        try { action(); } catch (InvalidDataException) { rejected = true; } catch (ArgumentException) { rejected = true; }
        Require(rejected, "accepted " + label);
    }
    static JArray Wire(JArray groups) {
        var wire = new JArray();
        foreach (var cloud in groups) wire.Add(new JObject {
            ["id"] = cloud["id"].DeepClone(), ["p"] = cloud["center"].DeepClone(),
            ["r"] = cloud["radius"].DeepClone(), ["kind"] = "gas",
        });
        return wire;
    }
    static int Main(string[] args) {
        string root = Path.GetFullPath(args[0]);
        string dir = Path.Combine(root, "native/Unity/Assets/Resources/CurrentSectorsV325");
        foreach (string file in new[] { "catalog", "clouds", "gate" })
            UnityEngine.Resources.Files["CurrentSectorsV325/" + file] = File.ReadAllText(Path.Combine(dir, file + ".json"));
        var catalog = CurrentSectorResources.LoadCatalog();
        Require(CurrentSectorResources.Names.Count == 12, "all current identities");
        foreach (string sector in CurrentSectorResources.Names) {
            var look = CurrentSectorResources.Sector(catalog, sector);
            bool pvp = (bool)look["pvp"];
            Require(CurrentSectorResources.GateVariant(catalog, sector) == (pvp ? "red" : "normal"), sector + " variant");
            Require(pvp == (sector == "crucible"), sector + " accepted source PvP");
            Require(File.Exists(Path.Combine(dir, (string)look["panoramaFile"])), sector + " panorama");
            var groups = CurrentSectorResources.LoadClouds(catalog, sector);
            Require(groups.Count == (sector == "hub" || sector == "gravlab" || sector == "greenhouse" ? 0 : 16), sector + " current count");
            var wire = Wire(groups);
            CurrentSectorResources.ValidateClouds(catalog, sector, wire, groups);
            Reject(() => CurrentSectorResources.ValidateClouds(catalog, sector, null, groups), sector + " missing wire");
            var doc = JObject.Parse(UnityEngine.Resources.Files[CurrentSectorResources.Root + "clouds"]);
            doc.Remove(sector);
            Reject(() => CurrentSectorResources.Clouds(catalog, doc, sector), sector + " missing clouds");
            if (groups.Count != 0) {
                Reject(() => CurrentSectorResources.ValidateClouds(catalog, sector, new JArray(), groups), sector + " silently empty wire clouds");
                var modified = (JArray)wire.DeepClone(); modified.RemoveAt(0);
                Reject(() => CurrentSectorResources.ValidateClouds(catalog, sector, modified, groups), sector + " empty/missing wire cloud");
                modified = (JArray)wire.DeepClone(); modified[0]["p"][0] = (double)modified[0]["p"][0] + .1;
                Reject(() => CurrentSectorResources.ValidateClouds(catalog, sector, modified, groups), sector + " relocated cloud");
                modified[0]["p"][0] = double.NaN;
                Reject(() => CurrentSectorResources.ValidateClouds(catalog, sector, modified, groups), sector + " nonfinite cloud");
            }
        }
        Require(CurrentSectorResources.GateVariant(catalog, "rim") == "normal", "Rim must be cyan");
        Require(CurrentSectorResources.GateVariant(catalog, "crucible") == "red", "Crucible must be red");
        foreach (string invalid in new[] { null, "", "Hub", "unknown", "../catalog", "a/b", "a\\b" })
            Reject(() => CurrentSectorResources.Sector(catalog, invalid), "unknown identity " + invalid);
        foreach (string invalid in new[] { null, "", "../catalog", "a/b", "a\\b", "." })
            Reject(() => CurrentSectorResources.Path(invalid), "unsafe resource path " + invalid);
        foreach (Action<JObject> mutate in new Action<JObject>[] {
            c => c["format"] = "QUB3-original-sectors-1", c => ((JObject)c["sectors"]).Remove("quarry"),
            c => c["sectors"]["gravlab"]["cloudCount"] = -1, c => c["sectors"]["rim"]["pvp"] = "false",
            c => c["sectors"]["hub"]["gates"][6]["red"] = true,
            c => c["sectors"]["haven"]["panoramaResource"] = "../old",
        }) {
            var modified = (JObject)catalog.DeepClone(); mutate(modified);
            Reject(() => CurrentSectorResources.ValidateCatalog(modified), "modified catalog");
        }
        foreach (string missing in new[] { "catalog", "clouds", "gate" }) {
            string path = CurrentSectorResources.Root + missing, saved = UnityEngine.Resources.Files[path];
            UnityEngine.Resources.Files.Remove(path);
            Reject(() => CurrentSectorResources.LoadJson(missing), "missing current asset " + missing);
            UnityEngine.Resources.Files[path] = saved;
        }
        Require(UnityEngine.Resources.Requested.TrueForAll(p => p.StartsWith("CurrentSectorsV325/", StringComparison.Ordinal)),
            "no historical resource fallback");
        Console.WriteLine("PASS " + checks + " actual current catalog/cloud consumer checks; 12 sectors, source PvP and fail-closed assets (no Unity/player)");
        return 0;
    }
}
