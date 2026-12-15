using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.UnityClient;
using Qub3.Native;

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

    static void ActualCoreCloakIngress()
    {
        using var session = new Session("http://127.0.0.1:1", 3);
        var game = new Game(session) { You = 1 };
        game.World.Ready = true;
        JObject Info(int id, int team) => new JObject
        {
            ["id"] = id, ["team"] = team, ["lo"] = new JObject { ["hull"] = "recon" },
            ["name"] = "synthetic", ["p"] = new JArray(0, 0, 0),
            ["q"] = new JArray(0, 0, 0, 1), ["alive"] = true, ["sp"] = 1,
        };
        foreach (var info in new[] { Info(1, 7), Info(2, 7), Info(3, 8) })
            game.Accept(new JObject { ["t"] = "e", ["e"] = new JArray { new JArray("add", info) } }, 0);
        JArray Row(int id, int flags) => new JArray(id, 50, 60, 70, 0, 0, 0, 1,
            1, 2, 3, 100, 40, flags, .8, 0, 0, 0, 0, 0, 0, 0);
        void Snap(int allyFlag, int enemyFlag) => game.Accept(new JObject
        {
            ["t"] = "s", ["ts"] = 1000,
            ["s"] = new JArray { Row(2, allyFlag), Row(3, enemyFlag) },
        }, 1);
        Snap(1, 1);
        int allySamples = game.Ships[2].Samples.Count, enemySamples = game.Ships[3].Samples.Count;
        Snap(129, 129);
        var ally = game.Ships[2]; var enemy = game.Ships[3];
        Need(!ally.Hidden && ally.Samples.Count == allySamples + 1 && ally.SnapshotFlags == 129,
            "actual Core allied cloak retains pose and typed bit128");
        Need(enemy.Hidden && enemy.Samples.Count == enemySamples && enemy.SnapshotFlags == 129,
            "actual Core enemy cloak blanks pose and retains typed bit128");
        Need(ShipFxRules.RemoteReady(ally.SnapshotFlags, true, ally.Samples[ally.Samples.Count - 1].Velocity.HasValue)
            && ShipFxRules.RemoteCloaked(ally.SnapshotFlags)
            && !ShipFxRules.EmissionVisible(false, ShipFxRules.RemoteCloaked(ally.SnapshotFlags)),
            "actual accepted allied flags must enter native draw as cloak-suppressed");
        Snap(1, 1);
        Need(!game.Ships[2].Hidden && !ShipFxRules.RemoteCloaked(game.Ships[2].SnapshotFlags),
            "actual Core uncloaked flag restores native trail permission");
    }

    static void Main(string[] args)
    {
        var fixture = JObject.Parse(File.ReadAllText(args[0]));
        var catalog = JObject.Parse(File.ReadAllText(args[1]));
        // Literal values of the v26.1 browser expressions (commit 22765a9, _partB.js).
        Need(ShipFxRules.ExhaustRate(true) == 2 && ShipFxRules.ExhaustRate(false) == 1, "boost doubles the exhaust clock");
        foreach (double t in new[] { 0, .07, .5, 3.21 })
        {
            Close(ShipFxRules.EngineScale(5, 0, false, ShipFxRules.EngineFlicker(t)),
                2.5 * (1 + .1 * Math.Sin(t * 22)), 1e-12, "engine glow pulse at " + t);
            for (int i = 0; i < ShipFxRules.TrailPoints; i++)
                Close(ShipFxRules.TrailPulse(i, t), .86 + .14 * Math.Cos(i * .7 - t * 7), 1e-12, "trail pulse");
        }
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
        foreach (JObject row in (JArray)fixture["frameClocks"])
        {
            double seconds = ShipFxRules.BrowserFrameSeconds((double)row["rawMilliseconds"] / 1000);
            Close(seconds, (double)row["dt"], 1e-12, "actual source RAF frame clock");
            double clock = .025;
            ShipFxRules.AdvanceTrail(ref clock, seconds);
            Close(clock, (double)row["trailClock"], 1e-12, "source RAF-fed trail shift");
            Close(.001 + (1 - .001) * (1 - Math.Exp(-seconds * 5)),
                (double)row["gearExtension"], 1e-12, "source RAF-fed gear easing");
        }
        Need(ShipFxRules.BrowserFrameSeconds(.08) == .05, "80ms source cap not flight .1 or remote .25");
        Need(ShipFxRules.BrowserFrameSeconds(0) == .016, "zero-delta browser fallback is not zero");
        var ownSkill = new FlightSkillState { Hull = "recon" };
        ownSkill.Use(2, true);
        Close(ownSkill.Cloak, (double)fixture["cloakCases"][4]["cloakSeconds"], 1e-12,
            "installed Core predicted source cloak activation");
        ownSkill.Tick(.05);
        Close(ownSkill.Cloak, (double)fixture["cloakCases"][5]["cloakSeconds"], 1e-12,
            "installed Core source cloak tick");
        ownSkill.Tick(6);
        Close(ownSkill.Cloak, (double)fixture["cloakCases"][6]["cloakSeconds"], 1e-12,
            "installed Core cloak expiry");
        foreach (JObject row in (JArray)fixture["cloakCases"])
        {
            bool own = (bool?)row["own"] == true;
            bool cloaked = own ? ShipFxRules.OwnCloaked((double)row["cloakSeconds"]) :
                ShipFxRules.RemoteCloaked((int)row["flags"]);
            Need(cloaked == (bool)row["cloaked"], "original accepted cloak bit/timer " + row);
            bool admitted = own || ShipFxRules.RemoteReady((int)row["flags"],
                (bool)row["sampledPose"], (bool)row["velocity"]);
            Need((admitted && ShipFxRules.EmissionVisible(false, cloaked)) ==
                (bool)row["trailVisible"], "original trail visibility " + row);
            Need((admitted && ShipFxRules.EmissionVisible(false, cloaked)) ==
                (bool)row["engineVisible"], "original engine visibility " + row);
        }
        Need(ShipFxRules.RemoteCloaked(null) && !ShipFxRules.RemoteReady(null, true, true),
            "missing remote flags cannot guess absence of cloak");
        Need(!ShipFxRules.EmissionVisible(true, false), "engineOff still silences source trail");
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
        ActualCoreCloakIngress();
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
