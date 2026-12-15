using System;

namespace Qub3.Native
{
    // _visualfx.js visualCombatSync: a shield impact is a *display* response to
    // an admitted shield drop, never evidence of a locally determined hit.
    public sealed class ShipShieldPulse
    {
        public int? LastShield { get; private set; }
        public double HitAt { get; private set; } = -1000;
        double lastTime = double.NegativeInfinity;

        public bool Observe(double now, int? shield, bool effectsVisible)
        {
            if (double.IsNaN(now) || double.IsInfinity(now) || now < lastTime)
            {
                LastShield = null;
                HitAt = -1000;
                lastTime = double.NegativeInfinity;
                return false;
            }
            lastTime = now;
            if (!shield.HasValue || shield.Value < 0)
            {
                LastShield = null; // never bridge an unknown/stale shield to a later life
                return false;
            }
            bool hit = effectsVisible && LastShield.HasValue
                && shield.Value < LastShield.Value - .5 && now - HitAt > .12;
            LastShield = shield.Value; // browser also updates this when the FX group is hidden
            if (hit) HitAt = now;
            return hit;
        }

        // _client.js projectile loop: a visible bolt ending on a shielded ship calls visualImpact.
        public void Impact(double now)
        {
            if (!double.IsNaN(now) && !double.IsInfinity(now)) HitAt = now;
        }

        public double Age(double now) => double.IsNaN(now) || double.IsInfinity(now)
            ? 1 : Math.Max(0, Math.Min(1, (now - HitAt) / .8));
    }
}
