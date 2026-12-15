using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Read-only, revision-scoped presentation of a server-accepted station profile.
    // No RNG or prediction for sealed paint; no inventory/equipment transactions.
    public static class FinishInventoryPresentation
    {
        // The bundled service catalog was extracted from this exact shared.js.
        public const string CatalogHash = "5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa";

        public sealed class Item
        {
            public readonly string Id, Name, Kind, Tier, Rarity, Swatch, Detail, Action, State;
            public readonly long Count;
            public readonly bool InVault, Collected, CanRequest, CanPreview;
            internal Item(string id, string name, string kind, string tier, string rarity,
                string swatch, string detail, string action, string state, long count,
                bool collected, bool request, bool preview)
            {
                Id = id; Name = name; Kind = kind; Tier = tier; Rarity = rarity;
                Swatch = swatch; Detail = detail; Action = action; State = state;
                Count = count; InVault = count > 0; Collected = collected;
                CanRequest = request; CanPreview = preview;
            }
        }

        public sealed class Snapshot
        {
            public readonly IReadOnlyList<Item> Items, PreviewOptions;
            internal Snapshot(List<Item> items, List<Item> options)
            { Items = items.AsReadOnly(); PreviewOptions = options.AsReadOnly(); }
        }

        public sealed class Preview
        {
            public readonly string Id, Name, FinishName, HullName, Slot;
            public readonly JObject Loadout; // a NEW copy; original accepted profile is never mutated
            internal Preview(Item item, string finishName, string hull, string slot, JObject lo)
            { Id = item.Id; Name = item.Name; FinishName = finishName;
                HullName = hull; Slot = slot; Loadout = lo; }
        }

        static bool Name(JToken token, out string value)
        { value = token?.Type == JTokenType.String ? (string)token : null; return !string.IsNullOrEmpty(value); }
        static bool Has(JToken array, string id)
        {
            if (!(array is JArray values)) return false;
            foreach (var value in values) if (value.Type == JTokenType.String && (string)value == id) return true;
            return false;
        }
        static bool Count(JToken token, out long n)
        { n = 0; return token?.Type == JTokenType.Integer && (n = (long)token) > 0; }
        static bool Valid(JObject catalog, JObject profile) => catalog != null
            && (string)catalog["hash"] == CatalogHash && profile?["vault"] is JObject
            && profile["finishes"] is JArray && profile["lo"] is JObject
            && catalog["FINISHES"] is JObject && catalog["PAINT_CASES"] is JObject
            && catalog["PAINT_TIERS"] is JArray && catalog["PAINTS"] is JArray
            && catalog["NAMES2"] is JObject && catalog["HULLS"] is JObject;

        static bool TryItem(JObject catalog, JObject profile, string id, long count, out Item item)
        {
            item = null;
            if (!Name(catalog["NAMES2"]?[id], out string name)) return false;
            bool collected = Has(profile["finishes"], id);
            if (catalog["FINISHES"]?[id] is JObject finish)
            {
                if (finish["tier"]?.Type != JTokenType.Integer || finish["index"]?.Type != JTokenType.Integer
                    || !(catalog["PAINT_TIERS"] is JArray tiers) || !(catalog["PAINTS"] is JArray paints)) return false;
                int tier = (int)finish["tier"], index = (int)finish["index"];
                if (tier < 0 || tier >= tiers.Count || index < 0 || index >= paints.Count
                    || !(tiers[tier] is JArray t) || t.Count < 3
                    || !(paints[index] is JArray p) || p.Count < 3 || (string)p[2] != id
                    || !Name(t[0], out string mk) || !Name(t[1], out string rarity)
                    || !Name(t[2], out string swatch) || !Name(p[1], out string color)
                    || !Name(finish["finishName"], out string finishName)) return false;
                item = new Item(id, name, "finish", mk, rarity, color,
                    finishName + " · Hull, trim and landing gear", "unlock",
                    collected ? "Already collected" : "Unlock", count, collected,
                    count > 0 && !collected, count > 0 || collected);
                return true;
            }
            if (catalog["PAINT_CASES"]?[id] is JArray family && family.Count > 0
                && Name(family[0], out string familyName))
            {
                item = new Item(id, name, "sealed", null, null, null,
                    "Unidentified " + familyName + " paint · possible Mk I–V; contents unknown",
                    "identify", "Identify", count, false, count > 0, false);
                return true;
            }
            if (id == "hunterGlow")
            {
                if (!(catalog["PAINT_TIERS"] is JArray tiers) || tiers.Count <= 3
                    || !(tiers[3] is JArray t) || t.Count < 2
                    || !Name(t[0], out string mk) || !Name(t[1], out string rarity)) return false;
                item = new Item(id, name, "engine glow", mk, rarity, "#ffa347",
                    "Engine glow", "unlock", collected ? "Already collected" : "Unlock",
                    count, collected, count > 0 && !collected, false);
                return true;
            }
            if (id == "wreckLead")
            {
                bool plotted = profile["wreckTrip"]?.Type == JTokenType.Boolean && (bool)profile["wreckTrip"];
                item = new Item(id, name, "salvage lead", null, null, null,
                    "Drift wreck coordinates", "plot", plotted ? "Route plotted" : "Plot Drift wreck",
                    count, false, count > 0 && !plotted, false);
                return true;
            }
            return false;
        }

        public static bool TryBuild(JObject catalog, JObject profile, out Snapshot snapshot)
        {
            snapshot = null;
            if (!Valid(catalog, profile)) return false;
            var items = new List<Item>(); var options = new List<Item>();
            var inVault = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in ((JObject)profile["vault"]).Properties())
            {
                if (!Count(entry.Value, out long count)) continue;
                if (!TryItem(catalog, profile, entry.Name, count, out Item item)) continue;
                items.Add(item);
                inVault.Add(entry.Name);
                if (item.CanPreview) options.Add(item);
            }
            // As in browser renderPostInventory, collected finishes remain previewable
            // after the last tradable item has left the vault.
            foreach (var token in (JArray)profile["finishes"])
            {
                if (token.Type != JTokenType.String) continue;
                string id = (string)token;
                if (inVault.Contains(id) || !TryItem(catalog, profile, id, 0, out Item item)
                    || !item.CanPreview) continue;
                options.Add(item);
                inVault.Add(id);
            }
            snapshot = new Snapshot(items, options);
            return true;
        }

        public static bool TryPreview(JObject catalog, JObject profile, string id, string slot,
            out Preview preview)
        {
            preview = null;
            if ((slot != "paint" && slot != "trim") || string.IsNullOrEmpty(id)) return false;
            if (!TryBuild(catalog, profile, out Snapshot state) || !(catalog["FINISHES"]?[id] is JObject finish)) return false;
            Item item = null;
            foreach (var candidate in state.PreviewOptions)
                if (candidate.Id == id) { item = candidate; break; }
            if (item == null || !(profile["lo"] is JObject accepted)
                || !Name(accepted["hull"], out string hull)
                || !Name(catalog["HULLS"]?[hull]?["name"], out string hullName)
                || !Name(finish["finishName"], out string finishName)) return false;
            var copy = (JObject)accepted.DeepClone();
            copy["skin"] = ""; // clear legacy skin flag for preview consistency
            copy[slot] = (int)finish["index"];
            preview = new Preview(item, finishName, hullName, slot, copy);
            return true;
        }
    }
}
