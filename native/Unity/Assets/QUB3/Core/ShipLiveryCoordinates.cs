using System;

namespace Qub3.Native
{
    // Pure _liveries.js liveryLayout/liveryBody projection, in SOURCE (+Z) axes.
    // Input bounds come from the full undamaged shipVox, not a damaged/remeshed hull.
    public struct ShipLiveryBox
    {
        public V3 Min, Max;
        public ShipLiveryBox(V3 min, V3 max) { Min = min; Max = max; }
    }

    public struct ShipLiveryVertex
    {
        public double U, V, X, Y, Z, Bare;
        public V3 Color;
    }

    public static class ShipLiveryCoordinates
    {
        static bool Finite(double d) => !double.IsNaN(d) && !double.IsInfinity(d);
        static int SourceRound(double d) => (int)Math.Floor(d + .5); // JS Math.round, including negative halves

        public static bool TryCell(V3 first, V3 opposite, V3 normal, double voxel,
            out int x, out int y, out int z)
        {
            x = y = z = 0;
            if (!Finite(voxel) || voxel <= 0 || !Finite(first.X) || !Finite(first.Y) || !Finite(first.Z)
                || !Finite(opposite.X) || !Finite(opposite.Y) || !Finite(opposite.Z)
                || !Finite(normal.X) || !Finite(normal.Y) || !Finite(normal.Z)) return false;
            var a = (first + opposite) / (2 * voxel) + new V3(.5, .5, .5) - normal / 2;
            if (!Finite(a.X) || !Finite(a.Y) || !Finite(a.Z)
                || Math.Abs(a.X) > 1000000 || Math.Abs(a.Y) > 1000000 || Math.Abs(a.Z) > 1000000) return false;
            x = SourceRound(a.X); y = SourceRound(a.Y); z = SourceRound(a.Z);
            return true;
        }

        public static bool TryVertex(V3 point, V3 sourceColor, char shade, ShipLiveryBox box,
            out ShipLiveryVertex vertex)
        {
            vertex = default;
            double dx = box.Max.X - box.Min.X, dy = box.Max.Y - box.Min.Y, dz = box.Max.Z - box.Min.Z;
            if (!Finite(dx) || !Finite(dy) || !Finite(dz) || dx <= 0 || dy <= 0 || dz <= 0
                || !Finite(point.X) || !Finite(point.Y) || !Finite(point.Z)
                || !Finite(sourceColor.X) || !Finite(sourceColor.Y) || !Finite(sourceColor.Z)) return false;
            bool bare = shade == 'w' || shade == 'k' || shade == 'm';
            double light = shade == 'd' ? .78 : shade == 'l' ? .68 : 1;
            vertex.X = 2 * (point.X - box.Min.X) / dx - 1;
            vertex.Y = 2 * (point.Y - box.Min.Y) / dy - 1;
            vertex.Z = 2 * (point.Z - box.Min.Z) / dz - 1;
            vertex.Bare = bare ? 1 : 0;
            vertex.U = bare ? .99 : .96 * (point.X - box.Min.X) / dx;
            vertex.V = bare ? .5 : (box.Max.Z - point.Z) / dz;
            vertex.Color = bare
                ? shade == 'w' ? sourceColor : new V3(shade == 'k' ? .07 : .42,
                    shade == 'k' ? .07 : .42, shade == 'k' ? .07 : .42)
                : new V3(light, light, light);
            return Finite(vertex.U) && Finite(vertex.V) && Finite(vertex.X)
                && Finite(vertex.Y) && Finite(vertex.Z);
        }
    }
}
