using System;

namespace Qub3.Native
{
    // Input intent only. No client-side timers, eligibility prediction or skill effects.
    // Host calls Observe AFTER all frame ownership changes; Game consumes inside admitted Step.
    public sealed class SkillRequestEdges
    {
        public readonly struct Scope : IEquatable<Scope>
        {
            public readonly int Generation,
                Mid,
                Actor,
                Spawn;
            public readonly long Epoch;

            public Scope(int generation, long epoch, int mid, int actor, int spawn)
            {
                Generation = generation;
                Epoch = epoch;
                Mid = mid;
                Actor = actor;
                Spawn = spawn;
            }

            public bool Equals(Scope other) =>
                Generation == other.Generation
                && Epoch == other.Epoch
                && Mid == other.Mid
                && Actor == other.Actor
                && Spawn == other.Spawn;

            public override bool Equals(object other) => other is Scope scope && Equals(scope);

            public override int GetHashCode() =>
                Generation ^ Mid ^ Actor ^ Spawn ^ Epoch.GetHashCode();
        }

        Scope scope;
        int held,
            pending;
        bool primed;
        public int Pending => pending; // diagnostic only; never grants a request

        public void Clear()
        {
            pending = held = 0;
            primed = false;
        }

        public void Observe(Scope next, bool eligible, int heldMask, int pressMask)
        {
            heldMask &= 7;
            pressMask &= 7;
            if (!eligible)
            {
                Clear();
                held = heldMask; // a held key cannot become a press when the overlay closes
                return;
            }
            if (!primed || !scope.Equals(next))
            {
                scope = next;
                pending = 0;
                held = heldMask;
                primed = true;
                return; // no event from first eligible frame or a changed life
            }
            pending |= pressMask | (heldMask & ~held);
            held = heldMask;
        }

        // Called only after Game.Step's existing admission gate. Never from Flush/LastCommand.
        public int Consume(Scope current)
        {
            if (!primed || !scope.Equals(current))
            {
                Clear();
                return 0;
            }
            int value = pending;
            pending = 0;
            return value;
        }
    }
}
