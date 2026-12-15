// Presentation only: where a visible shot or beam ends on what this client currently shows.
// Never grants a hit, damage or hit marker; those stay with the server.
using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    public sealed class ShotContacts
    {
        // shared.js TUR_SIZE, WL_W/2, WL_H/2 and the client's mine / beacon beam radii.
        public const double TurretRadius = 3, MineRadius = 2.5, BeaconRadius = 3.5, WallHalfWidth = 20, WallHalfHeight = 12.5;
        struct Target
        {
            public V3 P;
            public double Radius;
            public int Id, Team;
            public bool Ship;
        }
        struct Wall
        {
            public V3 P, Normal, Up;
            public int Team;
        }
        readonly List<Target> targets = new List<Target>();
        readonly List<Wall> walls = new List<Wall>();
        readonly Dictionary<int, int> turretTeams = new Dictionary<int, int>();
        public World World;
        // Ship the last Bolt() call stopped on, or -1 (world or miss). Presentation only.
        public int LastShip { get; private set; } = -1;

        public void Clear()
        {
            targets.Clear();
            walls.Clear();
            turretTeams.Clear();
            World = null;
        }

        public void AddShip(int id, int team, V3 p, double radius) =>
            targets.Add(new Target { Id = id, Team = team, P = p, Radius = radius, Ship = true });

        // Turrets, mines, beacons and walls stop beams only, as in the browser.
        public void AddObject(int team, V3 p, double radius) =>
            targets.Add(new Target { Id = -1, Team = team, P = p, Radius = radius });

        public void AddTurret(int id, int team, V3 p)
        {
            turretTeams[id] = team;
            AddObject(team, p, TurretRadius);
        }

        public void AddWall(int team, V3 p, V3 normal, V3 up) =>
            walls.Add(new Wall { Team = team, P = p, Normal = normal, Up = up });

        public int TurretTeam(int id) => turretTeams.TryGetValue(id, out int team) ? team : -1;

        static double SegmentDistance(V3 a, V3 b, V3 c)
        {
            V3 d = b - a;
            double l = d.Dot(d);
            double t = l > 0 ? Math.Max(0, Math.Min(1, (c - a).Dot(d) / l)) : 0;
            return (a + d * t - c).Length;
        }

        // Source projectile loop: segDist(q, p, s.pos) < s.r + prox, then hitsWorld(p, q).
        // An unknown team (-1) tests the world only, so a shot never stops on a possible ally.
        public bool Bolt(V3 from, V3 to, int owner, int team, double prox)
        {
            LastShip = -1;
            if (team >= 0)
                foreach (var t in targets)
                    if (t.Ship && t.Id != owner && t.Team != team && SegmentDistance(from, to, t.P) < t.Radius + prox)
                    {
                        LastShip = t.Id;
                        return true;
                    }
            return OwnBeamWorldClip.Blocks(World, from, to);
        }

        // Source beamShips / beamSphere / beamWall over an already world-clipped length.
        public double Beam(V3 origin, V3 direction, double length, int owner, int team, out bool hit)
        {
            hit = false;
            double best = length;
            if (team < 0)
                return best;
            foreach (var t in targets)
            {
                if (t.Team == team || (t.Ship && t.Id == owner))
                    continue;
                V3 c = t.P - origin;
                double along = c.Dot(direction), perp = c.Dot(c) - along * along;
                if (perp > t.Radius * t.Radius || along < -t.Radius)
                    continue;
                double at = Math.Max(0, along - Math.Sqrt(Math.Max(0, t.Radius * t.Radius - perp)));
                if (at < best)
                {
                    best = at;
                    hit = t.Ship;
                }
            }
            foreach (var w in walls)
            {
                double facing = direction.Dot(w.Normal);
                if (w.Team == team || Math.Abs(facing) < 1e-9)
                    continue;
                double at = (w.P - origin).Dot(w.Normal) / facing;
                if (at < 0 || at >= best)
                    continue;
                V3 local = origin + direction * at - w.P, u = w.Up, n = w.Normal;
                var right = new V3(u.Y * n.Z - u.Z * n.Y, u.Z * n.X - u.X * n.Z, u.X * n.Y - u.Y * n.X);
                if (Math.Abs(local.Dot(right)) <= WallHalfWidth && Math.Abs(local.Dot(u)) <= WallHalfHeight)
                {
                    best = at;
                    hit = false;
                }
            }
            return best;
        }
    }
}
