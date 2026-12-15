using System;

namespace Qub3.Native
{
    // Orbit camera locked to the local ship; never an actor position, target or outbound capability.
    // Input and rendering adapters keep both the pose and floating origin in double precision.
    public sealed class SourceFreecam
    {
        public const double MinDistance = 8, MaxDistance = 60, DefaultDistance = 24;
        public bool Active { get; private set; }
        public V3 Target { get; private set; }
        public double Distance { get; private set; } = DefaultDistance;
        public V3 Position { get; private set; }
        public double Pitch { get; private set; }
        public double Yaw { get; private set; }
        public double Roll { get; private set; }
        public Q4 Rotation => new Q4(0, Math.Sin(Yaw / 2), 0, Math.Cos(Yaw / 2))
            * new Q4(Math.Sin(Pitch / 2), 0, 0, Math.Cos(Pitch / 2))
            * new Q4(0, 0, Math.Sin(Roll / 2), Math.Cos(Roll / 2));
        public int Generation { get; private set; }
        public int Mid { get; private set; }
        public int Spawn { get; private set; }
        public long WorldEpoch { get; private set; }
        public string Sector { get; private set; }
        public bool SameScope(int generation, long epoch, int mid, int spawn, string sector) =>
            Active && Generation == generation && WorldEpoch == epoch && Mid == mid && Spawn == spawn && Sector == sector;
        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
        static bool Finite(V3 v) => Finite(v.X) && Finite(v.Y) && Finite(v.Z);
        public bool Start(bool admitted, V3 ship, Q4 shipRotation, double radius,
            int generation, long epoch, int mid, int spawn, string sector)
        {
            if (!admitted || Active || string.IsNullOrEmpty(sector) || !Finite(radius) || radius <= 0 || !Finite(ship)) return false;
            var q = shipRotation.Normalized;
            // Extract ship yaw/pitch in right-handed YXZ order; zero roll so orbit remains level.
            double m13 = 2 * (q.X * q.Z + q.Y * q.W), m23 = 2 * (q.Y * q.Z - q.X * q.W);
            double m33 = 1 - 2 * (q.X * q.X + q.Y * q.Y);
            double shipPitch = Math.Asin(Math.Max(-1, Math.Min(1, -m23)));
            Yaw = Math.Abs(m23) < .9999999
                ? Math.Atan2(m13, m33)
                : Math.Atan2(-2 * (q.X * q.Z - q.Y * q.W), 1 - 2 * (q.Y * q.Y + q.Z * q.Z));
            Pitch = Clamp(shipPitch - .22, -Math.PI * .48, Math.PI * .48);
            Roll = 0;
            Target = ship;
            double offsetY = radius + 5, offsetZ = radius * 4 + 12;
            Distance = Clamp(Math.Sqrt(offsetY * offsetY + offsetZ * offsetZ), MinDistance, MaxDistance);
            UpdatePosition();
            Generation = generation; WorldEpoch = epoch; Mid = mid; Spawn = spawn; Sector = sector;
            Active = true;
            return true;
        }
        public void Stop() { Active = false; Sector = null; }
        void UpdatePosition()
        {
            Position = Target + Rotation.Rotate(new V3(0, 0, Distance));
        }
        // Positive notches = scroll up = zoom in toward the ship.
        public void Zoom(double notches)
        {
            if (!Active || !Finite(notches) || notches == 0) return;
            Distance = Clamp(Distance - notches * 3.0, MinDistance, MaxDistance);
            UpdatePosition();
        }
        public void MouseLook(double dx, double dy, double sensitivity, bool invert)
        {
            if (!Active || !Finite(dx) || !Finite(dy) || !Finite(sensitivity)) return;
            Yaw -= dx * .002 * sensitivity;
            Pitch = Clamp(Pitch - dy * .002 * sensitivity * (invert ? -1 : 1), -Math.PI * .48, Math.PI * .48);
            UpdatePosition();
        }
        public void Update(V3 ship, double dt, double padX, double padY, double padSensitivity, bool padInvert)
        {
            if (!Active) return;
            if (Finite(ship)) Target = ship;
            if (Finite(dt) && dt > 0 && Finite(padX) && Finite(padY) && Finite(padSensitivity))
            {
                Yaw -= padX * dt * 1.8 * padSensitivity;
                Pitch = Clamp(Pitch - padY * dt * 1.8 * padSensitivity * (padInvert ? -1 : 1), -Math.PI * .48, Math.PI * .48);
            }
            UpdatePosition();
        }
        static double Clamp(double v, double min, double max) => Math.Max(min, Math.Min(max, v));
        // _partB.js fixed-step: ZERO+brake, P.thr=0, persistent engine and gear flags.
        public static Command Neutral(bool engineOff, bool gearDown) => new Command
        {
            Brake = true, EngineOff = engineOff, GearDown = gearDown
        };
        public static void Dead(double x, double y, double d, out double dx, out double dy)
        {
            double m = Math.Sqrt(x * x + y * y);
            if (m < d || m == 0) { dx = dy = 0; return; }
            double scale = Math.Pow(Math.Min(1, (m - d) / (1 - d)), 1.5) / m;
            dx = x * scale; dy = y * scale;
        }
    }
}
