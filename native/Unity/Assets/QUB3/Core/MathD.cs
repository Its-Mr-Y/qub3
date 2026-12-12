using System;

namespace Qub3.Native
{
    // Wire coordinates stay right-handed (-Z forward). Convert only at the Unity renderer boundary.
    public struct V3
    {
        public double X,
            Y,
            Z;

        public V3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public double Length => Math.Sqrt(Dot(this));

        public double Dot(V3 b) => X * b.X + Y * b.Y + Z * b.Z;

        public V3 Unit => Length > 1e-15 ? this / Length : new V3();

        public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

        public static V3 operator -(V3 a, V3 b) => new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        public static V3 operator *(V3 a, double b) => new V3(a.X * b, a.Y * b, a.Z * b);

        public static V3 operator /(V3 a, double b) => a * (1 / b);

        public double[] Array() => new[] { X, Y, Z };
    }

    public struct Q4
    {
        public double X,
            Y,
            Z,
            W;

        public Q4(double x, double y, double z, double w)
        {
            X = x;
            Y = y;
            Z = z;
            W = w;
        }

        public static Q4 Identity => new Q4(0, 0, 0, 1);
        public Q4 Normalized
        {
            get
            {
                double l = Math.Sqrt(X * X + Y * Y + Z * Z + W * W);
                return l > 0 ? new Q4(X / l, Y / l, Z / l, W / l) : Identity;
            }
        }

        public static Q4 operator *(Q4 a, Q4 b) =>
            new Q4(
                a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
                a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
                a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
                a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z
            );

        public static Q4 EulerXYZ(V3 e)
        {
            double a = Math.Cos(e.X / 2),
                b = Math.Cos(e.Y / 2),
                c = Math.Cos(e.Z / 2),
                x = Math.Sin(e.X / 2),
                y = Math.Sin(e.Y / 2),
                z = Math.Sin(e.Z / 2);
            return new Q4(
                x * b * c + a * y * z,
                a * y * c - x * b * z,
                a * b * z + x * y * c,
                a * b * c - x * y * z
            );
        }

        public V3 Rotate(V3 v)
        {
            var u = new V3(X, Y, Z);
            var uv = Cross(u, v);
            return v + uv * (2 * W) + Cross(u, uv) * 2;
        }

        static V3 Cross(V3 a, V3 b) =>
            new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        public static Q4 Slerp(Q4 a, Q4 b, double t)
        {
            double dot = a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W;
            if (dot < 0)
            {
                b = new Q4(-b.X, -b.Y, -b.Z, -b.W);
                dot = -dot;
            }
            if (dot > .9995)
                return new Q4(
                    a.X + (b.X - a.X) * t,
                    a.Y + (b.Y - a.Y) * t,
                    a.Z + (b.Z - a.Z) * t,
                    a.W + (b.W - a.W) * t
                ).Normalized;
            double angle = Math.Acos(Math.Min(1, dot)),
                sin = Math.Sin(angle),
                u = Math.Sin((1 - t) * angle) / sin,
                v = Math.Sin(t * angle) / sin;
            return new Q4(
                a.X * u + b.X * v,
                a.Y * u + b.Y * v,
                a.Z * u + b.Z * v,
                a.W * u + b.W * v
            );
        }

        public double[] Array() => new[] { X, Y, Z, W };
    }
}
