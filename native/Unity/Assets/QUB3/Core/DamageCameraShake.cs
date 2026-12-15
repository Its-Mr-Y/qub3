using System;

namespace Qub3.UnityClient
{
    // Accepted own health ONLY. Presentation state never writes predictor, aim or world poses.
    public sealed class DamageCameraShake
    {
        public readonly struct Scope : IEquatable<Scope>
        {
            public readonly int Generation, Mid, Ship, Spawn;
            public readonly long Epoch;
            public Scope(int generation, long epoch, int mid, int ship, int spawn)
            { Generation = generation; Epoch = epoch; Mid = mid; Ship = ship; Spawn = spawn; }
            public bool Equals(Scope other) => Generation == other.Generation && Epoch == other.Epoch
                && Mid == other.Mid && Ship == other.Ship && Spawn == other.Spawn;
        }
        public readonly struct Offset
        {
            public readonly double X, Y;
            public Offset(double x, double y) { X = x; Y = y; }
        }

        Scope scope;
        bool scoped, hasHealth;
        long health;
        uint random = 0x7f4a7c15;
        double intensity;
        public double Intensity => intensity;
        double raise;
        // Browser G.shake = max(G.shake, minimum): fishing bite etc. Applied on the next accepted frame.
        public void Raise(double minimum) { if (minimum > raise && minimum <= 1) raise = minimum; }

        public void Reset()
        {
            scoped = hasHealth = false;
            health = 0;
            intensity = 0;
        }

        double Unit()
        {
            random ^= random << 13;
            random ^= random >> 17;
            random ^= random << 5;
            return (random / (double)uint.MaxValue) * 2 - 1;
        }

        public Offset Frame(Scope current, bool active, bool acceptedOwnDamage,
            int hp, int shield, double seconds, bool cockpit, bool reducedMotion)
        {
            // Resume frames must not extend a stale pulse across a suspended player.
            if (!active || reducedMotion || hp < 0 || shield < 0 || seconds > 0.5)
            {
                Reset();
                raise = 0;
                return default;
            }
            if (!scoped || !scope.Equals(current))
            {
                Reset();
                scope = current;
                scoped = true;
                random = unchecked((uint)(current.Generation * 397 ^ current.Mid * 7919
                    ^ current.Ship * 67 ^ current.Spawn * 257 ^ current.Epoch));
                if (random == 0) random = 0x7f4a7c15;
            }
            // No first-sample pulse, including reconnect/replay and new spawn.
            long next = (long)hp + shield;
            if (hasHealth && acceptedOwnDamage && health - next > 1)
                intensity = Math.Min(1, intensity + (health - next) / 250.0);
            health = next;
            hasHealth = true;
            if (raise > 0) { intensity = Math.Max(intensity, raise); raise = 0; }
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
                seconds = 0;
            // Browser _partB.js camUpdate: position XY jitter * 0.2 cockpit / 0.6 chase,
            // intensity decays at 2.5 per second. Clamp frame time after resume.
            var result = new Offset(Unit() * intensity * (cockpit ? 0.2 : 0.6),
                Unit() * intensity * (cockpit ? 0.2 : 0.6));
            intensity = Math.Max(0, intensity - Math.Min(seconds, 0.1) * 2.5);
            return result;
        }
    }
}
