using System;

namespace Qub3.Native
{
    // Port of shared.js fishRopeLength/fishRopePoint as used by peachFieldTick (tagged Peachskip trail).
    public static class PeachTrailPath
    {
        public static double Length(V3[] path)
        {
            double total = 0;
            for (int i = 1; i < path.Length; i++) total += (path[i] - path[i - 1]).Length;
            return total;
        }

        // Point at arc distance d along the polyline (clamped to the ends).
        public static V3 PointAt(V3[] path, double d)
        {
            if (d <= 0) return path[0];
            for (int i = 1; i < path.Length; i++)
            {
                double seg = (path[i] - path[i - 1]).Length;
                if (d <= seg) return seg <= 1e-9 ? path[i] : path[i - 1] + (path[i] - path[i - 1]) * (d / seg);
                d -= seg;
            }
            return path[path.Length - 1];
        }
    }
}
