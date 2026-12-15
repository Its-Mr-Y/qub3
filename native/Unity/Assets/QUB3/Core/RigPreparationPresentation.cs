using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Qub3.Native
{
    // Presentation-only port of shared.cargoCap/mountHandling/fitBonus and browser
    // baitControls. Accepted server profile is the sole source of carried/fitted facts.
    public static class RigPreparationPresentation
    {
        public sealed class CraftFact
        {
            public readonly string Slot, Family;
            public readonly double? CargoFactor;
            public CraftFact(string slot, string family, double? cargoFactor)
            { Slot = slot; Family = family; CargoFactor = cargoFactor; }
        }
        public static readonly IReadOnlyDictionary<string,int> CargoByHull = new ReadOnlyDictionary<string,int>(
            new Dictionary<string,int>(StringComparer.Ordinal) {
                { "interceptor",60 }, { "recon",70 }, { "fighter",100 }, { "engineer",130 },
                { "lancer",110 }, { "frigate",160 }, { "harpoon",110 }, { "mirage",60 },
                { "aegis",140 }, { "prism",90 }, { "sapper",120 }, { "breaker",100 },
                { "breacher",120 }, { "anchor",80 }, { "oracle",100 }, { "furnace",110 }
            });
        static readonly string[] FitSlots = { "tool", "util", "mod", "gun1", "gun2" };
        public sealed class HullInput
        {
            public string Hull, CurrentHold, CurrentWinch;
            public double? HaulingXp;
            public long? CargoUsed;
            public bool DockedAtHub;
            public IReadOnlyList<long> XpAt;
            public IReadOnlyDictionary<string,string> Fit;
            public IReadOnlyDictionary<string,CraftFact> Craft;
        }
        public sealed class MountCard
        {
            public readonly bool Known, CanRequest, Current;
            public readonly int? Capacity, TurnPercent, BrakePercent, HaulingLevel;
            public readonly double? CargoFactor, Turn, Brake, ShieldBoosterFactor;
            public readonly string Hold, Winch, HoldEffect, WinchEffect, Reason;
            internal MountCard(bool known, bool canRequest, bool current, int? capacity,
                int? turnPercent, int? brakePercent, int? haulingLevel,
                double? cargoFactor, double? turn, double? brake, double? shieldBooster,
                string hold, string winch, string reason)
            {
                Known=known;CanRequest=canRequest;Current=current;Capacity=capacity;
                TurnPercent=turnPercent;BrakePercent=brakePercent;HaulingLevel=haulingLevel;
                CargoFactor=cargoFactor;Turn=turn;Brake=brake;ShieldBoosterFactor=shieldBooster;
                Hold=hold;Winch=winch;Reason=reason;
                HoldEffect = hold == "racks"
                    ? "Wing racks add capacity and free the center for a fitted shield booster."
                    : "The center hold keeps cargo close to the turning axis.";
                WinchEffect = winch == "center"
                    ? "The centerline winch pulls straight."
                    : "A tight line on this side can swing your bow.";
            }
        }
        static bool ValidXp(IReadOnlyList<long> xpAt)
        {
            if (xpAt == null || xpAt.Count != 61 || xpAt[0] != 0 || xpAt[1] != 0) return false;
            for (int i=2;i<xpAt.Count;i++) if (xpAt[i]<=xpAt[i-1]) return false;
            return true;
        }
        static int? HaulingLevel(double? xp, IReadOnlyList<long> xpAt)
        {
            if (!ValidXp(xpAt) || !xp.HasValue || double.IsNaN(xp.Value) || double.IsInfinity(xp.Value)
                || xp.Value < 0 || xp.Value > 9007199254740991d) return null;
            int level=1;
            while(level<60 && xp.Value>=xpAt[level+1]) level++;
            return level;
        }
        static bool TryFitBonus(HullInput i, out double cargo, out bool shieldBooster)
        {
            cargo=1;shieldBooster=false;
            if (i.Fit==null || i.Craft==null) return false;
            foreach (var slot in FitSlots)
            {
                if (!i.Fit.TryGetValue(slot,out string id) || string.IsNullOrEmpty(id)) continue;
                // A malformed/unrecognized received fit is not evidence of no modifier.
                if (!i.Craft.TryGetValue(id,out var item)) return false;
                if (item.Slot!=slot && !(item.Slot=="gun" && (slot=="gun1" || slot=="gun2"))) continue;
                if (item.CargoFactor.HasValue)
                {
                    var effect=item.CargoFactor.Value;
                    if (double.IsNaN(effect) || double.IsInfinity(effect) || effect<=0) return false;
                    cargo=effect; // source Object.assign: last eligible cargo modifier wins
                }
                if (slot=="mod" && item.Family=="sboost") shieldBooster=true;
            }
            return true;
        }
        static int RoundPositive(double value) => (int)Math.Floor(value+.5); // JS Math.round for positive inputs
        public static MountCard Mount(HullInput i, string hold, string winch)
        {
            if (i == null) throw new ArgumentNullException(nameof(i));
            if (hold!="center" && hold!="racks" || winch!="center" && winch!="port" && winch!="starboard")
                throw new ArgumentException("Unknown original mount choice");
            bool current = i.CurrentHold==hold && i.CurrentWinch==winch;
            if (!CargoByHull.TryGetValue(i.Hull ?? "",out int baseCargo) ||
                !TryFitBonus(i,out double factor,out bool booster) ||
                !HaulingLevel(i.HaulingXp,i.XpAt).HasValue ||
                (i.CurrentHold!="center" && i.CurrentHold!="racks") ||
                (i.CurrentWinch!="center" && i.CurrentWinch!="port" && i.CurrentWinch!="starboard"))
                return new MountCard(false,false,current,null,null,null,null,null,null,null,null,hold,winch,
                    "Loading…");
            int level=HaulingLevel(i.HaulingXp,i.XpAt).Value;
            var haul = level>=40 ? 1.5 : level>=25 ? 1.3 : level>=10 ? 1.15 : 1;
            double capacityRaw=baseCargo*haul*factor*(hold=="racks" ? 1.3 : 1);
            if (double.IsNaN(capacityRaw) || double.IsInfinity(capacityRaw) || capacityRaw>int.MaxValue-1)
                return new MountCard(false,false,current,null,null,null,null,null,null,null,null,hold,winch,
                    "Loading…");
            int cap=RoundPositive(capacityRaw);
            double load=Math.Min(3,Math.Max(0,(double)cap/baseCargo));
            double brake=1/(1+.35*load);
            double turn=1/(1+(hold=="racks" ? .08:0)+(hold=="racks" ? .38:.06)*load);
            double shield=hold=="racks" && booster ? 1.1 : 1;
            string reason = !i.DockedAtHub ? "Dock on the Hub ring to set mounts."
                : current ? "Already fitted."
                : !i.CargoUsed.HasValue || i.CargoUsed.Value<0 ? "Loading…"
                : i.CargoUsed.Value>cap ? "Unload cargo before fitting this smaller hold."
                : null;
            return new MountCard(true,reason==null,current,cap,RoundPositive(turn*100),RoundPositive(brake*100),
                level,factor,turn,brake,shield,hold,winch,reason);
        }
        public sealed class BaitInput
        {
            public bool DockedAtHub;
            public bool? RigEquipped;
            public string Item, LoadedItem;
            public int? Loaded, Cap;
            public long? VaultCount;
            public double? Quantity;
            public IReadOnlyDictionary<string,string> BaitEffects;
        }
        public sealed class BaitCard
        {
            public readonly bool CanLoad, CanUnload;
            public readonly string Reason, Effect;
            public readonly int? Remaining, Loaded, RequestQuantity;
            internal BaitCard(bool canLoad,bool canUnload,string reason,string effect,int? remaining,int? loaded,int? quantity)
            { CanLoad=canLoad;CanUnload=canUnload;Reason=reason;Effect=effect;Remaining=remaining;Loaded=loaded;RequestQuantity=quantity; }
        }
        public static BaitCard Bait(BaitInput i)
        {
            if (i == null) throw new ArgumentNullException(nameof(i));
            bool canUnload=i.DockedAtHub && i.Loaded.HasValue && i.Loaded.Value>0;
            bool known = i.Cap.HasValue && i.Cap.Value>0 && i.Loaded.HasValue
                && i.Loaded.Value>=0 && i.Loaded.Value<=i.Cap.Value
                && i.VaultCount.HasValue && i.VaultCount.Value>=0;
            string effect=null;
            bool knownBait=i.Item!=null && i.BaitEffects!=null && i.BaitEffects.TryGetValue(i.Item,out effect);
            string reason=!i.DockedAtHub ? "Dock on the Hub ring to load bait."
                : !i.RigEquipped.HasValue ? "Loading…"
                : !i.RigEquipped.Value ? "Equip a fishing rig in the tool slot first."
                : !known ? "Loading…"
                : !knownBait ? "Choose a known bait from the vault."
                : !i.Quantity.HasValue || double.IsNaN(i.Quantity.Value) || double.IsInfinity(i.Quantity.Value)
                    || i.Quantity.Value<1 || i.Quantity.Value>i.Cap.Value
                    || i.Quantity.Value!=Math.Floor(i.Quantity.Value) ? "Choose whole bait pieces within the rig limit."
                : i.Quantity.Value>i.VaultCount.Value ? "Not enough of this bait in your vault."
                : i.Loaded.Value>0 && i.LoadedItem!=i.Item ? "Unload the current bait before switching types."
                : i.Loaded.Value+i.Quantity.Value>i.Cap.Value ? "The rig has no room for that many pieces."
                : null;
            int? request = reason==null ? (int?)i.Quantity.Value : null;
            return new BaitCard(reason==null,canUnload,reason,effect,
                i.Cap.HasValue && i.Loaded.HasValue ? i.Cap.Value-i.Loaded.Value : (int?)null,i.Loaded,request);
        }
    }
}
