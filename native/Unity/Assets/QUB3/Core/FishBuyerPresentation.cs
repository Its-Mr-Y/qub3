using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Read-only projection of accepted Station.Profile and reviewed service catalog.
    // No local sale, credit grant, collection-log edit or request retry occurs here.
    public sealed class FishBuyerPresentation
    {
        public const string Empty = "No fish in your vault. Fit a Fishing Rig from the Craft tab, tow your hook through gas clouds in tool mode, then unload your catch here.";
        public const string Intro = "Unload into the station first. Sold fish stay recorded in your collection.";
        public const string Share = "Buyer pays 40% of reference value";
        public sealed class Row
        {
            public readonly string Key, Name, Rarity, Color;
            public readonly long Count, UnitPrice;
            public readonly decimal Value;
            internal Row(string key, string name, string rarity, string color, long count, long unitPrice)
            { Key = key; Name = name; Rarity = rarity; Color = color; Count = count; UnitPrice = unitPrice; Value = (decimal)count * unitPrice; }
            public string OneLabel => "Sell 1";
            public string AllLabel => "All (" + Value.ToString(CultureInfo.InvariantCulture) + " cr)";
        }
        public ReadOnlyCollection<Row> Rows { get; }
        public long Credits { get; }
        public decimal Total { get; }
        public string TotalText => Total.ToString(CultureInfo.InvariantCulture) + " cr";
        public int Revision { get; }
        public object SessionIdentity { get; }
        public int Generation { get; }
        FishBuyerPresentation(List<Row> rows, long credits, decimal total,
            int revision, object identity, int generation)
        {
            Rows = rows.AsReadOnly(); Credits = credits; Total = total;
            Revision = revision; SessionIdentity = identity; Generation = generation;
        }
        static long Count(JToken value)
        {
            if (value?.Type != JTokenType.Integer) throw new FormatException("Invalid accepted fish count.");
            long n = (long)value;
            if (n < 0 || n > 9007199254740991L) throw new FormatException("Invalid accepted fish count.");
            return n;
        }
        static string Text(JToken value)
        {
            if (value?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)value)
                || ((string)value).Length > 128) throw new FormatException("Invalid fish catalog text.");
            return (string)value;
        }
        static string Color(string rarity)
        {
            switch (rarity)
            {
                case "common": return "#d9e4ea";
                case "uncommon": return "#69ed9b";
                case "rare": return "#5fb8ff";
                case "legendary": return "#ffb84d";
                default: throw new FormatException("Junk or unknown fish rarity cannot be sold.");
            }
        }
        public static FishBuyerPresentation FromAccepted(JObject catalog, JObject profile,
            int revision, object sessionIdentity, int generation)
        {
            if (catalog == null || !(catalog["FISH_KEYS"] is JArray keys) || keys.Count > 36
                || !(catalog["FISH"] is JObject species) || !(catalog["fishPrices"] is JObject prices)
                || !(profile?["vault"] is JObject vault) || revision < 0 || sessionIdentity == null || generation < 0)
                throw new FormatException("Accepted fish buyer facts are unavailable.");
            long credits = Count(profile["credits"]);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var rows = new List<Row>(); decimal total = 0;
            foreach (var token in keys)
            {
                string key = Text(token);
                if (!seen.Add(key) || !(species[key] is JObject fish)) throw new FormatException("Invalid fish catalog key.");
                string rarity = Text(fish["r"]), color = Color(rarity);
                string name = Text(fish["n"]);
                long reference = Count(fish["v"]), unit = Count(prices[key]);
                long expected = (long)Math.Max(1m, Math.Floor(reference * .4m));
                if (unit != expected) throw new FormatException("Fish buyer price disagrees with catalog value.");
                long count = vault[key] == null ? 0 : Count(vault[key]);
                if (count == 0) continue; // ignore zero, junk and unknown inventory keys.
                var row = new Row(key, name, rarity, color, count, unit);
                rows.Add(row); total += row.Value;
            }
            return new FishBuyerPresentation(rows, credits, total, revision, sessionIdentity, generation);
        }
        public bool CanRequest(int currentRevision, object currentSession, int currentGeneration,
            bool docked, bool connected, bool pending, bool unknownResult, bool issued)
            => Rows.Count > 0 && docked && connected && !pending && !unknownResult && !issued
                && ReferenceEquals(SessionIdentity, currentSession) && Generation == currentGeneration
                && Revision == currentRevision;
        // Exactly the original sell wire shape: one/all per species carry n, global 'all' has NO n.
        // A per-species All n>10000 is capped by Node. Never auto-repeat a residual sale.
        public JObject Request(string key, bool allOfSpecies)
        {
            if (key == "all") return Rows.Count > 0 ? new JObject { ["t"]="sell", ["k"]="all" } : null;
            foreach (var row in Rows)
                if (row.Key == key)
                    return new JObject { ["t"]="sell", ["k"]=key, ["n"]=allOfSpecies ? row.Count : 1 };
            return null;
        }
    }
}
