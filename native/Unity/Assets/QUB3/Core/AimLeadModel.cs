using System;
using Qub3.Native;

namespace Qub3.TargetAssist.Proposal
{
    // Source target-only aim/lead math. No target acquisition, lock grant or weapon outcome authority.
    public struct AimResult
    {
        public V3 Primary, Secondary;
        public double Yaw, Pitch;
    }

    public static class AimLeadModel
    {
        // Exact S.leadPt arithmetic, including its non-intercept fallback and 1e9 sentinel.
        // Caller provides known values; do not replace missing remote velocity with zero.
        public static V3 LeadPoint(V3 shipPosition, V3 shipVelocity, V3 targetPosition,
            V3 targetVelocity, double speed, double k = 1)
        {
            V3 r = targetPosition - shipPosition, rv = targetVelocity - shipVelocity;
            double a = rv.Dot(rv) - speed * speed, b = 2 * r.Dot(rv), c = r.Dot(r);
            double disc = b * b - 4 * a * c;
            double tt = Math.Sqrt(c) / speed;
            if (Math.Abs(a) > 1e-6 && disc >= 0)
            {
                double sq = Math.Sqrt(disc), t1 = (-b - sq) / (2 * a), t2 = (-b + sq) / (2 * a);
                double m = Math.Min(t1 > 0 ? t1 : 1e9, t2 > 0 ? t2 : 1e9);
                if (m < 1e9) tt = m;
            }
            return targetPosition + rv * (tt * k);
        }

        // THREE.normalize divides by length || 1. V3.Unit's 1e-15 cutoff is NOT source-faithful.
        public static V3 SourceUnit(V3 v) { double n = v.Length; return v / (n == 0 ? 1 : n); }
        static double Clamp(double x, double lo, double hi) => x < lo ? lo : x > hi ? hi : x;

        // Exact target-only playerCtl block. Rotation is the original right-handed ship quaternion;
        // known source rotations are unit quaternions. Do not feed Unity/reflected camera rotations.
        // No selected target => BOTH slots retain nose. 'lockedToSelected' is an external fact,
        // never inferred here from another actor's target or a fabricated accepted lock.
        public static AimResult EvaluateKnown(V3 shipPosition, V3 shipVelocity, Q4 rotation,
            bool hasSelectedTarget, V3 targetPosition, V3 targetVelocity,
            double primarySpeed, double secondarySpeed, bool lockedToSelected, double yaw, double pitch)
        {
            V3 nose = rotation.Rotate(new V3(0, 0, -1));
            var result = new AimResult { Primary = nose, Secondary = nose, Yaw = yaw, Pitch = pitch };
            if (!hasSelectedTarget) return result;
            double cone = Math.Cos(lockedToSelected ? .16 : .045);
            V3 lead = LeadPoint(shipPosition, shipVelocity, targetPosition, targetVelocity, primarySpeed);
            V3 a = SourceUnit(lead - shipPosition);
            if (nose.Dot(a) > cone) result.Primary = a;
            V3 lead2 = LeadPoint(shipPosition, shipVelocity, targetPosition, targetVelocity, secondarySpeed);
            V3 a2 = SourceUnit(lead2 - shipPosition);
            if (nose.Dot(a2) > cone) result.Secondary = a2;
            if (lockedToSelected)
            {
                // THREE Quaternion.invert() conjugates, assumes a unit quaternion; no extra normalization.
                V3 local = new Q4(-rotation.X, -rotation.Y, -rotation.Z, rotation.W).Rotate(a);
                if (local.Z < 0 && Math.Sqrt(local.X * local.X + local.Y * local.Y) < .34)
                {
                    result.Yaw = Clamp(yaw - Clamp(local.X * 2.2, -.35, .35), -1, 1);
                    result.Pitch = Clamp(pitch + Clamp(local.Y * 2.2, -.35, .35), -1, 1);
                }
            }
            return result;
        }

        // Unknown-data boundary; not itself a source rule or a new state machine.
        // Unknown/hidden data -> false and exact nose-only result, without claiming assist/lock parity.
        // Current remote pose must carry a known typed velocity; missing velocity fails closed.
        public static bool TryEvaluate(V3 shipPosition, V3 shipVelocity, Q4 rotation,
            bool hasSelectedTarget, bool hidden, V3 targetPosition, V3? knownTargetVelocity,
            double? knownPrimarySpeed, double? knownSecondarySpeed, bool? knownLockedToSelected,
            double yaw, double pitch, out AimResult result)
        {
            result = EvaluateKnown(shipPosition, shipVelocity, rotation, false, default, default, 1, 1, false, yaw, pitch);
            if (!hasSelectedTarget) return true;
            if (hidden || !knownTargetVelocity.HasValue || !knownPrimarySpeed.HasValue ||
                !knownSecondarySpeed.HasValue || !knownLockedToSelected.HasValue) return false;
            double p = knownPrimarySpeed.Value, s = knownSecondarySpeed.Value;
            if (!Finite(shipPosition) || !Finite(shipVelocity) || !Finite(targetPosition) ||
                !Finite(knownTargetVelocity.Value) || !Finite(p) || !Finite(s) || p <= 0 || s <= 0) return false;
            result = EvaluateKnown(shipPosition, shipVelocity, rotation, true, targetPosition,
                knownTargetVelocity.Value, p, s, knownLockedToSelected.Value, yaw, pitch);
            return true;
        }
        static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        static bool Finite(V3 v) => Finite(v.X) && Finite(v.Y) && Finite(v.Z);
    }
}
