using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Server e.dm only. A floating number is a received credited-damage presentation,
    // never a local shot/hit, lock, health or reward decision.
    public sealed class DamageNumberPresentation
    {
        public const double CoalesceSeconds = .3, LifeSeconds = 1.2;
        public const double FloatPixelsPerSecond = 40, JitterMeters = 3;
        public const int MaxNumbers = 64;
        public const int WeakColor = 0x93a1ad;

        public sealed class Number
        {
            public readonly long Serial;
            public readonly RemoteShip Owner, Target;
            public readonly World World;
            public readonly int Generation, Mid, OwnSpawn, TargetSpawn, TargetId, Slot, Color;
            public readonly long Epoch;
            public readonly double Radius;
            public long Amount { get; internal set; }
            public V3 Position { get; internal set; }
            public double Born { get; internal set; }
            public bool RandomOffset { get; internal set; }
            internal Number(long serial, Game g, RemoteShip owner, RemoteShip target,
                int slot, int amount, int color, double radius, V3 position, double now)
            {
                Serial = serial; World = g.World; Owner = owner; Target = target;
                Generation = g.Generation; Mid = g.MatchMid; Epoch = g.WorldEpoch;
                OwnSpawn = g.Predictor.Spawn; TargetSpawn = target.ScopeSpawn;
                TargetId = target.Id; Slot = slot; Color = color; Radius = radius;
                Amount = amount; Position = position; Born = now; RandomOffset = true;
            }
        }

        readonly List<Number> numbers = new List<Number>();
        long serial;
        public int Count => numbers.Count;
        public Number Get(int index) => numbers[index];
        public void Clear() => numbers.Clear();
        static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);
        static bool Integer(JToken value, out int n)
        {
            n = 0;
            return value != null && value.Type == JTokenType.Integer
                && int.TryParse(value.ToString(), NumberStyles.None,
                    CultureInfo.InvariantCulture, out n);
        }
        // Retention is deliberately narrower than admission: an already-credited
        // browser G.dn entry outlives target kill/dead snapshots, but never its
        // private actor, own life, world, socket, match or spawn identity.
        static bool ScopeCurrent(Game g, RemoteShip owner, RemoteShip target)
        {
            return g != null && g.Welcomed && g.Playing && g.LocalAlive && !g.Fatal
                && g.CombatFireSupported && g.Session.Connected
                && g.Generation >= 0 && g.Generation == g.Session.Generation
                && g.World != null && g.World.Ready && g.WorldEpoch > 0 && g.MatchMid >= 0
                && !g.Matches.Leaving && g.IsAdmittedOwnActor(owner)
                && target != null && target.Id > 0 && target.Id != g.You
                && g.Ships.TryGetValue(target.Id, out var admitted)
                && ReferenceEquals(admitted, target)
                && target.ScopeGeneration == g.Generation
                && target.ScopeWorldEpoch == g.WorldEpoch && target.ScopeMid == g.MatchMid
                && target.ScopeSpawn >= 0;
        }
        static bool Current(Game g, RemoteShip owner, RemoteShip target)
        {
            return ScopeCurrent(g, owner, target)
                && target.Team >= 0 && target.Team != owner.Team && !target.Hidden
                && target.Samples.Count != 0
                && target.Samples[target.Samples.Count - 1].ScopeSpawn == target.ScopeSpawn
                && target.SnapshotFlags.HasValue && (target.SnapshotFlags.Value & 1) != 0
                && target.HudShield.HasValue && target.HudHp.HasValue;
        }
        static bool Alive(Number n, Game g) => n != null && g != null
            && ReferenceEquals(n.World, g.World) && ReferenceEquals(n.Owner, g.Ships.TryGetValue(g.You,
                out var owner) ? owner : null) && ReferenceEquals(n.Target,
                g.Ships.TryGetValue(n.TargetId, out var target) ? target : null)
            && n.Generation == g.Generation && n.Mid == g.MatchMid
            && n.Epoch == g.WorldEpoch && n.OwnSpawn == g.Predictor.Spawn
            && n.TargetSpawn == n.Target.ScopeSpawn && ScopeCurrent(g, n.Owner, n.Target);
        public void Prune(Game game, double now)
        {
            if (!Finite(now)) { Clear(); return; }
            for (int i = numbers.Count - 1; i >= 0; --i)
                if (!Alive(numbers[i], game) || now < numbers[i].Born
                    || now - numbers[i].Born > LifeSeconds)
                    numbers.RemoveAt(i);
        }
        public static double Alpha(double age) => !Finite(age) || age < 0 ? 0
            : Math.Max(0, Math.Min(1, 1.4 - age));

        // Invoked inside existing Game.Accept(e) after current ready+playing admission.
        // Older native 1.4..1.9 Node sector events omit MID; they are admitted only
        // on this authenticated, current socket/actor/world/spawn with original WS order.
        // Native >=1.10 and arena events carry explicit MID and MUST match it.
        public bool Accept(Game game, JObject envelope, JArray e, double now)
        {
            if (!Finite(now) || game == null || envelope == null || e == null || e.Count != 5
                || e[0]?.Type != JTokenType.String || (string)e[0] != "dm") return false;
            Prune(game, now);
            JToken midField = envelope["mid"];
            if (midField != null)
            {
                if (!Integer(midField, out int wireMid) || wireMid != game.MatchMid) return false;
            }
            else if (game.SalvageSupported || game.CompetitiveSupported
                && CompetitiveMatchState.Arena(game.Sector)) return false;
            if (!Integer(e[1], out int source) || source <= 0 || source != game.You
                || !Integer(e[2], out int targetId) || targetId <= 0 || targetId == source
                || !Integer(e[3], out int amount) || amount <= 0
                || !Integer(e[4], out int slot) || (slot != 0 && slot != 1)
                || !game.Ships.TryGetValue(source, out var owner)
                || !game.Ships.TryGetValue(targetId, out var target)
                || !Current(game, owner, target)) return false;
            string weapon = target == null ? null : (string)(slot == 0
                ? owner.Loadout?["wep"] : owner.Loadout?["wep2"]);
            string shield = target.Loadout?["shd"]?.Type == JTokenType.String
                ? (string)target.Loadout["shd"] : null;
            if (!CombatPresentation.WeaponOf(owner.Loadout, slot, out CombatWeapon style)
                || !TargetHudGeometry.TryThroughPercent(weapon, shield, out int through)
                || target.Loadout?["hull"]?.Type != JTokenType.String
                || (string)target.Loadout["hull"] != target.Hull
                || !TargetHudGeometry.TryRadius(target.Hull, out double radius)
                || !Finite(radius) || radius <= 0) return false;
            if (target.Npc == "guardian" || target.Npc == "dreadnought") radius = 190;
            var sample = target.Samples[target.Samples.Count - 1];
            V3 position = sample.P;
            if (!Finite(position.X) || !Finite(position.Y) || !Finite(position.Z)) return false;
            int color = target.HudShield.Value > 0 && through < 50
                ? WeakColor : CombatPresentation.Styles[(int)style].Color;
            for (int i = 0; i < numbers.Count; ++i)
            {
                Number old = numbers[i];
                if (old.TargetId != targetId || old.Slot != slot
                    || now - old.Born >= CoalesceSeconds) continue;
                if (old.Amount > 9007199254740991L - amount) return false;
                old.Amount += amount;
                old.Born = now;
                old.Position = position; // browser ex.p.copy(t.pos), not new random offset
                old.RandomOffset = false;
                return true;
            }
            if (numbers.Count >= MaxNumbers) numbers.RemoveAt(0); // bounded visual backlog only
            numbers.Add(new Number(++serial, game, owner, target, slot, amount,
                color, radius, position, now));
            return true;
        }
    }
}
