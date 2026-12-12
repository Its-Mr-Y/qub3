namespace Qub3.Native
{
    // Source _visuals.js VIS.active and _visualfx.js visualCombatSync.
    // Standard livery, cloak and original engine/achievement trails do NOT
    // disappear when enhanced effects are off; these are separate base systems.
    public static class ShipVideoEffects
    {
        public static bool Combat(bool enhancedGraphics, bool visibleUncloaked) =>
            enhancedGraphics && visibleUncloaked;
    }
}
