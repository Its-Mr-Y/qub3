using System;
using System.Linq;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.UnityClient;

static class Check
{
    static void Eq<T>(T actual, T expected, string name)
    {
        if (!object.Equals(actual, expected)) throw new Exception(name + ": expected " + expected + ", got " + actual);
    }
    static void Must(bool ok, string name) { if (!ok) throw new Exception(name); }
    static void Main(string[] args)
    {
        var catalog = JObject.Parse(File.ReadAllText(args[0]));
        var empty = new CollectionEntryPresentation(catalog, new JObject());
        Eq(empty.Heading, "Fish log · 0 of 36", "empty total");
        Eq(empty.Sectors.Count, 3, "source sector count");
        Eq(empty.Sectors[0].Heading, "Haven · 0 of 12", "Haven label");
        Eq(empty.Sectors[1].Heading, "The Drift · 0 of 12", "Drift label");
        Eq(empty.Sectors[2].Heading, "Black Rim · 0 of 12", "Rim label");
        foreach (var group in empty.Sectors)
            foreach (var entry in group.Entries)
                Must(!entry.Discovered && entry.Name == "???" && entry.Rarity == null && entry.RarityName == null && entry.Flavor == null && entry.Caught == 0 && entry.Details == "Unknown · Fishing " + entry.FishingLevel,
                    "unknown redaction: " + entry.Id);
        var profile = JObject.Parse("{\"flog\":{\"haven_crumbpod\":1,\"drift_keelwander\":9,\"rim_farwake\":2,\"haven_peachskip\":0,\"haven_pillowfin\":-1,\"rim_hushkite\":\"bad\",\"drift_rivetgill\":null,\"junk_cargo_tab\":100,\"made_up\":88}}");
        var mixed = new CollectionEntryPresentation(catalog, profile);
        Eq(mixed.Heading, "Fish log · 3 of 36", "server species count ignores junk/unknown");
        Eq(mixed.Sectors[0].Heading, "Haven · 1 of 12", "Haven catch");
        Eq(mixed.Sectors[1].Heading, "The Drift · 1 of 12", "Drift catch");
        Eq(mixed.Sectors[2].Heading, "Black Rim · 1 of 12", "Rim catch");
        foreach (var id in new[] { "haven_crumbpod", "drift_keelwander", "rim_farwake" })
        {
            var source = catalog["FISH"][id];
            var entry = mixed.Find(id);
            Must(entry.Discovered && entry.Name == (string)source["n"] && entry.Rarity == (string)source["r"] && entry.Flavor == (string)source["f"] && entry.RarityName == (entry.Rarity == "common" ? "Common" : entry.Rarity == "legendary" ? "Legendary" : "UNKNOWN") && entry.Caught == (long)profile["flog"][id], "source metadata " + id);
            Must(entry.Details.Contains(entry.Flavor), "flavor included " + id);
        }
        foreach (var id in new[] { "haven_peachskip", "haven_pillowfin", "rim_hushkite", "drift_rivetgill" })
            Must(!mixed.Find(id).Discovered && !mixed.Find(id).Caption.Contains((string)catalog["FISH"][id]["n"]), "unlogged hidden " + id);
        Must(mixed.Find("junk_cargo_tab") == null && mixed.Find("made_up") == null, "no junk or fabricated species in FISH_KEYS");
        var changed = new CollectionEntryPresentation(catalog, JObject.Parse("{\"flog\":{\"haven_peachskip\":1}}"));
        Must(changed.Find("haven_peachskip").Discovered && !mixed.Find("haven_peachskip").Discovered, "server revision reveals, no local unlock");
        Eq(new CollectionEntryPresentation(catalog, null).Discovered, 0, "null profile");
        Must(CollectionEntryPresentation.Instructions.StartsWith("Craft Mk I at the Hub with 2 Ferrite plates"), "original instructions");
        Console.WriteLine("PASS 36 fish, 3 sector totals, empty/mixed/revision, unknown disclosure denial, original flavor/instructions");
    }
}
