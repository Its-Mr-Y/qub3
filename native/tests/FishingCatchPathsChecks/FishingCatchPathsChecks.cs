using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.FishingPolicy;
using Qub3.UnityClient;

static class FishingCatchPathsChecks
{
    static int checks;
    static void Check(bool condition, string name)
    {
        checks++; if (!condition) throw new Exception("Fishing catch regression: " + name);
    }
    static void Reject(Action action, string name)
    {
        bool rejected = false;
        try { action(); } catch (FormatException) { rejected = true; }
        Check(rejected, name);
    }
    static NativeFishingState NewState()
    {
        var result = new NativeFishingState();
        result.Begin(JObject.Parse("{\"ships\":[{\"id\":1}],\"lines\":[]}"),
            new Dictionary<int, RemoteShip> { [1] = new RemoteShip { Id = 1 } });
        return result;
    }
    static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Pass executed original-browser/Node JSON output");
        var oracle = JObject.Parse(File.ReadAllText(args[0]));
        Check((bool)oracle["keepClearsOffer"] && (bool)oracle["wrongTagRetainsOffer"]
            && (bool)oracle["remoteTagRetainsOffer"], "source-executed decision semantics");
        var actions = (JArray)oracle["fieldActions"];
        Check(actions.Count == 9, "source-executed field action matrix");
        Check((string)actions[0]["type"] == "fishTag" && (int)actions[0]["tag"] == 7
            && (string)actions[1]["type"] == "fishMark" && (int)actions[1]["tag"] == 8,
            "original offer precedence and mark request shape");
        for (int i = 2; i < actions.Count; i++)
            Check(!(bool)actions[i]["admitted"] && actions[i]["type"].Type == JTokenType.Null,
                "source field action denied: " + actions[i]["name"]);
        var rows = (JArray)oracle["cards"];
        Check(rows.Count == 4, "four distinct original catch outcomes");
        var fish = NewState();
        foreach (JObject row in rows)
        {
            var receipt = (JObject)row["receipt"];
            string species = (string)receipt["id"];
            Check(FishingCatalog.FishById.TryGetValue(species, out var definition), "installed catalog species");
            fish.Catch(receipt, 1); // actual installed Core, not a copy
            string rendered = FishingCatchCardText.FromReceipt(fish.LastCatch, definition);
            string outcome = rendered.Substring(rendered.IndexOf('\n') + 1);
            Check(rendered.StartsWith((string)row["title"] + ((bool)receipt["first"] ? " · New" : "") + "\n"),
                "source name/first reveal " + species);
            Check(outcome == (string)row["message"], "original fishCatch outcome/level " + species);
            Check(fish.CatchCardPending && fish.Phase.Snapshot == null, "receipt-only card and ended phase");
            int? offered = row["offer"] is JObject offer ? (int?)offer["tag"] : null;
            Check(fish.OfferedTag == offered, "only author-sent peach offer");
            fish.AcknowledgeCard();
            Check(!fish.CatchCardPending, "single UI acknowledgment");
            // Even when interleaved with another species, same/older receipt cannot re-open a card.
            fish.Catch(receipt, 1);
            Check(!fish.CatchCardPending && fish.OfferedTag == offered,
                "duplicate private receipt does not re-open offer/card " + species);
        }
        var older = (JObject)rows[1]["receipt"].DeepClone();
        older["n"] = 1;
        fish.Catch(older, 1);
        Check(!fish.CatchCardPending && fish.OfferedTag == null,
            "stale receipt after newer catch never resurrects offer");
        var latest = (JObject)fish.LastCatch.DeepClone();
        foreach (var bad in new JObject[] {
            new JObject { ["id"] = "unknown" },
            Mutate(latest, "n", 0), Mutate(latest, "xp", "20"),
            Mutate(latest, "kept", "yes"), Mutate(latest, "tag", -1),
        })
        {
            Reject(() => fish.Catch(bad, 1), "malformed receipt refused: " + bad);
            Check(!fish.CatchCardPending && fish.OfferedTag == null,
                "malformed frame does not change presented facts");
        }
        Reject(() => fish.PocketReceived(JObject.Parse("{\"tag\":7,\"p\":[0,0,0]}")),
            "pocket without server trail refused");
        fish.Reset();
        Check(fish.LastCatch == null && fish.OfferedTag == null && !fish.CatchCardPending,
            "disconnect/world reset removes card and offer");
        fish.Catch((JObject)rows[0]["receipt"], 1);
        Check(fish.CatchCardPending && fish.OfferedTag == 7, "new scope may receive first authored receipt");
        // Browser peachTrailStart dismisses its fishcard even when pocket/mark
        // follow in the same received Pump; keep only an accepted matching tag.
        var card = (JObject)fish.LastCatch.DeepClone();
        fish.AcknowledgeCard();
        Check(!FishingCatchCardText.RetiredByTrail(card, fish.RetiredCatchTag),
            "no server trail: accepted catch card stays visible");
        var path = JObject.Parse("{\"tag\":7,\"path\":[[0,0,0],[2,3,4]],\"speed\":16}");
        Reject(() => fish.TrailReceived(Mutate(path, "speed", 0)), "invalid trail cannot dismiss catch card");
        Check(fish.OfferedTag == 7 && fish.RetiredCatchTag == null,
            "malformed trail preserves offer and card");
        var wrong = Mutate(path, "tag", 8);
        fish.TrailReceived(wrong); // Existing Core accepts any well-formed received trail; don't infer its outcome.
        Check(!FishingCatchCardText.RetiredByTrail(card, fish.RetiredCatchTag),
            "unrelated accepted trail does not retire newer catch card");
        fish.TrailReceived(path);
        Check((bool)oracle["trailDismissesCard"] && fish.RetiredCatchTag == 7
            && FishingCatchCardText.RetiredByTrail(card, fish.RetiredCatchTag),
            "matching accepted tag trail retires browser-equivalent card");
        fish.PocketReceived(JObject.Parse("{\"tag\":7,\"p\":[2,3,4]}"));
        fish.Mark(JObject.Parse("{\"rock\":3,\"support\":2,\"p\":[2,3,4],\"by\":\"Synthetic\"}"));
        Check(fish.PocketTag == null && fish.RetiredCatchTag == 7
            && FishingCatchCardText.RetiredByTrail(card, fish.RetiredCatchTag),
            "trail/pocket/mark in one Pump cannot leave card on screen");
        fish.Catch((JObject)rows[1]["receipt"], 1);
        Check(fish.RetiredCatchTag == null && !FishingCatchCardText.RetiredByTrail(fish.LastCatch, fish.RetiredCatchTag),
            "new catch clears old trail's retirement witness");
        fish.Reset();
        Check(fish.RetiredCatchTag == null, "world/scope reset clears retirement witness");
        // Journey reads server flog, Vault reads server vault. Catch alone never
        // writes either; a later accepted prof/cg is the only collection delivery.
        var station = new Station();
        var profile = JObject.Parse("{\"cargo\":{},\"vault\":{},\"flog\":{},\"tradeSeq\":0,\"credits\":0}");
        station.Accept(new JObject { ["t"] = "prof", ["prof"] = (JObject)profile.DeepClone() });
        Check(station.Profile["flog"]?["haven_peachskip"] == null && station.Profile["vault"]?["haven_peachskip"] == null,
            "receipt alone cannot reveal station collection/vault");
        ((JObject)profile["flog"])["haven_peachskip"] = 1;
        ((JObject)profile["cargo"])["haven_peachskip"] = 1;
        station.Accept(new JObject { ["t"] = "prof", ["prof"] = (JObject)profile.DeepClone() });
        Check((int)station.Profile["flog"]["haven_peachskip"] == 1 && station.Profile["vault"]?["haven_peachskip"] == null,
            "accepted profile reveals Journey catch without inventing station vault fish");
        ((JObject)profile["cargo"]).Remove("haven_peachskip");
        ((JObject)profile["vault"])["haven_peachskip"] = 1;
        station.Accept(new JObject { ["t"] = "cg", ["cargo"] = (JObject)profile["cargo"].DeepClone(),
            ["vault"] = (JObject)profile["vault"].DeepClone(), ["flog"] = (JObject)profile["flog"].DeepClone(),
            ["tradeSeq"] = 0, ["credits"] = 0 });
        Check(station.Profile["cargo"]?["haven_peachskip"] == null &&
            (int)station.Profile["vault"]["haven_peachskip"] == 1 &&
            (int)station.Profile["flog"]["haven_peachskip"] == 1,
            "accepted cg changes Vault inventory, Journey log preserved");
        var unsupported = new Game(new Session("http://127.0.0.1:18080", 5));
        Check(!unsupported.FishingScopeCurrent() && !unsupported.FishingRequest("fishTag", 7)
            && !unsupported.FishingRequest("fishKeep", 7) && !unsupported.FishingRequest("fishMark", 7),
            "unsupported protocol cannot send decision/mark");
        FeedbackChecks.Run();
        Console.WriteLine("PASS actual installed Core + HUD catch text/original source " + checks + " checks");
        return 0;
    }
    static JObject Mutate(JObject source, string property, JToken value)
    {
        var result = (JObject)source.DeepClone(); result[property] = value; return result;
    }
}
