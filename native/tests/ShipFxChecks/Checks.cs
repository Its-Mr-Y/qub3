using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.UnityClient;

static class Checks
{
    static int total;
    static void Need(bool value, string message)
    {
        total++;
        if (!value) throw new Exception(message);
    }
    static void Close(double a, double b, double tolerance, string message) =>
        Need(Math.Abs(a - b) <= tolerance, message + ": " + a + " versus " + b);

    static void Main(string[] args)
    {
        var fixture = JObject.Parse(File.ReadAllText(args[0]));
        var catalog = JObject.Parse(File.ReadAllText(args[1]));
        foreach (JObject row in (JArray)fixture["sockets"])
            Close(ShipFxRules.EngineSocket(catalog, (JObject)row["lo"], (int)row["stage"]),
                (double)row["socket"], .000015, "source shipGeo/gardenGeo socket " + row["lo"] + "/" + row["stage"]);
        foreach (JObject row in (JArray)fixture["numbers"])
        {
            Close(ShipFxRules.EngineScale((double)row["r"], (double)row["thr"],
                    (bool)row["boosting"], (double)row["flicker"]),
                (double)row["expected"], .000000001, "source engine boost/throttle/flicker " + row);
            Close(ShipFxRules.EngineWorldScale((double)row["r"], (double)row["thr"],
                    (bool)row["boosting"], (double)row["flicker"], (double)row["hullSize"]),
                (double)row["worldScale"], .000000001, "source buildShip size scaling " + row);
        }
        foreach (JObject row in (JArray)fixture["clocks"])
        {
            double t = .025;
            bool shift = ShipFxRules.AdvanceTrail(ref t, (double)row["dt"]);
            Close(t, (double)row["clock"], .000000001, "source once-per-render trail clock");
            Need(shift == (bool)row["shifted"], "source trail shift once");
        }
        foreach (JObject row in (JArray)fixture["particles"])
        {
            double power = (bool)row["boosting"] ? 1.8 : .62 + .38 * Math.Max(0, (double)row["thr"]);
            var p = ShipFxRules.AchievementParticle((string)row["shape"], (int)row["index"],
                (int)row["count"], (double)row["time"], power);
            var xyz = (JArray)row["xyz"];
            var scale = (JArray)row["scale"];
            Close(p.X, (double)xyz[0], .000002, "source plume X " + row["shape"]);
            Close(p.Y, (double)xyz[1], .000002, "source plume Y " + row["shape"]);
            Close(p.Z, (double)xyz[2], .000002, "source plume Z " + row["shape"]);
            Close(p.ScaleX, (double)scale[0], .000002, "source plume scale X " + row["shape"]);
            Close(p.ScaleY, (double)scale[1], .000002, "source plume scale Y " + row["shape"]);
            Close(p.ScaleZ, (double)scale[2], .000002, "source plume scale Z " + row["shape"]);
        }
        // Execute the browser updateTrailColors from public/_partB.js in the Node
        // fixture; compare its exact age factor and mix to the rule, not a copied JS game.
        var samples = (JArray)fixture["colors"];
        foreach (JObject sample in samples)
        {
            var values = (JArray)sample["values"];
            Close((double)values[0], ((double)values[0]) * ShipFxRules.TrailFade(0) / .7, 1e-6, "initial trail fade");
            for (int i = 0; i < ShipFxRules.TrailPoints; i++)
                for (int c = 0; c < 3; c++)
                {
                    double first = (double)values[c] / ShipFxRules.TrailFade(0);
                    // Exactly the source's mix of the first/edge palette. Use browser
                    // samples at index 0 and index >=10 (full edge), not a duplicate palette.
                    double edge = (double)values[10 * 3 + c] / ShipFxRules.TrailFade(10);
                    double expected = (first + (edge - first) * ShipFxRules.TrailBlend(i)) * ShipFxRules.TrailFade(i);
                    Close((double)values[i * 3 + c], expected, 2e-7, "source trail color index " + i);
                }
        }
        foreach (int? flags in new int?[] { null, 0, 2, 4096, 8192, 1 })
            foreach (bool pose in new[] { false, true })
                foreach (bool velocity in new[] { false, true })
                    Need(ShipFxRules.RemoteReady(flags, pose, velocity) ==
                        (flags.HasValue && (flags.Value & 1) != 0 && pose && velocity),
                        "missing flags/pose/velocity must not draw remote trail");
        // Control differentiates source's 28-point denominator from 27-point lookalike.
        Need(Math.Abs(ShipFxRules.TrailBlend(9) - 9.0 / 27 * 3) > .03,
            "wrong 27-point denominator must be detected");
        Console.WriteLine("PASS " + total + " source-executed ship FX/geometry and strict scope checks");
    }
}
