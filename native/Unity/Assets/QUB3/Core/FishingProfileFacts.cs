using System;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Read-only conversion AFTER Station has accepted/cloned the profile. Station's
    // cargo/trade validation intentionally does not certify unrelated skills/bait.
    public sealed class FishingProfileFacts
    {
        public double? FishingXp { get; private set; }
        public bool BaitKnown { get; private set; }
        public string BaitItem { get; private set; }
        public int? BaitCount { get; private set; }

        static bool TryFiniteNumber(JToken token, out double value)
        {
            value = 0;
            try { value = (double)token; }
            catch (Exception e) when (e is OverflowException || e is InvalidCastException || e is ArgumentException)
            { return false; }
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        public static FishingProfileFacts Read(JObject profile)
        {
            var facts = new FishingProfileFacts();
            if (profile == null) return facts;
            if (profile["skills"] is JObject skills)
            {
                JToken xp = skills["fishing"];
                // Original fishXP uses Math.round and adds to existing saved XP.
                // Do not infer integer-only historical XP: accept finite, nonnegative
                // JSON numeric values within JS's exact safe-integer magnitude.
                if (xp != null && (xp.Type == JTokenType.Integer || xp.Type == JTokenType.Float)
                    && TryFiniteNumber(xp, out double value)
                    && value >= 0 && value <= 9007199254740991d)
                    facts.FishingXp = value;
            }
            JToken bait = profile["bait"];
            if (bait == null) return facts; // absent is unknown, not empty
            if (bait.Type == JTokenType.Null)
            {
                facts.BaitKnown = true; // source's explicit no-loaded-bait sentinel
                return facts;
            }
            if (!(bait is JObject loaded) || loaded["item"]?.Type != JTokenType.String
                || loaded["n"]?.Type != JTokenType.Integer)
                return facts;
            string id = (string)loaded["item"];
            // Source workshop load requires 1..BAIT_CAP(50); catches set zero to null.
            if (!TryFiniteNumber(loaded["n"], out double count)
                || id == null || !FishingPolicy.FishingCatalog.BaitNames.ContainsKey(id)
                || count < 1 || count > 50 || Math.Floor(count) != count) return facts;
            facts.BaitKnown = true; facts.BaitItem = id; facts.BaitCount = (int)count;
            return facts;
        }
    }
}
