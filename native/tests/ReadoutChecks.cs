using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

public static class ReadoutChecks
{
    static int failed;

    static void Equal(string name, string field, string got, string expected)
    {
        if (got != expected)
        {
            Console.Error.WriteLine(name + " " + field + ": got " + got + " expected " + expected);
            failed++;
        }
    }

    public static int Run(string[] args)
    {
        var oracle = JObject.Parse(
            File.ReadAllText(args.Length > 0 ? args[0] : "browser-oracle.json")
        );
        var catalog = (JObject)oracle["catalog"];
        int n = 0;
        foreach (var item in (JArray)oracle["cases"])
        {
            n++;
            var p = (JObject)item["profile"];
            var f = item["flight"];
            var expected = item["expected"];
            var sample = new CockpitFlightSample
            {
                Playing = (bool)f["playing"],
                Hub = (bool)f["hub"],
                Speed = (double)f["speed"],
                Throttle = (double)f["throttle"],
                Energy = (double)f["energy"],
                Cooldown = (double)f["cooldown"],
                Altitude = (double)f["altitude"],
            };
            var bindingField = typeof(CockpitFlightSample).GetField("ToolBinding");
            if (bindingField != null)
            {
                object boxed = sample;
                bindingField.SetValue(boxed, (string)f["toolBinding"]);
                sample = (CockpitFlightSample)boxed;
            }
            var got = CockpitReadoutModel.Build(p, sample, catalog);
            var name = (string)item["name"];
            if ((double)f["speed"] >= 0)
            {
                using var session = new Session("http://127.0.0.1:18080");
                var game = new Game(session)
                {
                    Playing = true,
                    You = 1,
                    Hp = 80,
                    Shield = 50,
                };
                game.Predictor.State = new FlightState
                {
                    Hub = sample.Hub,
                    Throttle = sample.Throttle,
                    Energy = sample.Energy,
                    Cooldown = sample.Cooldown,
                    Velocity = new V3(sample.Speed, 0, 0),
                };
                game.Ships.Add(1, new RemoteShip { HpMax = 100, ShieldMax = 100 });
                var hud = HudReadout.From(game);
                Equal(name, "HUD speed", hud.Speed, (string)expected["speed"]);
                Equal(
                    name,
                    "HUD throttle",
                    hud.Throttle,
                    "throttle " + (string)expected["throttle"]
                );
                Equal(name, "HUD boost", hud.Boost, (string)expected["boost"]);
            }
            Equal(name, "title", got.QuestTitle, (string)expected["questTitle"]);
            Equal(name, "text", got.QuestText, (string)expected["questText"]);
            Equal(name, "speed", got.Speed, (string)expected["speed"]);
            Equal(name, "throttle", got.Throttle, (string)expected["throttle"]);
            Equal(name, "boost", got.Boost, (string)expected["boost"]);
            Equal(name, "skill", got.Skill, (string)expected["skill"]);
            Equal(name, "hold", got.Hold, (string)expected["hold"]);
            Equal(
                name,
                "cargo",
                string.Join("|", got.Cargo),
                string.Join("|", expected["cargo"].Values<string>())
            );
        }
        // Negative controls: absent authoritative profile cannot invent a quest or inventory.
        var missing = CockpitReadoutModel.Build(null, new CockpitFlightSample(), catalog);
        Equal("unknown", "title", missing.QuestTitle, "OBJECTIVE UNAVAILABLE");
        Equal("unknown", "cargo", missing.CargoSummary, "CARGO DATA UNAVAILABLE");
        var partial = CockpitReadoutModel.Build(
            new JObject { ["cargo"] = new JObject() },
            new CockpitFlightSample(),
            catalog
        );
        Equal("unknown", "partial objective", partial.QuestTitle, "OBJECTIVE UNAVAILABLE");
        Equal("unknown", "partial skill", partial.Skill, "SKILL DATA UNAVAILABLE");
        Equal("unknown", "offline speed", missing.Speed, "—");
        Equal("unknown", "offline boost", missing.Boost, "—");
        using var unknownSession = new Session("http://127.0.0.1:18080");
        var noShip = new Game(unknownSession) { Playing = true, You = 1 };
        var unknownHud = HudReadout.From(noShip);
        Equal("unknown HUD", "hull", unknownHud.Hull, HudReadout.Unavailable);
        Equal("unknown HUD", "shield", unknownHud.Shield, HudReadout.Unavailable);
        Console.WriteLine(
            n + " source-executed browser cases + 8 unknown-state controls; mismatches=" + failed
        );
        return failed == 0 ? 0 : 1;
    }
}
