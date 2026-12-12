using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Receive-only sound facts, not a collision/hit/death simulation. Game invokes
    // this only inside a ready, playing, current-generation match event frame.
    public enum CombatImpactKind { Pop, Boom, KillOnly }

    public readonly struct CombatImpactSoundEvent
    {
        public readonly CombatImpactKind Kind;
        public readonly V3 Position;
        public readonly bool OwnKill;
        public CombatImpactSoundEvent(CombatImpactKind kind, V3 position, bool ownKill)
        {
            Kind = kind;
            Position = position;
            OwnKill = ownKill;
        }
    }

    public sealed class CombatImpactSound
    {
        // One death per admitted actor/spawn. Until a typed later spawn/add, never
        // replay a duplicated k merely because a stale snapshot still says alive.
        readonly Dictionary<int, int> killedSpawns = new Dictionary<int, int>();
        public void Clear() => killedSpawns.Clear();
        public void Spawned(int id, int spawn)
        {
            if (id > 0 && spawn >= 0 && killedSpawns.TryGetValue(id, out int old) && spawn > old)
                killedSpawns.Remove(id);
        }
        public void Added(int id, int spawn) => Spawned(id, spawn);
        public void Removed(int id) { if (id > 0) killedSpawns.Remove(id); }

        static bool Id(JToken t, out int id)
        {
            id = -1;
            return t?.Type == JTokenType.Integer
                && int.TryParse(t.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id)
                && id >= 0;
        }
        static bool Number(JToken t, out double n)
        {
            n = 0;
            return t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer)
                && double.TryParse(t.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out n)
                && !double.IsNaN(n) && !double.IsInfinity(n) && Math.Abs(n) <= 1e12;
        }
        static bool Position(JArray e, int start, out V3 p)
        {
            p = new V3();
            if (!Number(e[start], out double x) || !Number(e[start + 1], out double y)
                || !Number(e[start + 2], out double z)) return false;
            p = new V3(x, y, z);
            return true;
        }
        static bool Scoped(RemoteShip s, int id, int generation, long epoch, int mid) =>
            s != null && s.Id == id && s.ScopeGeneration == generation
            && s.ScopeWorldEpoch == epoch && s.ScopeMid == mid && s.ScopeSpawn >= 0;

        public bool TryAccept(JArray e, IDictionary<int, RemoteShip> ships, int own,
            bool localAlive, int generation, long epoch, int mid, out CombatImpactSoundEvent sound)
        {
            sound = default;
            if (generation < 0 || epoch <= 0 || mid < 0
                || e == null || e.Count == 0 || e[0]?.Type != JTokenType.String) return false;
            string kind = (string)e[0];
            if (kind == "b")
            {
                // Server projectile/obstacle explosion: ['b',0,x,y,z,radius].
                if (e.Count != 6 || !Id(e[1], out int source) || source != 0
                    || !Position(e, 2, out V3 pos) || !Number(e[5], out double radius)
                    || radius <= 0 || radius > 1e5) return false;
                sound = new CombatImpactSoundEvent(CombatImpactKind.Pop, pos, false);
                return true;
            }
            if (kind != "k" || (e.Count != 10 && e.Count != 11)
                || !Id(e[1], out int killer) || !Id(e[2], out int victim) || victim == 0
                || !Position(e, 3, out V3 at)
                || !Number(e[6], out _) || !Number(e[7], out _) || !Number(e[8], out _)
                || !Id(e[9], out int slot) || slot > 1
                || e.Count == 11 && e[10]?.Type != JTokenType.String
                || victim == own // Own death resets voices after Pump; do not promise a clipped boom.
                || !ships.TryGetValue(victim, out var actor)
                || !Scoped(actor, victim, generation, epoch, mid)
                || actor.Hidden || !actor.SnapshotFlags.HasValue
                || (actor.SnapshotFlags.Value & 1) == 0
                || killedSpawns.TryGetValue(victim, out int killed) && killed >= actor.ScopeSpawn)
                return false;
            // The browser's killLocal skips explode for whale-swallowed victims but
            // still plays the nonpositional kill cue for a known own killer.
            bool swallowed = e.Count == 11 && (string)e[10] == "whale";
            bool ownKill = killer == own && victim != own && localAlive
                && ships.TryGetValue(own, out var owner)
                && Scoped(owner, own, generation, epoch, mid);
            if (swallowed && !ownKill) return false;
            killedSpawns[victim] = actor.ScopeSpawn;
            sound = new CombatImpactSoundEvent(swallowed ? CombatImpactKind.KillOnly : CombatImpactKind.Boom, at, ownKill);
            return true;
        }
    }
}
