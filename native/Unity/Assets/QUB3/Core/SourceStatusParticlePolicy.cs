using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // Browser public/_partB.js ship-loop status emissions and _partA.js spawnP/updFx.
    // Presentation-only: authoritative health and skill timers enter as inputs, never outcomes.
    public static class SourceStatusParticlePolicy
    {
        public const int Capacity = 1600; // browser PMAX; this is a SEPARATE pool, not the shared browser pool.
        public const double SmokeLowFactor = .4;
        public static double SmokeRate(int stage, bool low) =>
            stage < 2 ? 0 : (stage == 3 ? 28 : 12) * (low ? SmokeLowFactor : 1);
        public static double SiegeRate(double? seconds) => seconds > 0 ? 10 : 0;
        public static double RepairRate(double? repair, double? bulwark, bool low) =>
            repair > 0 || bulwark > 0 ? (low ? 6 : 16) : 0;
        public static double Scale(double size, double life, double max) =>
            size * Math.Min(1, life / max * 1.6);
        public static int SmokeColor(int stage, double roll) =>
            stage == 3 && roll < .4 ? 0xff8a3d : 0x55595f;
        public static int RepairColor(double? bulwark) => bulwark > 0 ? 0x5fb4ff : 0x6dffa0;
    }

    public sealed class SourceStatusParticleField
    {
        public struct Particle
        {
            public int ActorId, Color;
            public V3 Position, Velocity;
            public double Life, Max, Size, Drag, Ax, Ay;
        }
        sealed class Owner
        {
            public object Actor;
            public int Generation, Mid, Spawn, Stage;
            public long Epoch;
            public string Geometry;
            public bool Seen;
        }
        readonly Dictionary<int, Owner> owners = new Dictionary<int, Owner>();
        readonly List<Particle> particles = new List<Particle>(SourceStatusParticlePolicy.Capacity);
        readonly Random random;
        readonly List<int> expired = new List<int>();
        double dt;
        public int Count => particles.Count;
        public Particle Get(int index) => particles[index];
        public SourceStatusParticleField(Random random = null) => this.random = random ?? new Random();
        double Roll() => random.NextDouble();
        double Between(double lo, double hi) => lo + Roll() * (hi - lo);
        static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);
        static bool Finite(V3 p) => Finite(p.X) && Finite(p.Y) && Finite(p.Z);
        static V3 Unit(V3 p)
        {
            double l = p.Length;
            return l > 0 ? p / l : new V3(); // source normalizes zero to zero.
        }
        void Add(int id, V3 p, V3 v, double life, double size, int color, double drag)
        {
            var item = new Particle { ActorId = id, Position = p, Velocity = v, Life = life,
                Max = life, Size = size, Color = color, Drag = drag, Ax = Between(-4, 4), Ay = Between(-4, 4) };
            if (particles.Count < SourceStatusParticlePolicy.Capacity) particles.Add(item);
            else if (particles.Count > 0) particles[random.Next(particles.Count)] = item; // spawnP overflow.
        }
        void DropParticles(int id)
        {
            for (int i = particles.Count - 1; i >= 0; i--)
                if (particles[i].ActorId == id) particles.RemoveAt(i);
        }
        public void Hide(int id)
        {
            owners.Remove(id);
            DropParticles(id); // no recycled actor, dead ship or enemy-cloak ghost.
        }
        public void Clear() { owners.Clear(); particles.Clear(); expired.Clear(); dt = 0; }
        public void BeginFrame(double browserFrameSeconds)
        {
            if (!Finite(browserFrameSeconds) || browserFrameSeconds <= 0 || browserFrameSeconds > .05)
                throw new ArgumentOutOfRangeException(nameof(browserFrameSeconds));
            dt = browserFrameSeconds;
            foreach (var owner in owners.Values) owner.Seen = false;
            // Browser updFx: expire, exponential drag, then integrate; apply to old particles
            // before this frame's new ship-loop births (which the browser will age this frame).
            for (int i = particles.Count - 1; i >= 0; i--)
            {
                var p = particles[i];
                p.Life -= dt;
                if (p.Life <= 0) { particles.RemoveAt(i); continue; }
                p.Velocity *= Math.Exp(-p.Drag * dt);
                p.Position += p.Velocity * dt;
                particles[i] = p;
            }
        }
        public void Offer(int id, object actor, int generation, long worldEpoch, int mid, int spawn,
            string geometryKey, int stage, bool alive, bool visible, double radius,
            V3? smokePosition, V3 skillPosition, V3? velocity, bool lowQuality,
            double? siegeSeconds, double? repairSeconds, double? bulwarkSeconds)
        {
            if (dt <= 0) throw new InvalidOperationException("BeginFrame required");
            if (actor == null || generation < 0 || worldEpoch < 0 || mid < 0 || spawn < 0
                || geometryKey == null || stage < 0 || stage > 3 || !alive || !visible
                || !Finite(radius) || radius <= 0 || !Finite(skillPosition)
                || (smokePosition.HasValue && !Finite(smokePosition.Value))
                || (velocity.HasValue && !Finite(velocity.Value)))
            { Hide(id); return; }
            if (!owners.TryGetValue(id, out var owner)
                || !ReferenceEquals(owner.Actor, actor) || owner.Generation != generation
                || owner.Epoch != worldEpoch || owner.Mid != mid || owner.Spawn != spawn
                || owner.Geometry != geometryKey || owner.Stage != stage)
            {
                Hide(id); // scope, respawn, remesh/stage and world changes retire old particles.
                owner = new Owner { Actor = actor, Generation = generation, Epoch = worldEpoch,
                    Mid = mid, Spawn = spawn, Geometry = geometryKey, Stage = stage };
                owners[id] = owner;
            }
            owner.Seen = true;
            if (SourceStatusParticlePolicy.SiegeRate(siegeSeconds) > 0
                && Roll() < dt * SourceStatusParticlePolicy.SiegeRate(siegeSeconds))
            {
                var p = Unit(new V3(Between(-1, 1), Between(-.4, .4), Between(-1, 1)))
                    * (radius * 1.2) + skillPosition;
                Add(id, p, new V3(Between(-3, 3), Between(-3, 3), Between(-3, 3)),
                    .4, .4, 0xff9a3d, 1);
            }
            // Source damage smoke uses s.pos (latest authoritative snapshot) rather
            // than P.vpos. Missing own accepted pose or remote velocity => no guessed smoke.
            if (smokePosition.HasValue && velocity.HasValue
                && Roll() < dt * SourceStatusParticlePolicy.SmokeRate(stage, lowQuality))
            {
                var p = smokePosition.Value + new V3(Between(-1, 1), Between(-1, 1), Between(-1, 1))
                    * (radius * .5);
                var v = velocity.Value * .2 + new V3(Between(-2, 2), Between(1, 4), Between(-2, 2));
                Add(id, p, v, Between(.8, 1.5), Between(.5, .9),
                    SourceStatusParticlePolicy.SmokeColor(stage, Roll()), .8);
            }
            if (velocity.HasValue && SourceStatusParticlePolicy.RepairRate(repairSeconds, bulwarkSeconds, lowQuality) > 0
                && Roll() < dt * SourceStatusParticlePolicy.RepairRate(repairSeconds, bulwarkSeconds, lowQuality))
            {
                var p = Unit(new V3(Between(-1, 1), Between(-1, 1), Between(-1, 1)))
                    * (radius * 1.3) + skillPosition;
                // Source repair .95 velocity; if unavailable do NOT invent zero.
                Add(id, p, velocity.Value * .95, .5, .35,
                    SourceStatusParticlePolicy.RepairColor(bulwarkSeconds), 1);
            }
        }
        public void EndFrame()
        {
            expired.Clear();
            foreach (var pair in owners) if (!pair.Value.Seen) expired.Add(pair.Key);
            foreach (int id in expired) Hide(id);
            expired.Clear();
            // Apply source updFx to newborns once, as the browser does after the ship loop.
            // Existing particles were already advanced in BeginFrame.
            for (int i = 0; i < particles.Count; i++)
            {
                var p = particles[i];
                if (p.Life != p.Max) continue;
                p.Life -= dt;
                if (p.Life <= 0) { particles.RemoveAt(i--); continue; }
                p.Velocity *= Math.Exp(-p.Drag * dt);
                p.Position += p.Velocity * dt;
                particles[i] = p;
            }
            dt = 0;
        }
    }
}
