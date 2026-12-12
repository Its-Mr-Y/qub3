using System;

namespace Qub3.UnityClient
{
    // Raw-screen placement for the NATIVE-ONLY gate panel. The source target card
    // retains its logical HUD/CSS position and is converted to raw pixels here.
    public static class HudCollisionLayout
    {
        public readonly struct Box
        {
            public readonly double X, Y, Width, Height;
            public double Right => X + Width;
            public double Bottom => Y + Height;
            public bool Valid => Width > 0 && Height > 0;

            public Box(double x, double y, double width, double height)
            {
                X = x; Y = y; Width = width; Height = height;
            }
        }

        // #targetcard: right20, top124, content230, padding12 on both sides,
        // left border2, padding10 above/below; source rows are 20 logical pixels.
        public static Box LogicalTargetCard(double logicalWidth, bool shieldRow, bool throughRow) =>
            new Box(logicalWidth - 276, 124, 256,
                40 + (shieldRow ? 20 : 0) + (throughRow ? 20 : 0));

        public static Box TargetCard(double width, double height, bool shieldRow, bool throughRow)
        {
            if (!Finite(width) || !Finite(height) || width <= 760 || height <= 0)
                return default; // source @media(max-width:760px) hides the card
            double scale = Math.Min(width / 1280, height / 720);
            var logical = LogicalTargetCard(width / scale, shieldRow, throughRow);
            return new Box(logical.X * scale, logical.Y * scale,
                logical.Width * scale, logical.Height * scale);
        }

        public readonly struct NavigationPlacement
        {
            public readonly Box Bounds;
            public readonly bool ShowArrival;
            public bool CanDraw => Bounds.Valid;
            internal NavigationPlacement(Box bounds, bool showArrival)
            {
                Bounds = bounds; ShowArrival = showArrival;
            }
        }

        static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);
        public static bool Overlap(Box a, Box b) => a.Valid && b.Valid
            && a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

        // x/y/w/maxHeight match the former NativeApp.Draw call exactly when safe.
        // No text scaling, no guessed world positions and no game-side gate changes.
        public static NavigationPlacement Navigation(double width, double height,
            Box targetCard, int gates, bool arrival)
        {
            if (!Finite(width) || !Finite(height) || width < 380 || height <= 0
                || gates < 0 || gates > SectorNavigation.MaxGates)
                return default;
            double x = width - 390, y = 130;
            const double panelWidth = 360, clearance = 8, maxHeight = 210;
            double scale = Math.Min(width / 1280, height / 720);
            // Keep the reticle, cursor and ship center clear. On a short viewport
            // with no safe full-width rail, yield the optional panel entirely;
            // the original world gate geometry and flight HUD continue to draw.
            Box center = new Box(width * .5 - Math.Max(60, 110 * scale),
                height * .5 - Math.Max(60, 110 * scale),
                2 * Math.Max(60, 110 * scale), 2 * Math.Max(60, 110 * scale));
            if (x < center.Right + clearance)
                return default;
            var originalRows = HudLayoutIntent.Navigation(gates, arrival, maxHeight);
            double budget = Math.Min(maxHeight, height - y - 12);
            if (budget < 48) return default; // existing Draw entrance
            var rows = HudLayoutIntent.Navigation(gates, arrival, budget);
            var rect = new Box(x, y, panelWidth, rows.Height);
            if (Overlap(rect, targetCard))
            {
                y = targetCard.Bottom + clearance;
                budget = Math.Min(maxHeight, height - y - 12);
                if (budget < 48) return default;
                rows = HudLayoutIntent.Navigation(gates, arrival, budget);
                rect = new Box(x, y, panelWidth, rows.Height);
            }
            // Do not silently turn the gate readout into only a heading or
            // arrival message when the geometry cannot fit its admitted gate rows.
            // The pure row helper itself is unchanged for placements that fit.
            if (!rows.CanDraw || rows.GateRows < originalRows.GateRows
                || rows.ShowArrival != originalRows.ShowArrival || Overlap(rect, center)
                || Overlap(rect, targetCard) || rect.Right > width - 20)
                return default;
            return new NavigationPlacement(rect, arrival);
        }
    }
}
