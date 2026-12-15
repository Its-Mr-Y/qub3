using System;
using UnityEngine;

namespace Qub3.UnityClient
{
    // _partB.js buildAchievementPlume/updateAchievementPlume: source's two-sided,
    // 32-segment vertex-colored strips. Only the Z axis is mirrored for Unity.
    // This formula class has no meshes or shared state; the plume owns pooled buffers.
    public static class ShipAchievementRibbon
    {
        public const int Segments = 32;
        public const int Vertices = (Segments + 1) * 2;

        public static int Lanes(bool stitch) => stitch ? 2 : 3;

        public static void Fill(bool stitch, int lane, double time, double power, Vector3[] positions)
        {
            if (positions == null || positions.Length != Vertices || lane < 0 || lane >= Lanes(stitch))
                throw new ArgumentException("Invalid source ribbon buffer or lane");
            double length = 5.4 * power, width = .73 * Math.Sqrt(power);
            for (int i = 0; i <= Segments; i++)
            {
                double u = i / (double)Segments, phase = u * 13 - time * 3;
                double x = stitch
                    ? (lane == 0 ? -1 : 1) * Math.Sin(phase) * width * (.25 + u)
                    : Math.Sin(u * 10 - time * 2 + lane * .55) * width * (.25 + u);
                double y = stitch
                    ? (lane == 0 ? -1 : 1) * Math.Cos(phase) * width * .11
                    : (lane - 1) * width * (.12 + u * .4);
                double w = width * (stitch ? .1 : .27) * (1 - .7 * u);
                // Source +Z exhaust is Unity -Z; the source winding is two-sided.
                positions[2 * i] = new Vector3((float)x, (float)(y - w), (float)(-length * u));
                positions[2 * i + 1] = new Vector3((float)(x + .5 * w), (float)(y + w), (float)(-length * u));
            }
        }

        public static void FillColors(bool stitch, int lane, Color core, Color edge, Color[] colors)
        {
            if (colors == null || colors.Length != Vertices || lane < 0 || lane >= Lanes(stitch))
                throw new ArgumentException("Invalid source ribbon color buffer or lane");
            int lanes = Lanes(stitch);
            for (int i = 0; i <= Segments; i++)
            {
                float u = i / (float)Segments;
                // Source multiplyScalar(1-u) with material opacity .87/.56; the
                // additive shader uses Blend One One, so premultiply RGB here.
                Color shade = Color.Lerp(core, edge, stitch ? Math.Min(1, u * 8) : (lane + u) / lanes)
                    * ((1 - u) * (stitch ? .87f : .56f));
                colors[2 * i] = shade;
                colors[2 * i + 1] = shade;
            }
        }
    }
}
