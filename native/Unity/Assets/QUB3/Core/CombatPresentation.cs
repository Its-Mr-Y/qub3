// Receive-only presentation. Wire coordinates stay double and right-handed; no combat commands/hit decisions.
using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    public enum CombatWeapon
    {
        Laser,
        Kinetic,
        Rocket,
        Mag,
        Flak,
        Mortar,
        Arc,
        Gatling,
        Medbeam,
    }

    public struct CombatStyle
    {
        public int Color;
        public double Size,
            Life,
            Length;
        public bool Beam;

        public CombatStyle(int color, double size, double life, double length, bool beam = false)
        {
            Color = color;
            Size = size;
            Life = life;
            Length = length;
            Beam = beam;
        }
    }

    public sealed class CombatPresentation
    {
        public const int ProjectileCapacity = 512,
            BeamCapacity = 128,
            MiningBeamCapacity = 64;
        public const double BeamLife = .18,
            MiningBeamLife = .65;
        public static readonly CombatStyle[] Styles =
        {
            new CombatStyle(0x9ff4ff, .35, 1.22, 1.75, true),
            new CombatStyle(0xffd27a, .5, .68, 2.5),
            new CombatStyle(0xff8a3d, .9, 2.15, 4.5),
            new CombatStyle(0xc9a2ff, .45, .75, 16),
            new CombatStyle(0xffb85c, .42, .58, 3.2),
            new CombatStyle(0xff4db8, 1.05, 1.85, 2.4),
            new CombatStyle(0x3cf0ff, .44, .85, 10.5),
            new CombatStyle(0xffe484, .32, .64, 4.2),
            new CombatStyle(0x46ff9e, .4, 1.0, 1.75, true),
        };

        public struct Bolt
        {
            public V3 Position,
                Velocity;
            public double Born,
                Last,
                HomingAge;
            public CombatWeapon Weapon;
            public int Target; // Hint only. No locally inferred homing.
            // Presentation only: who fired, for the visual contact test. Turret = Owner is a turret id.
            public int Owner, Team;
            public bool Turret, MuzzleFlash;
        }

        public struct Beam
        {
            public int Id,
                Slot,
                Hit;
            public V3 LocalDirection;
            public double Length,
                Born;
            public bool Fresh; // contact flash not yet shown
        }

        public struct MiningBeam
        {
            public int Id;
            public V3 End;
            public double Born;
            public bool Hit,
                Fresh;
        }

        readonly Bolt[] bolts = new Bolt[ProjectileCapacity];
        readonly Beam[] beams = new Beam[BeamCapacity];
        readonly MiningBeam[] miningBeams = new MiningBeam[MiningBeamCapacity];
        public int BoltCount { get; private set; }
        public int BeamCount { get; private set; }
        public int MiningBeamCount { get; private set; }
        public int DroppedBolts { get; private set; }
        public int DroppedBeams { get; private set; }
        // Read-only counters of validated, pooled server records for this own ship.
        public int OwnBeamEvents { get; private set; }
        public int OwnBoltEvents { get; private set; }
        public long AcceptedSoundEvents { get; private set; }

        public void Clear()
        {
            BoltCount = BeamCount = MiningBeamCount = DroppedBolts = DroppedBeams = 0;
            OwnBeamEvents = OwnBoltEvents = 0;
            AcceptedSoundEvents = 0;
        }

        public Bolt GetBolt(int index) => bolts[index];

        public Beam GetBeam(int index) => beams[index];

        public MiningBeam GetMiningBeam(int index) => miningBeams[index];

        static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);

        static bool Number(JToken t, out double v)
        {
            v = 0;
            if (t == null || (t.Type != JTokenType.Float && t.Type != JTokenType.Integer))
                return false;
            return double.TryParse(
                    t.ToString(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out v
                )
                && Finite(v)
                && Math.Abs(v) <= 1e12;
        }

        static bool Vec(JToken t, out V3 v)
        {
            v = new V3();
            if (
                !(t is JArray a)
                || a.Count != 3
                || !Number(a[0], out double x)
                || !Number(a[1], out double y)
                || !Number(a[2], out double z)
            )
                return false;
            v = new V3(x, y, z);
            return true;
        }

        static bool Id(JToken t, out int id)
        {
            id = 0;
            if (t?.Type != JTokenType.Integer)
                return false;
            if (
                !long.TryParse(
                    t.ToString(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out long n
                )
                || n < 0
                || n > int.MaxValue
            )
                return false;
            id = (int)n;
            return true;
        }

        public static bool WeaponOf(JObject lo, int slot, out CombatWeapon weapon)
        {
            weapon = CombatWeapon.Laser;
            JToken token = lo?[slot == 0 ? "wep" : "wep2"];
            if (token?.Type != JTokenType.String)
                return false;
            string name = (string)token;
            switch (name)
            {
                case "laser":
                    weapon = CombatWeapon.Laser;
                    return true;
                case "kinetic":
                    weapon = CombatWeapon.Kinetic;
                    return true;
                case "rocket":
                    weapon = CombatWeapon.Rocket;
                    return true;
                case "mag":
                    weapon = CombatWeapon.Mag;
                    return true;
                case "flak":
                    weapon = CombatWeapon.Flak;
                    return true;
                case "plasma":
                case "mortar":
                    weapon = CombatWeapon.Mortar;
                    return true;
                case "arc":
                    weapon = CombatWeapon.Arc;
                    return true;
                case "gatling":
                    weapon = CombatWeapon.Gatling;
                    return true;
                case "medbeam":
                    weapon = CombatWeapon.Medbeam;
                    return true;
                default:
                    return false;
            }
        }

        // Parser deliberately skips unknown/invalid combat records, not the entire authoritative game frame.
        // A shooter must exist in the accepted match. Native shows local events too: it has NO speculative shots.
        public void Accept(
            JArray e,
            double now,
            IDictionary<int, RemoteShip> ships,
            int own,
            Q4 ownRotation
        )
        {
            if (
                e == null
                || e.Count == 0
                || !Finite(now)
                || !Id(e.Count > 1 ? e[1] : null, out int id)
            )
                return;
            if (e[0]?.Type != JTokenType.String)
                return;
            string kind = (string)e[0];
            if (kind == "tf")
            {
                // ['tf', turretId, [origin], [velocity]]: an Engineer turret's laser bolt. The id is not a ship.
                if (e.Count != 4 || !Vec(e[2], out V3 from) || !Vec(e[3], out V3 speed) || speed.Length < 1e-9)
                    return;
                if (BoltCount == ProjectileCapacity)
                {
                    DroppedBolts++;
                    return;
                }
                bolts[BoltCount++] = new Bolt
                {
                    Position = from,
                    Velocity = speed,
                    Born = now,
                    Last = now,
                    Weapon = CombatWeapon.Laser,
                    Owner = id,
                    Team = -1,
                    Turret = true,
                };
                AcceptedSoundEvents++;
                return;
            }
            if (kind == "mb")
            {
                // ['mb', shipId, ex, ey, ez, hit]: remote player's live mining laser beam.
                if (
                    id == own
                    || e.Count != 6
                    || !ships.ContainsKey(id)
                    || !Number(e[2], out double ex)
                    || !Number(e[3], out double ey)
                    || !Number(e[4], out double ez)
                )
                    return;
                bool hitRock = Number(e[5], out double hv) && hv > 0.5;
                var mb = new MiningBeam
                {
                    Id = id,
                    End = new V3(ex, ey, ez),
                    Born = now,
                    Hit = hitRock,
                    Fresh = true,
                };
                for (int i = 0; i < MiningBeamCount; i++)
                    if (miningBeams[i].Id == id)
                    {
                        miningBeams[i] = mb;
                        return;
                    }
                if (MiningBeamCount < MiningBeamCapacity)
                    miningBeams[MiningBeamCount++] = mb;
                return;
            }
            if (kind != "f" && kind != "bz")
                return;
            if (!ships.TryGetValue(id, out RemoteShip s) || s.Loadout == null)
                return;
            if (kind == "f")
            {
                // ['f', shipId, [origin], [[velocity],...], slot, lockTargetId]
                if (
                    e.Count != 6
                    || !Id(e[4], out int slot)
                    || slot > 1
                    || !WeaponOf(s.Loadout, slot, out var w)
                    || Styles[(int)w].Beam
                    || !Vec(e[2], out V3 origin)
                    || !(e[3] is JArray velocities)
                    || velocities.Count == 0
                    || velocities.Count > 16
                    || !Id(e[5], out int target)
                )
                    return;
                bool stored = false;
                foreach (JToken t in velocities)
                {
                    if (!Vec(t, out V3 velocity) || velocity.Length < 1e-9)
                        continue;
                    if (BoltCount == ProjectileCapacity)
                    {
                        DroppedBolts++;
                        continue;
                    } // Drop newest; do not evict still-live shots.
                    bolts[BoltCount++] = new Bolt
                    {
                        Position = origin,
                        Velocity = velocity,
                        Born = now,
                        Last = now,
                        Weapon = w,
                        Target = target,
                        Owner = id,
                        Team = s.Team,
                        MuzzleFlash = !stored,
                    };
                    stored = true;
                }
                if (stored) AcceptedSoundEvents++;
                if (stored && id == own) OwnBoltEvents++;
            }
            else
            {
                // ['bz', shipId, slot, dx,dy,dz, length, hitShipId]
                if (
                    e.Count != 8
                    || !Id(e[2], out int slot)
                    || slot > 1
                    || !WeaponOf(s.Loadout, slot, out var w)
                    || !Styles[(int)w].Beam
                    || !Number(e[3], out double x)
                    || !Number(e[4], out double y)
                    || !Number(e[5], out double z)
                    || !Number(e[6], out double length)
                    || length < 0
                    || length > 1e5
                    || !Id(e[7], out int hit)
                )
                    return;
                var dir = new V3(x, y, z);
                if (dir.Length < .9 || dir.Length > 1.1)
                    return;
                Q4 q =
                    id == own ? ownRotation
                    : s.Samples.Count > 0 ? s.Samples[s.Samples.Count - 1].Q
                    : Q4.Identity;
                // Browser beamSet stores the direction in shooter-local space, turns with its pose.
                q = q.Normalized;
                var inverse = new Q4(-q.X, -q.Y, -q.Z, q.W);
                var beam = new Beam
                {
                    Id = id,
                    Slot = slot,
                    LocalDirection = inverse.Rotate(dir.Unit),
                    Length = length,
                    Hit = hit,
                    Born = now,
                    Fresh = true,
                };
                for (int i = 0; i < BeamCount; i++)
                    if (beams[i].Id == id && beams[i].Slot == slot)
                    {
                        beams[i] = beam;
                        AcceptedSoundEvents++;
                        if (id == own) OwnBeamEvents++;
                        return;
                    }
                if (BeamCount == BeamCapacity)
                {
                    DroppedBeams++;
                    return;
                }
                beams[BeamCount++] = beam;
                AcceptedSoundEvents++;
                if (id == own) OwnBeamEvents++;
            }
        }

        // One-shot presentation flags, cleared once the renderer has used them.
        public void ShownMuzzle(int index) => bolts[index].MuzzleFlash = false;
        public void ShownBeam(int index) => beams[index].Fresh = false;
        public void ShownMiningBeam(int index) => miningBeams[index].Fresh = false;

        // Browser homeStep visual steering (HOME_DELAY=.12, HOME_TURN=1.6), no hit tests.
        // Target positions are snapshot hints, never local hit/damage or authoritative positions.
        public void Tick(
            double now,
            IDictionary<int, RemoteShip> ships = null,
            int own = 0,
            V3 ownPosition = default(V3),
            bool ownAlive = false,
            ShotContacts contacts = null,
            Action<Bolt> contact = null,
            World gravityWorld = null
        )
        {
            for (int i = 0; i < BoltCount; )
            {
                var b = bolts[i];
                if (now - b.Born >= Styles[(int)b.Weapon].Life || now < b.Born)
                {
                    bolts[i] = bolts[--BoltCount];
                    continue;
                }
                double dt = Math.Max(0, now - b.Last);
                if (dt > 0 && dt < 1 && b.Weapon == CombatWeapon.Rocket && b.Target != 0)
                {
                    RemoteShip target = null;
                    if (ships != null)
                        ships.TryGetValue(b.Target, out target);
                    V3? tp = null;
                    if (b.Target == own && ownAlive)
                        tp = ownPosition;
                    else if (
                        target != null
                        && b.Target != own
                        && !target.Hidden
                        && target.Samples.Count > 0
                        && target.Samples[target.Samples.Count - 1].Alive
                    )
                        tp = target.Samples[target.Samples.Count - 1].P;
                    if (tp.HasValue)
                    {
                        b.HomingAge += dt;
                        if (b.HomingAge > .12)
                        {
                            var delta = tp.Value - b.Position;
                            // Original homeStep keeps lock when distance is below .001.
                            if (delta.Length < .001)
                            {
                                b.Velocity += VoxelGravity.At(b.Position, gravityWorld) * dt;
                                b.Position += b.Velocity * dt;
                                b.Last = now;
                                bolts[i] = b;
                                i++;
                                continue;
                            }
                            var desired = delta.Unit;
                            double speed = b.Velocity.Length;
                            var current = b.Velocity.Unit;
                            double dot = Math.Max(-1, Math.Min(1, current.Dot(desired)));
                            if (dot < .1)
                                b.Target = 0; // Source: stop homing behind bolt.
                            else
                            {
                                double angle = Math.Acos(dot);
                                if (angle > 1e-4)
                                {
                                    double t = Math.Min(1, 1.6 * dt / angle);
                                    current = (current * (1 - t) + desired * t).Unit;
                                }
                                b.Velocity = current * speed;
                            }
                        }
                    }
                    else
                        b.Target = 0;
                }
                V3 previous = b.Position;
                b.Velocity += VoxelGravity.At(b.Position, gravityWorld) * dt;
                b.Position += b.Velocity * dt;
                b.Last = now;
                if (contacts != null && contacts.Bolt(previous, b.Position,
                        b.Turret ? -1 : b.Owner, b.Turret ? contacts.TurretTeam(b.Owner) : b.Team,
                        b.Weapon == CombatWeapon.Rocket || b.Weapon == CombatWeapon.Mortar ? 3 : 0))
                {
                    contact?.Invoke(b);
                    bolts[i] = bolts[--BoltCount];
                    continue;
                }
                bolts[i] = b;
                i++;
            }
            for (int i = 0; i < BeamCount; )
            {
                if (now - beams[i].Born >= BeamLife || now < beams[i].Born)
                    beams[i] = beams[--BeamCount];
                else
                    i++;
            }
            for (int i = 0; i < MiningBeamCount; )
            {
                if (now - miningBeams[i].Born >= MiningBeamLife || now < miningBeams[i].Born)
                    miningBeams[i] = miningBeams[--MiningBeamCount];
                else
                    i++;
            }
        }
    }
}
