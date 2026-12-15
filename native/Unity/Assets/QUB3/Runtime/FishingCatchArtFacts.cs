using System;
using Newtonsoft.Json.Linq;
using Qub3.Native.FishingPolicy;

namespace Qub3.UnityClient
{
    // Browser S.FISH's f/x fields live in the existing source-exported station
    // catalog; voxel geometry and its art identity live in OriginalCreatures.
    // Never pair text/mesh from different species or display guessed lore.
    public sealed class FishingCatchArtFacts
    {
        public readonly string Id, Name, Rarity, Sector, SectorName, Flavor, Description, TitleColor;
        public readonly int Level, Price;
        FishingCatchArtFacts(string id, FishingCatalog.Fish fish, string flavor, string description, int price)
        {
            Id = id; Name = fish.Name; Rarity = fish.Rarity; Sector = fish.Sector;
            SectorName = fish.Sector == "haven" ? "Haven"
                : fish.Sector == "drift" ? "The Drift" : "Black Rim";
            Flavor = flavor; Description = description; Level = fish.Level; Price = price;
            TitleColor = fish.Rarity == "junk" ? "#93a1ad"
                : fish.Rarity == "common" ? "#d9e4ea"
                : fish.Rarity == "uncommon" ? "#69ed9b"
                : fish.Rarity == "rare" ? "#5fb8ff" : "#ffb84d";
        }
        static bool Same(JObject obj, string field, string expected) => obj[field]?.Type == JTokenType.String
            && (string)obj[field] == expected;
        static bool Count(JToken token, long maximum, out long count)
        {
            count = 0;
            if (token?.Type != JTokenType.Integer) return false;
            try { count = token.Value<long>(); }
            catch (Exception e) when (e is OverflowException || e is ArgumentException || e is InvalidCastException) { return false; }
            return count >= 0 && count <= maximum;
        }
        public static bool TryRead(JObject receipt, JObject service, JObject art, out FishingCatchArtFacts facts)
        {
            facts = null;
            if (receipt?["id"]?.Type != JTokenType.String) return false;
            string id = (string)receipt["id"];
            if (!FishingCatalog.FishById.TryGetValue(id, out var fish)
                || !(service?["FISH"] is JObject species)
                || !(art?["models"] is JObject models)
                || !(species[id] is JObject source)
                || !(models[id] is JObject model)
                || !Same(source, "n", fish.Name) || !Same(source, "s", fish.Sector)
                || !Same(source, "r", fish.Rarity) || !Count(source["l"], int.MaxValue, out long level)
                || level != fish.Level || !Same(model, "name", fish.Name)
                || !Same(model, "sector", fish.Sector) || !Same(model, "rarity", fish.Rarity)
                || source["z"]?.Type != JTokenType.String || !Same(model, "size", (string)source["z"])
                || !Same(model, "asset", id + ".bytes")
                || source["f"]?.Type != JTokenType.String || source["x"]?.Type != JTokenType.String
                || string.IsNullOrEmpty((string)source["f"]) || string.IsNullOrEmpty((string)source["x"]))
                return false;
            int price = 0;
            if (fish.Rarity != "junk")
            {
                if (!(service["fishPrices"] is JObject prices)
                    || !Count(prices[id], int.MaxValue, out long priceValue)) return false;
                price = (int)priceValue;
            }
            facts = new FishingCatchArtFacts(id, fish, (string)source["f"], (string)source["x"], price);
            return true;
        }
        public string Subtitle => char.ToUpperInvariant(Rarity[0]) + Rarity.Substring(1) + " · " + SectorName
            + " · Fishing " + Level + (Rarity == "junk" ? "" : " · sells for " + Price + " cr");
    }
}
