using System;

namespace Qub3.Native
{
    // Original public/_partA.js newProj/beamSet/beamHold/beamDraw and shared.js WEAPONS.
    // No collision, damage, target, homing or server echo decisions are made here.
    public static class SourceProjectileVisualPolicy
    {
        public const int BoltCapacity = 128;
        public const double BeamTtl = .18;
        public const double BeamHoldFloor = BeamTtl * .6;
        public const double LaserRange = 850; // source WEAPONS.laser.range; NOT a traced hit distance.
        public const double HomeTurn = 1.6, HomeDelay = .12, HomeMaxStep = .1; // shared.js HOME_TURN/HOME_DELAY
        // shared.js homeStep: false once the target is behind the bolt (then it flies straight).
        public static bool HomeStep(V3 pos, ref V3 vel, V3 target, double dt)
        {
            V3 d = target - pos;
            double len = d.Length;
            if (len < 1e-3) return true;
            d = d / len;
            double spd = vel.Length;
            V3 v = vel / (spd > 0 ? spd : 1);
            double c = Math.Max(-1, Math.Min(1, v.Dot(d)));
            if (c < .1) return false;
            double ang = Math.Acos(c);
            if (ang > 1e-4)
            {
                double t = Math.Min(1, HomeTurn * dt / ang);
                v = (v + (d - v) * t).Unit;
            }
            vel = v * spd;
            return true;
        }
        public static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n) && Math.Abs(n) <= 1e9;
        public static bool Finite(V3 v) => Finite(v.X) && Finite(v.Y) && Finite(v.Z);
        public static bool Admit(OwnGunVisualState.Visual v)
        {
            if (v == null || !v.MayDraw || v.Slot < 0 || v.Slot > 1
                || !OwnGunSourceCatalog.Weapons.TryGetValue(v.WeaponKey ?? "", out var w)
                || v.Beam != w.Beam || v.Rocket != w.Rocket || v.Color != w.Color
                || v.Size != w.Size || v.Life != w.Life || !Finite(v.Muzzle)
                || !Finite(v.Velocity) || !Finite(v.Aim) || v.Aim.Length < .9
                || v.Aim.Length > 1.1 || (!v.Beam && v.Velocity.Length < 1e-8)) return false;
            return true;
        }
        // No per-shot ID in received f/bz. The server message also lacks accepted
        // sequence, ACK and spawn: never discard an independently accepted echo.
        public static bool SuppressReceivedEcho(bool drew, bool sameActor, bool sameSlot,
            bool correlatedSequenceAndSpawn) => drew && sameActor && sameSlot && correlatedSequenceAndSpawn;
    }
}
