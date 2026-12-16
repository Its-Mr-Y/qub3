using System;
using System.Globalization;
using Newtonsoft.Json.Linq;
using Qub3.Native;

class HudChecks
{
    static void Eq<T>(T got, T expected, string name)
    {
        if (!Equals(got, expected))
            throw new Exception(name + ": " + got + " != " + expected);
    }

    static void Near(double got, double expected, string name)
    {
        if (Math.Abs(got - expected) > 1e-8)
            throw new Exception(name + ": " + got + " != " + expected);
    }

    public static int Run(string[] args)
    {
        if (args.Length > 0 && args[0] == "--snapshot")
        {
            using var snapshotSession = new Session("http://127.0.0.1:18080");
            var g = new Game(snapshotSession)
            {
                Playing = true,
                You = 1,
                Hp = 29,
                Shield = 13,
            };
            g.Ships[1] = new RemoteShip { HpMax = 100, ShieldMax = 50 };
            g.Predictor.State = new FlightState
            {
                Hub = true,
                Energy = 1,
                Velocity = new V3(3, 4, 0),
                Throttle = -.45,
            };
            var h = HudReadout.From(g);
            Console.WriteLine(
                new JObject
                {
                    ["speed"] = h.Speed,
                    ["throttle"] = h.Throttle,
                    ["boost"] = h.Boost,
                    ["shield"] = h.Shield,
                    ["hull"] = h.Hull,
                    ["shieldFill"] = h.ShieldFill,
                    ["hullFill"] = h.HullFill,
                    ["boostFill"] = h.BoostFill,
                    ["headingNorth"] = h.Heading,
                    ["headingEast"] = HudReadout.HeadingDegrees(
                        Q4.EulerXYZ(new V3(0, -Math.PI / 2, 0))
                    ),
                }.ToString(Newtonsoft.Json.Formatting.None)
            );
            return 0;
        }
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        Near(HudReadout.Fill(25, 100), .25, "bar fraction");
        Near(HudReadout.Fill(200, 100), 1, "bar maximum");
        Near(HudReadout.Fill(-1, 100), 0, "bar minimum");
        Near(HudReadout.Fill(1, 0), 0, "unknown maximum");
        Near(HudReadout.HeadingDegrees(Q4.Identity), 0, "-Z north");
        Near(HudReadout.HeadingDegrees(Q4.EulerXYZ(new V3(0, -Math.PI / 2, 0))), 90, "+X east");
        Near(HudReadout.HeadingDegrees(Q4.EulerXYZ(new V3(0, Math.PI / 2, 0))), 270, "-X west");
        using var session = new Session("http://127.0.0.1:18080"); // not signed in; no network I/O
        var game = new Game(session)
        {
            Playing = true,
            You = 1,
            Hp = 29,
            Shield = 13,
            DockingSupported = true,
        };
        game.Predictor.State = new FlightState
        {
            Velocity = new V3(3, 4, 0),
            Throttle = -.45,
            Hub = true,
            Energy = 1,
        };
        game.Ships[1] = new RemoteShip { HpMax = 100, ShieldMax = 50 };
        var r = HudReadout.From(game);
        Eq(r.Speed, "5", "velocity magnitude");
        Eq(r.Throttle, "throttle -45%", "negative throttle");
        Eq(r.Boost, "∞", "unlimited Hub boost");
        Near(r.HullFill, .29, "authoritative hp");
        Near(r.ShieldFill, .26, "authoritative shield");
        Eq(r.LowHull, true, "low hull");
        Eq(r.CargoAvailable, false, "unknown cargo not invented");
        Eq(r.Cargo, "Unavailable", "unknown cargo label");
        Eq(r.Gear.StartsWith("GEAR UP"), true, "gear guidance");
        game.Predictor.State.Hub = false;
        game.Predictor.State.Cooldown = 1.26;
        game.Predictor.State.Energy = .34;
        r = HudReadout.From(game);
        Eq(r.Boost, "1.3s", "cooldown invariant decimal");
        game.Predictor.State.Cooldown = 0;
        r = HudReadout.From(game);
        Eq(r.Boost, "34%", "boost percentage");
        Eq(
            r.Navigation,
            "SECTOR · navigation unavailable",
            "unnegotiated sector label stays unavailable"
        );
        game.SectorTravelSupported = true;
        game.World.Ready = true;
        game.Sector = "rim";
        Eq(
            HudReadout.From(game).Navigation,
            "BLACK RIM",
            "accepted Rim label agrees with navigation panel"
        );
        game.Sector = "drift";
        Eq(HudReadout.From(game).Navigation, "THE DRIFT", "accepted Drift label");
        game.Sector = "haven";
        Eq(HudReadout.From(game).Navigation, "SOLARA BELT", "accepted haven ID uses shared SECTORS.haven name");
        game.Sector = "unsupported";
        Eq(
            HudReadout.From(game).Navigation,
            "SECTOR · navigation unavailable",
            "unknown sector is not invented"
        );

        game.Station.Accept(
            new JObject
            {
                ["t"] = "cg",
                ["cargo"] = new JObject(),
                ["vault"] = new JObject(),
                ["tradeSeq"] = 0,
                ["credits"] = 0,
                ["used"] = 20,
                ["cap"] = 20,
            }
        );
        r = HudReadout.From(game);
        Eq(r.Cargo, "Cargo 20/20 · full, head to the station", "server cargo full");
        Near(r.CargoFill, 1, "cargo bar");
        foreach (double height in new[] { 360d, 720d, 1080d })
        {
            Near(
                FlightHudGeometry.SkillTop(height, false)
                    + FlightHudGeometry.SkillHeight
                    + FlightHudGeometry.RowGap,
                FlightHudGeometry.WeaponTop(height),
                "skill/weapon rows preserve source order and exact gap without overlap"
            );
            Near(
                FlightHudGeometry.SkillTop(height, true) + FlightHudGeometry.SkillHeight,
                height - FlightHudGeometry.Bottom,
                "safe Hub hidden weapon row leaves skills at bottom"
            );
        }
        FlightHudGeometry.Cursor(
            1280,
            720,
            .5,
            -.25,
            out double cursorX,
            out double cursorY,
            out double radius
        );
        Near(radius, 216, "source steering cursor radius");
        Near(cursorX, 748, "source steering cursor pixel X");
        Near(cursorY, 306, "source steering cursor pixel Y");
        game.Playing = false;
        Eq(HudReadout.From(game) == null, true, "no flight readout without play");
        Console.WriteLine(
            "HUD readout/heading/gauge checks passed (pure core, not a rendered player test)."
        );
        return 0;
    }
}
