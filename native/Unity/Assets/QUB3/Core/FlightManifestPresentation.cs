using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Read-only view of one admitted pilot/connection and one admitted own ship. The caller
    // must supply Game.IsAdmittedOwnActor's current Loadout, never an arbitrary Ships row.
    public sealed class FlightManifestPresentation
    {
        public enum IntentKind { None, OpenStorage }

        public sealed class Intent
        {
            public readonly IntentKind Kind;
            // Optional one-shot request HINT. The host owns docking, Station and transport.
            // This type never grants an item, sends a request, or claims identification succeeded.
            public readonly string IdentifyItem;
            internal Intent(IntentKind kind, string identifyItem)
            {
                Kind = kind;
                IdentifyItem = identifyItem;
            }
        }

        public sealed class View
        {
            public readonly bool Visible, ReceiptVisible, PlotWreckVisible;
            public readonly string Hull, Equipment, Cargo, ReceiptItems, ReceiptXp,
                ReceiptAction, PlotWreckNeedsOwner;
            internal View(bool visible, string hull, string equipment, string cargo,
                bool receiptVisible, string receiptItems, string receiptXp,
                string receiptAction, bool plotWreckVisible, string plotWreckNeedsOwner)
            {
                Visible = visible;
                Hull = hull;
                Equipment = equipment;
                Cargo = cargo;
                ReceiptVisible = receiptVisible;
                ReceiptItems = receiptItems;
                ReceiptXp = receiptXp;
                ReceiptAction = receiptAction;
                PlotWreckVisible = plotWreckVisible;
                PlotWreckNeedsOwner = plotWreckNeedsOwner;
            }
        }

        public const string PlotNeedsOwner = "dock at the Hub to plot";
        string pilot;
        int generation = -1;
        bool receiptConsumed;
        JObject receiptSnapshot;
        View current;
        public View Current => current;
        public bool ReceiptShortcutAvailable => current != null && current.ReceiptVisible && !receiptConsumed;

        public void Clear()
        {
            pilot = null;
            generation = -1;
            receiptConsumed = false;
            receiptSnapshot = null;
            current = null;
        }

        static string Name(JObject catalog, string group, string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            JToken name = catalog?[group]?[key]?["name"];
            return name?.Type == JTokenType.String && !string.IsNullOrEmpty((string)name)
                ? (string)name : key;
        }

        static string ItemName(JObject catalog, string key)
        {
            if (string.IsNullOrEmpty(key)) return "Unknown item";
            var named = catalog?["NAMES2"]?[key];
            if (named?.Type == JTokenType.String && !string.IsNullOrEmpty((string)named))
                return (string)named;
            return Name(catalog, "CRAFT", key);
        }

        static string Fitted(JObject catalog, JObject fit, JObject lo, string slot, string baseKey)
        {
            // An omitted fit is UNKNOWN; an explicitly null/empty fit is a known base rig.
            if (!fit.TryGetValue(slot, out JToken item)) return "Equipment unavailable";
            if (item?.Type == JTokenType.String && !string.IsNullOrEmpty((string)item))
                return Name(catalog, "CRAFT", (string)item);
            if (item != null && item.Type != JTokenType.Null && item.Type != JTokenType.String)
                return "Equipment unavailable";
            if (slot == "gun1" || slot == "gun2")
                return Name(catalog, "WEAPONS", (string)lo?[baseKey]) ?? "Weapon unavailable";
            return slot == "tool" ? "Standard mining laser" : null;
        }

        static long? Count(JToken token)
        {
            if (token?.Type != JTokenType.Integer) return null;
            long n;
            try { n = token.Value<long>(); }
            catch (Exception) { return null; }
            return n >= 0 && n <= 9007199254740991L ? n : (long?)null;
        }

        static string Items(JObject catalog, JObject items, bool ordered)
        {
            var labels = new List<string>();
            if (ordered && catalog?["VAULT_KEYS"] is JArray keys)
            {
                foreach (JToken keyToken in keys)
                {
                    if (keyToken.Type != JTokenType.String) continue;
                    string key = (string)keyToken;
                    long? n = Count(items[key]);
                    if (n > 0)
                        labels.Add(ItemName(catalog, key) + " × " + n.Value.ToString(CultureInfo.InvariantCulture));
                }
            }
            else
            {
                // Receipt displays the server's own item-key iteration order, not catalog order.
                foreach (var p in items.Properties())
                {
                    long? n = Count(p.Value);
                    if (n > 0)
                        labels.Add(n.Value.ToString(CultureInfo.InvariantCulture) + " × " + ItemName(catalog, p.Name));
                }
            }
            return labels.Count == 0 ? "Empty" : string.Join(" · ", labels);
        }

        public View Update(string pilotId, int connectionGeneration, bool currentSector,
            bool alive, bool docked, JObject admittedLoadout, JObject acceptedProfile,
            JObject acceptedReceipt, JObject catalog)
        {
            if (pilot != pilotId || generation != connectionGeneration)
            {
                Clear();
                pilot = pilotId;
                generation = connectionGeneration;
            }
            if (string.IsNullOrEmpty(pilotId) || connectionGeneration < 0 || !currentSector
                || !alive || admittedLoadout == null || acceptedProfile == null || catalog == null)
            {
                // No old-pilot/old-ship view may survive a missing accepted fact.
                current = null;
                if (!docked)
                {
                    receiptConsumed = false;
                    receiptSnapshot = null;
                }
                // Temporary missing render facts must not re-arm a receipt in the
                // same docking; only a real undock or new pilot/generation can.
                return null;
            }

            string hull = Name(catalog, "HULLS", (string)admittedLoadout["hull"]);
            var fit = acceptedProfile["fit"] as JObject;
            var rig = new List<string>();
            if (fit == null)
                rig.Add("Equipment unavailable");
            else
            {
                foreach (string gun in new[] { "gun1", "gun2" })
                    rig.Add(Fitted(catalog, fit, admittedLoadout, gun, gun == "gun1" ? "wep" : "wep2"));
                rig.Add(Name(catalog, "SHIELDS", (string)admittedLoadout["shd"]) ?? "Shield unavailable");
                foreach (string slot in new[] { "tool", "util", "mod" })
                {
                    string name = Fitted(catalog, fit, admittedLoadout, slot, null);
                    if (!string.IsNullOrEmpty(name)) rig.Add(name);
                }
                if (acceptedProfile["bait"] is JObject bait && Count(bait["n"]) is long units && units > 0)
                    rig.Add(ItemName(catalog, (string)bait["item"]) + " × " + units.ToString(CultureInfo.InvariantCulture));
            }
            string equipment = string.Join(" · ", rig);
            string cargo = "Cargo unavailable";
            if (acceptedProfile["cargo"] is JObject c && catalog["VAULT_KEYS"] is JArray keys)
            {
                var known = new HashSet<string>(StringComparer.Ordinal);
                foreach (JToken key in keys)
                    if (key.Type == JTokenType.String) known.Add((string)key);
                bool unknown = false;
                foreach (var entry in c.Properties())
                    if (Count(entry.Value) == null || !known.Contains(entry.Name) && Count(entry.Value) > 0)
                        unknown = true;
                if (!unknown) cargo = Items(catalog, c, true);
            }
            bool plot = Count(acceptedProfile["vault"]?["wreckLead"]) > 0
                && acceptedProfile["wreckTrip"]?.Type == JTokenType.Boolean
                && (bool)acceptedProfile["wreckTrip"] == false;

            string receiptItems = null, receiptXp = null, action = null;
            bool receiptVisible = docked && acceptedReceipt?["items"] is JObject
                && Count(acceptedReceipt["xp"]) != null;
            if (!receiptVisible)
            {
                receiptConsumed = false; // Undock or LeaveDock discards one-shot shortcut.
                receiptSnapshot = null;
            }
            else
            {
                receiptSnapshot = (JObject)acceptedReceipt.DeepClone();
                var items = (JObject)acceptedReceipt["items"];
                receiptItems = "Moved to your vault · " + Items(catalog, items, false);
                receiptXp = "+" + Count(acceptedReceipt["xp"]).Value.ToString(CultureInfo.InvariantCulture)
                    + " Hauling XP";
                string canister = FirstCanister(items, catalog);
                action = canister != null && Count(acceptedProfile["vault"]?[canister]) > 0
                    ? "Identify " + (string)catalog["PAINT_CASES"][canister][0] + " canister"
                    : "View storage";
            }
            current = new View(true, hull ?? "Hull unavailable", equipment, cargo,
                receiptVisible, receiptItems, receiptXp, action, plot, null);
            return current;
        }

        static string FirstCanister(JObject items, JObject catalog)
        {
            foreach (var p in items.Properties())
                if (Count(p.Value) > 0 && catalog?["PAINT_CASES"]?[p.Name] is JArray paint
                    && paint.Count > 0 && paint[0].Type == JTokenType.String)
                    return p.Name;
            return null;
        }

        // Consumed BEFORE any transport attempt. No auto-retries when server response is ambiguous.
        public Intent ConsumeReceipt(string pilotId, int connectionGeneration, bool docked,
            JObject currentProfile, JObject currentReceipt, JObject catalog)
        {
            if (current == null || !current.Visible || !current.ReceiptVisible
                || receiptConsumed || !docked || pilot != pilotId || generation != connectionGeneration
                || !(currentReceipt?["items"] is JObject items) || currentProfile == null
                || receiptSnapshot == null || !JToken.DeepEquals(currentReceipt, receiptSnapshot))
                return new Intent(IntentKind.None, null);
            receiptConsumed = true;
            string canister = FirstCanister(items, catalog);
            if (canister == null || Count(currentProfile["vault"]?[canister]) < 1)
                canister = null;
            return new Intent(IntentKind.OpenStorage, canister);
        }
    }
}
