using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static void Check(bool yes, string name) { if (!yes) throw new Exception("FAIL " + name); Console.WriteLine("ok " + name); }
    static void Main(string[] args)
    {
        var cat = JObject.Parse(args.Length > 0 ? System.IO.File.ReadAllText(args[0]) : "{}");
        Check(HangarTabs.Ids.Length == 6 && HangarTabs.Labels[5] == "Upgrades" && !HangarTabs.ShowsStats(4) && HangarTabs.ShowsStats(0), "tabs");
        Check(HangarCards.WeaponLine(JObject.Parse("{type:'Laser',dmg:17,rof:0.1,beam:true,range:850}")) == "Laser · 170 dps · 850 m beam", "weapon beam line");
        Check(HangarCards.WeaponLine(JObject.Parse("{type:'Kinetic',dmg:30,rof:0.5,spd:100,life:2}")) == "Kinetic · 60 dps · 200 m", "weapon proj line");
        Check(HangarCards.ShieldLine(JObject.Parse("{res:{l:0.7,k:0.15,x:0.15}}")) == "Laser 70% · Kinetic 15% · Explosive 15%", "shield line");
        Check(HangarCards.ShowsLicenceHint("frigate", false, JObject.Parse("{done:false}")) && !HangarCards.ShowsLicenceHint("frigate", true, JObject.Parse("{done:false}")), "licence hint");
        var c = JObject.Parse("{UP_MAX:3,upCosts:[350,700,1050],HULLS:{interceptor:{hp:480,sh:320,spd:92,turn:3}}}");
        var lo = JObject.Parse("{hull:'interceptor'}");
        var up = JObject.Parse("{hull:1}");
        Check(HangarUpgradePreview.Preview(c, lo, up, "hull") == "Hull 504 → 528 (+24)", "hull preview: " + HangarUpgradePreview.Preview(c, lo, up, "hull"));
        Check(HangarUpgradePreview.Preview(c, lo, null, "shield") == "Shield 320 → 336 (+16)", "shield preview");
        Check(HangarUpgradePreview.Preview(c, lo, null, "engine") == "Speed 101 → 104 m/s · Turn 3.00 → 3.09", "engine preview: " + HangarUpgradePreview.Preview(c, lo, null, "engine"));
        Check(HangarUpgradePreview.Preview(c, lo, null, "cool") == "Weapon heat 100% → 92%", "heat preview");
        Check(HangarUpgradePreview.Preview(c, lo, JObject.Parse("{hull:3}"), "hull") == "", "maxed");
        Check(HangarUpgradePreview.Cost(c, JObject.Parse("{hull:2}"), "hull") == 1050 && HangarUpgradePreview.Cost(c, JObject.Parse("{hull:3}"), "hull") == 0, "cost");
        Check(ExchangeFilters.Tax(100) == 5 && ExchangeFilters.Tax(1) == 1 && ExchangeFilters.Tax(10, 10) == 0, "tax carry");
        var p = ExchangeFilters.Post(false, 10, 21, 1000, 0);
        Check(p.Total == 210 && p.Tax == 11 && p.Debit == 221 && p.CanSubmit, "buy post preview");
        Check(!ExchangeFilters.Post(true, 5, 10, 1000, 4).CanSubmit && ExchangeFilters.Post(true, 4, 10, 1000, 4).CanSubmit, "sell stock");
        Check(!ExchangeFilters.Post(false, 10, 100, 500, 0).CanSubmit, "insufficient credits");
        Check(!ExchangeFilters.Post(false, 0, 100, 500, 0).Valid, "invalid");
        if (cat.HasValues)
        {
            Check(ExchangeFilters.CategoryOf(cat, "wreckLead") == "Salvage", "cat salvage");
            Check(ExchangeFilters.CategoryOf(cat, "hunterGlow") == "Cosmetics", "cat cosmetics");
            Check(ExchangeFilters.CategoryOf(cat, "scrap") == "Materials", "cat materials");
            Check(ExchangeFilters.CategoryOf(cat, (string)((JObject)cat["BAITS"]).Properties().GetEnumerator().Current?.Name ?? "x") != null, "cat bait");
        }
    }
}
