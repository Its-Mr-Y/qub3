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
        Console.WriteLine("PASS " + count + " station-correlation checks");
    }
}
