using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class WeaponReadoutChecks
{
    static int checks;

    static void Check(bool ok, string label)
    {
        checks++;
        if (!ok)
            throw new Exception(label);
    }

    public static void Run()
    {
        var w = new WeaponReadout();
        Check(!w.Known, "no fabricated initial weapon state");
        w.Accept(null);
        Check(!w.Known, "absent optional w stays unknown");
        w.Accept(new JArray(.2, .7, 2, -.01, .1, -1, 1));
        Check(
            w.Known && w.PrimaryHeat == .2 && w.SecondaryHeat == .7,
            "exact two server heat values"
        );
        Check(
            !w.PrimaryHot
                && w.SecondaryHot
                && w.PrimaryCooldown == -.01
                && w.SecondaryCooldown == .1,
            "hot bits and spent-command cooldowns, no render tick"
        );
        Check(w.PrimarySide == -1 && w.SecondarySide == 1, "distinct authoritative muzzle side");
        w.Accept(null);
        Check(w.Known && w.SecondaryHeat == .7, "absent w preserves accepted sample as browser");
        foreach (
            JToken bad in new JToken[]
            {
                JValue.CreateNull(),
                new JObject(),
                new JArray(),
                new JArray(.2, .7, 4, 0, 0, 1, 1),
                new JArray(-.2, .7, 0, 0, 0, 1, 1),
                new JArray(.2, .7, "2", 0, 0, 1, 1),
                new JArray(.2, .7, 0, 0, 0, 0, 1),
                new JArray(.2, .7, 0, "0", 0, 1, 1),
                new JArray(.2, .7, 0, 0, 0, 1, new JObject()),
            }
        )
        {
            bool failed = false;
            try
            {
                w.Accept(bad);
            }
            catch (FormatException)
            {
                failed = true;
            }
            Check(
                failed && w.PrimaryHeat == .2 && w.SecondaryHeat == .7,
                "atomic invalid telemetry: " + bad.Type
            );
        }
        w.Accept(new JArray(1.02, 1.04, 3, 0, 0, 1, -1));
        Check(
            w.PrimaryHot && w.SecondaryHot && w.PrimaryHeat == 1.02,
            "server heat may exceed1 at overheat crossing; no guessed clamp"
        );
        w.Reset();
        Check(!w.Known && !w.PrimaryHot && w.SecondaryHeat == 0, "scope/death/spawn reset unknown");
        var lo = JObject.Parse("{\"wep\":\"laser\",\"wep2\":\"kinetic\",\"shd\":\"adaptive\"}");
        var catalog = JObject.Parse(
            "{\"WEAPONS\":{\"laser\":{\"name\":\"Pulse Laser\"},\"kinetic\":{\"name\":\"Autocannon\"}},\"SHIELDS\":{\"adaptive\":{\"name\":\"Adaptive Shield\"}}}"
        );
        Check(
            WeaponReadout.CatalogName(lo, "wep", catalog, "WEAPONS", true) == "Pulse Laser",
            "verified source primary name"
        );
        Check(
            WeaponReadout.CatalogName(lo, "wep2", catalog, "WEAPONS", true) == "Autocannon",
            "verified source secondary name"
        );
        Check(
            WeaponReadout.CatalogName(lo, "shd", catalog, "SHIELDS", true) == "Adaptive Shield",
            "verified source shield name"
        );
        Check(
            WeaponReadout.CatalogName(lo, "wep", catalog, "WEAPONS", false)
                == HudReadout.Unavailable,
            "unverified catalog must not invent labels"
        );
        Check(
            WeaponReadout.CatalogName(null, "wep", catalog, "WEAPONS", true)
                == HudReadout.Unavailable,
            "unknown loadout"
        );
        lo["wep"] = new JObject();
        Check(
            WeaponReadout.CatalogName(lo, "wep", catalog, "WEAPONS", true)
                == HudReadout.Unavailable,
            "malformed loadout must not throw"
        );
        var command = new Command
        {
            FirePrimary = true,
            FireSecondary = true,
            FireAimPrimary = new V3(0, 0, -1),
            FireAimSecondary = new V3(0, 0, -1),
            FireTimeMs = 1234.5,
        };
        Check(
            JToken.DeepEquals(Command.From(command.Wire()).Wire(), command.Wire()),
            "recorded fire-intent wire roundtrip preserves both slots/time"
        );
        Console.WriteLine(
            "PASS "
                + checks
                + " actual Core weapon telemetry/label/recorded-intent checks; synthetic catalog labels, no HTTP/player"
        );
    }
}
