using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.UnityClient
{
    // Pure, read-only presentation. Never synthesizes cooldown, weapon, gate, or server authority state.
    public sealed class CockpitReadouts
    {
        public string QuestTitle,
            QuestText,
            Sector,
            Tool,
            Skill,
            CargoSummary,
            WeaponSummary;
        public string Hold,
            Hull,
            Shield,
            Speed,
            Throttle,
            Boost,
            Altitude,
            Dock,
            Engine,
            Gear;
        public string[] Cargo = Array.Empty<string>();
        public bool HullKnown,
            ShieldKnown;
    }

    public struct CockpitFlightSample
    {
        public bool Playing,
            Hub,
            ServerDocked,
            EngineOff,
            GearDown;
        public string ToolBinding;
        public double Speed,
            Throttle,
            Altitude,
            Energy,
            Cooldown;
        public int? HullCurrent,
            HullMaximum,
            ShieldCurrent,
            ShieldMaximum;
    }

    public static class CockpitReadoutModel
    {
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        static long Count(JToken t) =>
            t != null && t.Type == JTokenType.Integer ? Math.Max(0, (long)t) : 0;

        static string String(JToken t) => t?.Type == JTokenType.String ? (string)t : null;

        static bool Truth(JToken t) => t?.Type == JTokenType.Boolean && (bool)t;

        static string Number(double d) => Math.Floor(d + 0.5).ToString("0", Invariant);

        static string Item(string key, JObject catalog) =>
            String(catalog?["NAMES2"]?[key]) ?? String(catalog?["CRAFT"]?[key]?["name"]) ?? key;

        public static CockpitReadouts Build(
            JObject profile,
            CockpitFlightSample flight,
            JObject catalog
        )
        {
            var r = new CockpitReadouts
            {
                Sector = flight.Playing ? (flight.Hub ? "HUB" : "SECTOR UNAVAILABLE") : "OFFLINE",
                Speed = flight.Playing ? Number(flight.Speed) : "—",
                Throttle = flight.Playing ? Number(flight.Throttle * 100) + "%" : "—",
                Altitude = flight.Playing ? Number(flight.Altitude) + " m" : "—",
                Hull = Percent(flight.HullCurrent, flight.HullMaximum),
                Shield = Percent(flight.ShieldCurrent, flight.ShieldMaximum),
                HullKnown = flight.HullCurrent.HasValue && flight.HullMaximum > 0,
                ShieldKnown = flight.ShieldCurrent.HasValue && flight.ShieldMaximum > 0,
                Boost =
                    !flight.Playing ? "—"
                    : flight.Hub ? "∞"
                    : flight.Cooldown > 0 ? flight.Cooldown.ToString("0.0", Invariant) + "s"
                    : Number(flight.Energy * 100) + "%",
                Dock = flight.ServerDocked ? "HUB RING / DOCKED" : "DOCKING GUIDANCE UNAVAILABLE",
                Engine = flight.Playing ? (flight.EngineOff ? "OFF" : "ON") : "—",
                Gear = flight.Playing ? (flight.GearDown ? "DOWN" : "UP") : "—",
                Tool = "TOOL MODE UNAVAILABLE",
                WeaponSummary = "WEAPON DATA UNAVAILABLE",
                Skill = "SKILL DATA UNAVAILABLE",
                Hold = "— / —",
            };
            if (profile == null)
            {
                r.QuestTitle = "OBJECTIVE UNAVAILABLE";
                r.QuestText = "Waiting for authoritative pilot profile.";
                r.CargoSummary = "CARGO DATA UNAVAILABLE";
                return r;
            }
            var cargo = profile["cargo"] as JObject;
            var vault = profile["vault"] as JObject;
            if (cargo != null)
            {
                var entries = new List<string>(3);
                long used = 0;
                // Source iterates S.VAULT_KEYS, not arbitrary profile properties.
                if (catalog?["VAULT_KEYS"] is JArray keys)
                    foreach (JToken token in keys)
                    {
                        string key = String(token);
                        if (key == null)
                            continue;
                        long amount = Count(cargo[key]);
                        if (amount <= 0)
                            continue;
                        used += amount;
                        if (entries.Count < 3)
                            entries.Add(Item(key, catalog) + " " + amount.ToString(Invariant));
                    }
                r.Cargo = entries.ToArray();
                r.CargoSummary =
                    entries.Count == 0 ? "CARGO HOLD EMPTY" : string.Join(" / ", entries);
                long? authoritativeUsed =
                    profile["used"]?.Type == JTokenType.Integer
                        ? Count(profile["used"])
                        : (catalog?["VAULT_KEYS"] is JArray ? (long?)used : null);
                long? cap =
                    profile["cap"]?.Type == JTokenType.Integer ? Count(profile["cap"]) : null;
                r.Hold =
                    (authoritativeUsed?.ToString(Invariant) ?? "—")
                    + " / "
                    + (cap?.ToString(Invariant) ?? "—");
            }
            else
                r.CargoSummary = "CARGO DATA UNAVAILABLE";

            if (profile["skills"] is JObject skills && catalog?["XP_AT"] is JArray xpAt)
            {
                // The cockpit follows the equipped tool's fishing effect, not the default mining XP.
                string toolKey = String(profile["fit"]?["tool"]);
                bool fishing =
                    toolKey != null && catalog["CRAFT"]?[toolKey]?["fx"]?["fish"] != null;
                long xp = Count(skills[fishing ? "fishing" : "mining"]);
                int level = 1;
                while (level + 1 < xpAt.Count && xp >= Count(xpAt[level + 1]))
                    level++;
                long baseXp = level < xpAt.Count ? Count(xpAt[level]) : 0;
                long next = level + 1 < xpAt.Count ? Count(xpAt[level + 1]) : baseXp;
                long progress =
                    next > baseXp
                        ? Math.Max(0, Math.Min(100, 100 * (xp - baseXp) / (next - baseXp)))
                        : 100;
                r.Skill = (fishing ? "Fishing " : "Mining ") + level + " / " + progress + "%";
            }
            // This is the source's firstOuting progression. Fail closed if the needed vault/cargo
            // or craft/fish catalog is absent; no completion guessed from missing fields.
            if (
                cargo == null
                || vault == null
                || catalog?["CRAFT"] == null
                || catalog["FISH_KEYS"] == null
            )
            {
                r.QuestTitle = "OBJECTIVE UNAVAILABLE";
                r.QuestText = "Waiting for journey data.";
                return r;
            }
            var project = profile["project"] as JObject;
            string selected = String(project?["selected"]);
            if (project != null && !Truth(project["done"]) && selected != null)
            {
                var def = catalog["PROJECTS"]?[selected];
                if (
                    def != null
                    && def["needs"] is JObject needs
                    && project["count"] is JObject counts
                )
                {
                    var goals = new List<string>();
                    foreach (var need in needs.Properties())
                        goals.Add(
                            Math.Min(Count(need.Value), Count(counts[need.Name]))
                                .ToString(Invariant)
                                + "/"
                                + Count(need.Value).ToString(Invariant)
                        );
                    r.QuestTitle = String(def["name"]);
                    r.QuestText = String(def["text"]) + " " + string.Join(" · ", goals);
                    return r;
                }
                r.QuestTitle = "OBJECTIVE UNAVAILABLE";
                r.QuestText = "Project metadata unavailable.";
                return r;
            }
            bool seen = false;
            foreach (JToken fish in (JArray)catalog["FISH_KEYS"])
                if (Count(profile["flog"]?[String(fish)]) > 0)
                {
                    seen = true;
                    break;
                }
            if (seen)
            {
                bool unfinished = project != null && !Truth(project["done"]);
                r.QuestTitle = unfinished
                    ? "Earn your first ship license"
                    : "Choose your next outing";
                r.QuestText = unfinished
                    ? "Press Esc and open Your first ship license. Pin a project, try a flight style, and earn your choice of Interceptor or Frigate."
                    : "Haven is safe. The Drift has pirates but keeps your items on death. Black Rim has open PvP. Your cargo drops on death and you keep your fitted modules.";
                return r;
            }
            string tool = String(profile["fit"]?["tool"]);
            if (tool != null && String(catalog["CRAFT"]?[tool]?["fam"]) == "rig")
            {
                r.QuestTitle = "Catch your first space fish";
                r.QuestText = flight.Hub
                    ? "Follow the green Haven route around the station to the gate. In tool mode, cast and tow your hook through a gas cloud. A stationary hook gets no bites."
                    : (
                        string.IsNullOrEmpty(flight.ToolBinding)
                            ? "Use your tool binding"
                            : "Use " + flight.ToolBinding
                    )
                        + " for tools. Cast into a gas cloud, release fire, then reverse or strafe until the line is taut. Keep towing for bites. Click on a bite; hold to reel, release before strain turns red.";
                return r;
            }
            foreach (var owned in vault.Properties())
                if (
                    Count(owned.Value) > 0
                    && String(catalog["CRAFT"]?[owned.Name]?["fam"]) == "rig"
                )
                {
                    r.QuestTitle = "Fit your fishing rig";
                    r.QuestText =
                        "Dock at the Hub, open Workshop → Equip and select your Fishing Rig in the Tool slot.";
                    return r;
                }
            if (Count(vault["plate"]) >= 2)
            {
                r.QuestTitle = "Build your first fishing rig";
                r.QuestText = "Use 2 Ferrite plates at Workshop → Craft. Your first catch is next.";
                return r;
            }
            long needed = Math.Max(0, 2 - Count(vault["plate"]));
            if (Count(vault["ferrite"]) >= needed * 5)
            {
                r.QuestTitle = "Refine your first plates";
                r.QuestText =
                    "Once docked at the Hub, refine "
                    + (needed * 5)
                    + " Ferrite into "
                    + needed
                    + " plate"
                    + (needed == 1 ? "" : "s")
                    + ", then craft a Fishing Rig.";
                return r;
            }
            long ferrite =
                Count(cargo["ferrite"]) + Count(vault["ferrite"]) + Count(vault["plate"]) * 5;
            if (ferrite >= 10)
            {
                r.QuestTitle = "Bring your ore home";
                r.QuestText =
                    (flight.Hub ? "" : "Take the gate to the Hub. ")
                    + "Approach anywhere above the Hub ring. Level your ship, lower the gear and slow below 12 m/s. Cargo unloads once secured.";
            }
            else
            {
                r.QuestTitle = "Your first outing: 10 Ferrite";
                r.QuestText = flight.Hub
                    ? "Press W to throttle up. Follow the green Haven route around the station; Shift boosts without limit in the Hub. Mine 10 Ferrite in Haven, then return to build your fishing rig."
                    : "Mine a gray asteroid in tool mode. "
                        + ferrite
                        + "/10 Ferrite collected. Your first fishing rig needs just 10 ore.";
            }
            return r;
        }

        static string Percent(int? current, int? maximum) =>
            current.HasValue && maximum > 0
                ? Number(Math.Max(0, (double)current.Value / maximum.Value) * 100) + "%"
                : "—";
    }
}
