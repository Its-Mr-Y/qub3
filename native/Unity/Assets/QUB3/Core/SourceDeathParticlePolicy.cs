using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // Browser _partB.js explode and _partA.js spawnP/updFx, not a combat or death authority.
    // Input voxels must be a frozen copy of shipGeo(...).all at the accepted death stage.
    public sealed class SourceDeathParticlePolicy
    {
        public const int ParticleCapacity = 1600, FlashCapacity = 48, ActorCapacity = 512;
        public const double VoxelSize = .21;
        public enum Quality { Low, Medium, High }
        public readonly struct Voxel
        {
            public readonly double X, Y, Z;
            public readonly double R, G, B;
            public Voxel(double x, double y, double z, double r, double g, double b)
            { X = x; Y = y; Z = z; R = r; G = g; B = b; }
        }
        public readonly struct Death
        {
            public readonly int Generation, Mid, Spawn, ActorId;
            public readonly long Epoch;
            public readonly object Actor; // reference identity, never just a reused numeric id
            public readonly V3 Position, Velocity;
            public readonly Q4 Rotation;
            public readonly double HullScale, Radius;
            public readonly bool Accepted, Swallowed;
            public Death(int generation, long epoch, int mid, int spawn, int actorId, object actor,
                V3 position, Q4 rotation, V3 velocity, double hullScale, double radius,
                bool accepted, bool swallowed)
            {
                Generation = generation; Epoch = epoch; Mid = mid; Spawn = spawn; ActorId = actorId;
                Actor = actor; Position = position; Rotation = rotation; Velocity = velocity;
                HullScale = hullScale; Radius = radius; Accepted = accepted; Swallowed = swallowed;
            }
        }
        public struct Particle
        {
            public V3 Position, Velocity;
            public double Life, Max, Size, R, G, B, Drag, Ax, Ay;
        }
        public struct Flash
        {
            public V3 Position;
            public double Life, Max, Size;
            public int Color;
        }
        readonly Particle[] particles = new Particle[ParticleCapacity];
        readonly Flash[] flashes = new Flash[FlashCapacity];
        readonly Dictionary<int, (object Actor, int Spawn)> lastDeaths = new Dictionary<int, (object, int)>();
        int generation, mid, nextFlash;
        long epoch;
        bool bound;
        public int ParticleCount { get; private set; }
        public int FlashCount { get; private set; }
        public int TrackedDeaths => lastDeaths.Count;
        // Despawn/identity replacement releases only the tombstone; live particles finish
        // their original lifetime, as in browser removeShip. Never erase a new actor token.
        public void ForgetActor(int id, object actor)
        {
            if (lastDeaths.TryGetValue(id, out var last) && ReferenceEquals(last.Actor, actor))
                lastDeaths.Remove(id);
        }
                public Particle GetParticle(int index) => index >= 0 && index < ParticleCount ? particles[index]
            : throw new ArgumentOutOfRangeException(nameof(index));
        public Flash GetFlash(int index) => index >= 0 && index < FlashCapacity ? flashes[index]
            : throw new ArgumentOutOfRangeException(nameof(index));
        static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);
        static bool Finite(V3 p) => Finite(p.X) && Finite(p.Y) && Finite(p.Z)
            && Math.Abs(p.X) <= 1e12 && Math.Abs(p.Y) <= 1e12 && Math.Abs(p.Z) <= 1e12;
        static bool Finite(Q4 q) => Finite(q.X) && Finite(q.Y) && Finite(q.Z) && Finite(q.W)
            && Math.Abs(q.X) <= 2 && Math.Abs(q.Y) <= 2
            && Math.Abs(q.Z) <= 2 && Math.Abs(q.W) <= 2
            && q.X*q.X+q.Y*q.Y+q.Z*q.Z+q.W*q.W > 1e-12;
        // Source clearGame clears particles and flashes at sector/session boundaries.
        public void Bind(int scopeGeneration, long scopeEpoch, int scopeMid)
        {
            if (bound && generation == scopeGeneration && epoch == scopeEpoch && mid == scopeMid) return;
            Clear(); bound = true; generation = scopeGeneration; epoch = scopeEpoch; mid = scopeMid;
        }
        public void Clear()
        {
            ParticleCount = FlashCount = nextFlash = 0;
            Array.Clear(flashes, 0, flashes.Length);
            lastDeaths.Clear(); bound = false;
        }
        static double Rnd(Func<double> random, double low, double high)
        {
            double n = random();
            if (!Finite(n) || n < 0 || n >= 1) throw new ArgumentOutOfRangeException(nameof(random));
            return low + n * (high - low);
        }
        void Put(Particle p, Func<double> random)
        {
            int slot = ParticleCount < ParticleCapacity ? ParticleCount++ : (int)(Rnd(random, 0, ParticleCount));
            p.Max = p.Life;
            particles[slot] = p; // browser replaces one random live particle at PCAP
        }
        void PutFlash(V3 p, double size, int color, double life, Quality quality, Func<double> random)
        {
            // _partA.js flash: small sprites are suppressed on low, 50% on medium.
            if (quality != Quality.High && size < 4
                && (quality == Quality.Low || Rnd(random, 0, 1) < .5)) return;
            if (quality == Quality.Low) size *= .75;
            flashes[nextFlash] = new Flash { Position = p, Size = size, Color = color, Max = life, Life = life };
            nextFlash = (nextFlash + 1) % FlashCapacity;
            if (FlashCount < FlashCapacity) FlashCount++;
        }
        // Browser onEvent flash()/spawnP() bursts for accepted non-death events (turret, ram, collision, decoy).
        public void AddFlash(V3 position, double size, int color, double life, Quality quality, Func<double> random)
        {
            if (bound && Finite(position)) PutFlash(position, size, color, life, quality, random);
        }
        public void AddSparks(V3 position, int count, double speedMin, double speedMax, double lifeMin,
            double lifeMax, double sizeMin, double sizeMax, int[] colors, double drag, Func<double> random)
        {
            if (!bound || !Finite(position)) return;
            for (int i = 0; i < count; i++)
            {
                var d = new V3(Rnd(random,-1,1), Rnd(random,-1,1), Rnd(random,-1,1)).Unit;
                var p = new Particle { Position=position, Velocity=d * Rnd(random,speedMin,speedMax),
                    Life=Rnd(random,lifeMin,lifeMax), Size=Rnd(random,sizeMin,sizeMax), Drag=drag,
                    Ax=Rnd(random,-4,4), Ay=Rnd(random,-4,4) };
                int color = colors[(int)Rnd(random,0,colors.Length)];
                p.R=((color>>16)&255)/255d; p.G=((color>>8)&255)/255d; p.B=(color&255)/255d;
                Put(p, random);
            }
        }
        // Host alone decides that the scoped event is an accepted, previously-alive kill.
        // A duplicate or malformed event cannot mint an additional explosion.
        public bool Accept(Death death, IReadOnlyList<Voxel> voxels, Quality quality, Func<double> random)
        {
            if (!bound || !death.Accepted || death.Generation != generation || death.Epoch != epoch
                || death.Mid != mid || death.Spawn < 0 || death.ActorId <= 0 || death.Actor == null
                || !Finite(death.Position) || !Finite(death.Velocity) || !Finite(death.Rotation)
                || !Finite(death.HullScale) || death.HullScale <= 0 || death.HullScale > 1e6
                || !Finite(death.Radius) || death.Radius <= 0 || death.Radius > 1e6 || voxels == null || random == null
                || quality < Quality.Low || quality > Quality.High) return false;
            if (lastDeaths.TryGetValue(death.ActorId, out var last)
                && ReferenceEquals(last.Actor, death.Actor) && last.Spawn == death.Spawn) return false;
            // Verify entire immutable snapshot before recording any live effects. Capital all=[] is valid.
            for (int i = 0; i < voxels.Count; i++)
            {
                Voxel v = voxels[i];
                if (!Finite(v.R) || !Finite(v.G) || !Finite(v.B)
                    || !Finite(v.X) || !Finite(v.Y) || !Finite(v.Z)
                    || Math.Abs((double)v.X) > 100000 || Math.Abs((double)v.Y) > 100000
                    || Math.Abs((double)v.Z) > 100000) return false;
            }
            if (!lastDeaths.ContainsKey(death.ActorId) && lastDeaths.Count >= ActorCapacity)
                return false; // Bound memory; never evict a live identity to allow duplicate FX.
            lastDeaths[death.ActorId] = (death.Actor, death.Spawn);
            if (death.Swallowed) return true; // original killLocal skips explode and both flashes
            int target = quality == Quality.Low ? 30 : quality == Quality.Medium ? 60 : 90;
            int stride = Math.Max(1, voxels.Count / target);
            Q4 rotation = death.Rotation.Normalized;
            for (int i = 0; i < voxels.Count; i += stride)
            {
                Voxel voxel = voxels[i];
                var pos = death.Position + rotation.Rotate(new V3(voxel.X * VoxelSize,
                    voxel.Y * VoxelSize, voxel.Z * VoxelSize) * death.HullScale);
                var direction = (pos - death.Position).Unit;
                var velocity = direction * Rnd(random, 6, 32) + death.Velocity * .5;
                Put(new Particle { Position=pos, Velocity=velocity, Life=Rnd(random, 1.8, 3.4),
                    Size=VoxelSize * 1.6, R=voxel.R, G=voxel.G, B=voxel.B,
                    Drag=.25, Ax=Rnd(random,-4,4), Ay=Rnd(random,-4,4) }, random);
            }
            int sparks = quality == Quality.Low ? 14 : 40;
            int[] colors = { 0xffd27a, 0xff8a3d, 0xfff4d6 };
            for (int i = 0; i < sparks; i++)
            {
                var d = new V3(Rnd(random,-1,1), Rnd(random,-1,1), Rnd(random,-1,1)).Unit;
                var p = new Particle { Position=death.Position, Velocity=d * Rnd(random,10,60),
                    Life=Rnd(random,.3,.9), Size=Rnd(random,.5,1.4), Drag=1.5,
                    Ax=Rnd(random,-4,4), Ay=Rnd(random,-4,4) };
                int color = colors[(int)Rnd(random,0,3)];
                p.R=((color>>16)&255)/255d; p.G=((color>>8)&255)/255d; p.B=(color&255)/255d;
                Put(p, random);
            }
            PutFlash(death.Position, death.Radius * 14, 0xffb060, .7, quality, random);
            PutFlash(death.Position, death.Radius * 6, 0xffffff, .25, quality, random);
            return true;
        }
        // Source updFx: decrement/swap dead, exponential drag and Euler position; flashes grow as they fade.
        public void Tick(double dt)
        {
            if (!Finite(dt) || dt < 0) return;
            for (int i=ParticleCount-1; i>=0; i--)
            {
                var p=particles[i]; p.Life-=dt;
                if (p.Life<=0) { particles[i]=particles[--ParticleCount]; continue; }
                p.Velocity=p.Velocity*Math.Exp(-p.Drag*dt);
                p.Position=p.Position+p.Velocity*dt;
                particles[i]=p;
            }
            for (int i=0;i<flashes.Length;i++)
            {
                if (flashes[i].Life<=0) continue;
                flashes[i].Life-=dt;
                if (flashes[i].Life<=0) flashes[i].Life=0;
            }
        }
    }
}
