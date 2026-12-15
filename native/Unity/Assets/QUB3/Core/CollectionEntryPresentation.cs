using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.UnityClient
{
    // Read-only fishLog projection from the server's flog and the original FISH/FISH_KEYS catalog.
    // Unknown fields never inherit a species name, rarity, flavor or source color.
    public sealed class CollectionEntryPresentation
    {
        public const string Instructions = "Craft Mk I at the Hub with 2 Ferrite plates (10 Ferrite ore). Equip it in Tool, fly to Haven and switch to tool mode. Cast in any direction, release fire and tow the hook through a gas cloud. Keep moving for bites, then press fire when you hear one. Hold to reel; release to ease strain. Return through the gate and unload to sell.";
        public const string PeachskipHint = "Peachskip · Fishing 6 · Look beneath Haven overhangs for puffs of peach-colored dust. Cast ahead of the sideways hop. Tag and release the catch to follow it to a sheltered pocket you can mark for miners.";

        public sealed class Entry
        {
            public string Id { get; private set; }
            public bool Discovered { get; private set; }
            public string Name { get; private set; }
            public int FishingLevel { get; private set; }
            public string Rarity { get; private set; }
            public long Caught { get; private set; }
            public string Flavor { get; private set; }
            internal Entry(string id, JObject species, long count)
            {
                Id = id;
                Discovered = count > 0;
                FishingLevel = (int?)species["l"] ?? 0;
                Caught = Discovered ? count : 0;
                Name = Discovered ? (string)species["n"] : "???";
                Rarity = Discovered ? (string)species["r"] : null;
                Flavor = Discovered ? (string)species["f"] : null;
            }
            // Browser fishLog title uses RARNAME, never the lowercase protocol rarity id.
            public string RarityName => !Discovered ? null :
                Rarity == "junk" ? "Junk" :
                Rarity == "common" ? "Common" :
                Rarity == "uncommon" ? "Uncommon" :
                Rarity == "rare" ? "Rare" :
                Rarity == "legendary" ? "Legendary" : null;
            public string Caption => Discovered ? Name + " · " + Caught + " logged · " + RarityName : "??? · Fishing " + FishingLevel;
            public string Details => Discovered
                ? Name + " · " + RarityName + " · caught " + Caught + "× · " + Flavor
                : "Unknown · Fishing " + FishingLevel;
        }

        public sealed class Sector
        {
            public string Id { get; private set; }
            public string Name { get; private set; }
            public IReadOnlyList<Entry> Entries { get; private set; }
            public int Discovered { get; private set; }
            internal Sector(string id, string name, List<Entry> entries)
            {
                Id = id;
                Name = name;
                Entries = entries.AsReadOnly();
                foreach (var entry in entries) if (entry.Discovered) Discovered++;
            }
            public string Heading => Name + " · " + Discovered + " of " + Entries.Count;
        }

        public IReadOnlyList<Sector> Sectors { get; private set; }
        public int Discovered { get; private set; }
        public int Total { get; private set; }
        public string Heading => "Fish log · " + Discovered + " of " + Total;

        // Catalog is the existing source-derived service-catalog. Never trust profile data for definitions.
        public CollectionEntryPresentation(JObject catalog, JObject profile)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            var keys = (JArray)catalog["FISH_KEYS"] ?? throw new ArgumentException("Missing FISH_KEYS", nameof(catalog));
            var definitions = (JObject)catalog["FISH"] ?? throw new ArgumentException("Missing FISH", nameof(catalog));
            var groups = new List<Sector>();
            var all = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sector in new[] { new[] { "haven", "Haven" }, new[] { "drift", "The Drift" }, new[] { "rim", "Black Rim" } })
            {
                var entries = new List<Entry>();
                foreach (var keyToken in keys)
                {
                    var id = (string)keyToken;
                    if (id == null || !all.Add(id)) throw new ArgumentException("Duplicate/invalid FISH_KEYS", nameof(catalog));
                    if (!(definitions[id] is JObject species)) throw new ArgumentException("Missing FISH definition " + id, nameof(catalog));
                    if ((string)species["s"] != sector[0]) continue;
                    var value = profile?["flog"]?[id];
                    // Fail closed for malformed/non-integer counts. Only the server-confirmed positive log reveals art.
                    long count = value?.Type == JTokenType.Integer && (long)value > 0 ? (long)value : 0;
                    entries.Add(new Entry(id, species, count));
                }
                var group = new Sector(sector[0], sector[1], entries);
                groups.Add(group);
                Discovered += group.Discovered;
                Total += entries.Count;
                all.Clear(); // The source iterates FISH_KEYS independently per sector.
            }
            if (Total != keys.Count) throw new ArgumentException("Collection contains an unrecognized sector", nameof(catalog));
            Sectors = groups.AsReadOnly();
        }

        public Entry Find(string id)
        {
            foreach (var group in Sectors)
                foreach (var entry in group.Entries)
                    if (entry.Id == id) return entry;
            return null;
        }
    }
}
