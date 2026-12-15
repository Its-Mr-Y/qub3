using System;
using Qub3.Native;

namespace Qub3.UnityClient
{
    // Pure browser drawHUD geometry. x/y/depth and camera x/y are projected by the
    // host's actual flight camera; input doubles are logical CSS pixels, not world floats.
    // Neither a local lock-set nor carrying-V exists on the admitted native wire.
    public static class ProjectedHudCues
    {
        static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);

        public static bool TryActor(Game game, int id, double frameSeconds,
            out RemoteShip ship, out RemoteSample pose, out bool enemy)
        {
            ship = null; pose = null; enemy = false;
            if (game == null || !game.Playing || !game.LocalAlive || !game.Session.Connected
                || id == game.You || !game.Ships.TryGetValue(game.You, out var viewer)
                || !game.Ships.TryGetValue(id, out ship) || ship == null) return false;
            enemy = ship.Team != viewer.Team;
            // Browser drawHUD hides engine-off enemies; check before allocating a pose.
            // Ally engine-off stays visible. Never return a concealed actor reference.
            if ((enemy && (!ship.SnapshotFlags.HasValue || (ship.SnapshotFlags.Value & 4096) != 0))
                || !game.TryRemotePose(id, frameSeconds, out pose))
            {
                ship = null; pose = null;
                return false;
            }
            return true;
        }

        public static bool TryMark(double x, double y, double depth, double w, double h)
            => Finite(x) && Finite(y) && Finite(depth) && Finite(w) && Finite(h)
               && w > 56 && h > 68 && depth > 1 && x > 28 && x < w - 28
               && y > 40 && y < h - 28;

        // Canvas edgeArrow: camera-relative x and y, *not* projected screen x/y.
        public static bool TryEdge(double cameraX, double cameraY, double w, double h,
            out double x, out double y, out double angle)
        {
            x = y = angle = 0;
            if (!Finite(cameraX) || !Finite(cameraY) || !Finite(w) || !Finite(h)
                || w <= 0 || h <= 0) return false;
            double dx = cameraX, dy = -cameraY;
            angle = Math.Abs(dx) + Math.Abs(dy) < .001 ? Math.PI : Math.Atan2(dy, dx);
            double ux = Math.Cos(angle), uy = Math.Sin(angle);
            double rx = Math.Max(1, w / 2 - 28), ry = Math.Max(1, h / 2 - 28);
            double r = Math.Min(rx / Math.Max(.0001, Math.Abs(ux)),
                ry / Math.Max(.0001, Math.Abs(uy)));
            x = w / 2 + ux * r; y = h / 2 + uy * r;
            return Finite(x) && Finite(y);
        }

        public static double Clamp(double n, double low, double high) => Math.Max(low, Math.Min(high, n));
        public static double ArrowLabelX(double x, double angle, double width, double viewportWidth) =>
            Clamp(x - Math.Cos(angle) * 22, width / 2 + 12, viewportWidth - width / 2 - 12);
        public static double ArrowLabelY(double y, double angle, double height) =>
            Clamp(y - Math.Sin(angle) * 24, 18, height - 12);
        public static bool LabelsOverlap(double x, double y, double width,
            double previousX, double previousY, double previousWidth) =>
            Math.Abs(previousX - x) < (previousWidth + width) / 2 + 6
            && Math.Abs(previousY - y) < 17;
    }
}
