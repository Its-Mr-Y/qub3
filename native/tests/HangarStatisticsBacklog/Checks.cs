using System;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;

internal static class Checks
{
    static int assertions;
    static void Eq(object actual, object expected, string where)
    {
        assertions++;
        if (!Equals(actual, expected)) throw new Exception(where + ": " + actual + " != " + expected);
    }
    static void Near(double actual, double expected, string where)
    {
        assertions++;
        if (!double.IsFinite(actual) || Math.Abs(actual - expected) > 1e-9 * Math.Max(1, Math.Abs(expected)))
            throw new Exception(where + ": " + actual.ToString("R", CultureInfo.InvariantCulture)
                + " != " + expected.ToString("R", CultureInfo.InvariantCulture));
    }
    static void Weapon(HangarRankedStatistics.Weapon actual, JToken expected, string where)
    {
        Eq(actual.Name, (string)expected["name"], where + ".name");
        Eq(actual.Type, (string)expected["type"], where + ".type");
        Near(actual.DamagePerSecond, (double)expected["dps"], where + ".dps");
        Near(actual.Range, (double)expected["range"], where + ".range");
        Eq(actual.Beam, (bool)expected["beam"], where + ".beam");
        Eq(actual.Label, (string)expected["label"], where + ".label");
    }
    static void Main(string[] args)
    {
        if (args.Length != 2) throw new Exception("pass catalog JSON and original-source fixture");
        var catalog = JObject.Parse(File.ReadAllText(args[0]));
        var fixture = JObject.Parse(File.ReadAllText(args[1]));
        Eq(HangarRankedStatistics.CatalogHash, (string)fixture["sourceSha256"], "source hash");
        Eq((string)catalog["hash"], HangarRankedStatistics.CatalogHash, "catalog hash");
        var cases = (JArray)fixture["cases"];
        Eq(cases.Count, 1024, "complete combinations");
        foreach (var sample in cases)
        {
            var lo = (JObject)sample["lo"];
            var before = lo.ToString(Newtonsoft.Json.Formatting.None);
            string id = (string)lo["hull"] + "/" + lo["wep"] + "/" + lo["wep2"] + "/" + lo["shd"];
            Eq(HangarRankedStatistics.TryBuild(catalog, lo, out var result), true, id + ".valid");
            Eq(lo.ToString(Newtonsoft.Json.Formatting.None), before, id + ".readOnly");
            Eq(result.HullId, (string)lo["hull"], id + ".hullId");
            Eq(result.HullName, (string)catalog["HULLS"]?[result.HullId]?["name"], id + ".hullName");
            Eq(result.ShieldName, (string)catalog["SHIELDS"]?[result.ShieldId]?["name"], id + ".shieldName");
            Weapon(result.Primary, sample["primary"], id + ".primary");
            Weapon(result.Secondary, sample["secondary"], id + ".secondary");
            Eq(result.HullSkill.Id, (string)sample["skill"]?["id"], id + ".skillId");
            Eq(result.HullSkill.Name, (string)sample["skill"]?["name"], id + ".skillName");
            Eq(result.HullSkill.Description, (string)sample["skill"]?["description"], id + ".skillDescription");
            Eq(result.Summary, result.HullName + " · " + result.Primary.Name + " + " + result.Secondary.Name
                + " · " + result.ShieldName + " · " + result.HullSkill.Name, id + ".summary");
            Eq(result.Rows.Count, 9, id + ".rows");
            for (int i = 0; i < 9; i++)
            {
                var want = sample["rows"][i]; var got = result.Rows[i];
                Eq(got.Label, (string)want["label"], id + ".row" + i + ".label");
                Eq(got.Text, (string)want["text"], id + ".row" + i + ".text");
                Near(got.Value, (double)want["value"], id + ".row" + i + ".value");
                Near(got.Maximum, (double)want["max"], id + ".row" + i + ".max");
                Near(got.Percent, (double)want["pct"], id + ".row" + i + ".percent");
            }
            // Source stats(lo,{}) ignores sector credit upgrades and fitted modules; never use them.
            if (id.StartsWith("fighter/laser/laser/adaptive", StringComparison.Ordinal))
            {
                var junk = (JObject)lo.DeepClone();
                junk["up"] = JObject.Parse("{\"hull\":3,\"engine\":3}");
                junk["fit"] = JObject.Parse("{\"armor\":\"armor5\"}");
                Eq(HangarRankedStatistics.TryBuild(catalog, junk, out var clean), true, "junk ignored");
                for (int r = 0; r < 9; r++) Near(clean.Rows[r].Value, result.Rows[r].Value, "ranked ignores upgrade/fit");
            }
        }
        var example = (JObject)cases[0]["lo"].DeepClone();
        foreach (string key in new[] { "hull", "shd", "wep", "wep2" })
        {
            var bad = (JObject)example.DeepClone(); bad[key] = "future-id";
            Eq(HangarRankedStatistics.TryBuild(catalog, bad, out var withheld), false, "unknown " + key);
            Eq(withheld, null, "no fake zero " + key);
        }
        Eq(HangarRankedStatistics.TryBuild(null, example, out _), false, "missing catalog");
        Eq(HangarRankedStatistics.TryBuild(catalog, null, out _), false, "missing profile");
        var wrong = (JObject)catalog.DeepClone(); wrong["hash"] = "new-shared-revision";
        Eq(HangarRankedStatistics.TryBuild(wrong, example, out _), false, "unreviewed catalog version");
        var malformed = (JObject)catalog.DeepClone(); malformed["HULLS"][(string)example["hull"]]["hp"] = "0";
        Eq(HangarRankedStatistics.TryBuild(malformed, example, out _), false, "malformed positive hp");
        malformed = (JObject)catalog.DeepClone(); malformed["SHIELDS"][(string)example["shd"]]["res"]["l"] = -1;
        Eq(HangarRankedStatistics.TryBuild(malformed, example, out _), false, "invalid resistance");
        malformed = (JObject)catalog.DeepClone(); malformed["WEAPONS"][(string)example["wep"]]["rof"] = 0;
        Eq(HangarRankedStatistics.TryBuild(malformed, example, out _), false, "invalid fire rate");
        // Source bar clamp's lower end; source fixtures exercise its upper end.
        malformed = (JObject)catalog.DeepClone(); malformed["SHIELDS"][(string)example["shd"]]["res"]["l"] = .001;
        Eq(HangarRankedStatistics.TryBuild(malformed, example, out var low), true, "small valid resistance");
        Near(low.Rows[6].Percent, 3, "bar 3% minimum");
        Console.WriteLine("PASS " + cases.Count + " original ranked combinations; " + assertions + " assertions and negative controls");
    }
}
