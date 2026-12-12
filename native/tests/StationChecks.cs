using System;
using System.IO;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;

internal static class StationChecks
{
    static int checks;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("Station assertion failed: " + name);
        checks++;
    }
    static JObject Data(long seq = 0) => JObject.Parse("{cargo:{scrap:0},vault:{scrap:4},credits:350,tradeSeq:" + seq + ",skills:{engineering:0},fit:{},mounts:{},project:{},lo:{hull:'fighter'}}");
    public static void Recorded(string file)
    {
        var trace = JObject.Parse(File.ReadAllText(file));
        if ((bool?)trace["synthetic"] != true || (string)trace["kind"] != "recorded-disposable-station") throw new Exception("Wrong station trace kind");
        var views = new Dictionary<string, Station>();
        int count = 0, receipts = 0, books = 0, serviceClients = 0;
        foreach (JObject frame in (JArray)trace["frames"])
        {
            string actor = (string)frame["actor"];
            if ((string)frame["direction"] != "server") continue;
            var message = (JObject)frame["message"];
            if ((string)message["t"] == "welcome")
            {
                var station = new Station(); views[actor] = station;
                if (message["protocol"] is JObject protocol)
                {
                    station.Negotiate(protocol, (string)trace["sourceHashes"]["shared.js"]);
                    if (station.Supported) serviceClients++;
                }
            }
            if (!views.TryGetValue(actor, out var view)) continue;
            view.Accept(message); count++;
            if (message["receipt"] != null)
            {
                receipts++; Check(JToken.DeepEquals(view.Receipt, message["receipt"]), "recorded receipt retained intact");
            }
            if ((string)message["t"] == "orderBook") { books++; Check(JToken.DeepEquals(view.Book, message), "recorded book retained intact"); }
            JObject source = (string)message["t"] == "cg" ? message : message["prof"] as JObject;
            if (source != null)
                foreach (string key in new[] { "cargo", "vault", "credits", "tradeSeq", "skills", "fit" })
                    Check(JToken.DeepEquals(view.Profile[key], source[key]), "recorded authoritative " + key + " parity");
        }
        Check(count > 50 && receipts >= 1 && books >= 1 && serviceClients >= 2, "recording exercises actual1.2 stations/multiple pilots/receipts/books");
        Console.WriteLine("PASS recorded station replay: " + count + " server frames, " + receipts + " receipts, " + books + " books, " + serviceClients + " service clients");
    }

    public static void Run()
    {
        var s = new Station();
        var proto = JObject.Parse("{minor:2,features:['hub-docking','hub-services'],catalogHash:'same'}");
        s.Negotiate(proto, "wrong"); Check(!s.Supported, "catalog mismatch disables services");
        s.Negotiate(proto, "same"); Check(s.Supported, "minor2+feature+catalog enables services");
        var profile = Data();
        s.Accept(new JObject { ["t"] = "welcome", ["prof"] = profile });
        profile["vault"]["scrap"] = 999;
        Check((int)s.Profile["vault"]["scrap"] == 4, "input profile is detached");
        var copy = s.Profile; copy["credits"] = 9999;
        Check((int)s.Profile["credits"] == 350, "UI cannot edit server balance");
        var request = JObject.Parse("{t:'postOrder',action:'post',side:'sell',item:'scrap',n:1,price:2,seq:999}");
        Check(!s.TryRequest(request, false, true, 0, out _), "predicted/undocked station request rejected");
        Check(!s.TryRequest(request, true, false, 0, out _), "disconnected request rejected");
        Check(!s.TryRequest(JObject.Parse("{t:'queue'}"), true, true, 0, out _), "unsupported operations rejected");
        Check(s.TryRequest(request, true, true, 0, out var wire) && (long)wire["seq"] == 1, "trade uses server sequence+1");
        Check((long)request["seq"] == 999, "caller request not mutated");
        Check(!s.TryRequest(request, true, true, 0, out _), "duplicate outstanding trade blocked");
        s.Tick(10); Check(s.PendingTrade && s.PendingRequest && s.Note.Contains("Reconnect"), "timeout never retries or guesses debit");
        var cg = Data(); cg["t"] = "cg"; s.Accept(cg);
        Check(s.PendingTrade, "stale cg cannot acknowledge trade");
        cg = Data(1); cg["t"] = "cg"; cg["vault"]["scrap"] = 3; cg["receipt"] = JObject.Parse("{items:{scrap:2},xp:4}"); s.Accept(cg);
        Check(!s.PendingTrade && !s.PendingRequest && s.TradeSequence == 1, "server cg resolves trade");
        Check((string)s.Profile["lo"]["hull"] == "fighter", "cg merge preserves full loadout");
        Check((int)s.Receipt["items"]["scrap"] == 2, "receipt retained before dock m ordering");
        Check((int)s.Profile["vault"]["scrap"] == 3, "no receipt-based speculative inventory changes");
        s.LeaveDock(); Check(s.Receipt == null && s.Book == null, "takeoff clears dock-only state");
        s.Accept(JObject.Parse("{t:'orderBook',rows:[{id:'synthetic',item:'scrap',side:'sell',price:2,left:1}],page:0,pages:1}"));
        var b = s.Book; b["rows"][0]["left"] = 100;
        Check((int)s.Book["rows"][0]["left"] == 1, "order book detached");
        Check(s.TryRequest(JObject.Parse("{t:'workshopItem',action:'identify',item:'test'}"), true, true, 11, out wire) && (long)wire["seq"] == 2, "workshop shares exact trade sequence");
        cg["cap"] = 123; cg["used"] = 0; cg["t"] = "cg"; s.Accept(cg);
        s.Accept(new JObject { ["t"] = "prof", ["prof"] = Data(1) });
        Check((int)s.Profile["cap"] == 123, "full profile retains authoritative cg capacity extension");
        s.Reset(); Check(!s.Supported && !s.PendingTrade && s.Profile == null && s.TradeSequence == -1, "connection reset cannot replay transaction");
        for (int minor = 0; minor < 2; minor++)
        {
            proto["minor"] = minor; s.Negotiate(proto, "same"); Check(!s.Supported, "old minor cannot gain services");
        }
        proto["minor"] = 2; proto["features"] = new JArray("hub-docking"); s.Negotiate(proto, "same");
        Check(!s.Supported, "missing service capability fails closed");
        foreach (var value in new JToken[] { new JValue(-1), new JValue(1.5), new JValue("2"), JValue.CreateNull() })
        {
            var bad = Data(); bad["vault"]["scrap"] = value;
            bool rejected = false; try { s.Accept(new JObject { ["t"] = "prof", ["prof"] = bad }); } catch (FormatException) { rejected = true; }
            Check(rejected, "invalid quantities rejected: " + value);
        }
        Console.WriteLine("PASS " + checks + " native station assertions (synthetic presentation/security cases, not player acceptance)");
    }
}
