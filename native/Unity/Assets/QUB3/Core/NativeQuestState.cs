using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Immutable client state model for Daily/Weekly Quests, Nova Tokens, Rotating Shop,
    // Owned Consumables, and Active Timed Boons parsed from server quest snapshots.
    public sealed class NativeQuestState
    {
        public sealed class QuestEntry
        {
            public readonly string Id;
            public readonly string Cadence;
            public readonly string Kind;
            public readonly string Title;
            public readonly string Description;
            public readonly int Target;
            public readonly int Progress;
            public readonly bool Completed;
            public readonly bool Claimed;
            public readonly int RewardTokens;
            public readonly int RewardCredits;

            public QuestEntry(
                string id,
                string cadence,
                string kind,
                string title,
                string description,
                int target,
                int progress,
                bool completed,
                bool claimed,
                int rewardTokens,
                int rewardCredits)
            {
                Id = id ?? string.Empty;
                Cadence = cadence ?? string.Empty;
                Kind = kind ?? string.Empty;
                Title = title ?? string.Empty;
                Description = description ?? string.Empty;
                Target = target > 0 ? target : 1;
                Progress = progress < 0 ? 0 : (progress > Target ? Target : progress);
                Completed = completed || Progress >= Target;
                Claimed = claimed;
                RewardTokens = rewardTokens > 0 ? rewardTokens : 0;
                RewardCredits = rewardCredits > 0 ? rewardCredits : 0;
            }

            public float ProgressRatio => Target > 0 ? Math.Min(1f, (float)Progress / Target) : 1f;
            public bool CanClaim => Completed && !Claimed;
        }

        public sealed class ShopItem
        {
            public readonly string Id;
            public readonly string Category;
            public readonly string Slot;
            public readonly string Name;
            public readonly string Description;
            public readonly int Cost;
            public readonly int DurationSeconds;
            public readonly bool Limited;
            public readonly bool Owned;

            public ShopItem(
                string id,
                string category,
                string slot,
                string name,
                string description,
                int cost,
                int durationSeconds,
                bool limited,
                bool owned)
            {
                Id = id ?? string.Empty;
                Category = category ?? string.Empty;
                Slot = slot ?? string.Empty;
                Name = name ?? string.Empty;
                Description = description ?? string.Empty;
                Cost = cost > 0 ? cost : 0;
                DurationSeconds = durationSeconds > 0 ? durationSeconds : 0;
                Limited = limited;
                Owned = owned;
            }
        }

        public sealed class ActiveModifiers
        {
            public static readonly ActiveModifiers Neutral = new ActiveModifiers(1.0, 1.0, 1.0, 1.0, 1.0);

            public readonly double MiningYield;
            public readonly double FishRarity;
            public readonly double XpMult;
            public readonly double ShieldRegen;
            public readonly double BoostRecharge;

            public ActiveModifiers(
                double miningYield,
                double fishRarity,
                double xpMult,
                double shieldRegen,
                double boostRecharge)
            {
                MiningYield = SanitizeMult(miningYield);
                FishRarity = SanitizeMult(fishRarity);
                XpMult = SanitizeMult(xpMult);
                ShieldRegen = SanitizeMult(shieldRegen);
                BoostRecharge = SanitizeMult(boostRecharge);
            }

            static double SanitizeMult(double v) => double.IsNaN(v) || double.IsInfinity(v) || v <= 0 ? 1.0 : v;
        }

        public sealed class ActiveBoon
        {
            public readonly string Id;
            public readonly string Name;
            public readonly string Description;
            public readonly long ActivatedAtMs;
            public readonly long ExpiresAtMs;
            public readonly int RemainingSeconds;
            public readonly ActiveModifiers Modifiers;

            public ActiveBoon(
                string id,
                string name,
                string description,
                long activatedAtMs,
                long expiresAtMs,
                int remainingSeconds,
                ActiveModifiers modifiers)
            {
                Id = id ?? string.Empty;
                Name = name ?? string.Empty;
                Description = description ?? string.Empty;
                ActivatedAtMs = activatedAtMs;
                ExpiresAtMs = expiresAtMs;
                RemainingSeconds = remainingSeconds > 0 ? remainingSeconds : 0;
                Modifiers = modifiers ?? ActiveModifiers.Neutral;
            }

            public int GetRemainingSeconds(long nowMs)
            {
                if (ExpiresAtMs <= nowMs) return 0;
                long diffMs = ExpiresAtMs - nowMs;
                return (int)Math.Min(int.MaxValue, (diffMs + 999L) / 1000L);
            }

            public bool IsActiveAt(long nowMs) => ExpiresAtMs > nowMs;
        }

        public static readonly NativeQuestState Empty = new NativeQuestState(
            0,
            string.Empty,
            string.Empty,
            0,
            0,
            0,
            0,
            Array.AsReadOnly(Array.Empty<QuestEntry>()),
            Array.AsReadOnly(Array.Empty<QuestEntry>()),
            string.Empty,
            0,
            Array.AsReadOnly(Array.Empty<ShopItem>()),
            Array.AsReadOnly(Array.Empty<ShopItem>()),
            Array.AsReadOnly(Array.Empty<ShopItem>()),
            Array.AsReadOnly(Array.Empty<string>()),
            new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(StringComparer.Ordinal)),
            Array.AsReadOnly(Array.Empty<ActiveBoon>()),
            ActiveModifiers.Neutral);

        public long SnapshotTimeMs { get; }
        public string DailyKey { get; }
        public string WeeklyKey { get; }
        public long DailyResetAtMs { get; }
        public long WeeklyResetAtMs { get; }
        public int NovaTokens { get; }
        public int RareBaitCharges { get; }
        public IReadOnlyList<QuestEntry> DailyQuests { get; }
        public IReadOnlyList<QuestEntry> WeeklyQuests { get; }
        public string ShopWeeklyKey { get; }
        public long ShopResetsAtMs { get; }
        public IReadOnlyList<ShopItem> ShopCosmetics { get; }
        public IReadOnlyList<ShopItem> ShopBoons { get; }
        public IReadOnlyList<ShopItem> ShopConsumables { get; }
        public IReadOnlyList<string> OwnedCosmetics { get; }
        public IReadOnlyDictionary<string, int> OwnedConsumables { get; }
        public IReadOnlyList<ActiveBoon> ActiveBoons { get; }
        public ActiveModifiers Modifiers { get; }

        readonly HashSet<string> ownedCosmeticSet;

        NativeQuestState(
            long snapshotTimeMs,
            string dailyKey,
            string weeklyKey,
            long dailyResetAtMs,
            long weeklyResetAtMs,
            int novaTokens,
            int rareBaitCharges,
            ReadOnlyCollection<QuestEntry> dailyQuests,
            ReadOnlyCollection<QuestEntry> weeklyQuests,
            string shopWeeklyKey,
            long shopResetsAtMs,
            ReadOnlyCollection<ShopItem> shopCosmetics,
            ReadOnlyCollection<ShopItem> shopBoons,
            ReadOnlyCollection<ShopItem> shopConsumables,
            ReadOnlyCollection<string> ownedCosmetics,
            ReadOnlyDictionary<string, int> ownedConsumables,
            ReadOnlyCollection<ActiveBoon> activeBoons,
            ActiveModifiers modifiers)
        {
            SnapshotTimeMs = snapshotTimeMs;
            DailyKey = dailyKey ?? string.Empty;
            WeeklyKey = weeklyKey ?? string.Empty;
            DailyResetAtMs = dailyResetAtMs;
            WeeklyResetAtMs = weeklyResetAtMs;
            NovaTokens = novaTokens > 0 ? novaTokens : 0;
            RareBaitCharges = rareBaitCharges > 0 ? rareBaitCharges : 0;
            DailyQuests = dailyQuests;
            WeeklyQuests = weeklyQuests;
            ShopWeeklyKey = shopWeeklyKey ?? string.Empty;
            ShopResetsAtMs = shopResetsAtMs;
            ShopCosmetics = shopCosmetics;
            ShopBoons = shopBoons;
            ShopConsumables = shopConsumables;
            OwnedCosmetics = ownedCosmetics;
            OwnedConsumables = ownedConsumables;
            ActiveBoons = activeBoons;
            Modifiers = modifiers ?? ActiveModifiers.Neutral;
            ownedCosmeticSet = new HashSet<string>(ownedCosmetics, StringComparer.Ordinal);
        }

        public bool OwnsCosmetic(string cosmeticId) =>
            !string.IsNullOrEmpty(cosmeticId) && ownedCosmeticSet.Contains(cosmeticId);

        public int GetConsumableCount(string itemId) =>
            !string.IsNullOrEmpty(itemId) && OwnedConsumables.TryGetValue(itemId, out int count) ? count : 0;

        public int ClaimableQuestCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < DailyQuests.Count; i++) if (DailyQuests[i].CanClaim) count++;
                for (int i = 0; i < WeeklyQuests.Count; i++) if (WeeklyQuests[i].CanClaim) count++;
                return count;
            }
        }

        public static NativeQuestState Parse(string rawJson)
        {
            if (string.IsNullOrWhiteSpace(rawJson) || rawJson.Length > 1000000)
                throw new FormatException("Invalid quest state JSON size.");

            JObject obj;
            try
            {
                using (var sr = new StringReader(rawJson))
                using (var reader = new JsonTextReader(sr) { MaxDepth = 12 })
                {
                    obj = JObject.Load(reader);
                    if (reader.Read()) throw new FormatException("Trailing quest state JSON data.");
                }
            }
            catch (JsonException ex)
            {
                throw new FormatException("Invalid quest state JSON.", ex);
            }

            return FromJObject(obj);
        }

        public static NativeQuestState FromJObject(JObject obj)
        {
            if (obj == null) throw new ArgumentNullException(nameof(obj));

            long nowMs = LongOrDefault(obj["now"], 0L);
            string dailyKey = StringOrEmpty(obj["dailyKey"]);
            string weeklyKey = StringOrEmpty(obj["weeklyKey"]);
            long dailyResetAt = LongOrDefault(obj["dailyResetAt"], 0L);
            long weeklyResetAt = LongOrDefault(obj["weeklyResetAt"], 0L);
            int novaTokens = NonNegInt(obj["novaTokens"]);
            int rareBaitCharges = NonNegInt(obj["rareBaitCharges"]);

            var dailyQuests = ParseQuests(obj["daily"], "daily");
            var weeklyQuests = ParseQuests(obj["weekly"], "weekly");

            var shopObj = obj["shop"] as JObject;
            string shopWeeklyKey = shopObj != null ? StringOrEmpty(shopObj["weeklyKey"]) : weeklyKey;
            long shopResetsAt = shopObj != null ? LongOrDefault(shopObj["resetsAt"], weeklyResetAt) : weeklyResetAt;
            var shopCosmetics = ParseShopItems(shopObj?["cosmetics"], "cosmetic");
            var shopBoons = ParseShopItems(shopObj?["boons"], "boon");
            var shopConsumables = ParseShopItems(shopObj?["consumables"], "consumable");

            var ownedCosmetics = ParseStringList(obj["novaCosmetics"]);
            var ownedConsumables = ParseConsumableMap(obj["consumables"]);
            var activeBoons = ParseActiveBoons(obj["activeBoons"], nowMs);
            var modifiers = ParseModifiers(obj["modifiers"]);

            return new NativeQuestState(
                nowMs,
                dailyKey,
                weeklyKey,
                dailyResetAt,
                weeklyResetAt,
                novaTokens,
                rareBaitCharges,
                dailyQuests,
                weeklyQuests,
                shopWeeklyKey,
                shopResetsAt,
                shopCosmetics,
                shopBoons,
                shopConsumables,
                ownedCosmetics,
                ownedConsumables,
                activeBoons,
                modifiers);
        }

        static ReadOnlyCollection<QuestEntry> ParseQuests(JToken token, string fallbackCadence)
        {
            if (!(token is JArray arr)) return Array.AsReadOnly(Array.Empty<QuestEntry>());
            var list = new List<QuestEntry>(arr.Count);
            foreach (var item in arr)
            {
                if (!(item is JObject q)) continue;
                string id = StringOrEmpty(q["id"]);
                if (id.Length == 0) continue;
                list.Add(new QuestEntry(
                    id,
                    StringOrDefault(q["cadence"], fallbackCadence),
                    StringOrEmpty(q["kind"]),
                    StringOrEmpty(q["title"]),
                    StringOrEmpty(q["description"]),
                    NonNegInt(q["target"], 1),
                    NonNegInt(q["progress"]),
                    BoolOrDefault(q["completed"], false),
                    BoolOrDefault(q["claimed"], false),
                    NonNegInt(q["rewardTokens"]),
                    NonNegInt(q["rewardCredits"])));
            }
            return list.AsReadOnly();
        }

        static ReadOnlyCollection<ShopItem> ParseShopItems(JToken token, string fallbackCategory)
        {
            if (!(token is JArray arr)) return Array.AsReadOnly(Array.Empty<ShopItem>());
            var list = new List<ShopItem>(arr.Count);
            foreach (var item in arr)
            {
                if (!(item is JObject s)) continue;
                string id = StringOrEmpty(s["id"]);
                if (id.Length == 0) continue;
                list.Add(new ShopItem(
                    id,
                    StringOrDefault(s["category"], fallbackCategory),
                    StringOrEmpty(s["slot"]),
                    StringOrEmpty(s["name"]),
                    StringOrEmpty(s["description"]),
                    NonNegInt(s["cost"]),
                    NonNegInt(s["durationSeconds"]),
                    BoolOrDefault(s["limited"], false),
                    BoolOrDefault(s["owned"], false)));
            }
            return list.AsReadOnly();
        }

        static ReadOnlyCollection<string> ParseStringList(JToken token)
        {
            if (!(token is JArray arr)) return Array.AsReadOnly(Array.Empty<string>());
            var list = new List<string>(arr.Count);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in arr)
            {
                string val = StringOrEmpty(item);
                if (val.Length > 0 && seen.Add(val)) list.Add(val);
            }
            return list.AsReadOnly();
        }

        static ReadOnlyDictionary<string, int> ParseConsumableMap(JToken token)
        {
            var dict = new Dictionary<string, int>(StringComparer.Ordinal);
            if (token is JObject obj)
            {
                foreach (var prop in obj.Properties())
                {
                    int count = NonNegInt(prop.Value);
                    if (count > 0 && !string.IsNullOrEmpty(prop.Name))
                        dict[prop.Name] = count;
                }
            }
            return new ReadOnlyDictionary<string, int>(dict);
        }

        static ReadOnlyCollection<ActiveBoon> ParseActiveBoons(JToken token, long nowMs)
        {
            if (!(token is JArray arr)) return Array.AsReadOnly(Array.Empty<ActiveBoon>());
            var list = new List<ActiveBoon>(arr.Count);
            foreach (var item in arr)
            {
                if (!(item is JObject b)) continue;
                string id = StringOrEmpty(b["id"]);
                if (id.Length == 0) continue;
                long activatedAt = LongOrDefault(b["activatedAt"], 0L);
                long expiresAt = LongOrDefault(b["expiresAt"], 0L);
                int remaining = NonNegInt(b["remainingSeconds"]);
                if (remaining == 0 && expiresAt > nowMs && nowMs > 0)
                    remaining = (int)Math.Min(int.MaxValue, (expiresAt - nowMs + 999L) / 1000L);
                list.Add(new ActiveBoon(
                    id,
                    StringOrEmpty(b["name"]),
                    StringOrEmpty(b["description"]),
                    activatedAt,
                    expiresAt,
                    remaining,
                    ParseModifiers(b["modifiers"])));
            }
            return list.AsReadOnly();
        }

        static ActiveModifiers ParseModifiers(JToken token)
        {
            if (!(token is JObject m)) return ActiveModifiers.Neutral;
            return new ActiveModifiers(
                DoubleOrDefault(m["miningYield"], 1.0),
                DoubleOrDefault(m["fishRarity"], 1.0),
                DoubleOrDefault(m["xpMult"], 1.0),
                DoubleOrDefault(m["shieldRegen"], 1.0),
                DoubleOrDefault(m["boostRecharge"], 1.0));
        }

        static string StringOrEmpty(JToken t) => t?.Type == JTokenType.String ? (string)t : string.Empty;
        static string StringOrDefault(JToken t, string fallback)
        {
            string s = StringOrEmpty(t);
            return s.Length > 0 ? s : fallback;
        }

        static bool BoolOrDefault(JToken t, bool fallback) => t?.Type == JTokenType.Boolean ? (bool)t : fallback;

        static int NonNegInt(JToken t, int fallback = 0)
        {
            if (t == null) return fallback;
            if (t.Type == JTokenType.Integer)
            {
                long v = (long)t;
                return v < 0 ? 0 : (v > int.MaxValue ? int.MaxValue : (int)v);
            }
            if (t.Type == JTokenType.Float)
            {
                double d = (double)t;
                if (double.IsNaN(d) || double.IsInfinity(d) || d < 0) return fallback;
                return d > int.MaxValue ? int.MaxValue : (int)Math.Floor(d);
            }
            return fallback;
        }

        static long LongOrDefault(JToken t, long fallback)
        {
            if (t == null) return fallback;
            if (t.Type == JTokenType.Integer) return (long)t;
            if (t.Type == JTokenType.Float)
            {
                double d = (double)t;
                if (double.IsNaN(d) || double.IsInfinity(d)) return fallback;
                return (long)Math.Floor(d);
            }
            return fallback;
        }

        static double DoubleOrDefault(JToken t, double fallback)
        {
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)) return fallback;
            double d = (double)t;
            return double.IsNaN(d) || double.IsInfinity(d) ? fallback : d;
        }
    }
}
