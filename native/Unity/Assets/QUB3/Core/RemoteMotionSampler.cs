using System;

namespace Qub3.Native
{
    // PROPOSED leaf: caller supplies srvNow()-130 in server milliseconds, original RH coordinates.
    // No clock, actor lifecycle, authority, selection, or rendering ownership.
    public static class RemoteMotionSampler
    {
        public static bool TrySample(RemoteShip ship, double renderServerMilliseconds, out RemoteSample pose)
        {
            pose = null;
            if (ship == null || ship.Hidden || !Finite(renderServerMilliseconds))
                return false;

            // Initial info has no original snapshot time/velocity. Never synthesize either.
            // Use only the latest contiguous known suffix; known nonfinite entries fail closed.
            int first = -1, last = -1;
            for (int n = 0; n < ship.Samples.Count; n++)
            {
                var sample = ship.Samples[n];
                if (!Known(sample))
                {
                    // Explicit native safety outside the original fully known sample domain:
                    // a missing latest time/velocity must not become stale known aim data.
                    // Resume only with the newest contiguous known suffix, never across a gap.
                    first = last = -1;
                    continue;
                }
                if (!Valid(sample))
                    return false;
                if (first < 0)
                    first = n;
                last = n;
            }
            if (first < 0)
                return false;

            double rt = renderServerMilliseconds;
            var end = ship.Samples[last];
            if (rt >= end.ServerMilliseconds.Value)
            {
                double dt = Math.Min(.25, (rt - end.ServerMilliseconds.Value) / 1000);
                pose = Result(end, end.P + end.Velocity.Value * dt, end.Q, end.Velocity.Value, rt);
                return true;
            }

            // Walk arrival order exactly as interp does; DO NOT sort/deduplicate timestamps.
            int i = last, previous = PreviousKnown(ship, i);
            while (previous >= first && ship.Samples[previous].ServerMilliseconds.Value > rt)
            {
                i = previous;
                previous = PreviousKnown(ship, i);
            }
            if (previous < first)
            {
                var begin = ship.Samples[first];
                pose = Result(begin, begin.P, begin.Q, begin.Velocity.Value, rt);
                return true;
            }

            var a = ship.Samples[previous];
            var c = ship.Samples[i];
            double k = Math.Max(0, Math.Min(1, (rt - a.ServerMilliseconds.Value)
                / Math.Max(1, c.ServerMilliseconds.Value - a.ServerMilliseconds.Value)));
            pose = Result(c, a.P + (c.P - a.P) * k, ThreeSlerp(a.Q, c.Q, k),
                a.Velocity.Value + (c.Velocity.Value - a.Velocity.Value) * k, rt);
            return true;
        }

        static int PreviousKnown(RemoteShip ship, int i)
        {
            while (--i >= 0)
                if (Known(ship.Samples[i]))
                    return i;
            return -1;
        }

        static bool Known(RemoteSample s) => s != null && s.ServerMilliseconds.HasValue && s.Velocity.HasValue;
        static bool Finite(double d) => !double.IsNaN(d) && !double.IsInfinity(d);
        static bool Valid(RemoteSample s) => Finite(s.ServerMilliseconds.Value)
            && Finite(s.P.X) && Finite(s.P.Y) && Finite(s.P.Z)
            && Finite(s.Q.X) && Finite(s.Q.Y) && Finite(s.Q.Z) && Finite(s.Q.W)
            && Finite(s.Velocity.Value.X) && Finite(s.Velocity.Value.Y) && Finite(s.Velocity.Value.Z);

        static RemoteSample Result(RemoteSample metadata, V3 p, Q4 q, V3 v, double rt) => new RemoteSample
        {
            P = p, Q = q, Velocity = v, ServerMilliseconds = rt,
            // Convenience metadata only; current lifecycle/flags MUST gate the consumer separately.
            Alive = metadata.Alive, GearDown = metadata.GearDown,
        };

        // Pinned Three r187 Quaternion.slerp. No input normalization or t=0/1 shortcut.
        // Q4.Slerp has a strict > cutoff (not >=) and different lerp arithmetic.
        static Q4 ThreeSlerp(Q4 a, Q4 b, double t)
        {
            double dot = a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W;
            if (dot < 0)
            {
                b = new Q4(-b.X, -b.Y, -b.Z, -b.W);
                dot = -dot;
            }
            double s = 1 - t;
            if (dot < .9995)
            {
                double theta = Math.Acos(dot), sin = Math.Sin(theta);
                s = Math.Sin(s * theta) / sin;
                t = Math.Sin(t * theta) / sin;
                return new Q4(a.X * s + b.X * t, a.Y * s + b.Y * t,
                    a.Z * s + b.Z * t, a.W * s + b.W * t);
            }
            var q = new Q4(a.X * s + b.X * t, a.Y * s + b.Y * t,
                a.Z * s + b.Z * t, a.W * s + b.W * t);
            double length = Math.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W);
            if (length == 0)
                return Q4.Identity;
            double inverseLength = 1 / length;
            return new Q4(q.X * inverseLength, q.Y * inverseLength, q.Z * inverseLength, q.W * inverseLength);
        }
    }
}
