using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Program
{
    static int checks;
    static void Check(bool yes, string why) { checks++; if (!yes) throw new Exception(why); }
    static JArray Owned(params string[] ids) => new JArray(ids.Select(id => new JObject { ["id"] = id, ["name"] = id }));
    static JObject Welcome(string file)
    {
        var record = JObject.Parse(File.ReadAllText(file));
        var welcome = (JObject)((JArray)record["frames"]).First(row => (string)row["message"]?["t"] == "welcome")["message"].DeepClone();
        welcome["protocol"] = new JObject { ["name"] = "qub3-native", ["major"] = 1, ["minor"] = 2,
            ["catalogHash"] = VerifiedFitCatalog.Hash, ["features"] = new JArray("hub-flight", "account-cookie", "hub-docking", "hub-services") };
        welcome["prof"]["equippedLivery"] = JValue.CreateNull();
        welcome["acct"]["equippedLivery"] = "flight-recorder";
        welcome["acct"]["testerLiveries"] = Owned("flight-recorder");
        return welcome;
    }
    static void Main(string[] args)
    {
        if (args.Length != 1) throw new Exception("expected existing recorded station fixture path");
        using var session = new Session("http://127.0.0.1:1", 2); // never connects or starts a server
        session.Generation = 1; session.Connected = true;
        var game = new Game(session, VerifiedFitCatalog.Hash, "stationfixture");
        game.Pump(0);
        var welcome = Welcome(args[0]);
        game.Accept(welcome, 1);
        Check(game.Welcomed && game.Station.Supported, "current identity-bound welcome");
        Check(game.Station.EquippedLivery == null && game.AcceptedAccountEquippedLivery == "flight-recorder",
            "explicit acct equipped fallback does not fabricate profile equipped");
        Check(game.AcceptedTesterLiveries.Count == 1 && (string)game.AcceptedTesterLiveries[0]["id"] == "flight-recorder",
            "only accepted welcome owns initial tester finish");
        var detached = game.AcceptedTesterLiveries;
        detached.Clear(); Check(game.AcceptedTesterLiveries.Count == 1, "ownership snapshot is detached");
        game.Accept(new JObject { ["t"] = "testerLiveries", ["added"] = new JArray("untrusted-id"),
            ["owned"] = Owned("flight-recorder", "event-horizon") }, 2);
        Check(game.AcceptedTesterLiveries.Count == 2 && (string)game.AcceptedTesterLiveries[1]["id"] == "event-horizon",
            "late current-generation owned list accepted without added-name inference");
        bool refused = false;
        try { game.Accept(new JObject { ["t"] = "testerLiveries", ["owned"] = Owned("invented-id") }, 3); }
        catch (FormatException) { refused = true; }
        Check(refused && game.AcceptedTesterLiveries.Count == 2, "unknown livery grant refused without replacing accepted facts");
        refused = false;
        try { game.Accept(new JObject { ["t"] = "testerLiveries", ["owned"] = Owned("flight-recorder", "flight-recorder") }, 3); }
        catch (FormatException) { refused = true; }
        Check(refused && game.AcceptedTesterLiveries.Count == 2, "duplicate grant refused");
        session.Generation = 2;
        game.Accept(new JObject { ["t"] = "testerLiveries", ["owned"] = Owned("event-horizon") }, 4);
        Check(game.AcceptedTesterLiveries == null && game.AcceptedAccountEquippedLivery == null,
            "stale generation never publishes account livery facts");
        game.Pump(5);
        Check(game.AcceptedTesterLiveries == null && game.Station.EquippedLivery == null,
            "reconnect retires account + profile facts");
        session.Connected = true;
        var mismatch = new Game(session, VerifiedFitCatalog.Hash, "not-the-account");
        bool mismatchRejected = false;
        try { mismatch.Accept(Welcome(args[0]), 6); }
        catch (InvalidOperationException) { mismatchRejected = true; }
        Check(mismatchRejected && mismatch.AcceptedTesterLiveries == null, "mismatched account identity refused");
        Console.WriteLine("PASS current installed Game account livery: " + checks + " assertions; recorded welcome, no server/player");
    }
}
