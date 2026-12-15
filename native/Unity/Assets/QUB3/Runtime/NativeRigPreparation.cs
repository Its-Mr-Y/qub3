using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using Qub3.Native;

namespace Qub3.UnityClient
{
    // Synchronous read-only companion for StationUI's accepted profile revision.
    // The host retains all mount/workshopItem commands, correlation and pending guards.
    public sealed class NativeRigPreparation
    {
        JObject parsedCatalog;
        IReadOnlyDictionary<string,RigPreparationPresentation.CraftFact> craft;
        IReadOnlyDictionary<string,string> baits;
        long[] xpAt;
        int? baitCap;
        static readonly string[] Holds = { "center", "racks" };
        static readonly string[] Winches = { "center", "port", "starboard" };
        static double? Numeric(JToken token)
        {
            if (token == null || token.Type != JTokenType.Float && token.Type != JTokenType.Integer) return null;
            try { return (double)token; }
            catch (Exception ex) when (ex is OverflowException || ex is FormatException || ex is InvalidCastException)
            { return null; }
        }
        static long? Count(JToken token)
        {
            if (token == null || token.Type != JTokenType.Integer) return null;
            try { return (long)token; }
            catch (Exception ex) when (ex is OverflowException || ex is FormatException || ex is InvalidCastException)
            { return null; }
        }
        void PrepareCatalog(JObject catalog)
        {
            if (ReferenceEquals(parsedCatalog,catalog)) return;
            parsedCatalog=catalog;craft=null;baits=null;xpAt=null;baitCap=null;
            if (catalog == null) return;
            if (catalog["CRAFT"] is JObject definitions)
            {
                var c=new Dictionary<string,RigPreparationPresentation.CraftFact>(StringComparer.Ordinal);
                foreach (var entry in definitions.Properties())
                {
                    if (!(entry.Value is JObject def)) continue;
                    double? cargo=null;
                    var fx=def["fx"]?["cargo"];
                    if (fx != null) cargo=Numeric(fx) ?? double.NaN; // invalid present modifier must not become a default 1
                    c[entry.Name]=new RigPreparationPresentation.CraftFact((string)def["slot"],(string)def["fam"],cargo);
                }
                craft=c;
            }
            if (catalog["BAITS"] is JObject baitDefs)
            {
                var result=new Dictionary<string,string>(StringComparer.Ordinal);
                foreach (var e in baitDefs.Properties())
                    if ((string)e.Value["effect"] is string effect) result[e.Name]=effect;
                baits=result;
            }
            if (catalog["XP_AT"] is JArray array && array.Count==61)
            {
                var values=new long[array.Count];bool valid=true;
                for (int i=0;i<array.Count;i++)
                {
                    long? n=Count(array[i]);
                    if (!n.HasValue) {valid=false;break;}
                    values[i]=n.Value;
                }
                if(valid) xpAt=values; // pure core validates shape and increasing thresholds
            }
            var cap=Count(catalog["BAIT_CAP"]);
            if(cap>0 && cap<=int.MaxValue) baitCap=(int)cap.Value;
        }
        static IReadOnlyDictionary<string,string> Fit(JToken token)
        {
            if (!(token is JObject fit)) return null;
            var map=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach (var e in fit.Properties())
            {
                if (e.Value.Type==JTokenType.Null) continue; // no equipment in that slot
                if (e.Value.Type!=JTokenType.String) {map[e.Name]="__invalid_fit__";continue;}
                map[e.Name]=(string)e.Value;
            }
            return map;
        }
        static long? CargoUsed(JToken token)
        {
            if (!(token is JObject cargo)) return null;
            long total=0;
            foreach (var e in cargo.Properties())
            {
                long? n=Count(e.Value);
                if (!n.HasValue || n.Value<0 || total>long.MaxValue-n.Value) return null;
                total+=n.Value;
            }
            return total;
        }
        RigPreparationPresentation.HullInput AcceptedHull(JObject profile,bool docked)
        {
            string hull=(string)profile?["lo"]?["hull"];
            JToken mounts=profile?["mounts"]?[hull ?? ""];
            JToken layout=mounts ?? parsedCatalog?["DEFAULT_MOUNT"];
            return new RigPreparationPresentation.HullInput {
                Hull=hull,CurrentHold=(string)layout?["hold"],CurrentWinch=(string)layout?["winch"],
                HaulingXp=Numeric(profile?["skills"]?["hauling"]),
                CargoUsed=CargoUsed(profile?["cargo"]),DockedAtHub=docked,
                Fit=Fit(profile?["fit"]),Craft=craft,XpAt=xpAt
            };
        }
        public RigPreparationPresentation.MountCard Mount(JObject profile,JObject catalog,
            bool dockedAtHub,string hold,string winch)
        {
            PrepareCatalog(catalog);
            return RigPreparationPresentation.Mount(AcceptedHull(profile,dockedAtHub),hold,winch);
        }
        public IReadOnlyList<RigPreparationPresentation.MountCard> Choices(JObject profile,JObject catalog,bool dockedAtHub)
        {
            PrepareCatalog(catalog);
            var input=AcceptedHull(profile,dockedAtHub);
            var list=new List<RigPreparationPresentation.MountCard>(6);
            foreach (string hold in Holds) foreach (string winch in Winches)
                list.Add(RigPreparationPresentation.Mount(input,hold,winch));
            return list.AsReadOnly();
        }
        public string MountSummary(JObject profile,JObject catalog,bool dockedAtHub)
        {
            PrepareCatalog(catalog);
            var facts=AcceptedHull(profile,dockedAtHub);
            if (facts.CurrentHold==null || facts.CurrentWinch==null)
                return "Loading…";
            var view=RigPreparationPresentation.Mount(facts,facts.CurrentHold,facts.CurrentWinch);
            if (!view.Known) return "Loading…";
            string name=(string)catalog?["HULLS"]?[facts.Hull ?? ""]?["name"] ?? facts.Hull;
            return name + " · " + view.Capacity + " cargo · " + view.TurnPercent
                + "% turning and " + view.BrakePercent + "% braking force at full load. "
                + view.HoldEffect + " " + view.WinchEffect
                + (view.ShieldBoosterFactor>1 ? " Fitted shield booster: +10% shield capacity on racks." : "");
        }
        static int? Loaded(JObject profile,out string item)
        {
            item=null;
            if (profile==null || !profile.ContainsKey("bait")) return null;
            var bait=profile["bait"];
            if (bait==null || bait.Type==JTokenType.Null) return 0;
            if (!(bait is JObject loaded)) return null;
            var n=Count(loaded["n"]);
            if (!n.HasValue || n.Value<0 || n.Value>int.MaxValue) return null;
            item=(string)loaded["item"];
            if (n.Value>0 && item==null) return null;
            return (int)n.Value;
        }
        bool? Rig(JObject profile)
        {
            if (!(profile?["fit"] is JObject fit) || craft==null) return null;
            var token=fit["tool"];
            if (token==null || token.Type==JTokenType.Null) return false;
            if (token.Type!=JTokenType.String || !craft.TryGetValue((string)token,out var definition)) return null;
            return definition.Slot=="tool" && definition.Family=="rig";
        }
        public RigPreparationPresentation.BaitCard Bait(JObject profile,JObject catalog,bool dockedAtHub,
            string item,string quantity)
        {
            PrepareCatalog(catalog);
            int? loaded=Loaded(profile,out string loadedItem);
            long? stock=profile?["vault"] is JObject vault
                ? vault.Property(item ?? "") == null ? (long?)0 : Count(vault[item ?? ""])
                : null;
            // The native text entry already accepts only whole unsigned quantities; no
            // new parsing/transaction bypass is introduced in this presentation adapter.
            double? amount=int.TryParse(quantity,NumberStyles.None,CultureInfo.InvariantCulture,out int parsed)
                ? (double?)parsed : null;
            return RigPreparationPresentation.Bait(new RigPreparationPresentation.BaitInput {
                DockedAtHub=dockedAtHub,RigEquipped=Rig(profile),Item=item,LoadedItem=loadedItem,
                Loaded=loaded,Cap=baitCap,VaultCount=stock,Quantity=amount,BaitEffects=baits
            });
        }
        public string BaitSummary(JObject profile,JObject catalog)
        {
            PrepareCatalog(catalog);
            int? loaded=Loaded(profile,out string item);
            bool? rig=Rig(profile);
            if (!rig.HasValue || !loaded.HasValue || !baitCap.HasValue) return "Loading…";
            string state=!rig.Value ? "Equip a fishing rig in the tool slot."
                : loaded.Value>0 ? (string)catalog?["NAMES2"]?[item ?? ""] ?? item
                : "Unbaited rig";
            return state + " · " + loaded + " / " + baitCap + " pieces";
        }
        public string BaitEffect(JObject profile,JObject catalog,string item)
        {
            PrepareCatalog(catalog);
            if (item==null || baits==null || !baits.TryGetValue(item,out string effect))
                return "Craft bait in the Workshop or buy it at the Exchange.";
            var count=Count(profile?["vault"]?[item]);
            return effect + (count.HasValue ? " " + count + " in vault. One piece per landed catch."
                : " Vault count unavailable. One piece per landed catch.");
        }
    }
}
