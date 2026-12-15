using System;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;

// Ship-trial 1.13 negotiation / fallback / verb gating checks (no sockets).
static class Checks
{
    static int count;
    static void Check(bool yes, string name) { count++; if (!yes) throw new Exception("FAIL " + name); }
    static JObject Welcome(int minor, bool trial, bool spoof = false)
    {
        var features = new JArray("hub-flight", "account-cookie", "world-chunks", "ack-replay", "hub-docking",
            "hub-services", "account-naming", "sector-travel", "combat-fire", "skill-requests", "fishing-intent",
            "mining-intent", "sector-social", "competitive-match", "salvage-intent", "race-intent", "tutorial-intent");
        if (trial) features.Add("ship-trial");
        var w = new JObject
        {
            ["t"] = "welcome", ["chatDisabled"] = false,
            ["protocol"] = new JObject { ["name"] = "qub3-native", ["major"] = 1, ["minor"] = minor, ["features"] = features },
        };
        if (spoof) w["trialAdmitted"] = true;
        return w;
    }
    static void Normalize(JObject w, bool offered) =>
        typeof(Session).GetMethod("NormalizeTrialWelcome", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { w, offered });
    static bool Tutorial(JObject w) =>
        (bool)typeof(Session).GetMethod("TutorialWelcome", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { w });
    static void Main()
    {
        var offering = new Session("http://127.0.0.1:1", 12, true);
        var plain = new Session("http://127.0.0.1:1", 12);
        var low = new Session("http://127.0.0.1:1", 11, true);
        Check(offering.OfferTrial && offering.HelloMinor == 13 && offering.RequestedMinor == 12, "offer 1.13 hello");
        Check(!plain.OfferTrial && plain.HelloMinor == 12, "default hello stays 12");
        Check(!low.OfferTrial && low.HelloMinor == 11, "lower minor never offers");

        var w13 = Welcome(13, true);
        Check(!Tutorial(w13), "raw 1.13 is not accepted by exact 1.12 check");
        Normalize(w13, true);
        Check((int)w13["protocol"]["minor"] == 12 && Tutorial(w13) && (bool)w13["trialAdmitted"], "1.13 normalizes to admitted 1.12");
        Check(!w13["protocol"]["features"].ToString().Contains("ship-trial"), "ship-trial token consumed");

        var w12 = Welcome(12, false);
        Normalize(w12, true);
        Check(Tutorial(w12) && w12["trialAdmitted"] == null, "1.12 server: working, no trial");
        var spoof = Welcome(12, false, true);
        Normalize(spoof, true);
        Check(spoof["trialAdmitted"] == null, "server-supplied marker discarded");
        var noFeature = Welcome(13, false);
        Normalize(noFeature, true);
        Check((int)noFeature["protocol"]["minor"] == 13 && noFeature["trialAdmitted"] == null, "13 without ship-trial left to fail closed");
        var notOffered = Welcome(13, true);
        Normalize(notOffered, false);
        Check((int)notOffered["protocol"]["minor"] == 13 && notOffered["trialAdmitted"] == null, "unoffered 1.13 not downgraded");

        var result = new JObject();
        var reqs = new[] { new JObject { ["t"] = "trial", ["hull"] = "frigate" } };
        Check(!MatchResultActions.NativePermitted(reqs), "trial refused without admission");
        Check(MatchResultActions.NativePermitted(reqs, true), "trial permitted when admitted");
        Check(!Game.TrialHull("destroyer") && Game.TrialHull("fighter") && Game.TrialHull("interceptor") && Game.TrialHull("frigate"), "hull set");
        Console.WriteLine("ShipTrialChecks OK " + count);
    }
}
