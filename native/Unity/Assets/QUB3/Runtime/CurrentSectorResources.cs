using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Presentation receipts only. Never supplies world authority, collision or gas gameplay.
    // Historical OriginalSectors stays immutable; no legacy fallback may hide a missing current asset.
    public static class CurrentSectorResources
    {
        public const string Root = "CurrentSectorsV325/";
        public const string Format = "QUB3-current-sectors-v325";
        public static readonly IReadOnlyList<string> Names = Array.AsReadOnly(new[] {
            "hub", "greenhouse", "gravlab", "haven", "quarry", "abyss", "drift", "foundry", "reach", "rim", "crucible", "strike"
        });
        static bool Known(string sector)
        {
            foreach (string name in Names) if (name == sector) return true;
            return false;
        }
        public static string Path(string resource)
        {
            if (string.IsNullOrEmpty(resource) || resource.IndexOf('/') >= 0 || resource.IndexOf('\\') >= 0
                || resource.IndexOf('.') >= 0)
                throw new InvalidDataException("Invalid current sector resource name");
            return Root + resource;
        }
        public static JObject LoadJson(string resource)
        {
            var asset = Resources.Load<TextAsset>(Path(resource));
            if (!asset) throw new InvalidDataException("Missing current sector resource: " + resource);
            return JObject.Parse(asset.text);
        }
        public static JObject LoadCatalog()
        {
            var catalog = LoadJson("catalog");
            ValidateCatalog(catalog);
            return catalog;
        }
        public static void ValidateCatalog(JObject catalog)
        {
            if (catalog == null || (string)catalog["format"] != Format
                || (string)catalog["gateGeometry"] != "gate" || (string)catalog["clouds"] != "clouds"
                || !(catalog["sectors"] is JObject sectors) || sectors.Count != Names.Count)
                throw new InvalidDataException("Invalid current sector catalog/coverage");
            foreach (string name in Names)
            {
                var look = Sector(catalog, name);
                string resource = (string)look["panoramaResource"];
                Path(resource);
                if ((string)look["panoramaFile"] != resource + ".jpg")
                    throw new InvalidDataException("Invalid current sector panorama: " + name);
                if (!(look["gates"] is JArray gates) || gates.Count > SectorGateVisual.MaxGates)
                    throw new InvalidDataException("Invalid current sector gate list: " + name);
                foreach (var gate in gates)
                {
                    if (!(gate is JObject)) throw new InvalidDataException("Invalid current gate record");
                    string to = gate?["to"]?.Type == JTokenType.String ? (string)gate["to"] : null;
                    if (gate?["red"]?.Type != JTokenType.Boolean
                        || (bool)gate["red"] != (GateVariant(catalog, to) == "red"))
                        throw new InvalidDataException("Current gate destination PvP receipt mismatch");
                }
            }
        }
        public static JObject Sector(JObject catalog, string sector)
        {
            if (!Known(sector)) throw new ArgumentException("Unknown explicit current sector", nameof(sector));
            if (!(catalog?["sectors"]?[sector] is JObject look) || look["pvp"]?.Type != JTokenType.Boolean
                || look["cloudCount"]?.Type != JTokenType.Integer || (int)look["cloudCount"] < 0
                || (int)look["cloudCount"] > SectorClouds.MaxClouds)
                throw new InvalidDataException("Missing/malformed current sector: " + sector);
            return look;
        }
        public static string GateVariant(JObject catalog, string destination) =>
            (bool)Sector(catalog, destination)["pvp"] ? "red" : "normal";
        public static JArray Clouds(JObject catalog, JObject document, string sector)
        {
            int expected = (int)Sector(catalog, sector)["cloudCount"];
            if (!(document?[sector] is JArray groups) || groups.Count != expected)
                throw new InvalidDataException("Missing/mismatched current sector clouds: " + sector);
            return groups;
        }
        static double Number(JToken value)
        {
            if (value == null || (value.Type != JTokenType.Integer && value.Type != JTokenType.Float))
                throw new InvalidDataException("Invalid current cloud number");
            double n = (double)value;
            if (double.IsNaN(n) || double.IsInfinity(n) || Math.Abs(n) > 1e12)
                throw new InvalidDataException("Nonfinite/unbounded current cloud number");
            return n;
        }
        public static void ValidateClouds(JObject catalog, string sector, JArray actual, JArray source)
        {
            int count = (int)Sector(catalog, sector)["cloudCount"];
            if (actual == null || source == null || actual.Count != count || source.Count != count)
                throw new InvalidDataException("Authoritative clouds differ from current source sector");
            for (int i = 0; i < count; i++)
            {
                if (!(actual[i] is JObject wire) || !(source[i] is JObject art)
                    || wire["id"]?.Type != JTokenType.Integer || art["id"]?.Type != JTokenType.Integer
                    || (int)wire["id"] != (int)art["id"] || (string)wire["kind"] != "gas"
                    || !(wire["p"] is JArray p) || p.Count != 3
                    || !(art["center"] is JArray center) || center.Count != 3)
                    throw new InvalidDataException("Invalid current source/wire cloud record");
                double distance2 = 0;
                for (int axis = 0; axis < 3; axis++) {
                    double delta = Number(p[axis]) - Number(center[axis]);
                    distance2 += delta * delta;
                }
                if (distance2 > .001 * .001 || Math.Abs(Number(wire["r"]) - Number(art["radius"])) > .001)
                    throw new InvalidDataException("Server cloud layout/current source mismatch");
            }
        }
        public static JArray LoadClouds(JObject catalog, string sector) =>
            Clouds(catalog, LoadJson((string)catalog["clouds"]), sector);
    }
}
