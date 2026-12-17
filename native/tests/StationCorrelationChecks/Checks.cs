using System;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;

// station-correlation client checks (no sockets): offer/admit/strip, cdone matching, err, bad-cid, disconnect.
static class Checks
{
    static int count;
    static void Check(bool yes, string name) { count++; if (!yes) throw new Exception("FAIL " + name); }
    static JObject Welcome(bool corr, int minor = 12)
    {
        var features = new JArray("hub-flight", "account-cookie", "world-chunks", "ack-replay", "hub-docking",
            "hub-services", "account-naming", "sector-travel", "combat-fire", "skill-requests", "fishing-intent",
            "mining-intent", "sector-social", "competitive-match", "salvage-intent", "race-intent", "tutorial-intent");
        if (minor == 13) features.Add("ship-trial");
        if (corr) features.Add("station-correlation");
        return new JObject { ["t"] = "welcome", ["chatDisabled"] = false,
            ["protocol"] = new JObject { ["name"] = "qub3-native", ["major"] = 1, ["minor"] = minor, ["features"] = features } };
    }
    static void NormC(JObject w, bool offered) =>
        typeof(Session).GetMethod("NormalizeCorrelationWelcome", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { w, offered });
    static void NormT(JObject w, bool offered) =>
        typeof(Session).GetMethod("NormalizeTrialWelcome", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { w, offered });
    static bool Tutorial(JObject w) =>
        (bool)typeof(Session).GetMethod("TutorialWelcome", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { w });
    static JObject Prof() => JObject.Parse("{cargo:{scrap:0},vault:{scrap:4},credits:350,tradeSeq:0}");
    static Station Open(bool admit)
    {
        var s = new Station();
        s.Negotiate(JObject.Parse("{minor:12,features:['hub-services'],catalogHash:'h'}"), "h");
        s.Accept(new JObject { ["t"] = "welcome", ["prof"] = Prof() });
        s.NegotiateCorrelation(admit);
        return s;
    }
    static JObject Send(Station s, string t, double now = 0)
    {
        Check(s.TryRequest(new JObject { ["t"] = t, ["item"] = "x" }, true, true, now, out var wire), "send " + t);
        return wire;
    }
    static JObject Done(string cid, bool err = false) { var d = new JObject { ["t"] = "cdone", ["cid"] = cid }; if (err) d["err"] = true; return d; }

    static void Main()
    {
        // offer / admit / strip
        var w = Welcome(true); NormC(w, true);
        Check((bool?)w["correlationAdmitted"] == true, "admit flag");
        Check(!w["protocol"]["features"].ToString().Contains("station-correlation"), "stripped");
        Check(Tutorial(w), "stripped welcome passes exact 1.12 check");
        var w13 = Welcome(true, 13); NormC(w13, true); NormT(w13, true);
        Check((bool?)w13["correlationAdmitted"] == true && (bool?)w13["trialAdmitted"] == true && Tutorial(w13), "both caps stripped");
        var nocap = Welcome(false); NormC(nocap, true);
        Check(nocap["correlationAdmitted"] == null && Tutorial(nocap), "legacy server: no flag");
        var spoof = Welcome(false); spoof["correlationAdmitted"] = true; NormC(spoof, true);
        Check(spoof["correlationAdmitted"] == null, "spoof marker discarded");
        var unoffered = Welcome(true); NormC(unoffered, false);
        Check(unoffered["correlationAdmitted"] == null && unoffered["protocol"]["features"].ToString().Contains("station-correlation"), "unoffered untouched");
        Check(new Session("https://example.invalid", 12).OfferCorrelation && !new Session("https://example.invalid", 11).OfferCorrelation, "offer only on 1.12");

        // legacy fallback unchanged
        var L = Open(false);
        var lw = Send(L, "craft");
        Check(lw["cid"] == null && L.RecoveryRequired && L.PendingCid == null, "legacy: no cid, recovery lock");
        L.Accept(Done("zzz"));
        Check(L.RecoveryRequired, "legacy: cdone ignored");

        // correlated: match unlocks
        var S = Open(true);
        var wire = Send(S, "craft");
        string cid = (string)wire["cid"];
        Check(cid != null && cid.Length <= 32 && System.Text.RegularExpressions.Regex.IsMatch(cid, "^[A-Za-z0-9_.:-]+$"), "cid format");
        Check(!S.RecoveryRequired && S.PendingRequest, "pending, not recovery");
        Check(!S.TryRequest(new JObject { ["t"] = "craft" }, true, true, 1, out _), "locked while pending");
        S.Accept(new JObject { ["t"] = "prof", ["prof"] = Prof(), ["cid"] = cid });
        Check(S.PendingRequest, "prof alone does not unlock");
        S.Accept(Done("other")); S.Accept(Done("")); S.Accept(new JObject { ["t"] = "cdone" });
        Check(S.PendingRequest, "wrong/unknown cdone ignored");
        S.Accept(Done(cid));
        Check(!S.PendingRequest && !S.CommandError, "matching cdone unlocks");
        var w2 = Send(S, "buy");
        Check((string)w2["cid"] != cid, "fresh cid per command");
        S.Accept(Done(cid)); // stale/duplicate of the first
        Check(S.PendingRequest, "stale duplicate cdone does not unlock next");
        S.Accept(Done((string)w2["cid"], true));
        Check(!S.PendingRequest && S.CommandError && S.Note.Contains("did not go through"), "err cdone unlocks with error");
        S.Accept(Done((string)w2["cid"]));
        Check(!S.PendingRequest, "duplicate harmless when idle");

        // bad-cid
        var w3 = Send(S, "sell");
        S.Accept(JObject.Parse("{t:'note',msg:'Station command needs a valid command id.',err:'bad-cid',op:'buy'}"));
        Check(S.PendingRequest, "bad-cid for other op ignored");
        S.Accept(JObject.Parse("{t:'note',msg:'Station command needs a valid command id.',err:'bad-cid',op:'sell'}"));
        Check(!S.PendingRequest && S.CommandError, "bad-cid for pending op releases with error");

        // disconnect while pending stays unknown
        var w4 = Send(S, "sell");
        S.Reset();
        Check(S.RecoveryRequired && !S.CorrelationAdmitted && S.PendingCid == null, "disconnect: unknown/recovery");
        S.Accept(Done((string)w4["cid"]));
        Check(S.RecoveryRequired, "late cdone after disconnect cannot unlock");
        S.Negotiate(JObject.Parse("{minor:12,features:['hub-services'],catalogHash:'h'}"), "h");
        S.Accept(new JObject { ["t"] = "welcome", ["prof"] = Prof() });
        Check(!S.RecoveryRequired, "fresh welcome recovers");
        S.NegotiateCorrelation(true);
        Check(!S.TryRequest(new JObject { ["t"] = "nonsense" }, true, true, 0, out _), "unknown op refused");
        var plotWireReq = new JObject { ["t"] = "workshopItem", ["action"] = "plot", ["item"] = "wreckLead" };
        Check(!S.TryRequest(plotWireReq, false, true, 0, out _, canPlotInSector: false), "undocked plot blocked outside sector/alive");
        Check(!S.TryRequest(new JObject { ["t"] = "workshopItem", ["action"] = "identify", ["item"] = "salvageCase" },
            false, true, 0, out _, canPlotInSector: true), "undocked identify stays refused");
        Check(S.TryRequest(plotWireReq, false, true, 0, out var plotWire, canPlotInSector: true)
            && !string.IsNullOrEmpty((string)plotWire["cid"]) && S.PendingTrade && S.PendingRequest,
            "undocked in-sector Drift wreck plot sends correlated workshopItem");
        S.Accept(Done((string)plotWire["cid"]));
        Check(!S.PendingRequest && !S.PendingTrade && !S.CommandError, "in-flight plot cdone resolves");
        MarketAdmission();
        MarketLane();
        MarketValidation();
        MarketRecovery();
        Console.WriteLine("PASS " + count + " station-correlation and Hub Market checks");
    }

    const string Id = "cc71b54e-85b8-4c96-9063-55063cc72acf";
    static JObject Profile() => JObject.Parse("{cargo:{scrap:1},vault:{ferrite:2,fishA:3,fishB:1,scrap:4},credits:350,tradeSeq:4}");
    static JObject MarketWelcome(int minor)
    {
        var w = Welcome(true, minor);
        ((JArray)w["protocol"]["features"]).Last.AddBeforeSelf("hub-market");
        w["prof"] = Profile(); w["pid"] = "synthetic";
        return w;
    }
    static Station OpenMarket()
    {
        var s = new Station();
        var w = MarketWelcome(12); NormC(w, true);
        s.Negotiate((JObject)w["protocol"], null);
        s.NegotiateCorrelation((bool)w["correlationAdmitted"], (bool)w["marketAdmitted"]);
        s.Accept(w);
        return s;
    }
    static JObject Quote() => new JObject { ["t"] = "dockQuote" };
    static JObject Trade(string item = "ferrite", long n = 2, string side = "buy") => new JObject {
        ["t"] = "dockTrade", ["quote"] = Id, ["side"] = side, ["item"] = item, ["n"] = n };
    static JObject Board(string cid)
    {
        var reply = JObject.Parse(@"{t:'dockMarket',op:'quote',ok:true,msg:'Check terms.',offer:{ttlMs:30000,
            seq:4,credits:350,fishCount:4,fishTotal:24,canSellAll:true,rows:[
            {item:'ferrite',name:'Ferrite',kind:'ore',stock:2,ask:32,bid:1,supply:'empty',reason:'No sellers',use:'Plates',maxBuy:10,maxSell:2},
            {item:'fishA',name:'Fish A',kind:'fish',stock:3,ask:0,bid:5,supply:'fixed',reason:'Fixed',use:'Log',maxBuy:0,maxSell:3},
            {item:'fishB',name:'Fish B',kind:'fish',stock:1,ask:0,bid:9,supply:'fixed',reason:'Fixed',use:'Log',maxBuy:0,maxSell:1}]}}");
        reply["offer"]["id"] = Id; reply["cid"] = cid;
        return reply;
    }
    static JObject BuyReceipt(string cid)
    {
        var reply = JObject.Parse(@"{t:'dockMarket',op:'trade',ok:true,msg:'Bought Ferrite.',receipt:{seq:5,
            side:'buy',item:'ferrite',name:'Ferrite',n:2,unit:32,total:64,credits:286,stock:4}}");
        reply["receipt"]["id"] = Id; reply["cid"] = cid;
        return reply;
    }
    static JObject BuyCargo(string cid)
    {
        var cg = Profile(); cg["t"] = "cg"; cg["cid"] = cid; cg["tradeSeq"] = 5;
        cg["vault"]["ferrite"] = 4; cg["credits"] = 286;
        return cg;
    }
    static bool Submit(Station s, JObject request, double now = 1) => s.TryRequest(request, true, true, now, out _);
    static Station Ready()
    {
        var s = OpenMarket();
        Check(Submit(s, Quote()), "quote submitted");
        s.Accept(Board(s.PendingCid)); s.Accept(Done(s.PendingCid));
        Check(s.MarketReply != null && !s.PendingRequest && !s.CommandError, "board ready");
        return s;
    }

    static void MarketAdmission()
    {
        using var smoke = new Session("http://127.0.0.1:1", 2); smoke.EnableCorrelationForSmoke();
        Check(smoke.OfferCorrelation && JToken.DeepEquals(Session.StationCapabilities(smoke.HelloMinor),
            new JArray("station-correlation")), "lower-minor smoke never asks for market");
        foreach (int minor in new[] { 12, 13 })
        {
            using var session = new Session("http://127.0.0.1:1", 12, minor == 13) { Connected = true, Generation = 2 };
            Check(session.HelloMinor == minor && JToken.DeepEquals(Session.StationCapabilities(session.HelloMinor),
                new JArray("pilot-style", "hub-market", "station-correlation")), "ordinary hello capability order " + minor);
            var w = MarketWelcome(minor); NormC(w, true); NormT(w, session.OfferTrial);
            Check(Tutorial(w) && (bool?)w["marketAdmitted"] == true && (bool?)w["correlationAdmitted"] == true
                && JToken.DeepEquals(w["protocol"], Welcome(false)["protocol"]), "strict normalized welcome " + minor);
            var g = new Game(session); session.Incoming.Enqueue(new InboundFrame(2, w)); g.Pump(0);
            Check(!g.Fatal && g.Welcomed && g.Station.MarketSupported && g.TrialSupported == (minor == 13),
                "host accepts exact opted-in capability chain " + minor);
            g.Playing = g.ConfirmedDock = g.Predictor.State.GearDown = true; g.Sector = "hub";
            Check(!g.Service(Quote(), 0), "nonliving pilot cannot use market");
            typeof(Game).GetProperty("LocalAlive").SetValue(g, true);
            g.Sector = "haven"; Check(!g.Service(Quote(), 0), "not Hub"); g.Sector = "hub";
            session.Generation++; Check(!g.Service(Quote(), 0), "stale generation"); session.Generation--;
            Check(g.Service(Quote(), 0) && g.Station.PendingRequest, "host submits when docked");
            string cid = g.Station.PendingCid;
            session.Incoming.Enqueue(new InboundFrame(1, Board(cid)));
            session.Incoming.Enqueue(new InboundFrame(1, Done(cid))); g.Pump(1);
            Check(g.Station.PendingRequest && g.Station.MarketReply == null, "stale frames ignored");
            session.Incoming.Enqueue(new InboundFrame(2, Board(cid)));
            session.Incoming.Enqueue(new InboundFrame(2, Done(cid))); g.Pump(2);
            Check(g.Station.MarketReply != null && !g.Station.PendingRequest, "host forwards dockMarket");
            typeof(Game).GetProperty("LocalAlive").SetValue(g, false);
            Check(g.Station.MarketReply == null, "death discards board");
        }
        var old = Welcome(true); old["marketAdmitted"] = true; NormC(old, true);
        Check(old["marketAdmitted"] == null && (bool?)old["correlationAdmitted"] == true, "old server, forged marker discarded");
        var unoffered = MarketWelcome(12); NormC(unoffered, false);
        Check(unoffered["marketAdmitted"] == null && !Tutorial(unoffered), "no admission without offer");
        var repeated = MarketWelcome(12);
        ((JArray)repeated["protocol"]["features"]).Last.AddBeforeSelf("hub-market"); NormC(repeated, true);
        Check(repeated["marketAdmitted"] == null && !Tutorial(repeated), "duplicate market rejected by exact welcome");
        foreach (string suffix in new[] { "['hub-market']", "['station-correlation','hub-market']",
            "['hub-market','other','station-correlation']", "['hub-market','hub-market','station-correlation']",
            "['station-correlation','hub-market','station-correlation']", "['hub-market',{},'station-correlation']" })
        {
            var bad = Welcome(false); bad["protocol"]["features"] = JArray.Parse(suffix); NormC(bad, true);
            Check(bad["marketAdmitted"] == null, "malformed feature suffix refused " + suffix);
        }
        var malformed = MarketWelcome(13); ((JArray)malformed["protocol"]["features"]).RemoveAt(17);
        NormC(malformed, true); NormT(malformed, true);
        Check(!Tutorial(malformed), "market cannot replace trial feature");
        foreach (bool correlation in new[] { false, true })
        {
            var s = Open(correlation);
            Check(!s.MarketSupported && !Submit(s, Quote()) && !Submit(s, Trade()), "legacy capability fallback");
            Check(Submit(s, new JObject { ["t"] = "sell" }), "original fish operation retained");
        }
    }

    static void MarketLane()
    {
        var s = OpenMarket(); int revision = s.Revision;
        Check(!Submit(s, new JObject { ["t"] = new JArray() }) && !Submit(s, Trade())
            && !s.TryRequest(Quote(), false, true, 1, out _, true)
            && !s.TryRequest(Quote(), true, false, 1, out _) && !Submit(s, Quote(), double.NaN), "request guards");
        Check(s.TryRequest(Quote(), true, true, 1, out var q) && q["seq"] == null && q.Count == 2, "read has cid only");
        string cid = s.PendingCid;
        s.Accept(Board("stale")); s.Accept(BuyReceipt(cid)); s.Accept(Done("stale"));
        Check(s.MarketReply == null && s.PendingRequest, "quote ignores unrelated operation and cid");
        var board = Board(cid); s.Accept(board); int marketRevision = s.MarketRevision;
        board["offer"]["rows"][0]["ask"] = 1; s.MarketReply["offer"]["credits"] = 1;
        s.Accept(board);
        Check(JToken.DeepEquals(s.MarketReply, Board(cid)) && marketRevision == s.MarketRevision
            && revision == s.Revision && !Submit(s, Trade()), "detached once, display is not an ACK or profile");
        var malformedDone = Done(cid); malformedDone["err"] = "false"; s.Accept(malformedDone);
        Check(s.PendingRequest && !Submit(s, Trade()), "malformed completion cannot release pending lane");
        s.Accept(Done(cid));
        var request = Trade(); request["seq"] = 99; request["cid"] = "forged"; request["price"] = 1;
        Check(s.TryRequest(request, true, true, 2, out var wire) && (long)wire["seq"] == 5 && (long)request["seq"] == 99
            && (string)wire["cid"] != cid && (string)wire["cid"] != "forged" && wire["price"] == null
            && (string)wire["quote"] == Id && wire.Count == 7, "exact terms plus server sequence and fresh cid");
        wire["n"] = 99; request["item"] = "fishA";
        string trade = s.PendingCid;
        s.Accept(Done(cid)); s.Accept(Board(cid)); s.Accept(BuyCargo("other")); s.Accept(BuyReceipt(trade));
        s.Accept(JObject.Parse("{t:'note',err:'bad-cid',op:'dockTrade'}"));
        s.Accept(JObject.Parse("{t:'orderBook',rows:[]}"));
        Check(s.PendingRequest && s.PendingTrade && s.MarketRevision == marketRevision && !Submit(s, Quote()),
            "unrelated cargo, duplicate cdone and note cannot acknowledge or prove settlement");
        s.Accept(BuyCargo(trade)); s.Accept(Done("stale"));
        Check(s.PendingRequest && s.PendingTrade && !Submit(s, Trade()) && !Submit(s, Quote()), "cg cannot release correlated lane");
        var reply = BuyReceipt(trade); s.Accept(reply); reply["receipt"]["stock"] = 9;
        Check(s.PendingTrade && s.Receipt == null && JToken.DeepEquals(s.MarketReply, BuyReceipt(trade))
            && s.MarketRevision == marketRevision + 1, "receipt distinct from auto-unload, still pending");
        s.Accept(Done(trade)); s.Accept(BuyReceipt(trade));
        Check(!s.PendingRequest && !s.PendingTrade && !s.CommandError && (long)s.Profile["credits"] == 286
            && s.TradeSequence == 5 && !Submit(s, Trade()), "confirmed once, no quote reuse");
        var book = Send(s, "postBook"); s.Accept(JObject.Parse("{t:'orderBook',rows:[]}"));
        Check(!Submit(s, Quote()) && s.PendingRequest, "book cannot release correlated lane");
        s.Accept(Done((string)book["cid"])); var order = Send(s, "postOrder");
        var update = BuyCargo((string)order["cid"]); update["tradeSeq"] = 6; s.Accept(update);
        Check(!Submit(s, Quote()) && s.PendingTrade, "sequenced Exchange cannot bypass cdone");
        s.Accept(Done((string)order["cid"])); Check(Submit(s, Quote()), "lane available after cdone");
    }

    static void MarketValidation()
    {
        var s = OpenMarket(); Submit(s, Quote());
        foreach (var mutation in new Action<JObject>[] {
            b => b["op"] = "trade", b => b["cid"] = new JArray(), b => b["msg"] = new JObject(),
            b => b["ok"] = 1, b => b["ok"] = false, b => b["last"] = new JObject(),
            b => b["last"] = BuyReceipt("")["receipt"], b => b["receipt"] = new JObject(),
            b => b["offer"]["id"] = "x", b => b["offer"]["seq"] = 3, b => b["offer"]["credits"] = 0,
            b => b["offer"]["ttlMs"] = 60000, b => b["offer"]["canSellAll"] = "true",
            b => b["offer"]["fishTotal"] = 25, b => b["offer"]["fishCount"] = 0,
            b => b["offer"]["rows"][0]["stock"] = 8, b => b["offer"]["rows"][0]["ask"] = 1.5,
            b => b["offer"]["rows"][0]["maxBuy"] = 11, b => b["offer"]["rows"][0]["maxSell"] = 3,
            b => b["offer"]["rows"][0]["reason"] = new JArray(), b => b["offer"]["rows"][0]["kind"] = "seed",
            b => b["offer"]["rows"][1]["ask"] = 32, b => b["offer"]["rows"][2]["bid"] = 9007199254740992L,
            b => b["offer"]["rows"][0]["ask"] = JToken.Parse("1234567890123456789012345"),
            b => b["offer"]["rows"][0] = "bad", b => ((JArray)b["offer"]["rows"]).Add(b["offer"]["rows"][0]),
            b => b["offer"]["rows"] = new JObject(), b => b["offer"] = new JArray() })
        {
            var bad = Board(s.PendingCid); mutation(bad); s.Accept(bad);
            Check(s.PendingRequest && s.MarketReply == null, "malformed board discarded: " + bad);
        }
        s.Accept(Done(s.PendingCid));
        Check(s.CommandError && !s.RecoveryRequired && s.MarketReply == null, "invalid read safe to request again");
        s = Ready();
        foreach (var n in new JToken[] { 0, -1, 1.5, "2", new JObject(), JValue.CreateNull(), 11, 9007199254740992L })
        {
            var bad = Trade(); bad["n"] = n; Check(!Submit(s, bad), "quantity rejected " + n);
        }
        var expired = Trade(); expired["quote"] = "old";
        Check(!Submit(s, expired) && !Submit(s, Trade("fishA")) && !Submit(s, Trade("all"))
            && !Submit(s, Trade("other")) && !Submit(s, Trade("all", 3, "sell")) && !Submit(s, Trade("fishB", 2, "sell"))
            && !Submit(s, Trade(), 31) && !Submit(s, Trade(), .5), "exact offer, inventory, direction and TTL enforced");
        var changed = Profile(); changed["vault"]["fishA"] = 2; changed["t"] = "cg"; s.Accept(changed);
        Check(!Submit(s, Trade("all", 4, "sell")), "same-sequence vault change invalidates quote");
        s = Ready(); Submit(s, Trade()); string cid = s.PendingCid;
        s.Accept(BuyReceipt(cid));
        Check(s.MarketReply["receipt"] == null, "no success receipt without matching cg");
        var wrongStock = BuyCargo(cid); wrongStock["vault"]["fishA"] = 0;
        s.Accept(wrongStock); s.Accept(BuyReceipt(cid));
        Check(s.MarketReply["receipt"] == null, "other quoted stock changed in settlement");
        s.Accept(BuyCargo(cid)); int revision = s.MarketRevision;
        foreach (string key in new[] { "seq", "side", "item", "id", "name", "n", "unit", "total", "credits", "stock" })
        {
            var bad = BuyReceipt(cid); var value = bad["receipt"][key];
            bad["receipt"][key] = value.Type == JTokenType.String ? (JToken)"wrong" : (long)value + 1;
            s.Accept(bad); bad["receipt"][key] = new JArray(); s.Accept(bad);
            Check(s.MarketRevision == revision && s.PendingRequest, "wrong receipt rejected " + key);
        }
        s.Accept(Done(cid));
        Check(s.RecoveryRequired && !Submit(s, Quote()) && s.MarketReply == null, "missing valid receipt is not a safe retry");

        foreach (bool all in new[] { false, true })
        {
            s = Ready(); string item = all ? "all" : "fishA";
            Check(Submit(s, Trade(item, all ? 4 : 1, "sell")), "sell " + item);
            var cg = BuyCargo(s.PendingCid); cg["credits"] = all ? 374 : 355; cg["vault"]["ferrite"] = 2;
            cg["vault"]["fishA"] = all ? 0 : 2; cg["vault"]["fishB"] = all ? 0 : 1;
            var result = BuyReceipt(s.PendingCid); var r = result["receipt"];
            r["item"] = item; r["side"] = "sell"; r["name"] = all ? "All fish" : "Fish A";
            r["n"] = all ? 4 : 1; r["unit"] = all ? 0 : 5; r["total"] = all ? 24 : 5;
            r["credits"] = cg["credits"]; r["stock"] = all ? 0 : 2;
            s.Accept(cg); s.Accept(result); s.Accept(Done(s.PendingCid));
            Check(!s.CommandError && JToken.DeepEquals(s.MarketReply["receipt"], r) && (int)s.Profile["vault"]["scrap"] == 4
                && (int)s.Profile["cargo"]["scrap"] == 1, "fish-only settlement " + item);
        }
    }

    static void MarketRecovery()
    {
        var s = Ready(); int revision = s.MarketRevision; Submit(s, Quote()); string cid = s.PendingCid;
        s.LeaveDock(); s.Accept(Board(cid));
        Check(s.PendingRequest && s.MarketRevision == revision + 1 && s.MarketReply == null, "no late board after takeoff");
        s.Accept(Done(cid)); Check(!Submit(s, Trade()) && Submit(s, Quote()), "fresh quote required on redock");
        s.Accept(new JObject { ["t"] = "note", ["msg"] = "Dock first", ["cid"] = s.PendingCid });
        s.Accept(Done(s.PendingCid));
        Check(!s.RecoveryRequired && s.CommandError && s.Note == "Dock first", "generic rejection note plus cdone");
        s = Ready(); Submit(s, Trade()); cid = s.PendingCid;
        var rejection = new JObject { ["t"] = "dockMarket", ["op"] = "trade", ["ok"] = false,
            ["msg"] = "Terms changed", ["cid"] = cid };
        s.Accept(rejection); s.Accept(Done(cid));
        Check(s.CommandError && !s.RecoveryRequired && JToken.DeepEquals(s.MarketReply, rejection)
            && !Submit(s, Trade()) && Submit(s, Quote()), "rejected trade consumes terms, never auto-resends");
        s = Ready(); Submit(s, Trade()); cid = s.PendingCid; s.Tick(10);
        s.Accept(BuyCargo(cid)); s.Accept(BuyReceipt(cid)); s.Accept(Done(cid));
        Check(s.RecoveryRequired && !Submit(s, Quote()) && s.MarketReply["receipt"] == null, "timeout ignores late receipt and ack");
        s.Reset(); Check(s.RecoveryRequired && !s.MarketSupported && s.MarketReply == null, "reset clears offer and admission");
        var welcome = MarketWelcome(12); NormC(welcome, true); var recovered = BuyCargo(cid);
        recovered.Remove("cid"); recovered.Remove("t"); welcome["prof"] = recovered;
        s.Negotiate((JObject)welcome["protocol"], null); s.NegotiateCorrelation(true, true); s.Accept(welcome);
        Check(!s.RecoveryRequired && !Submit(s, Trade()) && Submit(s, Quote()), "fresh explicit read after reconnect");
        s.Accept(Done(cid)); Check(s.PendingRequest, "old session completion ignored");
        var latest = Board(s.PendingCid); latest["offer"]["id"] = Guid.NewGuid().ToString("D");
        latest["offer"]["credits"] = 286; latest["offer"]["seq"] = 5; latest["offer"]["rows"][0]["stock"] = 4;
        latest["offer"]["rows"][0]["maxBuy"] = 8; latest["last"] = BuyReceipt(cid)["receipt"];
        var impossible = (JObject)latest.DeepClone();
        impossible["last"]["item"] = "fishA"; impossible["last"]["name"] = "Fish A";
        s.Accept(impossible);
        Check(s.PendingRequest && s.MarketReply == null, "impossible historical purchase of fish ignored");
        s.Accept(latest); s.Accept(Done(s.PendingCid));
        Check(!s.CommandError && JToken.DeepEquals(s.MarketReply["last"], latest["last"])
            && (int)s.Profile["credits"] == 286 && s.Receipt == null, "persisted receipt recovered without replay");
    }
}
