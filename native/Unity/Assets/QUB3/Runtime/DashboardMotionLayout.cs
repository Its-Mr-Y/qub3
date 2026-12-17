using System;
using Qub3.Native;

namespace Qub3.UnityClient
{
    // Camera slopes (x/z, y/z) BEFORE the original deck's XY fit. The outermost
    // screens end at .887 (upper) and .865 (lower). Use only the two side rails;
    // reserve the minimum available width across the entire FOV / boost range.
    public readonly struct DashboardMotionLayout
    {
        public const double Deck = -.391, GripY = -.63;
        public readonly double Outer, Width, MountX, GripX, GripScale;

        public DashboardMotionLayout(double aspect)
        {
            Outer = Math.Min(1.23, Math.Max(1, aspect * 1.78 / 2.55) - .008);
            Width = Outer - .899;
            MountX = .899 + Width * .5;
            GripX = .878 + (Outer - .878) * .4;
            GripScale = Math.Min(.012, (Outer - .878) / 22);
        }

        // The outer rails point inward by 45 degrees, with horizontal/depth
        // foreshortening corrected by 1/sqrt(2). A local point maps to
        // (anchorX + s*(x+z)/2, anchorY + s*y, 1 + s*(z-x)/2).
        // Bound each projected vertex against the frustum planes ONCE at equip,
        // including all possible tilts. No re-scaling or drifting base in motion.
        public struct Envelope
        {
            double radius, height;

            public void Include(V3 p, double springDistance, double hipDistance)
            {
                // A rotating point travels no farther than its arc length. The
                // coefficients include the length of each projected plane normal.
                double travel = (springDistance * DashboardMotion.MaxTilt
                    + hipDistance * DashboardMotion.MaxHips) * Math.PI / 180;
                double x = (p.X + p.Z) * .5, z = (p.Z - p.X) * .5;
                double side = Math.Max(Math.Abs(x - .899 * z), Math.Abs(x - 1.23 * z));
                radius = Math.Max(radius, side + travel * 1.13);
                height = Math.Max(height, p.Y + .13 * z + travel * 1.01);
            }

            public double Scale(double width) => Math.Min(.26, Math.Min((-.13 - Deck) / height, width * .5 / radius));
        }
    }
}
