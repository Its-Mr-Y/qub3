using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

static class Program
{
    static int checks;
    public static void Need(bool ok, string why)
    {
        checks++;
        if (!ok) throw new Exception(why);
    }
    static JObject catalog;
    static JObject source;
    static JObject FullProfile(JToken receipt) => new JObject {
        ["callsign"] = "Offline identity fixture", ["cargo"] = new JObject(), ["vault"] = new JObject(),
        ["credits"] = 10, ["tradeSeq"] = 0, ["lastRimLoss"] = receipt.DeepClone()
    };
    static JObject Loss(JObject dropped, JObject kept) => new JObject { ["dropped"] = dropped, ["kept"] = kept };
    static void Note(Fixture f, JToken loss, string message = "Your ship was lost in Black Rim.") =>
        f.Put(new JObject { ["t"] = "note", ["msg"] = message, ["loss"] = loss });
    static void CompareSource()
    {
        var f = Environment.GetEnvironmentVariable("QUB3_LOSS_ORACLE");
        if (f == null || !File.Exists(f)) throw new Exception("Missing source-executed loss oracle");
        source = JObject.Parse(File.ReadAllText(f));
        catalog = JObject.Parse(File.ReadAllText("native/Unity/Assets/Resources/service-catalog.json"));
        foreach (JObject row in (JArray)source["rows"])
        {
            var expected = (JObject)row["loss"];
            Need(expected["dropped"] is JObject && expected["kept"] is JObject,
                "original server loss writer produced both inventories");
            var after = (JObject)row["cargoAfter"];
            foreach (var item in ((JObject)expected["dropped"]).Properties())
                Need((int)after[item.Name] == 0, "original server cargo writer cleared " + item.Name);
        }
        foreach (JObject row in (JArray)source["cases"])
        {
            var expected = (JObject)row["expected"];
            using var f2 = new Fixture();
            var loss = row["loss"];
            if (loss?.Type == JTokenType.Object)
                Note(f2, loss.DeepClone());
            if ((string)row["sector"] == "rim")
                f2.Game.Sector = "rim"; // test UI sector visibility; no fabricated cargo.
            var menu = NativeRimLossMenu.For(f2.Game, catalog);
            Need((menu == null) == (bool)expected["hidden"], "source receipt visibility " + row["kind"]);
            if (menu == null) continue;
            Need(menu.Dropped == (string)expected["dropped"], "original dropped format " + row["kind"]);
            Need(menu.Kept == (string)expected["kept"], "original kept format " + row["kind"]);
            Need(NativeRimLossMenu.Heading == "Last Black Rim loss" && NativeRimLossMenu.DroppedLabel == "Dropped in wreck"
                && NativeRimLossMenu.KeptLabel == "Returned with ship", "original DOM label literals");
        }
    }
    static void Lifecycle()
    {
        using var f = new Fixture();
        var data = (JObject)((JObject)((JArray)source["rows"])[0])["loss"];
        var accepted = RimLossReceipt.TryRead(data);
        Need(accepted != null && accepted.Kept.Count == 3 && accepted.Dropped.Count == 2,
            "server writer fitted duplicates and bait, not client restored inventory");
        int notes = 0, leaves = 0;
        f.Game.NoticeAccepted += (_, loss, _, _) => { if (loss) notes++; };
        f.Game.LeftAccepted += () => { leaves++; Need(f.Game.CurrentRimLoss == null,
            "left opens menu before subsequent loss note, not inferred receipt"); };
        f.Put(new JObject { ["t"] = "left" });
        Need(leaves == 1, "server leave observed once");
        Note(f, data.DeepClone());
        var first = f.Game.CurrentRimLoss;
        Need(first != null && notes == 1, "note after left publishes accepted receipt");
        var displayed = NativeRimLossMenu.For(f.Game, catalog);
        Need(displayed.Dropped.Contains("3 × Ferrite") && displayed.Kept.Contains("2 × Cargo Pod I"),
            "source names and fitted duplicate count");
        // Source writer replaces old receipt even with identical note text; old object immutable.
        var next = Loss(new JObject { ["lumen"] = 7 }, new JObject());
        Note(f, next);
        Need(notes == 2 && !ReferenceEquals(first, f.Game.CurrentRimLoss), "same text publishes new receipt");
        Need(first.Dropped[0].Key == "ferrite" && first.Dropped[0].Quantity == 3,
            "first receipt detached and immutable");
        ((JObject)next["dropped"])["lumen"] = 999;
        Need(f.Game.CurrentRimLoss.Dropped[0].Quantity == 7, "original frame mutation cannot rewrite accepted receipt");
        f.Put(new JObject { ["t"] = "note", ["msg"] = "ordinary note" });
        Need(f.Game.CurrentRimLoss.Dropped[0].Quantity == 7, "generic diagnostic note cannot overwrite source receipt");
        f.Game.Sector = "rim";
        Need(f.Game.CurrentRimLoss == null, "outside Hub receipt hidden");
        f.Game.Sector = "hub";
        Need(f.Game.CurrentRimLoss != null, "same pilot Hub shows last accepted loss");
        f.Match(9, true);
        Need(f.Game.CurrentRimLoss != null, "same pilot next Hub world retains accepted loss");
        f.Session.Incoming.Enqueue(new InboundFrame(f.Session.Generation - 1,
            new JObject { ["t"] = "note", ["msg"] = "stale", ["loss"] = Loss(new JObject(), new JObject()) }));
        f.Pump();
        Need(f.Game.CurrentRimLoss.Dropped[0].Quantity == 7, "stale generation note cannot replace receipt");
        f.Game.Reconnect();
        Need(f.Game.CurrentRimLoss == null, "reconnect clears cached source receipt before welcome");
    }
    static void DeathReturnOrder()
    {
        using var f = new Fixture();
        var loss = (JObject)((JObject)((JArray)source["rows"])[0])["loss"];
        f.Put(new JObject {
            ["t"] = "match", ["mid"] = ++f.Mid, ["mode"] = "rim", ["sector"] = "rim", ["you"] = 1,
            ["nativeFlight"] = JObject.Parse(@"{'speed':120,'turn':1.8,'radius':3,'hub':true,'free':0,
                'boosting':false,'handling':{'turn':1,'brake':1}}"),
            ["ships"] = new JArray(Fixture.Info(1, 5), Fixture.Info(2, 15))
        });
        Need(f.Game.Sector == "rim" && f.Game.CurrentRimLoss == null, "authored Rim match is not Hub menu");
        int leaves = 0, losses = 0;
        f.Game.LeftAccepted += () => { leaves++; Need(f.Game.CurrentRimLoss == null,
            "left profile is accepted but Rim receipt remains hidden before Hub match"); };
        f.Game.NoticeAccepted += (_, isLoss, _, _) => { if (isLoss) losses++; };
        f.Put(new JObject { ["t"] = "left", ["prof"] = FullProfile(loss) });
        Need(leaves == 1 && f.Game.CurrentRimLoss == null, "source left before Hub arrival");
        f.Match(11, true);
        Need(NativeRimLossMenu.For(f.Game, catalog)?.Dropped.Contains("3 × Ferrite") == true,
            "same pilot Hub menu can show accepted left profile receipt");
        Note(f, loss.DeepClone());
        Need(losses == 1 && NativeRimLossMenu.For(f.Game, catalog).Dropped.Contains("3 × Ferrite"),
            "source Hub enter then note republishes same loss for menu");
    }
    static void ProfileAndNegatives()
    {
        using var f = new Fixture();
        var row = (JObject)((JObject)((JArray)source["rows"])[1])["loss"];
        f.Put(new JObject { ["t"] = "prof", ["prof"] = FullProfile(row) });
        Need(f.Game.CurrentRimLoss != null && f.Game.CurrentRimLoss.Dropped.Count == 0,
            "accepted same-pilot profile can restore last server loss, empty dropped != unknown");
        Note(f, new JObject { ["dropped"] = new JObject() });
        Need(f.Game.CurrentRimLoss == null, "malformed loss note clears stale receipt");
        f.Put(new JObject { ["t"] = "prof", ["prof"] = FullProfile(row) });
        Need(f.Game.CurrentRimLoss != null, "authoritative full profile restores");
        foreach (JToken bad in new JToken[] {
            new JValue(true), new JValue("oops"), new JValue(2.5),
            new JObject { ["dropped"] = new JObject(), ["kept"] = JValue.CreateNull() },
            Loss(new JObject { ["ferrite"] = -1 }, new JObject()),
            Loss(new JObject { ["ferrite"] = 0.5 }, new JObject()),
            Loss(new JObject { ["ferrite"] = 9007199254740992L }, new JObject()),
            Loss(new JObject { ["\nunsafe"] = 2 }, new JObject()),
            Loss(new JObject { ["toString"] = 2 }, new JObject()),
            new JObject { ["dropped"] = new JObject(), ["kept"] = new JObject(), ["credits"] = 10 },
        }) {
            Note(f, bad);
            Need(f.Game.CurrentRimLoss == null, "unsafe/missing loss withheld; old receipt never displayed: " + bad);
            Need(!f.Game.Fatal, "untrusted receipt never crashes session");
        }
        var order = RimLossReceipt.TryRead(Loss(new JObject {
            ["ordinaryFirst"] = 1, ["2"] = 2, ["ordinarySecond"] = 3, ["1"] = 4
        }, new JObject()));
        Need(order.Dropped[0].Key == "1" && order.Dropped[1].Key == "2"
            && order.Dropped[2].Key == "ordinaryFirst" && order.Dropped[3].Key == "ordinarySecond",
            "Object.entries index-first then stable non-index ordering");
        var keep = Loss(new JObject(), new JObject { ["unknownItem"] = 0 });
        Note(f, keep);
        Need(NativeRimLossMenu.For(f.Game, catalog).Kept == "0 × unknownItem", "explicit zero and unknown key fallback");
        f.Put(new JObject { ["t"] = "prof", ["prof"] = FullProfile(JValue.CreateNull()) });
        Need(f.Game.CurrentRimLoss == null, "explicit authoritative profile null clears receipt");
        Note(f, row.DeepClone());
        f.Session.Generation++;
        Need(f.Game.CurrentRimLoss == null, "generation guard before the next Pump");
        f.Game.Pump(40);
        Need(f.Game.CurrentRimLoss == null, "new transport generation cannot retain receipt");
        f.Session.Connected = false;
        Need(f.Game.CurrentRimLoss == null, "disconnected session cannot expose receipt");
        f.Session.Connected = true;
        // Same pilot restores only through a fresh, accepted server welcome profile.
        f.Put(new JObject { ["t"] = "welcome", ["pid"] = "offline-own-spawn-fixture",
            ["prof"] = FullProfile(row), ["protocol"] = new JObject {
                ["name"] = "qub3-native", ["major"] = 1, ["minor"] = f.Session.RequestedMinor,
                ["features"] = new JArray("sector-travel", "combat-fire", "skill-requests")
            }
        });
        Need(f.Game.CurrentRimLoss != null && f.Game.CurrentRimLoss.Dropped.Count == 0,
            "new generation same-pilot welcome restores authoritative persisted source loss");
        // A full welcome without this property is unknown, never the prior pilot's ledger.
        var withoutLoss = FullProfile(row);
        withoutLoss.Remove("lastRimLoss");
        f.Put(new JObject { ["t"] = "welcome", ["pid"] = "offline-own-spawn-fixture",
            ["prof"] = withoutLoss, ["protocol"] = new JObject {
                ["name"] = "qub3-native", ["major"] = 1, ["minor"] = f.Session.RequestedMinor,
                ["features"] = new JArray("sector-travel", "combat-fire", "skill-requests")
            }
        });
        Need(f.Game.CurrentRimLoss == null, "welcome without a new server receipt clears cached receipt");
        f.Put(new JObject { ["t"] = "prof", ["prof"] = FullProfile(row) });
        f.Game.PilotId = "another pilot";
        Need(f.Game.CurrentRimLoss == null, "accepted receipt never crosses pilot identity");
    }
    static void Main()
    {
        CompareSource();
        Lifecycle();
        DeathReturnOrder();
        ProfileAndNegatives();
        Console.WriteLine("PASS " + checks + " original-server/browser/all-Core loss receipt checks");
    }
}
