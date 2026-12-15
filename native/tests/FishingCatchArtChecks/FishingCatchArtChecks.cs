using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

static class FishingCatchArtChecks
{
    static int checks;
    static void Check(bool ok, string name) { checks++; if (!ok) throw new Exception("Fishing catch art: " + name); }
    static JObject Clone(JObject source) => (JObject)source.DeepClone();
    static int Main(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("Need executed JS source oracle, original service and art exports");
        var oracle = JObject.Parse(File.ReadAllText(args[0]));
        var service = JObject.Parse(File.ReadAllText(args[1]));
        var art = JObject.Parse(File.ReadAllText(args[2]));
        var cases = (JArray)oracle["cases"];
        Check(cases.Count == 45 && (bool)oracle["unknownSpeciesIgnored"], "all source species and original unknown denial");
        var fish = new NativeFishingState();
        foreach (JObject row in cases)
        {
            string id = (string)row["id"];
            var receipt = new JObject { ["id"] = id, ["xp"] = (int)row["xp"],
                ["kept"] = (string)row["rarity"] != "junk", ["junk"] = (string)row["rarity"] == "junk",
                ["first"] = true, ["lvl"] = 0, ["n"] = 1,
                ["tag"] = id == "haven_peachskip" ? new JValue(7) : JValue.CreateNull() };
            fish.Catch(receipt, 1); // actual installed Core accepts the synthetic private receipt
            Check(fish.CatchCardPending && (string)fish.LastCatch["id"] == id,
                "actual Core accepted this authored source species " + id);
            fish.AcknowledgeCard();
            Check(FishingCatchArtFacts.TryRead(fish.LastCatch, service, art, out var fact), "source-bound species " + id);
            Check(fact.Id == id && fact.Id == (string)row["artId"] && (int)row["px"] == 72,
                "browser fishSprite binds exact ID and 72px original voxel render " + id);
            Check(fact.Name == (string)row["name"] && fact.Rarity == (string)row["rarity"]
                && fact.Sector == (string)row["sector"] && fact.SectorName == (string)row["sectorName"]
                && fact.Level == (int)row["level"], "original species metadata " + id);
            Check(fact.Flavor == (string)row["flavor"] && fact.Description == (string)row["description"],
                "source original f/x text, not guessed lore " + id);
            Check(fact.TitleColor == (string)row["color"] && fact.Subtitle == (string)row["subtitle"]
                && (fact.Rarity == "junk" || fact.Price == (int)row["price"]), "original rarity/subtitle/price " + id);
        }
        var peach = new JObject { ["id"] = "haven_peachskip" };
        Check(!FishingCatchArtFacts.TryRead(new JObject { ["id"] = "unknown_fish" }, service, art, out _),
            "unknown receipt cannot render arbitrary species art");
        Check(!FishingCatchArtFacts.TryRead(peach, null, art, out _)
            && !FishingCatchArtFacts.TryRead(peach, service, null, out _), "missing catalog cannot guess art/lore");
        var brokenService = Clone(service); brokenService["FISH"] = new JValue("wrong container");
        Check(!FishingCatchArtFacts.TryRead(peach, brokenService, art, out _), "malformed catalog container refused");
        var brokenArt = Clone(art); brokenArt["models"] = new JArray();
        Check(!FishingCatchArtFacts.TryRead(peach, service, brokenArt, out _), "malformed model container refused");
        var wrong = Clone(art);
        ((JObject)wrong["models"])["haven_peachskip"] = wrong["models"]["junk_cargo_tab"].DeepClone();
        Check(!FishingCatchArtFacts.TryRead(peach, service, wrong, out _),
            "wrong-species source voxel model must never be paired with Peachskip text");
        foreach (var key in new[] { "name", "sector", "rarity", "asset", "size" })
        {
            wrong = Clone(art); ((JObject)wrong["models"]["haven_peachskip"])[key] = "wrong";
            Check(!FishingCatchArtFacts.TryRead(peach, service, wrong, out _), "art identity mismatch " + key);
        }
        foreach (var key in new[] { "n", "s", "r", "l", "f", "x", "z" })
        {
            var damaged = Clone(service); ((JObject)damaged["FISH"]["haven_peachskip"])[key] = JValue.CreateNull();
            Check(!FishingCatchArtFacts.TryRead(peach, damaged, art, out _), "source catalog missing field " + key);
        }
        var mismatched = Clone(service);
        ((JObject)mismatched["FISH"])["haven_peachskip"] = mismatched["FISH"]["junk_cargo_tab"].DeepClone();
        Check(!FishingCatchArtFacts.TryRead(peach, mismatched, art, out _), "wrong-species text is denied");
        foreach (var price in new JToken[] { new JValue("4"), new JValue(-1), new JValue(2147483648L),
            new JValue(System.Numerics.BigInteger.Parse("999999999999999999999999999999999")) })
        {
            mismatched = Clone(service); ((JObject)mismatched["fishPrices"])["haven_peachskip"] = price;
            Check(!FishingCatchArtFacts.TryRead(peach, mismatched, art, out _), "invalid price withheld " + price);
        }
        var oversized = Clone(service);
        ((JObject)oversized["FISH"]["haven_peachskip"])["l"] =
            new JValue(System.Numerics.BigInteger.Parse("999999999999999999999999999999999"));
        Check(!FishingCatchArtFacts.TryRead(peach, oversized, art, out _), "oversized source level refused");
        foreach (var wh in new[] { (1280, 720), (640, 360), (320, 240), (200, 180) })
        {
            int w = wh.Item1, h = wh.Item2;
            Check(FishingCatchCardLayout.TryFor(w, h, out var card, out var tag, out var keep, out var mark),
                "small native viewport has card/action layout " + w + "x" + h);
            Check(card.X >= 0 && card.Right <= w && card.Y >= 0 && card.Height >= 48 && card.Bottom + 8 <= tag.Y,
                "card scroll rect within viewport and above controls " + w + "x" + h);
            Check(FishingCatchCardLayout.ContentWidth(card) > 84
                && FishingCatchCardLayout.ContentWidth(card) <= card.Width - 32,
                "text/sprite fit beside vertical scrollbar without horizontal clipping");
            Check(tag.X >= 0 && tag.Right + 8 <= keep.X && keep.Right <= w && keep.Bottom <= h
                && mark.X >= 0 && mark.Right <= w && mark.Bottom <= h, "Tag/Keep/Mark usable without overlap");
            if (w < 260) Check(tag.Height >= 60 && keep.Height >= 60,
                "narrow viewport preserves three wrapped decision-label lines");
        }
        Check(!FishingCatchCardLayout.TryFor(160, 100, out _, out _, out _, out _),
            "unusable viewport fails closed instead of drawing buttons outside screen");
        Console.WriteLine("PASS actual installed Core + source-exported catch art/text/layout " + checks + " checks");
        return 0;
    }
}
