using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // Port of shared.js GRAVITY / VOXEL_DENSITY. Integer cell moments make
    // mining and restoration exactly reversible; no per-frame voxel scans.
    public static class VoxelGravity
    {
        public const double G = 5.4, Softening = 12, RadiusSoftening = .5, MaxAccel = 58.5;
        public const double DebrisAccel = 10.8, DebrisSpeed = 30, DebrisDamping = .15, DebrisRadius = 6;
        public const double SphereSurfaceLimit = 24, SphereEscapeLimit = 120;
        public static string Material(string sector, int id, int vi, int ore, bool hulk = false)
        {
            if (hulk) return ore == 1 ? "qubite" : ore == 2 ? "lumen" : ore == 3 ? "rock" : "ferrite";
            double hash = ((id * 73 + vi * 137) & 255) / 256.0;
            if (sector == "gravlab" && ore >= 2)
            {
                switch ((id + vi) & 3) { case 0: return "aetherium"; case 1: return "solarium";
                    case 2: return "qubite"; default: return "voidstone"; }
            }
            if (ore >= 2 && (sector == "abyss" || sector == "drift") && (ore >= 3 || hash < .58)) return "aetherium";
            if (ore >= 2 && (sector == "foundry" || sector == "reach") && (ore >= 3 || hash < .65)) return "solarium";
            if (ore >= 3 && sector == "rim" && hash < .58) return "voidstone";
            return ore == 0 ? "ferrite" : ore == 1 ? "lumen" : ore == 2 ? "pyrene" : ore == 3 ? "qubite" : "rock";
        }
        public static int Density(string material)
        {
            switch (material) { case "ferrite": return 3; case "lumen": return 4; case "pyrene": return 6;
                case "aetherium": return 8; case "solarium": return 10; case "qubite": return 12;
                case "voidstone": return 16; default: return 1; }
        }
        public sealed class MassProperties
        {
            readonly IReadOnlyList<int> packed;
            readonly string sector;
            readonly int id;
            readonly bool hulk;
            readonly HashSet<int> removed = new HashSet<int>();
            public double Mass { get; private set; }
            public V3 Moment { get; private set; }
            public V3 Center(V3 origin) => Mass > 0 ? origin + Moment * (1.5 / Mass) : origin;
            public MassProperties(IReadOnlyList<int> packed, string sector, int id, bool hulk = false)
            {
                this.packed = packed; this.sector = sector; this.id = id; this.hulk = hulk;
                for (int vi = 0; vi < packed.Count / 4; vi++) Accumulate(vi, 1);
            }
            void Accumulate(int vi, int sign)
            {
                int k = vi * 4, w = sign * Density(Material(sector, id, vi, packed[k + 3], hulk));
                Mass += w;
                Moment += new V3(packed[k] * w, packed[k + 1] * w, packed[k + 2] * w);
            }
            public void SetRemoved(int vi, bool value)
            {
                if (vi < 0 || vi >= packed.Count / 4) throw new ArgumentOutOfRangeException(nameof(vi));
                if (removed.Contains(vi) == value) return;
                if (value) removed.Add(vi); else removed.Remove(vi);
                Accumulate(vi, value ? -1 : 1);
            }
        }
        // Explicit analytic sources, never inferred from a voxel stream. See
        // gravitySphere/addSpherePull in shared.js and docs/voxel-gravity.md.
        public readonly struct Sphere
        {
            public readonly double Mass, Radius, SurfaceGravity, EscapeSpeed;
            public readonly V3 Center, Velocity;
            public Sphere(double mass, double radius, V3 center, V3 velocity = default)
            {
                if (!(radius > 0 && radius < double.PositiveInfinity)) throw new ArgumentOutOfRangeException(nameof(radius));
                if (!(mass >= 0 && mass < double.PositiveInfinity)) throw new ArgumentOutOfRangeException(nameof(mass));
                Mass = mass; Radius = radius; Center = center; Velocity = velocity;
                SurfaceGravity = mass == 0 ? 0 : 1 / ((radius / mass) * (radius / G)
                    + 1 / SphereSurfaceLimit + radius * (2 / (SphereEscapeLimit * SphereEscapeLimit)));
                EscapeSpeed = Math.Sqrt(2 * (SurfaceGravity * radius));
            }
            internal V3 Pull(V3 position, double seconds, double scale)
            {
                V3 delta = Center + Velocity * seconds - position;
                double unit = Math.Max(Radius, Math.Max(Math.Abs(delta.X), Math.Max(Math.Abs(delta.Y), Math.Abs(delta.Z))));
                if (!(unit > 0 && unit < double.PositiveInfinity)) return default;
                V3 scaled = new V3(delta.X / unit, delta.Y / unit, delta.Z / unit);
                double d2 = scaled.Dot(scaled), r = Radius / unit;
                double k = SurfaceGravity * scale * (d2 <= r * r ? 2.5 - 1.5 * d2 : (r * r) / (d2 * Math.Sqrt(d2)));
                return scaled * k;
            }
        }
        public static V3 At(V3 position, World world, double maxAccel = MaxAccel,
            IReadOnlyList<Sphere> spheres = null, double seconds = 0)
        {
            V3 sum = new V3();
            if (world == null || !world.Ready || !world.GravityEnabled) return sum;
            foreach (var body in world.Bodies)
            {
                if (body.Kind != "voxels" || body.Voxels.Count == 0) continue;
                var mass = body.GravityMass(world.Sector);
                if (mass.Mass <= 0) continue;
                V3 delta = mass.Center(body.Position) - position;
                double r2 = delta.Dot(delta);
                if (r2 <= 1e-18) continue;
                double radius = body.Field != null ? body.Field.CenteredRadius : body.Radius;
                double soft = Math.Max(Softening, radius * RadiusSoftening);
                sum += delta * (G * mass.Mass * world.GravityScale / ((r2 + soft * soft) * Math.Sqrt(r2)));
            }
            if (spheres != null)
                for (int i = 0; i < spheres.Count; i++)
                    sum += spheres[i].Pull(position, seconds, world.GravityScale);
            double length = sum.Length;
            if (length > maxAccel) sum *= maxAccel / length;
            return sum;
        }
    }
}
