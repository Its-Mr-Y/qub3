using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Qub3.Native
{
    // Original browser SKINFO + XP_AT presentation. Accepted profile facts enter this
    // view only; no local level, XP, perk or entitlement is ever sent to the server.
    public static class SkillProgressDetails
    {
        public const int SkillMax = 60;
        public sealed class Perk
        {
            public readonly int Level;
            public readonly string Text;
            public Perk(int level, string text) { Level = level; Text = text; }
        }
        public sealed class Definition
        {
            public readonly string Key, Name, How;
            public readonly IReadOnlyList<Perk> Perks;
            public Definition(string key, string name, string how, params Perk[] perks)
            {
                Key = key; Name = name; How = how;
                Perks = Array.AsReadOnly(perks);
            }
        }
        static Perk P(int level, string text) => new Perk(level, text);
        public static readonly IReadOnlyList<Definition> All = Array.AsReadOnly(new[]
        {
            new Definition("mining", "Mining", "Cut cubes from asteroids with the mining beam.",
                P(1,"Mine Ferrite"), P(10,"Mine Lumen"), P(20,"Mine Pyrene"),
                P(35,"Mine Qubite (Black Rim only)"),
                P(55,"Sometimes find Prismatic Qubite when cutting Qubite in Black Rim")),
            new Definition("salvage", "Salvage",
                "Earned for the salvage you pull out of wrecks and containers by hacking them.",
                P(1,"Scrap, Circuitry and Pirate cores"),
                P(55,"Recover Hunter command cores from some hunter wrecks")),
            new Definition("engineering", "Engineering", "Refine ore and craft modules.",
                P(1,"Refine Ferrite plates, Focusing lenses and Shaped charges"),
                P(5,"Craft Mining Laser Mk II, Cargo Pod I, Weapon Tuning Kit I and Mk I weapons"),
                P(10,"Craft Armor Plating I and Shield Booster I"),
                P(15,"Craft Tier II modules and Mk II weapons"),
                P(30,"Craft Tier III modules and Mk III weapons"),
                P(35,"Craft Qubite lattice"),
                P(45,"Craft Tier IV modules and Mk IV weapons"),
                P(60,"Craft Tier V modules and Mk V weapons")),
            new Definition("hacking", "Hacking",
                "Hack pirate wrecks and loot containers in the Drift: route power to the data nodes before time runs out.",
                P(1,"Wrecks: a 5×5 grid. Containers: 6×6, more scrambled"),
                P(0,"Every level scrambles fewer tiles and adds a little time")),
            new Definition("hauling", "Hauling",
                "Fly with cargo: distance times items carried earns 1.3 XP per item-km, paid on unloading at the Hub station.",
                P(10,"+15% cargo hold"), P(25,"+30% cargo hold"), P(40,"+50% cargo hold")),
            new Definition("fishing", "Fishing",
                "Fit a Fishing Rig in the tool slot at the Hub station, then cast anywhere outside the Hub in tool mode. Tow the hook through gas clouds for bites. Hook a bite, then reel while keeping the line out of the red.",
                P(1,"Haven creatures (the cozy ones)"),
                P(10,"Creatures of the Drift"),
                P(25,"Porchback, the Haven legendary"),
                P(30,"Black Rim creatures"),
                P(45,"Keelwander, the Drift legendary"),
                P(60,"Farwake, the Black Rim legendary")),
            new Definition("piloting", "Piloting", "Shoot down pirates in the Drift and hunters in Black Rim.",
                P(20,"Gate spool 17% shorter"), P(40,"Gate spool 33% shorter")),
            new Definition("botany", "Botany",
                "Find seeds in Haven wrecks and asteroid cores. Grow four pods through the green Hub gate. Every 10 levels: faster, thriftier growth, bigger harvests and more finds. Compost adds one plant.",
                P(1,"Plant Glowkelp Spores (T1)"), P(5,"Plant Starpepper Seeds (T2)"),
                P(15,"Plant Cryomoss Spores (T3)"), P(25,"Plant Solbloom Bulbs (T4)"),
                P(38,"Plant Nebula Orchid Pods (T5)"), P(50,"Plant Voidspore Nuclei (T6)")),
            new Definition("skimming", "Skimming",
                "Equip a Fuel Scoop. Hold [K] in a cloud to gather gas; seeds are rare. Look for H2O and Nitrogen in Haven and Solara Belt.",
                P(1,"Skim Ion Vapor (Haven / Solara)"), P(8,"Skim Velvet Mist (Velvet Abyss)"),
                P(18,"Skim Amber Plasma (The Drift)"), P(28,"Skim Solar Gas (The Foundry)"),
                P(40,"Skim Aether Fume (Shattered Reach)"), P(50,"Skim Void Condensate (Black Rim)")),
            new Definition("cooking", "Cooking",
                "Try Dock stock: 3 common/uncommon fish + H2O. Alternate harvests make 30–45 min rations and tactical cells. One ration; timers run offline.",
                P(1,"Solara Fish Skewer, Prospector Chowder & Nanite Hull Patch"),
                P(5,"Capacitor Shield Cell"), P(8,"Starpepper Seared Fillet (fire rate / cooling)"),
                P(12,"Thermal Purge Cell"), P(18,"Cryomoss Bastion Broth (+DEF)"),
                P(20,"Overdrive Surge Cell"), P(28,"Solbloom Velocity Elixir (+AGI)"),
                P(38,"Nebula Orchid Infusion (healing / shield regen)"), P(50,"Apex Void Banquet (+10% combat pack)"))
        });
        static readonly IReadOnlyDictionary<string,Definition> ByKey = BuildLookup();
        static IReadOnlyDictionary<string,Definition> BuildLookup()
        {
            var map = new Dictionary<string,Definition>(StringComparer.Ordinal);
            foreach (var definition in All) map.Add(definition.Key,definition);
            return new ReadOnlyDictionary<string,Definition>(map);
        }
        public static bool KnownKey(string key) => key != null && ByKey.ContainsKey(key);
        public sealed class PerkStatus
        {
            public readonly Perk Perk;
            public readonly bool Reached; // Level 0 is descriptive information, never an entitlement.
            public PerkStatus(Perk perk, bool reached) { Perk = perk; Reached = reached; }
        }
        public sealed class Entry
        {
            public readonly Definition Skill;
            public readonly double? Xp, NextXp, Percent;
            public readonly int? Level;
            public readonly bool Maxed;
            public bool Known => Xp.HasValue;
            internal Entry(Definition skill, double? xp, int? level, double? next, double? percent, bool maxed)
            { Skill = skill; Xp = xp; Level = level; NextXp = next; Percent = percent; Maxed = maxed; }
            public IReadOnlyList<PerkStatus> Details()
            {
                var rows = new List<PerkStatus>();
                foreach (var perk in Skill.Perks)
                    rows.Add(new PerkStatus(perk, Known && perk.Level > 0 && Level.Value >= perk.Level));
                if (Skill.Key == "hacking" && Known)
                    rows.Add(new PerkStatus(P(0, HackingNow(Level.Value)), false));
                return rows.AsReadOnly();
            }
        }
        public sealed class View
        {
            public readonly IReadOnlyList<Entry> Entries;
            public readonly Entry Selected;
            public readonly string SelectedKey;
            public readonly int? TotalLevel;
            public readonly double? TotalXp;
            public int MaxTotalLevel => All.Count * SkillMax;
            internal View(IReadOnlyList<Entry> entries, Entry selected, string key, int? totalLevel, double? totalXp)
            { Entries = entries; Selected = selected; SelectedKey = key; TotalLevel = totalLevel; TotalXp = totalXp; }
        }
        // The approved native resource is built from shared.XP_AT. Invalid/incomplete
        // thresholds are never interpreted as an authoritative new progression curve.
        public static View Build(IReadOnlyDictionary<string,double?> acceptedXp,
            IReadOnlyList<long> xpAt, string selectedKey)
        {
            if (xpAt == null || xpAt.Count != SkillMax + 1 || xpAt[0] != 0 || xpAt[1] != 0)
                throw new ArgumentException("Expected original complete XP_AT", nameof(xpAt));
            for (int i = 2; i < xpAt.Count; ++i)
                if (xpAt[i] <= xpAt[i-1]) throw new ArgumentException("Invalid XP_AT order", nameof(xpAt));
            if (!KnownKey(selectedKey)) selectedKey = "mining";
            var entries = new List<Entry>(All.Count);
            Entry selected = null;
            int totalLevel = 0;
            double totalXp = 0;
            bool complete = true;
            foreach (var skill in All)
            {
                double? xp;
                if (acceptedXp == null || !acceptedXp.TryGetValue(skill.Key,out xp) || !xp.HasValue
                    || double.IsNaN(xp.Value) || double.IsInfinity(xp.Value) || xp.Value < 0
                    || xp.Value > 9007199254740991d) xp = null;
                Entry entry;
                if (!xp.HasValue) { entry = new Entry(skill,null,null,null,null,false);complete = false; }
                else
                {
                    int level = 1;
                    while (level < SkillMax && xp.Value >= xpAt[level + 1]) level++;
                    var min = xpAt[level];
                    var max = level < SkillMax ? xpAt[level+1] : min;
                    double percent = max > min ? Math.Max(0,Math.Min(100,(xp.Value-min)*100/(max-min))) : 100;
                    entry = new Entry(skill,xp,level,Math.Max(0,max-xp.Value),percent,level==SkillMax);
                    totalXp += xp.Value;totalLevel += level;
                }
                entries.Add(entry);
                if (skill.Key == selectedKey) selected = entry;
            }
            return new View(entries.AsReadOnly(),selected,selectedKey,
                complete ? (int?)totalLevel : null,complete && !double.IsInfinity(totalXp) ? (double?)totalXp : null);
        }
        // Source shared.hackSpec and renderSkills math; Math.round for nonnegative
        // values rounds midpoint upward, unlike the default C# bankers rounding.
        public static string HackingNow(int level)
        {
            if (level < 1 || level > SkillMax) throw new ArgumentOutOfRangeException(nameof(level));
            double multiplier = 1 - level * .008;
            int wreckTiles = (int)Math.Floor(.66 * multiplier * 25 + .5);
            int containerTiles = (int)Math.Floor(.82 * multiplier * 36 + .5);
            int wreckSeconds = (int)Math.Floor(55 + level * .25 + .5);
            int containerSeconds = (int)Math.Floor(80 + level * .25 + .5);
            return $"At your level: about {wreckTiles} scrambled tiles and {wreckSeconds} s on a wreck, {containerTiles} and {containerSeconds} s on a container";
        }
    }
}
