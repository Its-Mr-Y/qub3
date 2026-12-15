using System;

namespace Qub3.Native
{
    // Local presentation only: no transport, account or authoritative state writes.
    // Game admits calls only after scoped, typed accepted match/snapshot/kill events.
    public readonly struct HapticPulse
    {
        public readonly float Strong, Weak;
        public readonly int DurationMs;
        public readonly string Kind;
        public HapticPulse(string kind, float strong, float weak, int durationMs)
        {
            Kind = kind;
            Strong = strong;
            Weak = weak;
            DurationMs = durationMs;
        }
    }

    public sealed class SourceHaptics
    {
        const int Capacity = 32;
        readonly HapticPulse[] pulses = new HapticPulse[Capacity];
        int head, count, generation, mid, ship, spawn;
        long epoch, health;
        bool scoped, alive, hasHealth;
        double spawnAt;
        public int Pending => count;
        public int OwnSpawn => spawn;

        public void DropPending() { head = count = 0; }

        public void Clear()
        {
            head = count = 0;
            scoped = alive = hasHealth = false;
        }

        public void Begin(int acceptedGeneration, long acceptedEpoch, int acceptedMid,
            int ownShip, int ownSpawn, bool ownAlive, double now)
        {
            Clear();
            if (ownShip <= 0 || acceptedMid < 0 || double.IsNaN(now) || double.IsInfinity(now)) return;
            generation = acceptedGeneration;
            epoch = acceptedEpoch;
            mid = acceptedMid;
            ship = ownShip;
            spawn = ownSpawn;
            alive = ownAlive;
            spawnAt = now;
            scoped = true;
        }

        public bool Current(int acceptedGeneration, long acceptedEpoch, int acceptedMid, int ownShip)
            => scoped && generation == acceptedGeneration && epoch == acceptedEpoch
                && mid == acceptedMid && ship == ownShip;

        void Push(HapticPulse pulse)
        {
            // Bounded; never turn dropped presentation events into fabricated outcomes.
            if (count == Capacity) return;
            pulses[(head + count++) % Capacity] = pulse;
        }

        public bool TryTake(int acceptedGeneration, long acceptedEpoch, int acceptedMid,
            int ownShip, out HapticPulse pulse)
        {
            pulse = default;
            if (!Current(acceptedGeneration, acceptedEpoch, acceptedMid, ownShip))
            {
                Clear();
                return false;
            }
            if (count == 0) return false;
            pulse = pulses[head];
            head = (head + 1) % Capacity;
            --count;
            return true;
        }

        public void Spawn(int acceptedGeneration, long acceptedEpoch, int acceptedMid,
            int ownShip, int ownSpawn, double now)
        {
            if (!Current(acceptedGeneration, acceptedEpoch, acceptedMid, ownShip)
                || double.IsNaN(now) || double.IsInfinity(now)) return;
            if (ownSpawn != spawn)
            {
                // Accepted new life retires presentations from the previous spawn.
                DropPending();
                spawn = ownSpawn;
                alive = true;
                hasHealth = false;
                spawnAt = now;
            }
        }

        public void Snapshot(int acceptedGeneration, long acceptedEpoch, int acceptedMid,
            int ownShip, bool authoritativeAlive, int hp, int shield, double now)
        {
            if (!Current(acceptedGeneration, acceptedEpoch, acceptedMid, ownShip)
                || double.IsNaN(now) || double.IsInfinity(now)) return;
            // Unknown/malformed totals cannot establish a source damage baseline.
            if (hp < 0 || shield < 0) { hasHealth = false; return; }
            long current = (long)hp + shield;
            // Browser still considers the previous local ship alive while processing a
            // fatal row: enqueue health damage before the accepted dead transition.
            if (alive && hasHealth && current < health - 1)
            {
                double damage = health - current;
                Push(new HapticPulse("damage", (float)Math.Max(.15, Math.Min(.8, damage / 300)), .3f, 120));
            }
            health = current;
            hasHealth = true;
            if (authoritativeAlive && !alive)
            {
                alive = true;
                spawnAt = now;
            }
            else if (!authoritativeAlive && alive && now - spawnAt > 1)
            {
                alive = false;
                Push(new HapticPulse("death", 1, 1, 500));
            }
        }

        public void Kill(int acceptedGeneration, long acceptedEpoch, int acceptedMid,
            int ownShip, int killer, int victim, bool accepted, double now)
        {
            if (!accepted || !Current(acceptedGeneration, acceptedEpoch, acceptedMid, ownShip)
                || double.IsNaN(now) || double.IsInfinity(now)) return;
            if (victim == ship)
            {
                if (!alive) return; // Dead snapshot or duplicate already consumed this life.
                alive = false;
                // Browser killLocal checks killer===P before victim===P: self-kill
                // therefore requests kill 150ms then death 500ms, in that order.
                if (killer == ship)
                    Push(new HapticPulse("kill", .2f, .5f, 150));
                Push(new HapticPulse("death", 1, 1, 500));
            }
            else if (killer == ship && victim > 0 && killer != victim)
                Push(new HapticPulse("kill", .2f, .5f, 150));
        }
    }
}
