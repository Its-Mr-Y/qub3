using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Receive-only original snap().tu and 'tu'/'tx' events. A skill timer, actor
    // position or missing pose is never a substitute for a turret's server pose.
    public static class ArenaTurretPresentation
    {
        public const double Lifetime = 20, RepairRadius = 90; // shared.js TUR_T/TUR_HR
        public const double BaseWidth = 3.2, BaseHeight = 1.2, CoreWidth = 1.8, CoreHeight = 1.4;
        public const double BarrelWidth = .5, BarrelDepth = 3.2, BarrelOffset = 1.8, HeadHeight = 1.3;
        public const double LegWidth = .5, LegDepth = 2.4, LegOffset = 1.6, LegHeight = -.9;
        public const double RepairOpacity = .045;
        public sealed class Turret
        {
            public readonly int Id, Owner, Team, OwnerSpawn;
            public readonly V3 Position;
            public readonly RemoteShip OwnerActor;
            public readonly double Health, Seconds;
            internal Turret(int id, int owner, int team, int spawn, RemoteShip actor, V3 position, double health, double seconds)
            { Id = id; Owner = owner; Team = team; OwnerSpawn = spawn; OwnerActor = actor; Position = position; Health = health; Seconds = seconds; }
        }
        static int Number(JToken t, int max = int.MaxValue)
        {
            if (t?.Type != JTokenType.Integer || (long)t < 0 || (long)t > max) throw new FormatException("Turret identity");
            return (int)t;
        }
        static double Finite(JToken t, double min, double max)
        {
            if (t?.Type != JTokenType.Float && t?.Type != JTokenType.Integer) throw new FormatException("Turret number");
            double v = (double)t;
            if (double.IsNaN(v) || double.IsInfinity(v) || v < min || v > max) throw new FormatException("Turret range");
            return v;
        }
        static V3 Position(JToken x, JToken y, JToken z) => new V3(
            Finite(x, -100000, 100000), Finite(y, -100000, 100000), Finite(z, -100000, 100000));
        static bool Owner(IReadOnlyDictionary<int, RemoteShip> ships, int id, int team,
            int generation, long epoch, int mid, out RemoteShip actor)
        {
            actor = null;
            return ships != null && ships.TryGetValue(id, out actor) && actor != null
                && actor.Id == id && actor.Team == team && actor.ScopeSpawn >= 0
                && actor.ScopeGeneration == generation && actor.ScopeWorldEpoch == epoch
                && actor.ScopeMid == mid;
        }
        // Source snap() omits tu when there are zero turrets. A validated current
        // snapshot with this omission means an empty list, not a position at zero.
        public static IReadOnlyList<Turret> Snapshot(JToken token, IReadOnlyDictionary<int, RemoteShip> ships,
            int generation, long epoch, int mid)
        {
            if (token == null) return Array.Empty<Turret>();
            if (!(token is JArray rows) || rows.Count > 64) throw new FormatException("Turret rows");
            var parsed = new List<Turret>(rows.Count);
            var ids = new HashSet<int>();
            foreach (var item in rows)
            {
                if (!(item is JArray row) || row.Count != 8) throw new FormatException("Turret row");
                int id = Number(row[0]), team = Number(row[4]), owner = Number(row[7]);
                if (id == 0 || !ids.Add(id)) throw new FormatException("Turret duplicate/zero id");
                var position = Position(row[1], row[2], row[3]);
                double hp = Finite(row[5], 0, 1), seconds = Finite(row[6], 0, Lifetime);
                if (Owner(ships, owner, team, generation, epoch, mid, out var actor))
                    parsed.Add(new Turret(id, owner, team, actor.ScopeSpawn, actor, position, hp, seconds));
                // Browser turAdd also refuses an unknown owner. Never guess its team.
            }
            return parsed.AsReadOnly();
        }
        public static IReadOnlyList<Turret> Event(JArray e, IReadOnlyList<Turret> current,
            IReadOnlyDictionary<int, RemoteShip> ships, int generation, long epoch, int mid)
        {
            string kind = (string)e[0];
            if (kind != "tu" && kind != "tx") return current;
            if (current == null) return null; // Wait for accepted match/clock provenance.
            if (kind == "tu" && e.Count != 6 || kind == "tx" && e.Count != 3) throw new FormatException("Turret event");
            int id = Number(e[1]); if (id == 0) throw new FormatException("Turret event id");
            // Browser turAdd ignores duplicate ids; never refresh its pose/timer.
            if (kind == "tu") foreach (var turret in current) if (turret.Id == id) return current;
            var updated = new List<Turret>(current.Count + 1);
            foreach (var turret in current) if (turret.Id != id) updated.Add(turret);
            if (kind == "tx") { Number(e[2], 1); return updated.AsReadOnly(); }
            int owner = Number(e[2]);
            var position = Position(e[3], e[4], e[5]);
            // Source turAdd initializes hp=1, t=TUR_T on this accepted event.
            if (ships != null && ships.TryGetValue(owner, out var actor) && actor != null
                && Owner(ships, owner, actor.Team, generation, epoch, mid, out actor))
            {
                if (current.Count >= 64) throw new FormatException("Turret event capacity");
                updated.Add(new Turret(id, owner, actor.Team, actor.ScopeSpawn, actor, position, 1, Lifetime));
            }
            return updated.AsReadOnly();
        }
        public static bool CanShow(CompetitiveMatchState state, Game game, bool overlay) =>
            game != null && !CompetitiveMatchState.Arena(game.Sector)
            ? !overlay && game.Turrets != null && game.Session.Connected && game.Playing && game.World.Ready
                && game.Generation == game.Session.Generation && game.World.Sector == game.Sector
            : game != null && game.CompetitiveSupported && ArenaPresentation.CanShow(state,
                game.Generation, game.WorldEpoch, game.MatchMid, game.Sector,
                game.Session.Connected, game.Playing, game.World.Ready, overlay)
            && game.Generation == game.Session.Generation && state.Turrets != null
            && game.World.CompetitiveArena && game.World.Sector == game.Sector
            && game.World.Mid == game.MatchMid && game.World.Edits.Ready
            && game.World.Edits.WorldEpoch == game.WorldEpoch
            && game.World.Edits.MatchId == game.MatchMid;
        public static bool CurrentOwner(Turret u, IReadOnlyDictionary<int, RemoteShip> ships,
            int generation, long epoch, int mid) =>
            u != null && ships != null && ships.TryGetValue(u.Owner, out var ship)
            && ReferenceEquals(ship, u.OwnerActor) && ship.Id == u.Owner && ship.Team == u.Team
            && ship.ScopeSpawn == u.OwnerSpawn && ship.ScopeGeneration == generation
            && ship.ScopeMid == mid && ship.ScopeWorldEpoch == epoch;
        public static bool CurrentOwner(Turret u, Game game) => game != null
            && CurrentOwner(u, game.Ships, game.Generation, game.WorldEpoch, game.MatchMid);
        public static double MarkerSize(double distance) => Math.Max(6, Math.Min(22, 2100 / distance));
    }
}
