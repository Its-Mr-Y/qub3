using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Presentation of server-authored Black Rim loss only. No inventory, credit or save authority.
    // Missing/malformed payloads remain unknown, never an invented empty hold or fitted ship.
    public sealed class RimLossReceipt
    {
        // Object.prototype keys would resolve to inherited JS values in postName,
        // not to an item name. They are not source inventory/catalog keys.
        static readonly HashSet<string> UnsafeObjectKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "__proto__", "constructor", "prototype", "toString", "toLocaleString",
            "valueOf", "hasOwnProperty", "isPrototypeOf", "propertyIsEnumerable",
            "__defineGetter__", "__defineSetter__", "__lookupGetter__", "__lookupSetter__"
        };

        public sealed class Item
        {
            public string Key { get; }
            public long Quantity { get; }
            internal Item(string key, long quantity) { Key = key; Quantity = quantity; }
        }

        public ReadOnlyCollection<Item> Dropped { get; }
        public ReadOnlyCollection<Item> Kept { get; }
        RimLossReceipt(Item[] dropped, Item[] kept)
        {
            Dropped = Array.AsReadOnly(dropped);
            Kept = Array.AsReadOnly(kept);
        }

        // Server's writer uses cargo and fitted/bait counts; preserve zero if explicitly
        // present but refuse fractional, non-finite, negative or unsafe JS integers.
        static Item[] ReadItems(JToken value)
        {
            if (!(value is JObject obj) || obj.Count > 256) return null;
            var items = new List<Item>();
            foreach (var property in obj.Properties())
            {
                string key = property.Name;
                if (key.Length == 0 || key.Length > 128 || UnsafeObjectKeys.Contains(key)) return null;
                foreach (char c in key)
                    if (char.IsControl(c) || char.IsSurrogate(c)) return null;
                var number = property.Value;
                if (number.Type != JTokenType.Integer
                    || !long.TryParse(number.ToString(), NumberStyles.None,
                        CultureInfo.InvariantCulture, out long count)
                    || count > 9007199254740991L) return null;
                items.Add(new Item(key, count));
            }
            // Object.entries places canonical JS array-index properties first, numerically;
            // non-index properties keep their insertion order (List.Sort is not stable).
            var indexed = new List<Item>();
            var ordinary = new List<Item>();
            foreach (var item in items)
            {
                if (ArrayIndex(item.Key, out _)) indexed.Add(item);
                else ordinary.Add(item);
            }
            indexed.Sort((a, b) =>
            {
                ArrayIndex(a.Key, out uint ai);
                ArrayIndex(b.Key, out uint bi);
                return ai.CompareTo(bi);
            });
            indexed.AddRange(ordinary);
            return indexed.ToArray();
        }

        static bool ArrayIndex(string key, out uint index)
        {
            index = 0;
            return (key.Length == 1 || key[0] != '0')
                && uint.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out index)
                && index < uint.MaxValue;
        }

        public static RimLossReceipt TryRead(JToken value)
        {
            if (!(value is JObject loss) || loss.Count != 2) return null;
            var dropped = ReadItems(loss["dropped"]);
            var kept = ReadItems(loss["kept"]);
            return dropped == null || kept == null ? null : new RimLossReceipt(dropped, kept);
        }

        // Exact source formatter: Object.entries(items).map(([key,n]) =>
        // `${n} × ${postName(key)}`).join(', ') || 'None'. Resolver is the pinned
        // NAMES2 -> CRAFT.name -> key catalog, never a client inventory inference.
        public static string List(ReadOnlyCollection<Item> items, Func<string, string> postName)
        {
            if (items == null || postName == null) throw new ArgumentNullException();
            if (items.Count == 0) return "None";
            var parts = new string[items.Count];
            for (int i = 0; i < items.Count; i++)
                parts[i] = items[i].Quantity.ToString(CultureInfo.InvariantCulture)
                    + " × " + postName(items[i].Key);
            return string.Join(", ", parts);
        }
    }
}
