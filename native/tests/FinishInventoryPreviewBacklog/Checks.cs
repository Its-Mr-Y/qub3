using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static int assertions;
    static void Eq<T>(T got, T want, string label)
    { assertions++; if (!Equals(got, want)) throw new Exception(label + ": " + got + " != " + want); }
    static void Main(string[] args)
    {
        if (args.Length != 2) throw new Exception("Catalog and source oracle fixture required");
        var catalog = JObject.Parse(File.ReadAllText(args[0]));
        var oracle = JObject.Parse(File.ReadAllText(args[1]));
        Eq(FinishInventoryPresentation.CatalogHash, (string)oracle["sha"], "pinned shared");
        var profile = (JObject)oracle["profile"];
        var before = profile.ToString(Newtonsoft.Json.Formatting.None);
        Eq(FinishInventoryPresentation.TryBuild(catalog, profile, out var state), true, "accepted profile");
        var items = (JArray)oracle["items"];
        Eq(state.Items.Count, items.Count, "items");
        Eq(state.PreviewOptions.Count, 56, "all finishes previewable");
        for (int i = 0; i < items.Count; i++)
        {
            var e = items[i]; var a = state.Items[i]; string prefix = (string)e["id"];
            Eq(a.Id, prefix, prefix+".id"); Eq(a.Name, (string)e["name"],prefix+".name");
            Eq(a.Kind,(string)e["kind"],prefix+".kind"); Eq(a.Count,(long)e["count"],prefix+".count");
            Eq(a.Tier,(string)e["tier"],prefix+".tier"); Eq(a.Rarity,(string)e["rarity"],prefix+".rarity");
            Eq(a.Swatch,(string)e["swatch"],prefix+".swatch");Eq(a.Detail,(string)e["detail"],prefix+".detail");
            Eq(a.Action,(string)e["action"],prefix+".action"); Eq(a.State,(string)e["state"],prefix+".state");
            Eq(a.Collected,(bool)e["collected"],prefix+".collected");
            Eq(a.CanRequest,(bool)e["request"],prefix+".request");
            Eq(a.CanPreview,(bool)e["preview"],prefix+".preview");
        }
        foreach (var e in (JArray)oracle["previews"])
        {
            string id = (string)e["id"];
            foreach (string slot in new[] { "paint", "trim" })
            {
                Eq(FinishInventoryPresentation.TryPreview(catalog, profile, id, slot, out var p),true,id+slot);
                Eq(p.Id,id,id+".previewId"); Eq(p.Slot,slot,id+".slot");
                Eq(p.Loadout.ToString(Newtonsoft.Json.Formatting.None),
                    e[slot == "paint" ? "hull" : slot].ToString(Newtonsoft.Json.Formatting.None),id+".copy");
                Eq(p.FinishName, (string)catalog["FINISHES"]?[id]?["finishName"],id+".surface");
                Eq(p.HullName, (string)catalog["HULLS"]?["fighter"]?["name"],id+".hull");
                Eq((string)p.Loadout["skin"], "", id+".noGardenSkin");
            }
        }
        Eq(profile.ToString(Newtonsoft.Json.Formatting.None),before,"accepted vault/loadout never mutated");
        foreach (string id in new[] { "future", "mineralCase", "hunterGlow", "wreckLead", null })
            Eq(FinishInventoryPresentation.TryPreview(catalog, profile, id,"paint",out _),false,"withhold "+id);
        Eq(FinishInventoryPresentation.TryPreview(catalog,profile,"mineralCase1","gearPaint",out _),false,"only hull/trim");
        // Accepted revision removes finish; old selection cannot survive or predict another item.
        var changed = (JObject)profile.DeepClone(); changed["vault"]["mineralCase1"] = 0;
        foreach (var token in ((JArray)changed["finishes"]).ToArray())
            if ((string)token == "mineralCase1") { token.Remove(); break; }
        Eq(FinishInventoryPresentation.TryPreview(catalog,changed,"mineralCase1","paint",out _),false,"revoked finish");
        // Collected finishes remain available after tradable vault quantity reaches zero.
        changed["vault"]["mineralCase2"] = 0;
        Eq(FinishInventoryPresentation.TryPreview(catalog,changed,"mineralCase2","trim",out _),false,"unowned disabled");
        changed["vault"]["mineralCase1"] = 0;
        ((JArray)changed["finishes"]).Add("mineralCase1");
        Eq(FinishInventoryPresentation.TryPreview(catalog,changed,"mineralCase1","trim",out _),true,"collected still available");
        Eq(FinishInventoryPresentation.TryBuild(catalog,changed,out var after),true,"accepted revision");
        Eq(after.PreviewOptions.Count, 55,"collected preview persists while uncollected removal stays revoked");
        var tampered = (JObject)catalog.DeepClone();tampered["hash"]="new-shared";
        Eq(FinishInventoryPresentation.TryBuild(tampered,profile,out _),false,"unreviewed catalog withheld");
        tampered = (JObject)catalog.DeepClone();tampered["FINISHES"]["mineralCase1"]["index"] = 0;
        Eq(FinishInventoryPresentation.TryPreview(tampered,profile,"mineralCase1","paint",out _),false,"catalog index/key mismatch");
        Eq(FinishInventoryPresentation.TryBuild(null,profile,out _),false,"missing catalog");
        Eq(FinishInventoryPresentation.TryBuild(catalog,null,out _),false,"missing profile");
        Console.WriteLine("finish model PASS " + items.Count + " disclosed keys + 112 previews, " + assertions + " assertions");
    }
}
