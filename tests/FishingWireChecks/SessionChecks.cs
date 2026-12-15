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
        foreach (var minor in new[] { 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 })
            using (var explicitSession = new Session("http://127.0.0.1:18710", minor))
                Check(explicitSession.RequestedMinor == minor, "explicit version");
        foreach (var minor in new[] { -1, 0, 1, 13, 99 })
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
        // This branch also installs the Game client. A valid negotiated 1.6 welcome
        // must be admitted; missing capabilities must fail, not silently downgrade.
        using (var session = new Session("http://127.0.0.1:18710", 6))
        {
            var game = new Game(session);
            var welcome = JObject.Parse(valid);
            welcome["pid"] = "synthetic-pilot";
            welcome["prof"] = new JObject { ["callsign"] = "Synthetic", ["fit"] = new JObject() };
            game.Accept(welcome, 0);
            Check(game.Welcomed && !game.Fatal && game.FishingSupported && game.SkillRequestsSupported,
                "Game accepts explicit 1.6 with fishing and skill capabilities");
            Check(!game.FishingInputAllowed && !game.FishingScopeCurrent(),
                "welcome alone never admits tool32 without actual world/own spawn");
        }
        using (var session = new Session("http://127.0.0.1:18710", 6))
        {
            var game = new Game(session);
            var bad = JObject.Parse(valid.Replace("\"fishing-intent\"", "\"not-fishing\""));
            bad["pid"] = "synthetic-pilot";
            bad["prof"] = new JObject { ["callsign"] = "Synthetic", ["fit"] = new JObject() };
            bool rejected = false;
            try { game.Accept(bad, 0); } catch (InvalidOperationException) { rejected = true; }
            Check(rejected && !game.Welcomed && !game.FishingSupported, "Game rejects missing 1.6 capability");
        }
        SessionTransportChecks.Run();
        Console.WriteLine("PASS " + checks + " actual Core Session and welcome gate checks");
    }
}
