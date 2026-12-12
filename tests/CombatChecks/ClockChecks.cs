using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class ClockChecks
{
    static int checks;

    static void Check(bool b, string label)
    {
        checks++;
        if (!b)
            throw new Exception("clock: " + label);
    }

    public static void Run()
    {
        var fixture = JObject.Parse(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "clock-oracle.json"))
        );
        var clock = new CombatClock();
        var rows = (JArray)fixture["rows"];
        foreach (JObject row in rows)
        {
            double wall = (double)row["wall"],
                local = (double)row["local"];
            if (row["ts"].Type != JTokenType.Null)
                clock.Observe((double)row["ts"], local);
            // Browser wall and mono share a fixed epoch shift in this recorded trace.
            double value = clock.ShotMilliseconds(local, wall);
            Check(
                value == (double)row["shot"],
                "browser smoothing frame " + checks + ": " + value + "/" + row["shot"]
            );
        }
        Check(
            (double)rows[2]["shot"] != Math.Floor((double)rows[2]["ts"] + 50 - 130 + .5),
            "reject latest snapshot offset"
        );
        Check((double)rows[3]["shot"] != (double)rows[3]["wall"] - 130, "reject raw UTC timestamp");
        clock.Observe(double.NaN, 11);
        clock.Observe(double.PositiveInfinity, 11);
        clock.Observe(-1, 11);
        Check(
            clock.ShotMilliseconds((double)rows[7]["local"], 0) == (double)rows[7]["shot"],
            "invalid snapshots ignored"
        );
        clock.Reset();
        Check(
            clock.ShotMilliseconds(11, 101000) == (double)fixture["resetShot"],
            "reset falls back to wall before first snapshot"
        );
        Check(clock.ShotMilliseconds(double.NaN, double.NaN) == 0, "invalid fallback finite");
        Console.WriteLine("PASS " + checks + " browser-clock source-trace assertions");
    }
}
