using System;

namespace Qub3.Native
{
    // _freecam.js: a local camera, never an actor position, target or outbound capability.
    // Input and rendering adapters keep both the pose and floating origin in double precision.
    public sealed class SourceFreecam
    {
        public bool Active { get; private set; }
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
        public bool Start(bool admitted, V3 ship, Q4 shipRotation, double radius,
            int generation, long epoch, int mid, int spawn, string sector)
        {
            if (!admitted || Active || string.IsNullOrEmpty(sector) || radius <= 0) return false;
            var q = shipRotation.Normalized;
            Position = ship + q.Rotate(new V3(0, radius + 5, radius * 4 + 12));
            // three.js Euler.setFromQuaternion(q,'YXZ'); retain roll on entry, zero roll only at gimbal lock.
            double m13 = 2 * (q.X * q.Z + q.Y * q.W), m23 = 2 * (q.Y * q.Z - q.X * q.W);
            double m33 = 1 - 2 * (q.X * q.X + q.Y * q.Y);
            Pitch = Math.Asin(Math.Max(-1, Math.Min(1, -m23)));
            if (Math.Abs(m23) < .9999999)
            {
                Yaw = Math.Atan2(m13, m33);
                Roll = Math.Atan2(2 * (q.X * q.Y + q.Z * q.W), 1 - 2 * (q.X * q.X + q.Z * q.Z));
            }
            else
            {
                Yaw = Math.Atan2(-2 * (q.X * q.Z - q.Y * q.W), 1 - 2 * (q.Y * q.Y + q.Z * q.Z));
                Roll = 0;
            }
            Generation = generation; WorldEpoch = epoch; Mid = mid; Spawn = spawn; Sector = sector;
            Active = true;
            return true;
        }
        public void Stop() { Active = false; Sector = null; }
        public void MouseLook(double dx, double dy, double sensitivity, bool invert)
        {
            if (!Active) return;
            Yaw -= dx * .002 * sensitivity;
            Pitch = Clamp(Pitch - dy * .002 * sensitivity * (invert ? -1 : 1), -Math.PI * .49, Math.PI * .49);
        }
        public void Update(double dt, double padX, double padY, double padSensitivity, bool padInvert,
            double strafeRight, double strafeLeft, double rise, double fall, double backward, double forward,
            double leftX, double leftY, bool boost, double bound)
        {
            if (!Active) return;
            Yaw -= padX * dt * 1.8 * padSensitivity;
            Pitch = Clamp(Pitch - padY * dt * 1.8 * padSensitivity * (padInvert ? -1 : 1), -Math.PI * .49, Math.PI * .49);
            var move = new V3(Clamp(strafeRight - strafeLeft + leftX, -1, 1), rise - fall,
                Clamp(backward - forward + leftY, -1, 1));
            if (move.Length > 1) move = move.Unit;
            Position += Rotation.Rotate(move) * (dt * (boost ? 240 : 60));
            if (Position.Length > bound) Position = Position.Unit * bound;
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
