using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class SessionChecks
{
    static int checks;
    static void Check(bool pass, string reason)
    {
        if (!pass) throw new Exception(reason);
        checks++;
    }
    static bool Accept(string json) => Session.FishingWelcome(JObject.Parse(json));
    static void Main(string[] args)
    {
        using (var defaultSession = new Session("http://127.0.0.1:18710"))
            Check(defaultSession.RequestedMinor == 2, "default unchanged");
        foreach (var minor in new[] { 3, 4, 5, 6 })
            using (var explicitSession = new Session("http://127.0.0.1:18710", minor))
                Check(explicitSession.RequestedMinor == minor, "explicit version");
        foreach (var minor in new[] { -1, 0, 1, 7, 99 })
        {
            bool rejected = false;
            try { using (var invalid = new Session("http://127.0.0.1:18710", minor)) { } }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            Check(rejected, "unsupported request rejected");
        }
        const string valid = "{\"t\":\"welcome\",\"protocol\":{\"name\":\"qub3-native\",\"major\":1,\"minor\":6,\"features\":[\"hub-flight\",\"sector-travel\",\"combat-fire\",\"skill-requests\",\"fishing-intent\"]}}";
        Check(Accept(valid), "true 1.6 plus both capabilities");
        foreach (var variant in new[] {
            valid.Replace("\"minor\":6", "\"minor\":5"),
            valid.Replace("\"minor\":6", "\"minor\":7"),
            valid.Replace("\"minor\":6", "\"minor\":\"6\""),
            valid.Replace("\"major\":1", "\"major\":2"),
            valid.Replace("qub3-native", "fake-native"),
            valid.Replace("\"fishing-intent\"", "\"fake-fishing\""),
            valid.Replace("\"skill-requests\"", "\"fake-skills\""),
            valid.Replace("\"sector-travel\"", "\"fake-sector\""),
            valid.Replace("\"combat-fire\"", "\"fake-combat\""),
            valid.Replace("\"fishing-intent\"", "32"),
            valid.Replace("\"features\":[", "\"wrongFeatures\":["),
        }) Check(!Accept(variant), "malformed/downgraded/missing capability rejected");
        if (args.Length == 1)
        {
            var recording = JObject.Parse(System.IO.File.ReadAllText(args[0]));
            var recordedWelcome = new JObject { ["t"] = "welcome", ["protocol"] = recording["welcome"].DeepClone() };
            Check(Session.FishingWelcome(recordedWelcome), "real authenticated Node 1.6 welcome accepted by Session gate");
        }
        // Integration gate: this wire lane cannot claim the current Game accepts 1.6.
        using (var session = new Session("http://127.0.0.1:18710", 6))
        {
            var game = new Game(session);
            game.Accept(JObject.Parse(valid), 0);
            Check(game.Fatal && !game.Welcomed, "current Game deliberately rejects 1.6 until fishing runtime installs its gate");
        }
        SessionTransportChecks.Run();
        Console.WriteLine("PASS " + checks + " actual Core Session and welcome gate checks");
    }
}
