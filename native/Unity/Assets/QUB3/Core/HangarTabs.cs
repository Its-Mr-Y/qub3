using System;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Browser renderHangar tab model + card text + credit-upgrade previews (shared.js stats()/upCost()).
    // Pure display logic; the server stays authoritative for purchases and equips.
    public static class HangarTabs
    {
        public static readonly string[] Ids = { "ship", "weapons", "shield", "paint", "cosmetics", "up" };
        public static readonly string[] Labels = { "Ship", "Weapons", "Shield", "Paint", "Cosmetics", "Upgrades" };
        public static int Clamp(int tab) => Math.Max(0, Math.Min(Ids.Length - 1, tab));
        // Browser hides the stat bars + loadout summary on the Cosmetics tab.
        public static bool ShowsStats(int tab) => Clamp(tab) != 4;
    }

    public static class HangarCards
    {
        static long JsRound(double v) => (long)Math.Floor(v + .5);

        // _partB.js wx(): "Laser · 170 dps · 850 m beam"
        public static string WeaponLine(JToken def)
        {
            if (def == null || def["type"] == null) return "";
            double dmg = (double?)def["dmg"] ?? 0, rof = (double?)def["rof"] ?? 0;
            if (rof <= 0) return (string)def["type"];
            bool beam = (bool?)def["beam"] == true;
            double range = beam ? ((double?)def["range"] ?? 0) : ((double?)def["spd"] ?? 0) * ((double?)def["life"] ?? 0);
            return def["type"] + " · " + JsRound(dmg / rof) + " dps · " + JsRound(range) + " m" + (beam ? " beam" : "");
        }

        public static string ShieldLine(JToken def)
        {
            if (def?["res"] is JObject r)
                return "Laser " + JsRound(((double?)r["l"] ?? 0) * 100) + "% · Kinetic "
                    + JsRound(((double?)r["k"] ?? 0) * 100) + "% · Explosive " + JsRound(((double?)r["x"] ?? 0) * 100) + "%";
            return "";
        }

        // Browser opt(): the free-licence hint on locked Interceptor/Frigate while the licence project is open.
        public static bool ShowsLicenceHint(string hull, bool owned, JToken project) =>
            !owned && (hull == "interceptor" || hull == "frigate")
            && project is JObject p && (bool?)p["done"] != true;
    }

    // shared.js: hp = round(hp*(1+.05*hull)), sh = round(sh*(1+.05*shield)), spd *(1+.03*engine)*1.1 (player),
    // turn *(1+.03*engine), heat 1-.08*cool. UP_MAX 3, upCost = 350*(lvl+1) (catalog upCosts).
    public static class HangarUpgradePreview
    {
        public sealed class Stats
        {
            public long Hull, Shield;
            public double Speed, Turn, Heat;
        }

        static int Lv(JToken up, string k) => Math.Max(0, Math.Min(3, (int?)up?[k] ?? 0));

        public static bool TryStats(JObject catalog, JToken lo, JToken up, out Stats stats)
        {
            stats = null;
            var hull = catalog?["HULLS"]?[(string)lo?["hull"] ?? ""];
            if (hull == null || hull["hp"] == null) return false;
            stats = new Stats
            {
                Hull = JsRoundL((double)hull["hp"] * (1 + .05 * Lv(up, "hull"))),
                Shield = JsRoundL((double)hull["sh"] * (1 + .05 * Lv(up, "shield"))),
                Speed = (double)hull["spd"] * (1 + .03 * Lv(up, "engine")) * 1.1,
                Turn = (double)hull["turn"] * (1 + .03 * Lv(up, "engine")),
                Heat = 1 - .08 * Lv(up, "cool"),
            };
            return true;
        }

        static long JsRoundL(double v) => (long)Math.Floor(v + .5);
        static string F(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);

        // "Now Hull 480 -> next 504 (+24)" for the next level of upgrade `key`; "" when maxed/unknown.
        public static string Preview(JObject catalog, JToken lo, JToken up, string key)
        {
            int level = Lv(up, key), max = (int?)catalog?["UP_MAX"] ?? 3;
            if (level >= max || !TryStats(catalog, lo, up, out var now)) return "";
            var next = (JObject)(up is JObject ? up.DeepClone() : new JObject());
            next[key] = level + 1;
            if (!TryStats(catalog, lo, next, out var after)) return "";
            switch (key)
            {
                case "hull": return "Hull " + now.Hull + " → " + after.Hull + " (+" + (after.Hull - now.Hull) + ")";
                case "shield": return "Shield " + now.Shield + " → " + after.Shield + " (+" + (after.Shield - now.Shield) + ")";
                case "engine":
                    return "Speed " + JsRoundL(now.Speed) + " → " + JsRoundL(after.Speed) + " m/s · Turn "
                        + F(now.Turn, "F2") + " → " + F(after.Turn, "F2");
                case "cool": return "Weapon heat " + JsRoundL(now.Heat * 100) + "% → " + JsRoundL(after.Heat * 100) + "%";
                default: return "";
            }
        }

        public static long Cost(JObject catalog, JToken up, string key)
        {
            int level = Lv(up, key);
            return level >= ((int?)catalog?["UP_MAX"] ?? 3) ? 0 : (long?)catalog?["upCosts"]?[level] ?? 0;
        }
    }
}
