using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Read-only BASE stats for the original Hangar's ranked/practice comparison.
    // Input must be an accepted station profile and its matching, pinned local service catalog.
    // Never apply sector modules, credit upgrades, trial overrides, or a pending equip request.
    public static class HangarRankedStatistics
    {
        public const string CatalogHash = "5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa";

        public sealed class Row
        {
            public readonly string Label, Text;
            public readonly double Value, Maximum, Percent;
            internal Row(string label, double value, double maximum, string text)
            {
                Label = label; Value = value; Maximum = maximum; Text = text;
                Percent = Math.Max(3, Math.Min(100, value / maximum * 100));
            }
        }

        public sealed class Weapon
        {
            public readonly string Id, Name, Type, Label;
            public readonly double DamagePerSecond, Range;
            public readonly bool Beam;
            internal Weapon(string id, string name, string type, double damage, double range, bool beam)
            {
                Id = id; Name = name; Type = type;
                DamagePerSecond = damage; Range = range; Beam = beam;
                Label = type + " · " + JsRound(damage) + " dps · " + JsRound(range) + " m" + (beam ? " beam" : "");
            }
        }

        public sealed class Skill
        {
            public readonly string Id, Name, Description;
            internal Skill(string id, string name, string description)
            { Id = id; Name = name; Description = description; }
        }

        public sealed class Snapshot
        {
            public readonly string HullId, HullName, ShieldId, ShieldName, Summary;
            public readonly Weapon Primary, Secondary;
            public readonly Skill HullSkill;
            public readonly IReadOnlyList<Row> Rows;
            internal Snapshot(string hullId, string hullName, string shieldId, string shieldName,
                Weapon primary, Weapon secondary, Skill skill, Row[] rows)
            {
                HullId = hullId; HullName = hullName; ShieldId = shieldId; ShieldName = shieldName;
                Primary = primary; Secondary = secondary; HullSkill = skill;
                Rows = Array.AsReadOnly(rows);
                Summary = hullName + " · " + primary.Name + " + " + secondary.Name + " · "
                    + shieldName + " · " + skill.Name;
            }
        }

        // Generated from shared.js SHIPSKILL + SKILLS (SHA256 CatalogHash). The bundled
        // service-catalog.json has HULLS/WEAPONS/SHIELDS but omits these two tables.
        static readonly IReadOnlyDictionary<string, Skill> Skills =
            new Dictionary<string, Skill>(StringComparer.Ordinal)
            {
                { "interceptor", new Skill("dash", "Afterburner Dash", "1 s at 2.6x speed. Close the gap or get clear.") },
                { "recon", new Skill("cloak", "Cloak", "6 s hidden: no markers or locks; bots lose you. Firing ends it: +30% shot damage for 1.5 s.") },
                { "fighter", new Skill("overcharge", "Overcharge", "6 s of 30% faster fire with no heat buildup.") },
                { "engineer", new Skill("deploy", "Deploy Turret", "Drops a turret for 20 s that shoots enemies within 320 m and repairs allies within 90 m. One at a time.") },
                { "lancer", new Skill("siege", "Siege Mode", "7 s: 70% slower, +45% damage, +35% shot speed and range, 40% less heat.") },
                { "frigate", new Skill("bulwark", "Bulwark", "6 s of 40% less damage, and 30% shields back for you and allies within 150 m.") },
                { "harpoon", new Skill("tether", "Tether Line", "Tether a target ahead within 300 m for 4 s: pull, no boost/Dash, 60% top speed. You: 80% speed. Flares/Cloak break it.") },
                { "mirage", new Skill("phantom", "Phantom Wing", "2 decoys for 6 s: one copies you, one mirrors you. Breaks locks; rockets follow a decoy. One hit destroys a decoy.") },
                { "aegis", new Skill("wall", "Barrier Wall", "A 40 m wall ahead of you for 6 s with 1,200 health. Enemy shots stop on it; your team shoots through.") },
                { "prism", new Skill("shift", "Spectrum Shift", "7 s: shots use the struck shield's weakest damage type at 90% damage. Impact damage is unchanged.") },
                { "sapper", new Skill("mines", "Mine Belt", "5 mines: 140 explosive splash each, 30 s. Arm in 1.5 s. Visible at 80 m (Sapper: 160 m), or when revealed.") },
                { "breaker", new Skill("emp", "EMP Pulse", "Ends enemy hull skills within 180 m, adds 5 s to their cooldowns, shuts turrets off and wipes mines, walls and beacons.") },
                { "breacher", new Skill("ram", "Ram Charge", "1.5 s at 2.2x speed, 50% turning; you take no impact damage. First enemy hit takes 220 hull damage and knockback.") },
                { "anchor", new Skill("recall", "Recall Beacon", "Drop a beacon, then press again within 10 s to snap back to it with the shield you had. Enemies can shoot the beacon.") },
                { "oracle", new Skill("scan", "Deep Scan", "Reveals every enemy within 650 m to your team for 5 s, cloaked ones and decoys included. They take 12% more damage from your team.") },
                { "furnace", new Skill("vent", "Vent", "Dumps your weapon heat as a 120 m explosive shockwave, up to 400 damage with both guns hot. Your guns cool at once.") },
            };

        static bool Text(JToken token, out string text)
        {
            text = token?.Type == JTokenType.String ? (string)token : null;
            return !string.IsNullOrEmpty(text);
        }

        static bool Number(JToken token, out double number)
        {
            number = 0;
            if (token == null || (token.Type != JTokenType.Integer && token.Type != JTokenType.Float))
                return false;
            number = (double)token;
            return !double.IsNaN(number) && !double.IsInfinity(number);
        }

        static bool Positive(JToken token, out double value) => Number(token, out value) && value > 0;
        static string Invariant(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
        // JS Math.round(nonnegative): .5 rounds upwards, unlike Math.Round's ties-to-even.
        static long JsRound(double value) => (long)Math.Floor(value + .5);

        static bool TryWeapon(JObject definitions, string id, out Weapon weapon)
        {
            weapon = null;
            if (!(definitions?[id] is JObject def)
                || !Text(def["name"], out string name) || !Text(def["type"], out string type)
                || !Positive(def["dmg"], out double dmg) || !Positive(def["rof"], out double rof)
                || !Positive(def["spd"], out double speed) || !Positive(def["life"], out double life))
                return false;
            bool beam = (bool?)def["beam"] == true;
            double range = speed * life;
            if (beam && !Positive(def["range"], out range)) return false;
            double dps = dmg / rof;
            if (double.IsInfinity(range) || double.IsNaN(range) || double.IsInfinity(dps)) return false;
            weapon = new Weapon(id, name, type, dps, range, beam);
            return true;
        }

        // No fallback to zero or to DEFLO: unknown/malformed accepted IDs must withhold
        // the entire ranked comparison rather than imply an authoritative value.
        public static bool TryBuild(JObject catalog, JToken loadout, out Snapshot snapshot)
        {
            snapshot = null;
            if (catalog == null || (string)catalog["hash"] != CatalogHash
                || !(loadout is JObject lo) || !(catalog["HULLS"] is JObject hulls)
                || !(catalog["WEAPONS"] is JObject weapons) || !(catalog["SHIELDS"] is JObject shields)
                || !Text(lo["hull"], out string hullId) || !Text(lo["wep"], out string primaryId)
                || !Text(lo["wep2"], out string secondaryId) || !Text(lo["shd"], out string shieldId)
                || !Skills.TryGetValue(hullId, out Skill skill)
                || !(hulls[hullId] is JObject hull) || !(shields[shieldId] is JObject shield)
                || !Text(hull["name"], out string hullName) || !Text(shield["name"], out string shieldName)
                || !Positive(hull["hp"], out double hp) || !Positive(hull["sh"], out double sh)
                || !Positive(hull["spd"], out double speed) || !Positive(hull["turn"], out double turn)
                || !(shield["res"] is JObject resistance)
                || !Number(resistance["l"], out double laser) || laser < 0 || laser > 1
                || !Number(resistance["k"], out double kinetic) || kinetic < 0 || kinetic > 1
                || !Number(resistance["x"], out double explosive) || explosive < 0 || explosive > 1
                || !TryWeapon(weapons, primaryId, out Weapon primary)
                || !TryWeapon(weapons, secondaryId, out Weapon secondary)) return false;

            double playerSpeed = speed * 1.1; // shared.stats(lo, {}, true) default
            double firepower = primary.DamagePerSecond + secondary.DamagePerSecond;
            double range = Math.Max(primary.Range, secondary.Range);
            if (double.IsInfinity(playerSpeed) || double.IsInfinity(firepower)) return false;
            var rows = new[]
            {
                new Row("Hull", hp, 1500, Invariant(hp, "0")),
                new Row("Shield", sh, 880, Invariant(sh, "0")),
                new Row("Speed", playerSpeed, 104, JsRound(playerSpeed) + " m/s"),
                new Row("Agility", turn, 2.9, Invariant(turn, "F2")),
                new Row("Firepower", firepower, 700, JsRound(firepower) + " dps"),
                new Row("Range", range, 1250, JsRound(range) + " m"),
                new Row("Laser resist", laser, 1, JsRound(laser * 100) + "%"),
                new Row("Kinetic resist", kinetic, 1, JsRound(kinetic * 100) + "%"),
                new Row("Explosive resist", explosive, 1, JsRound(explosive * 100) + "%"),
            };
            snapshot = new Snapshot(hullId, hullName, shieldId, shieldName, primary, secondary, skill, rows);
            return true;
        }
    }
}
