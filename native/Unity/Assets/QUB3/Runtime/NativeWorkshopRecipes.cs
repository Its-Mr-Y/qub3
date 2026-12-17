using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Qub3.UnityClient
{
    // IMGUI-independent coordinator. The StationUI host supplies its existing focus-aware controls
    // and sends at most one returned intent through its existing authoritative Service path.
    public sealed class NativeWorkshopRecipes
    {
        public sealed class Intent
        {
            public string Operation { get; internal set; }
            public string Item { get; internal set; }
            public string Slot { get; internal set; }
            public int Quantity { get; internal set; }
            // Prevent applying a click composed from an obsolete accepted station revision.
            public int ProfileRevision { get; internal set; }
        }
        public string Category { get; private set; } = "tools";
        public bool CraftableOnly { get; private set; }
        public bool Refining { get; private set; }
        readonly Dictionary<string, int> tiers = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, int> quantities = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, string> fitSlots = new Dictionary<string, string>(StringComparer.Ordinal);

        // Navigation is deliberately available during a pending result; actions are not.
        // Nothing in this class modifies a profile, sends a request, or retries an unknown result.
        public Intent Draw(
            JObject catalog,
            JObject acceptedProfile,
            int profileRevision,
            bool docked,
            bool pending,
            Action<string, bool> label,
            Func<string, string, float, bool> navigate,
            Func<string, string, bool, float, bool> click)
        {
            var plan = new WorkshopRecipePlanner(catalog, acceptedProfile, docked);
            bool sendable = docked && !pending;
            label("Workshop · Engineering " + plan.EngineeringLevel, true);
            if (navigate("workshop:craft", Refining ? "Browse recipes" : "Recipes ✓", 140)) Refining = false;
            if (navigate("workshop:refine", Refining ? "Refinery ✓" : "Refinery", 140)) Refining = true;
            if (Refining)
            {
                label("Refine ore and gas from your vault. Quantity selects the output.", false);
                foreach (var row in plan.Refineries())
                {
                    var choices = row.Choices;
                    int selected = quantities.TryGetValue(row.Id, out int saved) && choices.Contains(saved)
                        ? saved : Math.Max(1, row.Maximum);
                    label(row.Conversion + " · " + row.BatchDetails(selected), false);
                    foreach (int n in choices)
                    {
                        var caption = n == row.Maximum && n > 1 ? (row.AllIsCapped ? "Up to " : "All · ") + n : "×" + n;
                        if (navigate("workshop:qty:" + row.Id + ":" + n,
                            caption + (n == selected ? " ✓" : ""), 110)) quantities[row.Id] = n;
                    }
                    // Selection takes effect next GUI event; never transmit stale quantity if the vault changed.
                    if (click("workshop:refine:" + row.Id, "Refine " + selected, sendable && plan.CanRefine(row.Id, selected), 160))
                        return new Intent { Operation = "refine", Item = row.Id, Quantity = selected, ProfileRevision = profileRevision };
                }
                return null;
            }
            foreach (string category in WorkshopRecipePlanner.Categories)
                if (navigate("workshop:category:" + category,
                    category + (Category == category ? " ✓" : ""), 133)) Category = category;
            if (navigate("workshop:craftable", CraftableOnly ? "Craftable now ✓" : "Show craftable now", 185))
                CraftableOnly = !CraftableOnly;
            var page = plan.Plan(Category, CraftableOnly, tiers);
            if (page.Empty)
            {
                if (CraftableOnly)
                {
                    label("No recipes in this category can be crafted here.", false);
                    if (navigate("workshop:show-all", "Show all recipes", 160)) CraftableOnly = false;
                }
                return null;
            }
            foreach (var recipe in page.Cards)
            {
                label(recipe.Name + " · " + recipe.Status, true);
                if (recipe.Versions.Count > 0)
                    foreach (var version in recipe.Versions)
                    {
                        string owned = version.Owned > 0 || version.Fitted ? " · Owned" : "";
                        if (navigate("workshop:tier:" + recipe.Family + ":" + version.Tier,
                            version.Name + owned + " · Eng " + version.Engineering +
                            (recipe.Tier == version.Tier ? " ✓" : ""), 240))
                            tiers[recipe.Family] = version.Tier;
                    }
                if (!string.IsNullOrEmpty(recipe.Blurb)) label(recipe.Blurb, false);
                if (recipe.Part)
                    label(recipe.Yield > 1 ? "Batch of " + recipe.Yield : Category == "finishes" ? "Collectible finish" : "Component", false);
                if (recipe.Trail) label("Permanent thruster trail", false);
                label("In vault / needed", false);
                if (!recipe.Trail) label("Makes " + recipe.Yield + " · +" + recipe.Xp + " Engineering XP", false);
                foreach (var material in recipe.Materials)
                    label(material.Name + "  " + material.Owned + " / " + material.Needed +
                        (material.Missing > 0 ? " · missing " + material.Missing + " · " + material.Origin : ""), false);
                if (page.GasRefiningHint(recipe) is string conversion)
                    label("Refine: " + conversion, false);
                label("Engineering " + recipe.Engineering + (recipe.Owned > 0 ? " · " + recipe.Owned + " in vault" : ""), false);
                if (recipe.CanRefineMissing && navigate("workshop:to-refine:" + recipe.Id, "Refine materials →", 180))
                    Refining = true;
                if (recipe.CanQuickFit)
                {
                    var allowed = recipe.FitSlots;
                    string selected = fitSlots.TryGetValue(recipe.Id, out string saved) && allowed.Contains(saved)
                        ? saved : allowed[0];
                    if (allowed.Count > 1)
                        foreach (string slot in allowed)
                            if (navigate("workshop:fit-slot:" + recipe.Id + ":" + slot,
                                (slot == "gun1" ? "Primary gun" : "Secondary gun") + (slot == selected ? " ✓" : ""), 145))
                                fitSlots[recipe.Id] = slot;
                    if (click("workshop:quick-fit:" + recipe.Id,
                        "Equip " + (selected == "tool" ? "tool" : selected == "util" ? "utility" : selected == "mod" ? "module" : selected),
                        sendable && plan.CanQuickFit(recipe.Id, selected), 145))
                        return new Intent { Operation = "fit", Item = recipe.Id, Slot = selected, ProfileRevision = profileRevision };
                }
                if (click("workshop:craft:" + recipe.Id,
                    recipe.Trail && recipe.TrailOwned ? "Unlocked" : recipe.CraftableHere ?
                        recipe.Owned > 0 || recipe.Fitted ? "Craft another" : "Craft" :
                        !recipe.MeetsEngineering ? "Needs Engineering " + recipe.Engineering : "Missing materials",
                    sendable && recipe.CraftableHere && plan.CanCraft(recipe.Id), 175))
                    return new Intent { Operation = "craft", Item = recipe.Id, ProfileRevision = profileRevision };
            }
            return null;
        }
    }
}
