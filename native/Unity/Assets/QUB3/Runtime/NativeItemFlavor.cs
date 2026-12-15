using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Examine text for items, ported from shared.js FLAVOR (and FISH.f) via Resources/item-flavor.json.
    // Mirrors the browser lookup: S.FLAVOR[k], else the family's tier 1/2 entry.
    public static class NativeItemFlavor
    {
        static JObject table;

        public static void SetTable(JObject value) => table = value;

        static JObject Table
        {
            get
            {
                if (table != null) return table;
                var asset = Resources.Load<TextAsset>("item-flavor");
                return table = asset != null ? JObject.Parse(asset.text) : new JObject();
            }
        }

        // Returns "" when the item has no flavour text. family may be null.
        public static string Examine(string key, string family = null)
        {
            var t = Table;
            var e = t[key] ?? (family != null ? t[family + "1"] ?? t[family + "2"] : null);
            if (e == null) return "";
            string f = (string)e["f"] ?? "", x = (string)e["x"] ?? "";
            return x.Length > 0 ? f + " " + x : f;
        }
    }
}
