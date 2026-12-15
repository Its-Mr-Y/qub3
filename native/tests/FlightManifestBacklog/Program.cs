using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;

internal static class Program
{
    static int passed;
    static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception("Flight manifest: " + description);
        Console.WriteLine("PASS " + ++passed + " " + description);
    }
    static JObject Json(string value) => JObject.Parse(value);
    static JObject catalog;
    static JObject Catalog() => catalog;
    static JObject Loadout() => Json("{hull:'fighter',wep:'laser',wep2:'kinetic',shd:'adaptive'}");
    static JObject Profile() => Json("{fit:{gun1:null,gun2:null,tool:'mlaser2',util:'armor1',mod:null},bait:{item:'scrap',n:2},cargo:{scrap:3,plate:2},vault:{mineralCase:1,wreckLead:1},wreckTrip:false}");
    static JObject Receipt() => Json("{items:{scrap:3,mineralCase:1},xp:7}");
    static FlightManifestPresentation.View Update(FlightManifestPresentation p,JObject prof,bool dock=false,JObject receipt=null,int gen=1,bool sector=true,bool alive=true) =>
        p.Update("pilot-one",gen,sector,alive,dock,Loadout(),prof,receipt,Catalog());
    static FlightManifestPresentation.Intent Click(FlightManifestPresentation p,JObject prof,JObject receipt,int gen=1) =>
        p.ConsumeReceipt("pilot-one",gen,true,prof,receipt,Catalog());
    static void Main(string[] args)
    {
        if (args.Length != 1) throw new Exception("Pass actual service-catalog.json path");
        catalog = JObject.Parse(File.ReadAllText(args[0]));
        var p = new FlightManifestPresentation();
        var a = Profile(); var r = Receipt();
        Check(Update(p,a) is FlightManifestPresentation.View v && v.Visible && v.Hull == "Fighter"
            && v.Equipment == "Pulse Laser · Autocannon · Adaptive Shield · Mining Laser Mk II · Armor Plating I · Scrap × 2"
            && v.Cargo == "Scrap × 3 · Ferrite plate × 2", "live active hull/base guns/fit/bait/catalog cargo order without docking");
        var fitted=Profile(); fitted["fit"]["gun1"]="plaser2";
        Check(Update(p,fitted).Equipment.StartsWith("Pulse Laser Mk II · Autocannon"),
            "one fitted crafted gun and one Hangar gun fallback from original catalog");
        Check(p.Current.PlotWreckVisible && p.Current.PlotWreckNeedsOwner == null,
            "undocked wreck in sector allows in-flight plot button, no dock-at-Hub or developer text");
        Check(Update(p,a).PlotWreckVisible && p.Current.PlotWreckNeedsOwner == null,
            "repeated undocked sector update keeps plot button available");
        Check(Update(p,a,dock:true).PlotWreckVisible && p.Current.PlotWreckNeedsOwner == null,
            "docked wreck shows the plot button, no developer text");
        var plotted = Profile(); plotted["wreckTrip"] = true;
        Check(!Update(p,plotted).PlotWreckVisible, "already-plotted wreck hides plot button");
        var noLead = Profile(); noLead["vault"]["wreckLead"] = 0;
        Check(!Update(p,noLead).PlotWreckVisible, "zero wreckLead hides plot button");
        Check(Update(p,a,dock:true,receipt:r).ReceiptVisible && p.Current.ReceiptItems == "Moved to your vault · 3 × Scrap · 1 × Unidentified paint · Mineral"
            && p.Current.ReceiptXp == "+7 Hauling XP" && p.Current.ReceiptAction == "Identify Mineral canister",
            "dock-only itemized source receipt and first canister intent");
        var old = Json("{items:{scrap:9},xp:9}");
        Check(Click(p,a,old).Kind == FlightManifestPresentation.IntentKind.None,
            "click with stale different receipt cannot consume or identify");
        var intent=Click(p,a,r);
        Check(intent.Kind == FlightManifestPresentation.IntentKind.OpenStorage && intent.IdentifyItem == "mineralCase"
            && !p.ReceiptShortcutAvailable && Click(p,a,r).Kind == FlightManifestPresentation.IntentKind.None,
            "storage/identify is one-shot even after duplicate click; never sends transport");
        Update(p,a,dock:true,receipt:r);
        Check(!p.ReceiptShortcutAvailable && Click(p,a,r).Kind == FlightManifestPresentation.IntentKind.None,
            "repeated receipt cannot re-arm shortcut during same docking");
        p.Update("pilot-one",1,true,true,true,null,a,r,Catalog());
        Check(p.Current == null && Update(p,a,dock:true,receipt:r).ReceiptVisible
            && !p.ReceiptShortcutAvailable,
            "temporary missing accepted actor cannot re-arm same-docking receipt");
        a["vault"]["mineralCase"] = 0;
        Update(p,a,dock:false,receipt:r);
        Check(!p.Current.ReceiptVisible && !p.ReceiptShortcutAvailable,
            "undock invalidates receipt even if stale server receipt is supplied");
        Update(p,a,dock:true,receipt:r);
        Check(p.Current.ReceiptAction == "View storage" && Click(p,a,r).IdentifyItem == null,
            "already-absent sealed canister never requests identify");
        Check(Update(p,a,dock:false,gen:2) != null && !p.Current.ReceiptVisible,
            "new generation has no inherited receipt");
        Check(p.ConsumeReceipt("pilot-one",1,true,a,r,Catalog()).Kind == FlightManifestPresentation.IntentKind.None,
            "old-generation click denied");
        p.Update("pilot-two",3,false,true,false,null,null,null,Catalog());
        Check(p.Current == null && p.ConsumeReceipt("pilot-one",1,true,a,r,Catalog()).Kind == FlightManifestPresentation.IntentKind.None,
            "pilot replacement cannot display or act on old data");
        var unknown=Profile(); unknown.Remove("fit"); unknown.Remove("cargo"); unknown["wreckTrip"]=JValue.CreateNull();
        Check(Update(p,unknown).Equipment == "Equipment unavailable" && p.Current.Cargo == "Cargo unavailable" && !p.Current.PlotWreckVisible,
            "missing equipment/cargo/trip facts are not invented");
        unknown["fit"]=Json("{gun1:null,gun2:null,tool:null,util:null,mod:null}");
        unknown["cargo"]=Json("{}");
        Check(Update(p,unknown).Equipment.Contains("Standard mining laser") && p.Current.Cargo == "Empty",
            "explicit unequipped tool and known empty cargo retain source fallback");
        unknown["cargo"]=Json("{unknownMaterial:4}");
        Check(Update(p,unknown).Cargo == "Cargo unavailable", "positive unknown material cannot masquerade as Empty");
        unknown["cargo"]=Json("{scrap:'invalid'}");
        Check(Update(p,unknown).Cargo == "Cargo unavailable", "malformed cargo count cannot masquerade as Empty");
        Check(Update(p,a,sector:false)==null && p.Current==null, "out-of-sector clears menu view");
        Check(Update(p,a,alive:false)==null && p.Current==null, "dead local ship clears menu view");
        Console.WriteLine("PASS total="+passed+" exact source presenter synthetic checks");
    }
}
