using System;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Flight display only. No command generation, guessed inventory, or derived server outcomes.
    public sealed class HudReadout
    {
        public string Shield,
            Hull,
            Boost,
            Speed,
            Throttle,
            Cargo,
            CargoState,
            Navigation,
            Engine,
            Gear,
            Gravity,
            CarrierApproach;
        public double ShieldFill,
            HullFill,
            BoostFill,
            CargoFill,
            Heading;
        public bool CargoAvailable,
            Hub,
            LowHull;
        public const string Unavailable = "Unavailable";

        public static double Fill(double value, double max) =>
            max > 0 && !double.IsNaN(value) && !double.IsNaN(max)
                ? Math.Max(0, Math.Min(1, value / max))
                : 0;

        // Source forward is local -Z (shared.js + native MathD), 0 = north (-Z), 90 = east (+X).
        public static double HeadingDegrees(Q4 orientation)
        {
            V3 f = orientation.Rotate(new V3(0, 0, -1));
            return (Math.Atan2(f.X, -f.Z) * 180 / Math.PI + 360) % 360;
        }

        static string SectorLabel(Game game)
        {
            if (game.SectorTravelSupported && game.World.Ready)
                switch (game.Sector)
                {
                    case "greenhouse":
                        return "GREENHOUSE";
                    case "gravlab":
                        return "GRAVITY TEST RANGE";
                    case "quarry":
                        return "HAVEN · MINING";
                    case "haven":
                        return "SOLARA BELT";
                    case "abyss":
                        return "VELVET ABYSS";
                    case "drift":
                        return "THE DRIFT";
                    case "foundry":
                        return "THE FOUNDRY";
                    case "reach":
                        return "SHATTERED REACH";
                    case "rim":
                        return "BLACK RIM";
                }
            return "SECTOR · navigation unavailable";
        }

        static string Round(double n) => Math.Floor(n + .5).ToString(CultureInfo.InvariantCulture);

        // Field strength and dominant ship-relative axis. Gravity is a world vector;
        // rotate it back to the pilot's frame without subtracting the world position.
        public static string GravityLabel(FlightState s)
        {
            var q = s.Rotation.Normalized;
            V3 local = new Q4(-q.X, -q.Y, -q.Z, q.W).Rotate(s.Gravity);
            double g = local.Length / 9.81;
            if (g < .005) return "GRAV <0.01 g";
            double x = Math.Abs(local.X), y = Math.Abs(local.Y), z = Math.Abs(local.Z);
            string direction = z >= x && z >= y ? (local.Z < 0 ? "AHEAD" : "AFT")
                : y >= x ? (local.Y > 0 ? "UP" : "DOWN") : (local.X > 0 ? "RIGHT" : "LEFT");
            return "GRAV " + g.ToString("0.00", CultureInfo.InvariantCulture) + " g · " + direction;
        }

        // At the same distance where the projected marker clears, retain a small
        // instrument label instead. Never put text over the through-hangar.
        public static string CarrierApproachLabel(World world, string sector, V3 position)
        {
            if (sector != "gravlab" || world == null || !world.Ready) return null;
            foreach (var body in world.Bodies)
            {
                if (body.SourceKind != "hulk") continue;
                double distance = (body.Position - position).Length;
                return !double.IsNaN(distance) && !double.IsInfinity(distance)
                    && distance <= body.Radius + 95
                    ? "MERIDIAN · " + TargetHudGeometry.DistanceLabel(distance) + " m" : null;
            }
            return null;
        }

        public static HudReadout From(Game game)
        {
            if (game == null || !game.Playing)
                return null;
            FlightState s = game.Predictor.State;
            game.Ships.TryGetValue(game.You, out RemoteShip local);
            double hpMax = local != null ? local.HpMax : 0;
            double shieldMax = local != null ? local.ShieldMax : 0;
            var r = new HudReadout
            {
                Hull =
                    hpMax > 0
                        ? Math.Max(0, game.Hp).ToString(CultureInfo.InvariantCulture)
                        : Unavailable,
                Shield = shieldMax > 0 ? Round(game.Shield) : Unavailable,
                HullFill = Fill(game.Hp, hpMax),
                ShieldFill = Fill(game.Shield, shieldMax),
                LowHull = hpMax > 0 && game.Hp / hpMax < .3,
                Hub = s.Hub,
                Boost =
                    s.Hub ? "∞"
                    : s.Cooldown > 0
                        ? s.Cooldown.ToString("0.0", CultureInfo.InvariantCulture) + "s"
                    : Round(s.Energy * 100) + "%",
                BoostFill = Fill(s.Energy, 1),
                Speed = Round(s.Velocity.Length),
                Throttle = "throttle " + Round(s.Throttle * 100) + "%",
                Heading = HeadingDegrees(s.Rotation),
                Engine = s.EngineOff ? "ENGINES OFF" : "ENGINES ON",
                Gravity = game.World.GravityEnabled ? GravityLabel(s) : null,
                CarrierApproach = CarrierApproachLabel(game.World, game.Sector, s.Position),
                Gear =
                    game.Sector == "greenhouse" ? (s.Parked ? "DOCKED · BIO-LAB" : "AUTO-DOCK · APPROACH WITHIN 65 m")
                    : !game.DockingSupported ? "GEAR UNAVAILABLE"
                    : game.Docked ? "DOCKED"
                    : s.Parked ? "SECURING"
                    : s.GearDown ? "GEAR DOWN · level over ring, below 12 m/s"
                    : "GEAR UP · N / View+D-pad down to deploy",
                Navigation = s.Hub
                    ? (game.World.Ready ? "HUB RING" : "HUB · waiting for world")
                    : SectorLabel(game),
                Cargo = Unavailable,
                CargoState = "Hold unavailable",
            };
            // Welcome and cg/prof are server-owned. Missing used/cap remains unavailable;
            // no summing a possibly stale client cargo list or computing a speculative capacity.
            JObject profile = game.Station.Profile;
            if (
                profile?["used"]?.Type == JTokenType.Integer
                && profile["cap"]?.Type == JTokenType.Integer
            )
            {
                long used = (long)profile["used"],
                    cap = (long)profile["cap"];
                if (used >= 0 && cap > 0)
                {
                    r.CargoAvailable = true;
                    r.Cargo =
                        "Cargo "
                        + used.ToString(CultureInfo.InvariantCulture)
                        + "/"
                        + cap.ToString(CultureInfo.InvariantCulture)
                        + (used >= cap ? " · full, head to the station" : "");
                    r.CargoFill = Fill(used, cap);
                    r.CargoState = used == 0 ? "Hold empty" : "Hold aboard";
                }
            }
            return r;
        }
    }
}
