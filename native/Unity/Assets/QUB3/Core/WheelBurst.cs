using System;

namespace Qub3.Native
{
    // Composition of x -> clamp(x + offset, lower, upper) on the throttle domain.
    // The first event is retained separately so an out-of-domain initial throttle
    // also receives the original browser's first clamp. O(1) space and apply time.
    public struct WheelBurst
    {
        const double Min = -.45,
            Max = 1,
            Step = .1;
        double firstSign,
            lower,
            upper,
            constant;
        int steps;
        bool hasEvents,
            hasTail,
            isConstant,
            isNaN;

        public bool HasEvents => hasEvents;
        public double FirstSign => firstSign;

        public void Record(double deltaY)
        {
            double sign =
                double.IsNaN(deltaY) ? double.NaN
                : deltaY > 0 ? 1
                : deltaY < 0 ? -1
                : 0;
            if (!hasEvents)
            {
                hasEvents = true;
                firstSign = sign;
                return;
            }
            if (!hasTail)
            {
                hasTail = true;
                lower = Min;
                upper = Max;
            }
            if (double.IsNaN(sign))
            {
                isNaN = true;
                return;
            }
            if (isNaN)
                return;
            // For a constant map there is no input-dependent translation left.
            // This path also handles arbitrarily long bursts without counter overflow.
            double displacement = -sign * Step;
            if (isConstant)
            {
                constant = Clamp(constant + displacement, Min, Max);
                return;
            }
            lower = Clamp(lower + displacement, Min, Max);
            upper = Clamp(upper + displacement, Min, Max);
            steps +=
                sign < 0 ? 1
                : sign > 0 ? -1
                : 0;
            // Every post-first input lies inside [Min,Max]. At 15 net steps
            // the width 1.45 is exhausted and BOTH ends are the same bound.
            if (steps >= 15 || steps <= -15)
            {
                isConstant = true;
                constant = steps > 0 ? Max : Min;
                steps = 0;
            }
        }

        public void Apply(ThrottleInput throttle)
        {
            if (!hasEvents)
                return;
            // The first step normalizes even out-of-range initial values; the
            // existing method retains stop-hold fields and matches NaN behavior.
            throttle.AdjustWheel(firstSign, true, true, false);
            if (hasTail)
                throttle.ApplyWheelTranslation(steps, lower, upper, isConstant, constant, isNaN);
        }

        public void Reset() => this = default(WheelBurst);

        static double Clamp(double x, double lo, double hi) => Math.Max(lo, Math.Min(hi, x));
    }
}
