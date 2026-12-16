using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // Labels ONLY, captured from the installed service-catalog.json CRAFT table.
    // Both the local catalog and welcome fingerprint must match Hash; never infer an effect.
    internal static class VerifiedFitCatalog
    {
        internal const string Hash =
            "5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa";
        internal static readonly IReadOnlyDictionary<string, FittedPresentation.CraftLabel> Labels =
            new Dictionary<string, FittedPresentation.CraftLabel>(StringComparer.Ordinal)
            {
                { "mlaser2", new FittedPresentation.CraftLabel("Mining Laser Mk II", "tool") },
                { "cargo1", new FittedPresentation.CraftLabel("Cargo Pod I", "util") },
                { "armor1", new FittedPresentation.CraftLabel("Armor Plating I", "util") },
                { "wtune1", new FittedPresentation.CraftLabel("Weapon Tuning Kit I", "mod") },
                { "sboost1", new FittedPresentation.CraftLabel("Shield Booster I", "mod") },
                { "mlaser3", new FittedPresentation.CraftLabel("Mining Laser Mk III", "tool") },
                { "mlaser4", new FittedPresentation.CraftLabel("Mining Laser Mk IV", "tool") },
                { "mlaser5", new FittedPresentation.CraftLabel("Mining Laser Mk V", "tool") },
                { "mlaser6", new FittedPresentation.CraftLabel("Mining Laser Mk VI", "tool") },
                { "cargo2", new FittedPresentation.CraftLabel("Cargo Pod II", "util") },
                { "cargo3", new FittedPresentation.CraftLabel("Cargo Pod III", "util") },
                { "cargo4", new FittedPresentation.CraftLabel("Cargo Pod IV", "util") },
                { "cargo5", new FittedPresentation.CraftLabel("Cargo Pod V", "util") },
                { "armor2", new FittedPresentation.CraftLabel("Armor Plating II", "util") },
                { "armor3", new FittedPresentation.CraftLabel("Armor Plating III", "util") },
                { "armor4", new FittedPresentation.CraftLabel("Armor Plating IV", "util") },
                { "armor5", new FittedPresentation.CraftLabel("Armor Plating V", "util") },
                { "wtune2", new FittedPresentation.CraftLabel("Weapon Tuning Kit II", "mod") },
                { "wtune3", new FittedPresentation.CraftLabel("Weapon Tuning Kit III", "mod") },
                { "wtune4", new FittedPresentation.CraftLabel("Weapon Tuning Kit IV", "mod") },
                { "wtune5", new FittedPresentation.CraftLabel("Weapon Tuning Kit V", "mod") },
                { "sboost2", new FittedPresentation.CraftLabel("Shield Booster II", "mod") },
                { "sboost3", new FittedPresentation.CraftLabel("Shield Booster III", "mod") },
                { "sboost4", new FittedPresentation.CraftLabel("Shield Booster IV", "mod") },
                { "sboost5", new FittedPresentation.CraftLabel("Shield Booster V", "mod") },
                { "plaser1", new FittedPresentation.CraftLabel("Pulse Laser Mk I", "gun") },
                { "plaser2", new FittedPresentation.CraftLabel("Pulse Laser Mk II", "gun") },
                { "plaser3", new FittedPresentation.CraftLabel("Pulse Laser Mk III", "gun") },
                { "plaser4", new FittedPresentation.CraftLabel("Pulse Laser Mk IV", "gun") },
                { "plaser5", new FittedPresentation.CraftLabel("Pulse Laser Mk V", "gun") },
                { "acan1", new FittedPresentation.CraftLabel("Autocannon Mk I", "gun") },
                { "acan2", new FittedPresentation.CraftLabel("Autocannon Mk II", "gun") },
                { "acan3", new FittedPresentation.CraftLabel("Autocannon Mk III", "gun") },
                { "acan4", new FittedPresentation.CraftLabel("Autocannon Mk IV", "gun") },
                { "acan5", new FittedPresentation.CraftLabel("Autocannon Mk V", "gun") },
                { "rpod1", new FittedPresentation.CraftLabel("Rocket Pods Mk I", "gun") },
                { "rpod2", new FittedPresentation.CraftLabel("Rocket Pods Mk II", "gun") },
                { "rpod3", new FittedPresentation.CraftLabel("Rocket Pods Mk III", "gun") },
                { "rpod4", new FittedPresentation.CraftLabel("Rocket Pods Mk IV", "gun") },
                { "rpod5", new FittedPresentation.CraftLabel("Rocket Pods Mk V", "gun") },
                { "mdrv1", new FittedPresentation.CraftLabel("Mag Driver Mk I", "gun") },
                { "mdrv2", new FittedPresentation.CraftLabel("Mag Driver Mk II", "gun") },
                { "mdrv3", new FittedPresentation.CraftLabel("Mag Driver Mk III", "gun") },
                { "mdrv4", new FittedPresentation.CraftLabel("Mag Driver Mk IV", "gun") },
                { "mdrv5", new FittedPresentation.CraftLabel("Mag Driver Mk V", "gun") },
                { "rig1", new FittedPresentation.CraftLabel("Fishing Rig Mk I", "tool") },
                { "rig2", new FittedPresentation.CraftLabel("Fishing Rig Mk II", "tool") },
                { "rig3", new FittedPresentation.CraftLabel("Fishing Rig Mk III", "tool") },
                { "rig4", new FittedPresentation.CraftLabel("Fishing Rig Mk IV", "tool") },
                { "rig5", new FittedPresentation.CraftLabel("Fishing Rig Mk V", "tool") },
                { "scoop1", new FittedPresentation.CraftLabel("Fuel Scoop Mk I", "tool") },
                { "scoop2", new FittedPresentation.CraftLabel("Fuel Scoop Mk II", "tool") },
                { "scoop3", new FittedPresentation.CraftLabel("Fuel Scoop Mk III", "tool") },
                { "scoop4", new FittedPresentation.CraftLabel("Fuel Scoop Mk IV", "tool") },
                { "scoop5", new FittedPresentation.CraftLabel("Fuel Scoop Mk V", "tool") },
            };
    }
}
