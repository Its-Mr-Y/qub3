using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.UnityClient;

static class Check
{
    static void Is(bool ok, string why) { if (!ok) throw new Exception(why); }
    static void Eq<T>(T actual, T expected, string why) { if (!Equals(actual, expected)) throw new Exception(why + " expected " + expected + " got " + actual); }
    static JObject Profile(long xp, JObject vault = null, JObject fit = null, JArray trails = null) => new JObject {
        ["skills"] = new JObject { ["engineering"] = xp }, ["vault"] = vault ?? new JObject(),
        ["fit"] = fit ?? new JObject(), ["owned"] = new JObject { ["trails"] = trails ?? new JArray() }
    };
    static WorkshopRecipePlanner.Recipe Find(WorkshopRecipePlanner.Page page, string id) => page.Cards.FirstOrDefault(c => c.Id == id);
    static void Main(string[] args)
    {
        var catalog = JObject.Parse(File.ReadAllText(args[0]));
        var xp = (JArray)catalog["XP_AT"];
        var vault = JObject.Parse("{\"plate\":10000,\"lens\":10000,\"scrap\":10000,\"ferrite\":50006,\"lumen\":15,\"pyrene\":50,\"core\":10,\"qubite\":100,\"lattice\":10,\"prism\":10,\"hcore\":10,\"circuitry\":50,\"rig1\":1}");
        var fit = JObject.Parse("{\"tool\":\"mlaser2\",\"mod\":\"sboost5\"}");
        var p = new WorkshopRecipePlanner(catalog, Profile((long)xp[60], vault, fit), true);
        Eq(p.EngineeringLevel, 60, "server XP threshold level");
        Eq(WorkshopRecipePlanner.Categories.Length, 7, "all browser categories");
        var tools = p.Plan("tools", false);
        Is(tools.Cards.Count > 0 && tools.Cards[0].Family == "rig", "rig first source sort");
        var laser = tools.Cards.First(c => c.Family == "mlaser");
        Eq(laser.Id, "mlaser2", "fitted tier before owned tier");
        Eq(laser.Versions.Count, 5, "all five Mining Laser tiers");
        Is(laser.Fitted && laser.Status == "Fitted to ship", "fitted-only even with zero in vault");
        Is(!laser.CanQuickFit, "cannot quick-fit fitted-only item without vault inventory");
        var saveTier = p.Plan("tools", false, new Dictionary<string,int> { ["mlaser"] = 5 }).Cards.First(c => c.Family == "mlaser");
        Eq(saveTier.Tier, 5, "explicit tier selection");
        var filtered = p.Plan("tools", true, new Dictionary<string,int> { ["mlaser"] = 5 });
        Is(filtered.Cards.All(c => c.CraftableHere), "craftable-now excludes engineering/material denials");
        var first = new WorkshopRecipePlanner(catalog, Profile((long)xp[5], new JObject { ["plate"] = 12, ["lens"] = 4 }), true);
        Is(first.Plan("tools", true).Cards.Any(c => c.Id == "mlaser2"), "starter Mk II craftable from accepted vault");
        Is(!first.Plan("tools", true).Cards.Any(c => c.Id == "mlaser3"), "unaffordable/higher tier filtered");
        Is(!first.Plan("tools", false).Cards.First(c => c.Family == "mlaser").CanRefineMissing, "no refinable ore: shortcut hidden");
        var missing = new WorkshopRecipePlanner(catalog, Profile((long)xp[5], new JObject { ["ferrite"] = 60 }), true);
        laser = missing.Plan("tools", false).Cards.First(c => c.Family == "mlaser");
        Is(laser.Materials.Any(x => x.Id == "plate" && x.Owned == 0 && x.Needed == 12 && x.Missing == 12), "owned/required/missing material row");
        Is(laser.CanRefineMissing && laser.Status == "Materials needed" && !laser.CraftableHere, "refine shortcut not automatic craft");
        Is(!missing.CanCraft("invented") && !missing.CanQuickFit("invented", "gun1") && !missing.CanRefine("invented", 1), "unknown request denial");
        Is(!new WorkshopRecipePlanner(catalog, Profile((long)xp[5], JObject.Parse("{\"plate\":12,\"lens\":4}")), false).CanCraft("mlaser2"), "undocked cannot craft");
        // A full hold does not fund a Workshop job. Test live recipe data, not a duplicate cost table.
        var parts = (JObject)catalog["CRAFT"]["cargo2"]["cost"].DeepClone();
        parts.Remove("liquidNitrogen");
        parts["gas_nitrogen"] = 2;
        var coolant = Profile((long)xp[15], parts);
        coolant["cargo"] = new JObject { ["gas_nitrogen"] = 7, ["liquidNitrogen"] = 1 };
        var cold = new WorkshopRecipePlanner(catalog, coolant, true);
        var modules = cold.Plan("modules", false, new Dictionary<string, int> { ["cargo"] = 2 });
        var pod = modules.Cards.Single(c => c.Id == "cargo2");
        Is(!cold.CanCraft("cargo2") && !cold.CanRefine("liquidNitrogen", 1), "no credit for undocked cargo");
        Is(modules.GasRefiningHint(pod) == "3 Nitrogen → 1 Liquid Nitrogen", "show conversion before first batch");
        parts["gas_nitrogen"] = 6;
        var ready = new WorkshopRecipePlanner(catalog, coolant, true);
        Is(ready.CanRefine("liquidNitrogen", 2) && !ready.CanRefine("liquidNitrogen", 3), "nitrogen batch limit");
        parts["liquidNitrogen"] = 1;
        Is(new WorkshopRecipePlanner(catalog, coolant, true).CanCraft("cargo2"), "pod available after refining");
        Is(new WorkshopRecipePlanner(catalog, Profile(0, new JObject { ["plate"] = 2, ["lens"] = 1 }), true).CanCraft("scoop1"),
            "starter scoop has no gas dependency");
        var owned = new WorkshopRecipePlanner(catalog, Profile((long)xp[60], vault, new JObject()), true);
        Is(owned.CanQuickFit("rig1", "tool") && !owned.CanQuickFit("rig1", "gun1"), "quick-fit compatible slot only");
        var guns = owned.Plan("weapons", false).Cards.First(c => c.FitSlots.Count == 2);
        Is(guns.FitSlots.SequenceEqual(new[] { "gun1", "gun2" }), "two gun slots source order");
        foreach (var name in WorkshopRecipePlanner.Categories) Is(p.Plan(name, false).Cards.Count > 0, "category nonempty " + name);
        Is(p.Plan("components", false).Cards.Any(c => c.Id == "lattice" && c.Part && c.Yield == 1), "component category");
        Is(p.Plan("bait", false).Cards.Any(c => c.Yield == 10 && c.Part), "bait batch yield not ten craft requests");
        Is(p.Plan("finishes", false).Cards.Any(c => c.Part), "finish category");
        var trail = p.Plan("trails", false).Cards.First();
        Is(trail.Trail && trail.FitSlots.Count == 0 && trail.Status == "Ready to craft", "trail permanent unlock not fit");
        var learned = new WorkshopRecipePlanner(catalog, Profile((long)xp[60], vault, fit, new JArray(trail.Id)), true);
        Is(learned.Plan("trails", false).Cards.Any(c => c.Id == trail.Id && c.Status == "Unlocked"), "accepted learned trail state");
        Is(!learned.CanCraft(trail.Id) && learned.Plan("trails", true).Cards.All(c => c.Id != trail.Id), "no repeated learned trail request");
        var refill = p.Refineries().First(r => r.Id == "plate");
        Eq(refill.Maximum, 10000, "server per-request cap");
        Is(refill.AllIsCapped && refill.Choices.SequenceEqual(new [] { 1,10,10000 }), "one ten capped-all, no invented multiple requests");
        Is(!p.CanRefine("plate", 10001) && p.CanRefine("plate", 10), "cap deny and accepted quantity");
        var ten = new WorkshopRecipePlanner(catalog, Profile(0, JObject.Parse("{\"ferrite\":50}")), true).Refineries().First(r => r.Id == "plate");
        Is(ten.Choices.SequenceEqual(new [] {1,10}) && !ten.AllIsCapped, "no duplicate ten/all selection");
        var zero = new WorkshopRecipePlanner(catalog, Profile(0), true);
        Is(zero.Plan("tools", true).Empty && zero.Plan("trails", true).Empty, "empty craftable / show-all model");
        Eq(zero.Refineries().First(r=>r.Id=="plate").Maximum, 0, "empty vault denies refine");
        var ui = new NativeWorkshopRecipes();
        var clicks = new HashSet<string>();
        Func<string,string,float,bool> nav = (id,caption,width) => clicks.Remove(id);
        Func<string,string,bool,float,bool> button = (id,caption,enabled,width) => enabled && clicks.Remove(id);
        Action<string,bool> label = (_,__) => {};
        var full = Profile((long)xp[60], vault, fit);
        clicks.Add("workshop:category:trails");ui.Draw(catalog,full,22,true,false,label,nav,button);
        Eq(ui.Category,"trails","category selection persists");
        clicks.Add("workshop:craft:"+trail.Id);
        var intent=ui.Draw(catalog,full,22,true,false,label,nav,button);
        Is(intent != null && intent.Operation=="craft" && intent.Item==trail.Id && intent.ProfileRevision==22, "craft request only, version stamped");
        clicks.Add("workshop:craft:"+trail.Id);
        Is(ui.Draw(catalog,full,23,true,true,label,nav,button)==null, "pending request not retried");
        clicks.Add("workshop:craftable");ui.Draw(catalog,Profile(0),24,true,true,label,nav,button);
        Is(ui.CraftableOnly, "navigation permitted pending");
        clicks.Add("workshop:show-all");ui.Draw(catalog,Profile(0),24,true,true,label,nav,button);
        Is(!ui.CraftableOnly, "show all from empty state");
        clicks.Add("workshop:refine");ui.Draw(catalog,full,25,true,false,label,nav,button);
        clicks.Add("workshop:refine:plate");
        intent=ui.Draw(catalog,full,25,true,false,label,nav,button);
        Is(intent!=null && intent.Operation=="refine" && intent.Quantity==10000 && intent.ProfileRevision==25, "capped accepted-vault refinery intent");
        clicks.Add("workshop:refine:plate");
        Is(ui.Draw(catalog,Profile(0),26,true,false,label,nav,button)==null, "revision with no ore blocks stale quantity");
        // Source default/fallback selection and owned component caption obey accepted data only.
        var filteredTier = first.Plan("tools", true, new Dictionary<string,int> { ["mlaser"] = 5 });
        Eq(filteredTier.Cards.First(c => c.Family == "mlaser").Tier, 1, "saved tier hidden by craftable filter falls back to first available");
        var component = p.Plan("components", false).Cards.First(c => c.Id == "lattice");
        Is(component.Owned > 0 && component.Status == "Ready to craft", "craftable owned component shows craft-ready browser caption");
        var limited = new WorkshopRecipePlanner(catalog, Profile(0, JObject.Parse("{\"ferrite\":12}")), true)
            .Refineries().First(r => r.Id == "plate");
        Is(limited.Maximum == 2 && limited.Choices.SequenceEqual(new [] {1,2}), "partial quantity only 1 / all");
        var prep = new NativeWorkshopRecipes();
        var missingProfile = Profile((long)xp[5], new JObject { ["ferrite"] = 60 });
        clicks.Add("workshop:to-refine:mlaser2");
        Is(prep.Draw(catalog, missingProfile, 31, true, false, label, nav, button) == null && prep.Refining,
            "refine shortcut navigates, never crafts/refines optimistically");
        var gunVault = (JObject)vault.DeepClone();
        gunVault["plaser1"] = 1;
        var gunProfile = Profile((long)xp[60], gunVault);
        var equipUi = new NativeWorkshopRecipes();
        clicks.Add("workshop:category:weapons");
        equipUi.Draw(catalog, gunProfile, 41, true, false, label, nav, button);
        clicks.Add("workshop:fit-slot:plaser1:gun2");
        equipUi.Draw(catalog, gunProfile, 41, true, false, label, nav, button);
        clicks.Add("workshop:quick-fit:plaser1");
        intent = equipUi.Draw(catalog, gunProfile, 41, true, false, label, nav, button);
        Is(intent != null && intent.Operation == "fit" && intent.Item == "plaser1" && intent.Slot == "gun2" && intent.ProfileRevision == 41,
            "primary/secondary quick-fit returns chosen slot intent only");
        gunVault["plaser1"] = 0;
        clicks.Add("workshop:quick-fit:plaser1");
        Is(equipUi.Draw(catalog, Profile((long)xp[60], gunVault), 42, true, false, label, nav, button) == null,
            "accepted revision removes quick-fit action when vault lacks item");
        // GUI delegates are inert in this test; nothing mutates an accepted profile.
        Eq((long)vault["ferrite"], 50006L, "no local refine debit");
        Is(JToken.DeepEquals(full["vault"], vault), "no local crafting/fit grant");
        Console.WriteLine("PASS Workshop source catalog families1..5, seven categories, materials/refine cap, status/fit/trails, guarded intents");
    }
}
