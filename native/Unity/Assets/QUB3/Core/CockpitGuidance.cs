using System;

namespace Qub3.Native
{
    // Port of _guidance.js QUB3_GUIDANCE.docking plus the dockingGuidance() hint wrapper.
    // Advisory presentation only; never changes flight or authoritative docking rules.
    public sealed class CockpitDockGuidance
    {
        // Option 3 Hub moving floating circular docking discs (matches shared.js hubDiscPos/hubDiscVel).
        public const int DiscCount = 6;
        public const double Inner = 0, Outer = 190, Ceiling = 48, SpeedLimit = 45;
        public static double HubClockSeconds;

        public static void DiscPosition(int i, double t, out double x, out double y, out double z)
        {
            double angle = i * (Math.PI / 3.0) + t * 0.0065;
            double r = 1080.0 + 140.0 * Math.Sin(t * 0.017 + i * 1.0471975512);
            y = 140.0 * Math.Sin(t * 0.015 + i * 2.0943951024);
            x = Math.Sin(angle) * r;
            z = Math.Cos(angle) * r;
        }

        public static void DiscVelocity(int i, double t, out double vx, out double vy, out double vz)
        {
            DiscPosition(i, t, out double ax, out double ay, out double az);
            DiscPosition(i, t + 0.05, out double bx, out double by, out double bz);
            vx = (bx - ax) * 20.0;
            vy = (by - ay) * 20.0;
            vz = (bz - az) * 20.0;
        }

        public static bool TryFindDockDeck(double px, double py, double pz,
            out double deckY, out double vx, out double vy, out double vz)
        {
            return TryFindDockDeck(px, py, pz, out _, out _, out deckY, out _, out vx, out vy, out vz);
        }

        public static bool TryFindDockDeck(double px, double py, double pz,
            out int discIndex, out double discX, out double deckY, out double discZ,
            out double vx, out double vy, out double vz)
        {
            double t = HubClockSeconds;
            for (int i = 0; i < DiscCount; i++)
            {
                DiscPosition(i, t, out double dx0, out double dy0, out double dz0);
                double dx = px - dx0, dz = pz - dz0;
                double r = Math.Sqrt(dx * dx + dz * dz);
                if (r >= Inner && r <= Outer && py >= dy0 - 4.0 && py < dy0 + Ceiling)
                {
                    discIndex = i;
                    discX = dx0;
                    deckY = dy0;
                    discZ = dz0;
                    DiscVelocity(i, t, out vx, out vy, out vz);
                    return true;
                }
            }
            discIndex = -1;
            discX = deckY = discZ = vx = vy = vz = 0;
            return false;
        }
        public string Phase, Action, Hint;
        public int Speed, Altitude, Distance;
        public bool Cargo, UnloadZone;
        // Browser docking().p: the docking disc point the world marker is drawn on.
        public double TargetX, TargetY, TargetZ;

        public static bool Aligned(double qx, double qz) =>
            1 - 2 * (qx * qx + qz * qz) >= Math.Cos(Math.PI / 12);

        static int Round(double d) => (int)Math.Floor(d + .5);

        // Returns null exactly where the browser does. Key names are supplied by the caller
        // (live keyName/padName of the player's current binding).
        public static CockpitDockGuidance Compute(
            double px, double py, double pz,
            double vx, double vy, double vz,
            double qx, double qz,
            bool gear, bool engineOff, bool park, bool cargo, bool requested,
            string gearKey, string brakeKey)
        {
            double t = HubClockSeconds;
            int bestIdx = 0;
            double nx = 0, ny = 0, nz = 0, bestDistSq = double.PositiveInfinity;
            for (int i = 0; i < DiscCount; i++)
            {
                DiscPosition(i, t, out double x, out double y, out double z);
                double dx = px - x, dy = py - y, dz = pz - z;
                double dsq = dx * dx + dy * dy + dz * dz;
                if (dsq < bestDistSq) { bestDistSq = dsq; bestIdx = i; nx = x; ny = y; nz = z; }
            }
            DiscVelocity(bestIdx, t, out double dvx, out double dvy, out double dvz);
            double rx = px - nx, rz = pz - nz;
            double relY = py - ny;
            double radius = Math.Sqrt(rx * rx + rz * rz);
            double gap = Math.Max(Inner - radius, Math.Max(0, radius - Outer));
            if (!cargo && !requested && !park && (gap >= 140 || relY <= -20 || relY >= 160))
                return null;
            double rvx = vx - dvx, rvy = vy - dvy, rvz = vz - dvz;
            double speed = Math.Sqrt(rvx * rvx + rvy * rvy + rvz * rvz);
            double targetRadius = gap != 0 ? (Inner + Outer) / 2 : radius;
            double tx = nx + (radius != 0 ? rx / radius * targetRadius : 0),
                ty = ny + 20,
                tz = nz + (radius != 0 ? rz / radius * targetRadius : targetRadius);
            string phase = "settling", action = "Settling on the landing disc";
            if (park)
            {
                ty = py;
                phase = "parked";
                action = "Docked · raise gear to release";
            }
            else if (gap != 0)
            {
                phase = "approach";
                action = "Approach any floating landing disc";
                ty = ny + 55;
            }
            else if (relY < 0)
            {
                phase = "climb";
                action = "Approach from above the landing disc";
            }
            else if (speed >= SpeedLimit)
            {
                phase = "brake";
                action = engineOff ? "Start engines to brake" : "Brake below " + (int)SpeedLimit + " m/s";
            }
            else if (!gear)
            {
                phase = "gear";
                action = "Lower landing gear";
            }
            else if (relY >= Ceiling)
            {
                phase = "descend";
                action = "Descend toward the landing disc";
            }
            else if (!Aligned(qx, qz))
            {
                phase = "align";
                action = engineOff ? "Start engines to level the ship" : "Level the ship with the deck";
            }
            string hint = phase == "gear" ? gearKey + " lower gear"
                : phase == "brake" && !engineOff ? brakeKey + " · " + action
                : action;
            return new CockpitDockGuidance
            {
                Phase = phase,
                TargetX = tx,
                TargetY = ty,
                TargetZ = tz,
                Action = action,
                Hint = hint,
                Speed = Round(speed),
                Altitude = Round(relY),
                Distance = Round(Math.Sqrt((px - tx) * (px - tx) + (py - ty) * (py - ty) + (pz - tz) * (pz - tz))),
                Cargo = cargo,
                UnloadZone = park,
            };
        }
    }
}
