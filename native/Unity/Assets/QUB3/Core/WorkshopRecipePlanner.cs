using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Qub3.UnityClient
{
    // A read-only view of the source-derived service catalog and the last accepted station profile.
    // No vault, fit, skill, trail, or craft result is ever predicted from a button press.
    public sealed class WorkshopRecipePlanner
    {
        public static readonly string[] Categories = { "tools", "weapons", "modules", "components", "bait", "finishes", "trails" };
        public sealed class Material
        {
            public string Id { get; internal set; }
            public string Name { get; internal set; }
            public long Owned { get; internal set; }
            public string Origin { get; internal set; }
            public long Needed { get; internal set; }
            public long Missing => Math.Max(0, Needed - Owned);
        }
        public sealed class Recipe
        {
            public string Id { get; internal set; }
            public string Name { get; internal set; }
            public string Blurb { get; internal set; }
            public string Family { get; internal set; }
            public string Category { get; internal set; }
            public int Tier { get; internal set; }
            public int Engineering { get; internal set; }
            public int Xp { get; internal set; }
            public int Yield { get; internal set; }
            public long Owned { get; internal set; }
            public bool Fitted { get; internal set; }
            public bool TrailOwned { get; internal set; }
            public bool Part { get; internal set; }
            public bool MeetsRequirements { get; internal set; }
            public bool CraftableHere { get; internal set; }
            public bool CanRefineMissing { get; internal set; }
            public IReadOnlyList<Material> Materials { get; internal set; }
            public IReadOnlyList<string> FitSlots { get; internal set; }
            public IReadOnlyList<Recipe> Versions { get; internal set; }
            public bool CanQuickFit => !Part && !Trail && Owned > 0 && FitSlots.Count > 0;
            public bool Trail => Category == "trails";
            public string Status => Trail
                ? TrailOwned ? "Unlocked" : !MeetsEngineering ? "Requires Engineering " + Engineering : MeetsRequirements ? "Ready to craft" : "Materials needed"
                : Part && MeetsRequirements ? "Ready to craft"
                : Fitted ? "Fitted to ship" : Owned > 0 ? Part ? "In vault" : "Ready to equip" : MeetsRequirements ? "Ready to craft" : !MeetsEngineering ? "Requires Engineering " + Engineering : "Materials needed";
            public bool MeetsEngineering { get; internal set; }
        }
        public sealed class Refinery
        {
            public string Id { get; internal set; }
            public string Name { get; internal set; }
            public string From { get; internal set; }
            public string OreName { get; internal set; }
            public long OreOwned { get; internal set; }
            public int OrePerUnit { get; internal set; }
            public int XpPerUnit { get; internal set; }
            // Ore* is the existing API for the input, which can also be a gas.
            public string Conversion => OrePerUnit + " " + OreName + " → 1 " + Name;
            public string BatchDetails(int quantity) => "In vault: " + OreOwned + " " + OreName
                + " · Cost for " + quantity + ": " + ((long)quantity * OrePerUnit)
                + " · +" + ((long)quantity * XpPerUnit) + " Engineering XP";
            // Server caps one request at 10,000; do not call a capped request "all" when stock exceeds it.
            public int Maximum => (int)Math.Min(10000L, OreOwned / OrePerUnit);
            public IReadOnlyList<int> Choices => Maximum < 1 ? new[] { 1 } :
                Maximum == 1 ? new[] { 1 } : Maximum == 10 ? new[] { 1, 10 } :
                Maximum < 10 ? new[] { 1, Maximum } : new[] { 1, 10, Maximum };
            public bool AllIsCapped => OreOwned / OrePerUnit > Maximum;
        }
        public sealed class Page
        {
            public string Category { get; internal set; }
            public bool CraftableOnly { get; internal set; }
            public bool Empty => Cards.Count == 0;
            public IReadOnlyList<Recipe> Cards { get; internal set; }
            public IReadOnlyList<Refinery> Refineries { get; internal set; }

            // Show how to make missing coolant even before the pilot can afford a batch.
            public string GasRefiningHint(Recipe recipe) => Refineries.FirstOrDefault(r =>
                r.From.StartsWith("gas_", StringComparison.Ordinal) &&
                recipe.Materials.Any(m => m.Id == r.Id && m.Missing > 0))?.Conversion;
        }

        readonly JObject catalog;
        readonly JObject profile;
        readonly JObject craft;
        readonly JObject refine;
        readonly JObject trails;
        readonly JArray slots;
        readonly JObject vault;
        readonly JObject fit;
        readonly HashSet<string> ownedTrails;
        readonly int level;
        readonly bool docked;

        static long Count(JToken token) => token?.Type == JTokenType.Integer && (long)token > 0 ? (long)token : 0;
        static int Positive(JToken token, int fallback = 0) => Count(token) > 0 ? (int)Math.Min(int.MaxValue, Count(token)) : fallback;
        public WorkshopRecipePlanner(JObject catalog, JObject acceptedProfile, bool dockedAtHub)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            profile = acceptedProfile ?? throw new ArgumentNullException(nameof(acceptedProfile));
            craft = catalog["CRAFT"] as JObject ?? throw new ArgumentException("Missing CRAFT", nameof(catalog));
            refine = catalog["REFINE"] as JObject ?? throw new ArgumentException("Missing REFINE", nameof(catalog));
            trails = catalog["TRAIL_RECIPES"] as JObject ?? throw new ArgumentException("Missing TRAIL_RECIPES", nameof(catalog));
            slots = catalog["FIT_SLOTS"] as JArray ?? throw new ArgumentException("Missing FIT_SLOTS", nameof(catalog));
            vault = profile["vault"] as JObject ?? new JObject();
            fit = profile["fit"] as JObject ?? new JObject();
            ownedTrails = new HashSet<string>((profile["owned"]?["trails"] as JArray ?? new JArray()).Values<string>(), StringComparer.Ordinal);
            var thresholds = catalog["XP_AT"] as JArray ?? throw new ArgumentException("Missing XP_AT", nameof(catalog));
            long xp = Count(profile["skills"]?["engineering"]);
            level = 1;
            while (level + 1 < thresholds.Count && xp >= Count(thresholds[level + 1])) level++;
            docked = dockedAtHub;
        }
        public int EngineeringLevel => level;
        public string Name(string id) => (string)catalog["NAMES2"]?[id] ?? (string)craft[id]?["name"] ?? (string)trails[id]?["name"] ?? id;
        public long InVault(string id) => Count(vault[id]);
        public bool IsFitted(string id) => fit.Properties().Any(p => (string)p.Value == id);
        public bool FitsSlot(string id, string slot)
        {
            var it = craft[id];
            return it != null && slots.Any(s => (string)s == slot) &&
                ((string)it["slot"] == slot || (string)it["slot"] == "gun" && (slot == "gun1" || slot == "gun2"));
        }
        public Page Plan(string category, bool craftableOnly, IReadOnlyDictionary<string, int> selectedTiers = null)
        {
            if (!Categories.Contains(category)) category = "tools";
            var cards = new List<Recipe>();
            var families = new List<string>();
            foreach (var prop in craft.Properties())
            {
                var definition = prop.Value;
                var fam = (string)definition["fam"];
                if (fam != null && !families.Contains(fam) && Category(definition) == category) families.Add(fam);
            }
            // Original puts rig first, preserving insertion order for other families.
            if (families.Remove("rig")) families.Insert(0, "rig");
            foreach (var fam in families)
            {
                var versions = craft.Properties().Where(p => (string)p.Value["fam"] == fam)
                    .Select(p => Build(p.Name, p.Value, category)).Where(p => !craftableOnly || p.CraftableHere)
                    .OrderBy(p => p.Tier).ToList();
                if (versions.Count == 0) continue;
                int saved = 0;
                bool hasSelected = selectedTiers != null && selectedTiers.TryGetValue(fam, out saved) && saved > 0;
                int selected = hasSelected ? versions.FindIndex(x => x.Tier == saved) : 0;
                if (hasSelected)
                {
                    // Browser falls back to first visible tab when the requested tier is filtered out.
                    if (selected < 0) selected = 0;
                }
                else
                {
                    selected = versions.FindIndex(x => x.Fitted);
                    if (selected < 0) selected = versions.FindLastIndex(x => x.Owned > 0);
                    if (selected < 0) selected = 0;
                }
                var chosen = versions[selected];
                chosen.Versions = versions.AsReadOnly();
                cards.Add(chosen);
            }
            foreach (var prop in craft.Properties())
                if ((bool?)prop.Value["part"] == true && Category(prop.Value) == category)
                {
                    var part = Build(prop.Name, prop.Value, category);
                    if (!craftableOnly || part.CraftableHere) cards.Add(part);
                }
            if (category == "trails")
                foreach (var prop in trails.Properties())
                {
                    var trail = Build(prop.Name, prop.Value, category);
                    if (!craftableOnly || (!trail.TrailOwned && trail.CraftableHere)) cards.Add(trail);
                }
            return new Page { Category = category, CraftableOnly = craftableOnly, Cards = cards.AsReadOnly(), Refineries = Refineries() };
        }
        public IReadOnlyList<Refinery> Refineries() => refine.Properties().Select(p => new Refinery {
            Id = p.Name, Name = Name(p.Name), From = (string)p.Value["from"],
            OreName = Name((string)p.Value["from"]), OreOwned = InVault((string)p.Value["from"]),
            OrePerUnit = Positive(p.Value["n"], 1), XpPerUnit = Positive(p.Value["xp"])
        }).ToList().AsReadOnly();
        public bool CanCraft(string id)
        {
            if (trails[id] is JObject trail) return Build(id, trail, "trails").CraftableHere;
            if (craft[id] is JObject recipe) return Build(id, recipe, Category(recipe)).CraftableHere;
            return false;
        }
        public bool CanRefine(string id, int quantity) => refine[id] != null &&
            Refineries().Any(r => r.Id == id && quantity > 0 && quantity <= r.Maximum);
        public bool CanQuickFit(string id, string slot) => InVault(id) > 0 && FitsSlot(id, slot);

        string Category(JToken it)
        {
            if ((bool?)it["part"] == true) return (string)it["category"] ?? "components";
            string slot = (string)it["slot"];
            return slot == "tool" ? "tools" : slot == "gun" ? "weapons" : "modules";
        }
        Recipe Build(string id, JToken definition, string category)
        {
            var materials = ((JObject)definition["cost"]).Properties().Select(p => new Material {
                Origin = (string)catalog["MATERIAL_ORIGIN"]?[p.Name], Id = p.Name, Name = Name(p.Name), Needed = Count(p.Value), Owned = InVault(p.Name)
            }).ToList();
            bool eng = level >= Positive(definition["eng"]);
            bool ok = eng && materials.All(m => m.Missing == 0);
            bool part = (bool?)definition["part"] == true;
            bool trail = category == "trails";
            bool unlocked = trail && ownedTrails.Contains(id);
            return new Recipe {
                Id = id, Name = (string)definition["name"] ?? id, Blurb = (string)definition["blurb"],
                Family = (string)definition["fam"], Category = category, Tier = Positive(definition["tier"]),
                Engineering = Positive(definition["eng"]), Xp = (int?)definition["xp"] ?? 0, Yield = Positive(definition["yield"], 1),
                Owned = InVault(id), Fitted = !trail && IsFitted(id), TrailOwned = unlocked,
                Part = part, MeetsEngineering = eng, MeetsRequirements = ok,
                CraftableHere = docked && ok && !unlocked,
                CanRefineMissing = materials.Any(m => m.Missing > 0 && refine[m.Id] is JObject r &&
                    InVault((string)r["from"]) >= Positive(r["n"], 1)),
                Materials = materials.AsReadOnly(),
                FitSlots = trail || part ? new List<string>().AsReadOnly() : slots.Values<string>().Where(s => FitsSlot(id, s)).ToList().AsReadOnly(),
                Versions = Array.Empty<Recipe>()
            };
        }
    }
}
