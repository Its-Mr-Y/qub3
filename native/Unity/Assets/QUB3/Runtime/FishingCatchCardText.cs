using System;
using Newtonsoft.Json.Linq;
using Qub3.Native.FishingPolicy;

namespace Qub3.UnityClient
{
    // Render only accepted fcatch facts. Node owns loot, level, log, bait and cargo;
    // this card never treats a catch as a refreshed station profile.
    public static class FishingCatchCardText
    {
        public static bool RetiredByTrail(JObject card, int? retiredCatchTag)
        {
            return retiredCatchTag.HasValue && card?["tag"]?.Type == JTokenType.Integer
                && (int)card["tag"] == retiredCatchTag.Value;
        }

        public static string FromReceipt(JObject card, FishingCatalog.Fish fish)
        {
            string outcome = (bool)card["kept"] ? " · in your hold"
                : (bool)card["junk"] ? " · not worth keeping"
                : card["tag"] != null && card["tag"].Type != JTokenType.Null ? " · hold full, ready to tag"
                : " · hold full, you let it go";
            int level = (int)card["lvl"];
            return fish.Name + ((bool)card["first"] ? " · New" : "")
                + "\n" + char.ToUpperInvariant(fish.Rarity[0]) + fish.Rarity.Substring(1) + " · +" + card["xp"] + " Fishing XP"
                + outcome + (level > 0 ? " · Fishing level " + level + "!" : "");
        }
    }
}
