using System;

namespace Qub3.Native
{
    // Browser onSnap clock policy, expressed relative to a monotonic local clock.
    // An epoch offset cancels algebraically: off = serverMs - localMs; fast upward,
    // 2% downward smoothing, then Math.round(srvNow() - 130) for input history.
    // Presentation timestamp only. Node independently clamps rewind to MAXREW.
    public sealed class CombatClock
    {
        bool known;
        double offset;

        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        public void Reset()
        {
            known = false;
            offset = 0;
        }

        public void Observe(double serverMilliseconds, double localSeconds)
        {
            if (
                !Finite(serverMilliseconds)
                || serverMilliseconds <= 0
                || serverMilliseconds > 9007199254740991d
                || !Finite(localSeconds)
                || localSeconds < 0
            )
                return;
            double candidate = serverMilliseconds - localSeconds * 1000;
            if (!known || candidate > offset)
                offset = candidate;
            else
                offset += (candidate - offset) * .02;
            known = true;
        }

        // Exact unrounded srvNow()-130 for remote interpolation. No wall/receipt fallback:
        // without a server clock observation, current motion time is unknown.
        public bool TryRenderMilliseconds(double localSeconds, out double renderServerMilliseconds)
        {
            renderServerMilliseconds = 0;
            if (!known || !Finite(localSeconds) || localSeconds < 0) return false;
            renderServerMilliseconds = localSeconds * 1000 + offset - 130;
            return Finite(renderServerMilliseconds);
        }

        public double ShotMilliseconds(double localSeconds, double fallbackWallMilliseconds)
        {
            double serverNow =
                known && Finite(localSeconds) && localSeconds >= 0
                    ? localSeconds * 1000 + offset
                    : fallbackWallMilliseconds;
            return Finite(serverNow) ? Math.Floor(serverNow - 130 + .5) : 0;
        }
    }
}
