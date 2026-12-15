using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class BuyerChecks
{
    static int checks;
    static void Yes(bool actual, string label) { checks++; if (!actual) throw new Exception(label); }
    static void No(Action action, string label) { checks++; try { action(); } catch(FormatException) { return; } throw new Exception(label); }
    static void Main(string[] args)
    {
        var catalog = JObject.Parse(File.ReadAllText(args[0]));
        var keys=(JArray)catalog["FISH_KEYS"];
        Yes(keys.Count == 36, "all 36 original sellable species");
        var vault = new JObject();
        foreach (var key in keys) vault[(string)key] = 0;
        vault[(string)keys[0]] = 2; vault[(string)keys[1]] = 3;
        vault["junk_split_shroud"] = 12; vault["unknown_key"] = 500;
        var log = new JObject { [(string)keys[0]]=99,[(string)keys[1]]=12 };
        var profile = new JObject { ["credits"] = 445, ["vault"] = vault, ["flog"] = log };
        var original=(JObject)profile.DeepClone();
        var session = new object();
        var buyer=FishBuyerPresentation.FromAccepted(catalog, profile, 20, session, 4);
        Yes(buyer.Rows.Count == 2 && buyer.Rows[0].Key == (string)keys[0]
            && buyer.Rows[1].Key == (string)keys[1], "source FISH_KEYS order, no junk/unknown");
        var p0=(long)catalog["fishPrices"][(string)keys[0]];
        var p1=(long)catalog["fishPrices"][(string)keys[1]];
        Yes(buyer.Rows[0].UnitPrice == p0 && buyer.Rows[1].UnitPrice == p1
            && buyer.Total == p0 * 2m + p1 * 3m && buyer.Credits == 445, "exact accepted prices and total");
        Yes(buyer.Rows[0].Name == (string)catalog["FISH"][(string)keys[0]]["n"]
            && buyer.Rows[0].Color == "#d9e4ea" && buyer.Rows[0].Rarity == "common", "rarity/name/color");
        Yes((string)buyer.Request((string)keys[0], false)["t"] == "sell"
            && (long)buyer.Request((string)keys[0], false)["n"] == 1
            && (string)buyer.Request((string)keys[0], false)["k"] == (string)keys[0], "Sell1 wire");
        Yes((long)buyer.Request((string)keys[0], true)["n"] == 2
            && buyer.Request("all", true)["n"] == null
            && (string)buyer.Request("all", true)["k"] == "all", "species All and global sell-all wire");
        Yes(buyer.Request("junk_split_shroud", true) == null && buyer.Request("unknown_key", false) == null,
            "junk/unknown never sellable");
        Yes(buyer.CanRequest(20,session,4,true,true,false,false,false),"accepted current dock scope");
        Yes(!buyer.CanRequest(21,session,4,true,true,false,false,false),"stale profile revision");
        Yes(!buyer.CanRequest(20,new object(),4,true,true,false,false,false),"stale session identity");
        Yes(!buyer.CanRequest(20,session,5,true,true,false,false,false),"stale generation");
        Yes(!buyer.CanRequest(20,session,4,false,true,false,false,false),"undocked");
        Yes(!buyer.CanRequest(20,session,4,true,false,false,false,false),"disconnected");
        Yes(!buyer.CanRequest(20,session,4,true,true,true,false,false),"pending service");
        Yes(!buyer.CanRequest(20,session,4,true,true,false,true,false),"unknown result");
        Yes(!buyer.CanRequest(20,session,4,true,true,false,false,true),"issued sell latch");
        Yes(JToken.DeepEquals(profile,original) && (long)profile["flog"][(string)keys[0]] == 99,
            "projection/intents cannot alter stock/credits/flog collection");
        var empty=(JObject)profile.DeepClone();empty["vault"] = new JObject { ["unknown_key"]=20,["junk_split_shroud"]=2 };
        var e=FishBuyerPresentation.FromAccepted(catalog,empty,21,session,4);
        Yes(e.Rows.Count == 0 && e.Total == 0 && e.Request("all",true)==null && FishBuyerPresentation.Empty.Contains("unload"),"empty guidance");
        var full=(JObject)profile.DeepClone();foreach (var key in keys) full["vault"][(string)key]=1;
        var all=FishBuyerPresentation.FromAccepted(catalog,full,21,session,4);
        Yes(all.Rows.Count==36 && all.Rows[35].Key==(string)keys[35] && all.Total>0,"source36 full vault");
        foreach (var key in keys) full["vault"][(string)key]=9007199254740991L;
        var big=FishBuyerPresentation.FromAccepted(catalog,full,22,session,4);
        Yes(big.Total>long.MaxValue && (long)big.Request((string)keys[35],true)["n"] == 9007199254740991L,
            "large total decimal, exact original all-n; Node caps per species to10000 once");
        void Bad(Action<JObject> change,string label) { var altered=(JObject)catalog.DeepClone();change(altered);No(()=>FishBuyerPresentation.FromAccepted(altered,profile,20,session,4),label); }
        Bad(c=>c["fishPrices"][(string)keys[0]] = 999999,"catalog mismatched price");
        Bad(c=>c["FISH"][(string)keys[0]]["r"] = "junk","junk in FISH_KEYS");
        Bad(c=>((JArray)c["FISH_KEYS"]).Add(keys[0]),"duplicate fish catalog key");
        var negative=(JObject)profile.DeepClone();negative["vault"][(string)keys[0]]=-1;
        No(()=>FishBuyerPresentation.FromAccepted(catalog,negative,20,session,4),"negative stock denied");
        var malformed=(JObject)profile.DeepClone();malformed["vault"][(string)keys[0]]="NaN";
        No(()=>FishBuyerPresentation.FromAccepted(catalog,malformed,20,session,4),"malformed stock denied");
        Console.WriteLine("FISH BUYER: " + checks + " accepted-catalog/source-shaped checks PASS");
    }
}
