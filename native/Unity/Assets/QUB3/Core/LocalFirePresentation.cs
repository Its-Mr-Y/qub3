using System;

namespace Qub3.Native
{
    // Renderer-owned, bounded optimistic birth records. Unlike a command witness these
    // survive ordinary ACK revisions; only the actor/world/life lease and TTL govern life.
    public sealed class LocalFirePresentation
    {
        public struct Bolt
        {
            public V3 Muzzle, Velocity;
            public double Born, Life, Size;
            public int Color;
            public string Weapon;
            // Presentation-only homing: target actor id captured at fire time (0 = ballistic).
            public int HomeId;
            public bool Integrated; // true once Pos/Vel are stepped instead of closed form
            public double HomeAge, LastStep;
            public V3 Pos, Vel;
        }
        public struct Beam
        {
            public V3 LocalMuzzle, LocalAim;
            public double Deadline, SideOffset;
            public int Slot, Side, Color;
            public string Weapon;
            public bool Fresh; // contact flash not yet shown for this shot
        }
        readonly Bolt[] bolts = new Bolt[SourceProjectileVisualPolicy.BoltCapacity];
        readonly Beam[] beams = new Beam[2];
        readonly bool[] beamActive = new bool[2];
        int generation, mid, actorId, spawn;
        long epoch, lastSequence;
        Game bound;
        World world;
        RemoteShip actor;
        public int BoltCount { get; private set; }
        public int BeamCount => (beamActive[0] ? 1 : 0) + (beamActive[1] ? 1 : 0);
        public long LastBirthSequence => lastSequence;
        public bool EchoSuppressionEnabled => false; // no exact wire correspondence for own f/bz
        public Bolt GetBolt(int i) => i >= 0 && i < BoltCount ? bolts[i] : throw new ArgumentOutOfRangeException(nameof(i));
        public Beam GetBeam(int slot) => slot >= 0 && slot < 2 && beamActive[slot] ? beams[slot]
            : throw new ArgumentOutOfRangeException(nameof(slot));
        static Q4 Inverse(Q4 q) => new Q4(-q.X, -q.Y, -q.Z, q.W);
        void ClearEntries() { BoltCount = 0; beamActive[0] = beamActive[1] = false; lastSequence = 0; }
        public void Clear() { ClearEntries(); bound = null; world = null; actor = null; }
        bool Lease(Game g) => g != null && ReferenceEquals(bound, g) && g.Playing
            && !g.Fatal && g.LocalAlive && g.Session.Connected && g.World.Ready
            && g.Generation == generation && g.Session.Generation == generation
            && g.WorldEpoch == epoch && g.MatchMid == mid && g.You == actorId
            && g.Predictor.Spawn == spawn && ReferenceEquals(g.World, world)
            && g.Ships.TryGetValue(actorId, out var current) && ReferenceEquals(current, actor)
            && actor.ScopeGeneration == generation && actor.ScopeWorldEpoch == epoch
            && actor.ScopeMid == mid && actor.ScopeSpawn == spawn;
        public void Sync(Game g, double now)
        {
            if (!SourceProjectileVisualPolicy.Finite(now) || !Lease(g)) { Clear(); return; }
            for (int i = BoltCount - 1; i >= 0; i--)
                if (now - bolts[i].Born >= bolts[i].Life)
                    bolts[i] = bolts[--BoltCount];
            for (int slot = 0; slot < 2; slot++)
                if (beamActive[slot] && (now >= beams[slot].Deadline || !g.OwnGun.Known))
                    beamActive[slot] = false;
        }
        public void ShownBeam(int slot) => beams[slot].Fresh = false;
        // Advance bolts for this frame. pose(id) returns the target's current visible pose or null
        // (hidden/dead/engine-off/unknown): the bolt then continues ballistic. dt is bounded.
        public void Step(Func<int, V3?> pose, double now,
            ShotContacts contacts = null, int owner = 0, int team = -1, Action<Bolt> contact = null)
        {
            // Downward, so a bolt removed on contact never skips the one swapped into its place.
            for (int i = BoltCount - 1; i >= 0; i--)
            {
                var b = bolts[i];
                V3 previous = b.Pos;
                if (b.HomeId == 0 && !b.Integrated && (world == null || !world.GravityEnabled))
                {
                    b.Pos = b.Muzzle + b.Velocity * Math.Max(0, now - b.Born);
                    Settle(i, b, previous, contacts, owner, team, contact);
                    continue;
                }
                double dt = Math.Max(0, Math.Min(SourceProjectileVisualPolicy.HomeMaxStep, now - b.LastStep));
                b.LastStep = now;
                if (!b.Integrated) { b.Integrated = true; b.Pos = b.Muzzle; b.Vel = b.Velocity; }
                if (b.HomeId != 0)
                {
                    b.HomeAge += dt;
                    V3? target = pose?.Invoke(b.HomeId);
                    if (!target.HasValue || !SourceProjectileVisualPolicy.Finite(target.Value)) b.HomeId = 0;
                    else if (b.HomeAge > SourceProjectileVisualPolicy.HomeDelay
                        && !SourceProjectileVisualPolicy.HomeStep(b.Pos, ref b.Vel, target.Value, dt)) b.HomeId = 0;
                }
                b.Vel += VoxelGravity.At(b.Pos, world) * dt;
                b.Pos = b.Pos + b.Vel * dt;
                Settle(i, b, previous, contacts, owner, team, contact);
            }
        }
        void Settle(int i, Bolt b, V3 previous, ShotContacts contacts, int owner, int team, Action<Bolt> contact)
        {
            if (contacts != null && contacts.Bolt(previous, b.Pos, owner, team, b.Weapon == "rocket" ? 3 : 0))
            {
                contact?.Invoke(b);
                bolts[i] = bolts[--BoltCount];
            }
            else bolts[i] = b;
        }
        public int Accept(Game g, Game.OwnGunCommandVisual record, double now)
        {
            if (record == null || !SourceProjectileVisualPolicy.Finite(now)
                || !record.Current(g)) return 0;
            if (!Lease(g))
            {
                Clear();
                bound = g; world = record.World; actor = record.Actor;
                generation = record.Generation; epoch = record.WorldEpoch;
                mid = record.MatchId; actorId = record.ActorId; spawn = record.Spawn;
            }
            Sync(g, now);
            if (record.Sequence <= lastSequence) return 0;
            lastSequence = record.Sequence;
            int born = 0;
            born += AcceptSlot(g, record.Primary, now);
            born += AcceptSlot(g, record.Secondary, now);
            return born;
        }
        int AcceptSlot(Game g, OwnGunVisualState.Visual visual, double now)
        {
            if (visual == null || visual.Slot < 0 || visual.Slot > 1) return 0;
            int slot = visual.Slot;
            if (visual.MayRefreshHeldBeam)
            {
                // Original beamHold: only refresh an existing, live, same weapon beam.
                if (beamActive[slot] && now < beams[slot].Deadline
                    && beams[slot].Weapon == visual.WeaponKey)
                {
                    var b = beams[slot];
                    b.LocalAim = Inverse(g.Predictor.State.Rotation).Rotate(visual.Aim);
                    b.Deadline = Math.Max(b.Deadline, now + SourceProjectileVisualPolicy.BeamHoldFloor);
                    beams[slot] = b;
                }
                return 0;
            }
            if (!SourceProjectileVisualPolicy.Admit(visual))
            {
                if (visual.Result == OwnGunVisualState.Decision.NotReady || visual.Overheated)
                    beamActive[slot] = false;
                return 0;
            }
            if (visual.Beam)
            {
                // Left click (slot 0) fires from the left wing mount (-X); right click (slot 1)
                // fires from the right wing mount (+X) as a single beam per slot.
                if (!OwnGunSourceCatalog.Hulls.TryGetValue(actor.Hull ?? "", out var hull)) return 0;
                var mount = hull.Mount(0) * (OwnGunSourceCatalog.Voxel * hull.Size);
                int sideSign = slot == 0 ? -1 : 1;
                Q4 inv = Inverse(visual.MuzzleRotation);
                beams[slot] = new Beam { Slot = slot, Side = sideSign,
                    Weapon = visual.WeaponKey, Color = visual.Color,
                    LocalMuzzle = new V3(mount.X * sideSign, mount.Y, mount.Z), SideOffset = 0,
                    LocalAim = inv.Rotate(visual.Aim), Fresh = true,
                    Deadline = now + SourceProjectileVisualPolicy.BeamTtl };
                beamActive[slot] = true;
            }
            else
            {
                if (BoltCount == bolts.Length) return 0; // no eviction of still-live fire
                bolts[BoltCount++] = new Bolt { Muzzle = visual.Muzzle,
                    Velocity = visual.Velocity, Born = now, Life = visual.Life,
                    Size = visual.Size, Color = visual.Color, Weapon = visual.WeaponKey,
                    Pos = visual.Muzzle, Vel = visual.Velocity, LastStep = now,
                    HomeId = visual.Rocket ? Math.Max(0, g.HomingTargetAtFire()) : 0 };
            }
            return 1;
        }
    }
}
