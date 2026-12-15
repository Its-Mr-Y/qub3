using System;

namespace Qub3.UnityClient
{
    // Engine-free gate/scale formulas of browser _visualfx.js visualCombatSync (plume part).
    public static class ShipEnhancedEngineFlameRules
    {
        public const double MaxDistanceSquared = 1440000.0; // 1200 m

        // Throttle unknown (remote actors) hides the flame instead of guessing.
        public static bool Visible(bool enhancedCombat, bool alive, bool shown, bool cloaked,
            double distanceSquared, bool engineOff, double? throttle) =>
            enhancedCombat && alive && shown && !cloaked && distanceSquared < MaxDistanceSquared
            && !engineOff && throttle.HasValue;

        public static double Width(double sizeX, bool boost) =>
            Math.Max(0.18, Math.Min(2, sizeX * 0.1)) * (1 + (boost ? 0.25 : 0));

        public static double Length(double sizeZ, double throttle, bool boost)
        {
            double thr = Math.Max(0, Math.Min(1, throttle));
            return Math.Max(1, sizeZ) * (0.1 + thr * 0.3 + (boost ? 0.35 : 0));
        }

        // buildShip() scales the complete ship group by HULLS[hull].size;
        // the unparented Unity flame mesh must inherit that scale explicitly.
        public static double WorldWidth(double sizeX, bool boost, double hullSize) =>
            Width(sizeX, boost) * hullSize;

        public static double WorldLength(double sizeZ, double throttle, bool boost, double hullSize) =>
            Length(sizeZ, throttle, boost) * hullSize;

        // color = ecIdle.lerp(ecBoost, boost*0.35)
        public static float ColorBlend(bool boost) => boost ? 0.35f : 0f;
    }
}
