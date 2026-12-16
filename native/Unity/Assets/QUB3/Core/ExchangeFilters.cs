using System;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Browser _market.js: category filter list, shared.js marketCategory(), and the post-order cost/tax preview.
    public static class ExchangeFilters
    {
        public static readonly string[] Categories = { "", "Materials", "Equipment", "Bio & Cooking", "Fishing", "Cosmetics", "Salvage" };
        public static string CategoryLabel(string c) => string.IsNullOrEmpty(c) ? "All categories" : c;

        static bool Has(JToken obj, string k) => obj is JObject o && o[k] != null;

        public static string CategoryOf(JObject catalog, string item)
        {
            if (Has(catalog?["FINISHES"], item) || Has(catalog?["PAINT_CASES"], item)
                || item == "hunterGlow" || item == "mineralPigment" || item == "pearlPigment") return "Cosmetics";
            if (!string.IsNullOrEmpty(item) && (item == "bio_compost"
                || item.StartsWith("seed_", StringComparison.Ordinal)
                || item.StartsWith("crop_", StringComparison.Ordinal)
                || item.StartsWith("gas_", StringComparison.Ordinal)
                || item.StartsWith("food_", StringComparison.Ordinal)
                || item.StartsWith("cons_", StringComparison.Ordinal))) return "Bio & Cooking";
            if (Has(catalog?["BAITS"], item) || Has(catalog?["FISH"], item)) return "Fishing";
            if (catalog?["CRAFT"]?[item]?["slot"] != null) return "Equipment";
            return item == "wreckLead" ? "Salvage" : "Materials";
        }

        // shared.js marketTax(gross, prior): whole credits, rounded across partial fills.
        public static long Tax(long gross, long prior = 0) => Ceil20(prior + gross) - Ceil20(prior);
        static long Ceil20(long v) => (v + 19) / 20;

        public sealed class PostPreview
        {
            public bool Valid, Affordable, HasStock;
            public long Total, Tax, Debit;
            public string Text;
            public bool CanSubmit => Valid && Affordable && HasStock;
        }

        public static PostPreview Post(bool sell, long n, long price, long credits, long inVault)
        {
            var p = new PostPreview();
            p.Valid = n >= 1 && n <= 10000 && price >= 1 && price <= 1000000;
            if (!p.Valid) { p.Text = "Enter a valid quantity and unit price."; return p; }
            p.Total = n * price;
            p.Tax = Tax(p.Total);
            p.Debit = p.Tax + (sell ? 0 : p.Total);
            p.Affordable = p.Debit <= credits;
            p.HasStock = !sell || n <= inVault;
            var c = CultureInfo.InvariantCulture;
            p.Text = (sell ? n.ToString("N0", c) + " units" : p.Total.ToString("N0", c) + " cr") + " reserved · "
                + p.Tax.ToString("N0", c) + " cr listing tax · Pay " + p.Debit.ToString("N0", c) + " cr now · "
                + credits.ToString("N0", c) + " cr available · " + inVault.ToString("N0", c) + " in vault"
                + (!p.HasStock ? " · not enough in vault" : !p.Affordable ? " · not enough credits" : "");
            return p;
        }
    }
}
