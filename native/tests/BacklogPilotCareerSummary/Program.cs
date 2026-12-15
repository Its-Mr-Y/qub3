using System;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
class Program
{
    static int checks;
    static void Check(bool pass, string note) { checks++; if (!pass) throw new Exception(note); }
    static void Equal(object actual, object expected, string note) => Check(Equals(actual, expected),
        note + ": " + actual + " != " + expected);
    static void Main()
    {
        var cases = JArray.Parse(File.ReadAllText("oracle.json"));
        var catalog = JObject.Parse(@"{""HULLS"":{""fighter"":{""name"":""Fighter""}},""WEAPONS"":{""laser"":{""name"":""Pulse Laser""},""rocket"":{""name"":""Rockets""}},""SHIELDS"":{""adaptive"":{""name"":""Adaptive""}}}");
        foreach (JObject row in cases)
        {
            int rating = (int)row["rating"];
            var profile = JObject.Parse(@"{""rating"":0,""w"":3,""l"":1,""d"":0,""credits"":42,""lo"":{""hull"":""fighter"",""wep"":""laser"",""wep2"":""rocket"",""shd"":""adaptive""}}");
            profile["rating"] = rating;
            profile["w"] = (int)row["wins"];
            profile["l"] = (int)row["losses"];
            profile["d"] = (int)row["draws"];
            profile["credits"] = (int)row["credits"];
            if ((bool)row["hasSolo"])
                profile["solo"] = JObject.Parse(@"{""rating"":1234,""w"":2,""l"":4,""d"":1}");
            var before = profile.DeepClone();
            Check(PilotCareerPresentation.TryBuild(profile, catalog, 7, out var card), "admitted profile " + rating);
            Check(JToken.DeepEquals(before, profile), "profile remains immutable " + rating);
            Equal(card.Revision, 7, "revision");
            Equal(card.Tier, (string)row["tier"], "tier " + rating);
            Equal(card.Color, (string)row["color"], "color " + rating);
            Equal(card.BadgeInitial, (string)row["initial"], "badge " + rating);
            Equal(card.TeamRecord, (string)row["record"], "record " + rating);
            Equal(card.SoloRecord, (string)row["solo"], "solo " + rating);
            Equal(card.TopTier ? "Top tier" : card.NextGap + " to " + card.NextTier,
                (string)row["next"], "gap " + rating);
            string html = "<b>" + card.Hull + "</b><span>" + card.Weapon1 + " + " + card.Weapon2 + " · " + card.Shield + "</span>";
            Equal(html, (string)row["loadout"], "loadout " + rating);
            string sourceProgress = (string)row["progressText"];
            if (sourceProgress == "-Infinity") Check(double.IsNegativeInfinity(card.ProgressPercent), "below-bronze CSS progress");
            else Check(Math.Abs(card.ProgressPercent - double.Parse(sourceProgress, CultureInfo.InvariantCulture)) < 1e-8,
                "progress " + rating);
        }
        var invalid = JObject.Parse(@"{""rating"":1100,""w"":0,""l"":0,""d"":0,""credits"":0,""lo"":{""hull"":""fighter"",""wep"":""laser"",""wep2"":""rocket"",""shd"":""adaptive""}}");
        Check(!PilotCareerPresentation.TryBuild(invalid, catalog, -1, out _), "stale revision withheld");
        Check(!PilotCareerPresentation.TryBuild(null, catalog, 1, out _), "absent profile withheld");
        invalid["rating"] = new JValue(1100.5);
        Check(!PilotCareerPresentation.TryBuild(invalid, catalog, 1, out _), "noninteger team rating withheld");
        invalid["rating"] = 1100;
        invalid["solo"] = JObject.Parse(@"{""rating"":1234,""w"":2}");
        Check(!PilotCareerPresentation.TryBuild(invalid, catalog, 1, out _), "partial solo record withheld");
        invalid.Remove("solo"); invalid["lo"]["wep"] = "unknown";
        Check(PilotCareerPresentation.TryBuild(invalid, catalog, 2, out var missingFit) && !missingFit.LoadoutKnown
            && missingFit.Weapon1 == null, "no invented equipment for unknown fit");
        invalid["credits"] = -1;
        Check(!PilotCareerPresentation.TryBuild(invalid, catalog, 2, out _), "negative unknown credits withheld");
        invalid["credits"] = 2147483648L;
        Check(PilotCareerPresentation.TryBuild(invalid, catalog, 3, out var largeCredits)
            && largeCredits.Credits == 2147483648L, "valid JS-safe credits above 32-bit remain intact");
        invalid["credits"] = 9007199254740992L;
        Check(!PilotCareerPresentation.TryBuild(invalid, catalog, 3, out _), "unsafe JS integer does not fabricate exact credits");
        Console.WriteLine("PASS original tier/badge/renderMenu/lobbyStatus source-executed " + cases.Count + " scenarios; " + checks + " assertions");
    }
}
