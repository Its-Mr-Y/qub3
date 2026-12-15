using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;

internal static class Program
{
    static int assertions;
    static readonly JArray Keys = new JArray("scrap");
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("Station buy-fill assertion: " + message);
        assertions++;
    }
    static JObject Row(long price = 1, long left = 1, long prior = 19) => new JObject
    {
        ["id"] = "other-buy", ["item"] = "scrap", ["side"] = "buy", ["mine"] = false,
        ["price"] = price, ["left"] = left, ["filledGross"] = prior, ["until"] = 2000,
    };
    static JObject Profile(long seq = 0) => new JObject
    {
        ["cargo"] = new JObject { ["scrap"] = 0 }, ["vault"] = new JObject { ["scrap"] = 4 },
        ["credits"] = 350, ["tradeSeq"] = seq,
    };
    static void Main()
    {
        var cases = new (long price, long units, long prior, long floor)[] {
            (1, 1, 0, 0), (1, 1, 1, 1), (1, 1, 19, 1), (1, 1, 20, 0),
            (3, 7, 19, 20), (9, 2, 19, 17), (1000000, 10000, 77, 9500000000),
        };
        foreach (var c in cases)
        {
            var row = Row(c.price, c.units, c.prior);
            var q = Station.QuoteFill(row, c.units, 1000, Keys);
            Check(q.Allowed && q.Gross == c.price * c.units && q.Proceeds == c.floor
                && q.Tax == q.Gross - c.floor, "cumulative rounding " + c);
            var request = q.Request;
            Check(JToken.DeepEquals(request, Station.FillRequest(row, c.units, 1000, Keys))
                && request["minProceeds"]?.Type == JTokenType.Integer
                && (long)request["minProceeds"] == c.floor && (long)request["n"] == c.units
                && (string)request["id"] == "other-buy", "quote and intent share exact row " + c);
        }
        var original = Row();
        var bound = Station.QuoteFill(original, 1, 1000, Keys);
        original["id"] = "different-order"; original["filledGross"] = 20;
        Check((string)bound.Request["id"] == "other-buy" && (long)bound.Request["minProceeds"] == 1,
            "quote request is detached from later changes to received row");
        var clone = bound.Request; clone["minProceeds"] = 0;
        Check((long)bound.Request["minProceeds"] == 1, "UI cannot mutate quote-owned request");
        var sell = Row(); sell["side"] = "sell"; sell.Remove("filledGross");
        var purchase = Station.QuoteFill(sell, 1, 1000, Keys);
        Check(purchase.Allowed && purchase.Gross == 1 && purchase.Tax == 0
            && purchase.Request["minProceeds"] == null, "buying from sell order sends gross without floor");
        var bad = new List<JObject>();
        void Invalid(string reason, Action<JObject> change)
        {
            var r = Row(); change(r); bad.Add(r);
            Check(!Station.QuoteFill(r, 1, 1000, Keys).Allowed
                && Station.FillRequest(r, 1, 1000, Keys) == null, "malformed " + reason + " refuses");
        }
        Invalid("missing filledGross", x => x.Remove("filledGross"));
        foreach (JToken v in new JToken[] { new JValue(-1), new JValue("19"), new JValue(1.5),
            new JValue(true), JValue.CreateNull(), new JValue(9007199254740992L),
            new JValue(9223372036854775807L) })
            Invalid("filledGross " + v, x => x["filledGross"] = v);
        Invalid("unsafe gross sum", x => x["filledGross"] = 9007199254740991L);
        Invalid("missing id", x => x.Remove("id"));
        Invalid("numeric id", x => x["id"] = 12);
        Invalid("empty id", x => x["id"] = "  ");
        Invalid("own row", x => x["mine"] = true);
        Invalid("missing mine", x => x.Remove("mine"));
        Invalid("string mine", x => x["mine"] = "false");
        Invalid("missing side", x => x.Remove("side"));
        Invalid("bad side", x => x["side"] = "other");
        Invalid("unknown item", x => x["item"] = "not-in-catalog");
        Invalid("numeric item", x => x["item"] = 4);
        Invalid("zero price", x => x["price"] = 0);
        Invalid("big price", x => x["price"] = 1000001);
        Invalid("price string", x => x["price"] = "1");
        Invalid("zero left", x => x["left"] = 0);
        Invalid("big left", x => x["left"] = 10001);
        Invalid("missing until", x => x.Remove("until"));
        Invalid("invalid until", x => x["until"] = "2000");
        Invalid("out-of-range until", x => x["until"] = 253402300800000L);
        Invalid("expired", x => x["until"] = 1000);
        Invalid("explicit sell gross malformed", x => { x["side"] = "sell"; x["filledGross"] = "0"; });
        Check(!Station.QuoteFill(Row(), 0, 1000, Keys).Allowed
            && !Station.QuoteFill(Row(1, 10001), 10001, 1000, Keys).Allowed
            && !Station.QuoteFill(Row(), 2, 1000, Keys).Allowed
            && !Station.QuoteFill(Row(), 1, 1000, new JArray()).Allowed,
            "quantity/available/cap/catalog bounds fail closed");
        var station = new Station();
        station.Negotiate(JObject.Parse("{minor:12,features:['hub-services'],catalogHash:'same'}"), "same");
        station.Accept(new JObject { ["t"] = "welcome", ["prof"] = Profile() });
        var valid = Station.QuoteFill(Row(), 1, 1000, Keys).Request;
        Check(!station.TryRequest(valid, false, true, 0, out _)
            && !station.TryRequest(valid, false, true, 0, out _, canPlotInSector: true)
            && !station.TryRequest(valid, true, false, 0, out _), "docked and connected gates unchanged");
        var plot = new JObject { ["t"] = "workshopItem", ["action"] = "plot", ["item"] = "wreckLead" };
        Check(!station.TryRequest(plot, false, true, 0, out _, canPlotInSector: false),
            "undocked Drift wreck plot requires live sector+alive scope");
        Check(!station.TryRequest(new JObject { ["t"] = "workshopItem", ["action"] = "unlock", ["item"] = "hunterGlow" },
            false, true, 0, out _, canPlotInSector: true),
            "undocked exemption never allows other workshopItem actions");
        Check(station.TryRequest(valid, true, true, 1, out var wire)
            && wire.ToString(Newtonsoft.Json.Formatting.None) == "{\"t\":\"postOrder\",\"action\":\"fill\",\"id\":\"other-buy\",\"n\":1,\"minProceeds\":1,\"seq\":1}",
            "exact native wire retains floor and adds server sequence");
        Check(!station.TryRequest(valid, true, true, 2, out _), "pending fill refuses duplicate");
        station.Accept(new JObject { ["t"] = "prof", ["prof"] = Profile() });
        var cg = Profile(); cg["t"] = "cg"; station.Accept(cg);
        station.Accept(new JObject { ["t"] = "note", ["msg"] = "Unrelated" });
        Check(station.PendingRequest && station.PendingTrade && !station.RecoveryRequired,
            "unrelated same-sequence frames do not acknowledge fill");
        station.Tick(10);
        cg["tradeSeq"] = 1; station.Accept(cg);
        Check(station.RecoveryRequired && !station.TryRequest(valid, true, true, 11, out _)
            && station.Receipt == null, "late cg after timeout cannot fabricate success or retry");
        station.Reset(); station.Negotiate(JObject.Parse("{minor:12,features:['hub-services'],catalogHash:'same'}"), "same");
        station.Accept(new JObject { ["t"] = "welcome", ["prof"] = Profile(1) });
        Check(!station.RecoveryRequired && station.Note.Contains("Reconnected"),
            "new accepted profile refreshes unknown result without receipt");
        Console.WriteLine("PASS " + assertions + " actual Station buy-fill source assertions; no socket/player acceptance");
    }
}
