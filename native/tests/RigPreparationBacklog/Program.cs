using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

static class Program
{
    static int checks;
    static void Check(bool valid,string name) { checks++;if (!valid)throw new Exception(name); }
    static int Main(string[] args)
    {
        try { Run(args);Console.WriteLine("PASS original mount/rig source and received-profile preparation: "+checks+" assertions; no Unity or server authority");return 0; }
        catch (Exception e) { Console.Error.WriteLine("REFUSED " + e.Message);return 1; }
    }
    static void Run(string[] args)
    {
        if(args.Length!=1)throw new Exception("Expected original-source oracle path");
        var oracle=JObject.Parse(File.ReadAllText(args[0]));
        var xpAt=oracle["xpAt"].Values<long>().ToArray();
        var baseCargo=(JObject)oracle["baseCargo"];
        Check(baseCargo.Count==16 && RigPreparationPresentation.CargoByHull.Count==16,"original 16 hull capacities");
        foreach(var p in baseCargo.Properties())Check(RigPreparationPresentation.CargoByHull[p.Name]==p.Value.Value<int>(),"hull capacity "+p.Name);
        var craft=new Dictionary<string,RigPreparationPresentation.CraftFact>(StringComparer.Ordinal) {
            ["cargo1"]=new RigPreparationPresentation.CraftFact("util","cargo",1.3),
            ["cargo5"]=new RigPreparationPresentation.CraftFact("util","cargo",1.8),
            ["sboost1"]=new RigPreparationPresentation.CraftFact("mod","sboost",null),
            ["rig1"]=new RigPreparationPresentation.CraftFact("tool","rig",null)
        };
        foreach(var token in (JArray)oracle["mountCases"])
        {
            var fit=((JObject)token["fit"]).Properties().ToDictionary(p=>p.Name,p=>p.Value.Value<string>(),StringComparer.Ordinal);
            var input=new RigPreparationPresentation.HullInput { Hull=token["hull"].Value<string>(),HaulingXp=token["haulingXp"].Value<double>(),
                Fit=fit,Craft=craft,XpAt=xpAt,CurrentHold="center",CurrentWinch="center",CargoUsed=0,DockedAtHub=true };
            var m=RigPreparationPresentation.Mount(input,token["hold"].Value<string>(),token["winch"].Value<string>());
            Check(m.Known && m.Capacity==token["capacity"].Value<int>(),"original cargoCap "+input.Hull);
            Check(Math.Abs(m.Turn.Value-token["turn"].Value<double>())<1e-12 && Math.Abs(m.Brake.Value-token["brake"].Value<double>())<1e-12,"original mountHandling");
            Check(m.TurnPercent==token["turnPercent"].Value<int>() && m.BrakePercent==token["brakePercent"].Value<int>(),"browser full load %");
            Check(Math.Abs(m.CargoFactor.Value-token["cargoFactor"].Value<double>())<1e-12 && Math.Abs(m.ShieldBoosterFactor.Value-token["shieldFactor"].Value<double>())<1e-12,"source fit bonus/shield rack condition");
        }
        var baits=((JObject)oracle["baitEffects"]).Properties().ToDictionary(p=>p.Name,p=>p.Value.Value<string>(),StringComparer.Ordinal);
        Check(baits.Count==4 && oracle["baitCap"].Value<int>()==50,"source four baits/cap");
        foreach(var token in (JArray)oracle["baitCases"])
        {
            int loaded=token["loaded"].Value<int>();bool mixed=token["mixed"].Value<bool>();
            var bait=RigPreparationPresentation.Bait(new RigPreparationPresentation.BaitInput { DockedAtHub=token["atHub"].Value<bool>(),RigEquipped=token["rig"].Value<bool>(),
                Item="softBait",Loaded=loaded,LoadedItem=loaded>0 ? (mixed?"prismBait":"softBait") : null,Cap=50,
                VaultCount=token["stock"].Value<int>(),Quantity=token["n"].Value<double>(),BaitEffects=baits });
            Check(bait.CanLoad==token["load"].Value<bool>(),"original browser bait load guard");
            Check(bait.CanUnload==token["unload"].Value<bool>(),"original browser bait unload guard");
            Check(bait.Effect==baits["softBait"] && bait.Remaining==50-loaded,"bait effect/capacity from accepted facts");
            Check(bait.CanLoad == bait.RequestQuantity.HasValue,"only allowed load has exact request quantity");
        }
        var candidate=new RigPreparationPresentation.HullInput{Hull="fighter",HaulingXp=0,CurrentHold="racks",CurrentWinch="center",CargoUsed=110,
            DockedAtHub=true,XpAt=xpAt,Fit=new Dictionary<string,string>(),Craft=craft};
        var smaller=RigPreparationPresentation.Mount(candidate,"center","center");
        Check(smaller.Known && smaller.Capacity==100 && !smaller.CanRequest && smaller.Reason.Contains("Unload"),"cannot fit smaller hold over accepted cargo");
        candidate.CargoUsed=0;candidate.DockedAtHub=false;
        Check(!RigPreparationPresentation.Mount(candidate,"center","center").CanRequest,"undocked mount disabled");
        candidate.DockedAtHub=true;candidate.HaulingXp=null;
        Check(!RigPreparationPresentation.Mount(candidate,"center","center").Known,"unknown haul XP is not zero");
        candidate.HaulingXp=0;candidate.Fit=null;
        Check(!RigPreparationPresentation.Mount(candidate,"center","center").Known,"unknown fit does not invent cargo bonus");
        candidate.Fit=new Dictionary<string,string>{{"util","__unknown__"}};
        Check(!RigPreparationPresentation.Mount(candidate,"center","center").Known,"unknown accepted fit is not ignored");
        var badXp=(long[])xpAt.Clone();badXp[10]=badXp[9];candidate.Fit=new Dictionary<string,string>();candidate.XpAt=badXp;
        Check(!RigPreparationPresentation.Mount(candidate,"center","center").Known,"inconsistent XP catalog refuses projection");
        var badBait=RigPreparationPresentation.Bait(new RigPreparationPresentation.BaitInput {DockedAtHub=true,RigEquipped=null,Item="softBait",Loaded=0,Cap=50,VaultCount=50,Quantity=1,BaitEffects=baits});
        Check(!badBait.CanLoad,"unknown accepted rig cannot load");
        var profile=JObject.Parse("{\"lo\":{\"hull\":\"fighter\"},\"mounts\":{},\"skills\":{\"hauling\":0},\"fit\":{\"tool\":\"rig1\"},\"cargo\":{},\"vault\":{\"softBait\":4},\"bait\":null}");
        var catalog=JObject.Parse("{\"HULLS\":{\"fighter\":{\"name\":\"Fighter\"}},\"CRAFT\":{\"rig1\":{\"slot\":\"tool\",\"fam\":\"rig\"}},\"BAITS\":{\"softBait\":{\"effect\":\"Soft-grip effect\"}},\"BAIT_CAP\":50,\"DEFAULT_MOUNT\":{\"hold\":\"center\",\"winch\":\"center\"}}");
        catalog["XP_AT"]=new JArray(xpAt);
        var view=new NativeRigPreparation();
        Check(view.Choices(profile,catalog,true).Count==6 && view.MountSummary(profile,catalog,true).Contains("100 cargo"),"six accepted hull mount choices/readout");
        Check(view.Bait(profile,catalog,true,"softBait","4").CanLoad,"accepted rig/stock may load four");
        Check(!view.Bait(profile,catalog,true,"softBait","5").CanLoad,"stock deficit denied");
        Check(view.BaitEffect(profile,catalog,"softBait").Contains("One piece per landed catch"),"source bait help");
        ((JObject)profile["fit"])["tool"]=null;
        Check(!view.Bait(profile,catalog,true,"softBait","1").CanLoad,"unfitted rig cannot load");
        profile["bait"]=new JObject { ["item"]="softBait",["n"]=1 };
        Check(view.Bait(profile,catalog,true,"softBait","1").CanUnload,"unload remains allowed without rig");
        ((JObject)profile["fit"])["tool"]="rig1";
        Check(!view.Bait(profile,catalog,false,"softBait","1").CanLoad,"undocked native bait disabled");
        ((JObject)profile["vault"]).Remove("softBait");
        Check(!view.Bait(profile,catalog,true,"softBait","1").CanLoad,"accepted absent vault item means zero stock");
        profile.Remove("bait");
        Check(!view.Bait(profile,catalog,true,"softBait","1").CanLoad,"missing accepted bait state not fabricated");
    }
}
