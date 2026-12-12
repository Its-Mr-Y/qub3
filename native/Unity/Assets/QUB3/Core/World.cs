using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    public sealed class Body
    {
        public int Id;
        public string Kind;
        public V3 Position,
            Half;
        public double Radius;
        public readonly List<int> Voxels = new List<int>();
        public readonly HashSet<(int, int, int)> Solid = new HashSet<(int, int, int)>();

        public void Add(JArray a, int offset)
        {
            if (offset != Voxels.Count || a.Count % 4 != 0)
                throw new InvalidOperationException("Noncontiguous world chunk");
            foreach (var n in a)
                Voxels.Add((int)n);
            for (int i = 0; i < a.Count; i += 4)
                Solid.Add(((int)a[i], (int)a[i + 1], (int)a[i + 2]));
        }
    }

    public sealed class World
    {
        public readonly List<Body> Bodies = new List<Body>();
        public JArray Gates = new JArray();
        public bool Ready;
        public double Bound = 3300,
            VoxelSize = 1.5,
            TorusRadius = 81,
            TorusTube = 13;
        public int Mid;
        bool begun;

        public void Read(JObject m)
        {
            if ((bool?)m["begin"] == true)
            {
                Ready = false;
                begun = true;
                Bodies.Clear();
                Mid = (int)m["mid"];
                Bound = (double)m["bound"];
                VoxelSize = (double)m["voxelSize"];
                TorusRadius = (double)m["torus"]["R"];
                TorusTube = (double)m["torus"]["r"];
                Gates = (JArray)m["gates"];
                return;
            }
            if (!begun || Ready)
                throw new InvalidOperationException("World chunk outside begin/end");
            if ((int)m["mid"] != Mid)
                throw new InvalidOperationException("World match mismatch");
            if (m["body"] is JObject b)
            {
                if (Bodies.Count >= 512)
                    throw new InvalidOperationException("World body limit");
                Bodies.Add(
                    new Body
                    {
                        Id = (int)b["id"],
                        Kind = (string)b["kind"],
                        Position = FlightState.Vector(b["p"]),
                        Radius = (double)b["r"],
                        Half = b["half"] == null ? new V3() : FlightState.Vector(b["half"]),
                    }
                );
            }
            if (m["vox"] is JArray v)
            {
                var target = Bodies.Find(x => x.Id == (int)m["id"]);
                if (target == null || target.Voxels.Count + v.Count > 2000000)
                    throw new InvalidOperationException("World voxel limit");
                target.Add(v, (int)m["offset"]);
            }
            if ((bool?)m["end"] == true)
                Ready = true;
        }

        static double Clamp(double x, double a, double b) => Math.Max(a, Math.Min(b, x));

        static void Bump(FlightState s, V3 n, double depth)
        {
            s.Position += n * depth;
            double vn = s.Velocity.Dot(n);
            if (vn < 0)
                s.Velocity -= n * (vn * 1.5);
        }

        public static double RevolvedDistance(V3 p, bool core, out V3 normal)
        {
            double r = Math.Sqrt(p.X * p.X + p.Z * p.Z);
            double[][] v = core
                ? new[]
                {
                    new[] { 0.0, -500 },
                    new[] { 18.0, -500 },
                    new[] { 230.0, 250 },
                    new[] { 18.0, 1000 },
                    new[] { 0.0, 1000 },
                }
                : new[]
                {
                    new[] { 460.0, -24 },
                    new[] { 620.0, -24 },
                    new[] { 620.0, 0 },
                    new[] { 460.0, 0 },
                };
            double best = double.PositiveInfinity,
                nr = 0,
                ny = 1;
            bool inside = false;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
            {
                var a = v[j];
                var b = v[i];
                double dx = b[0] - a[0],
                    dy = b[1] - a[1],
                    t = Clamp(((r - a[0]) * dx + (p.Y - a[1]) * dy) / (dx * dx + dy * dy), 0, 1),
                    x = r - a[0] - t * dx,
                    y = p.Y - a[1] - t * dy,
                    d = Math.Sqrt(x * x + y * y);
                if (d < best && !(core && a[0] == 0 && b[0] == 0))
                {
                    best = d;
                    nr = x;
                    ny = y;
                }
                if (
                    (a[1] > p.Y) != (b[1] > p.Y)
                    && r < (b[0] - a[0]) * (p.Y - a[1]) / (b[1] - a[1]) + a[0]
                )
                    inside = !inside;
            }
            if (core)
                inside = p.Y >= -500 && p.Y <= 1000 && r < 230 - Math.Abs(p.Y - 250) * 212 / 750;
            double sign = inside ? -1 : 1,
                len = Math.Sqrt(nr * nr + ny * ny);
            if (len == 0)
                len = 1;
            normal = new V3(
                r > 0 ? sign * nr / len * p.X / r : sign * nr / len,
                sign * ny / len,
                r > 0 ? sign * nr / len * p.Z / r : 0
            );
            return best * sign;
        }

        void VoxelPush(FlightState s, Body b)
        {
            double rv = s.Radius / VoxelSize;
            for (int it = 0; it < 3; it++)
            {
                V3 p = (s.Position - b.Position) / VoxelSize,
                    n = new V3();
                double best = 0;
                for (int x = (int)Math.Floor(p.X - rv - .5); x <= Math.Ceiling(p.X + rv + .5); x++)
                for (int y = (int)Math.Floor(p.Y - rv - .5); y <= Math.Ceiling(p.Y + rv + .5); y++)
                for (int z = (int)Math.Floor(p.Z - rv - .5); z <= Math.Ceiling(p.Z + rv + .5); z++)
                {
                    if (!b.Solid.Contains((x, y, z)))
                        continue;
                    V3 d =
                        p
                        - new V3(
                            Clamp(p.X, x - .5, x + .5),
                            Clamp(p.Y, y - .5, y + .5),
                            Clamp(p.Z, z - .5, z + .5)
                        );
                    double l = d.Length;
                    if (l * l >= rv * rv)
                        continue;
                    double pen;
                    V3 normal;
                    if (l > 1e-6)
                    {
                        normal = d / l;
                        pen = rv - l;
                    }
                    else
                    {
                        V3 e = p - new V3(x, y, z);
                        double ax = Math.Abs(e.X),
                            ay = Math.Abs(e.Y),
                            az = Math.Abs(e.Z);
                        normal =
                            ax >= ay && ax >= az ? new V3(e.X < 0 ? -1 : 1, 0, 0)
                            : ay >= az ? new V3(0, e.Y < 0 ? -1 : 1, 0)
                            : new V3(0, 0, e.Z < 0 ? -1 : 1);
                        pen = rv + .5 - Math.Max(ax, Math.Max(ay, az));
                    }
                    if (pen > best)
                    {
                        best = pen;
                        n = normal;
                    }
                }
                if (best == 0)
                    return;
                Bump(s, n, best * VoxelSize);
            }
        }

        public void Collide(FlightState s)
        {
            if (!Ready)
                return;
            foreach (var b in Bodies)
            {
                V3 delta = s.Position - b.Position;
                double margin = b.Radius + s.Radius;
                if (delta.Dot(delta) >= margin * margin)
                    continue;
                if (b.Kind == "voxels")
                {
                    VoxelPush(s, b);
                    continue;
                }
                if (b.Kind == "core" || b.Kind == "ring")
                {
                    double d = RevolvedDistance(s.Position, b.Kind == "core", out V3 n);
                    double radius =
                        b.Kind == "ring" && s.Parked && s.GearDown && n.Y > .99
                            ? Math.Min(s.Radius, s.LandingHeight)
                            : s.Radius;
                    if (d < radius)
                        Bump(s, n, radius - d);
                    continue;
                }
                if (b.Kind == "halo")
                {
                    Torus(s, 330, 6, 550);
                    continue;
                }
                if (b.Kind == "box")
                {
                    V3 p = delta,
                        d =
                            p
                            - new V3(
                                Clamp(p.X, -b.Half.X, b.Half.X),
                                Clamp(p.Y, -b.Half.Y, b.Half.Y),
                                Clamp(p.Z, -b.Half.Z, b.Half.Z)
                            );
                    double l = d.Length;
                    if (l >= s.Radius)
                        continue;
                    if (l > 1e-6)
                    {
                        Bump(s, d / l, s.Radius - l);
                        continue;
                    }
                    double x = b.Half.X - Math.Abs(p.X),
                        y = b.Half.Y - Math.Abs(p.Y),
                        z = b.Half.Z - Math.Abs(p.Z);
                    if (x <= y && x <= z)
                        Bump(s, new V3(p.X < 0 ? -1 : 1, 0, 0), x + s.Radius);
                    else if (y <= z)
                        Bump(s, new V3(0, p.Y < 0 ? -1 : 1, 0), y + s.Radius);
                    else
                        Bump(s, new V3(0, 0, p.Z < 0 ? -1 : 1), z + s.Radius);
                    continue;
                }
                double len = delta.Length;
                if (len == 0)
                    len = 1;
                Bump(s, delta / len, margin - len);
            }
            Torus(s, TorusRadius, TorusTube, 0);
            double L = s.Position.Length;
            if (L > Bound)
            {
                s.Velocity -= s.Position / L * ((L - Bound) * .08);
                if (L > Bound + 150)
                    s.Position *= (Bound + 150) / L;
            }
        }

        static void Torus(FlightState s, double r, double tube, double y)
        {
            V3 p = s.Position;
            double rad = Math.Sqrt(p.X * p.X + p.Z * p.Z);
            if (rad == 0)
                rad = 1e-6;
            double qx = rad - r,
                qy = p.Y - y,
                d = Math.Sqrt(qx * qx + qy * qy);
            if (d == 0)
                d = 1e-6;
            double margin = tube + s.Radius;
            if (d < margin)
                Bump(s, new V3(p.X / rad * qx / d, qy / d, p.Z / rad * qx / d), margin - d);
        }
    }
}
