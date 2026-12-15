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
            new Box(logicalWidth - 250, 124, 230,
                40 + (shieldRow ? 20 : 0) + (throughRow ? 20 : 0));

        // CSS grid rows grow with actual installed-font measurements. Keep the
        // original 20px minimum, and share this rectangle with native navigation.
        public static Box LogicalTargetCard(double logicalWidth, int title, int shield, int through) =>
            new Box(logicalWidth - 250, 124, 230,
                20 + Math.Max(19, title) + Math.Max(0, shield) + Math.Max(0, through));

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

        // Supplemental banner only: browser #landinghint is empty during ordinary
        // Hub flight. Keep the native engines-off safety warning, not the persistent
        // gear strip that crossed the chase ship. Docked guidance remains. Units here are HUD logical pixels.
        public static Box EngineWarning(double width, double height, bool cockpit, bool overlay,
            bool warningOrDocked, bool compact)
        {
            if (cockpit || overlay || !warningOrDocked || !Finite(width) || !Finite(height)
                || width < 600 || height < 200) return default;
            double y = compact ? 70 : height - 200;
            return new Box((width - 600) / 2, y, 600, 30);
        }

        // Browser edgeArrow and mark labels retain their projected point/arrow.
        // Only the gate label backing/text is lifted when it would be *under*
        // native status/skill panels. y is the source baseline after labelSlot.
        // This is not a world marker or a navigation/authority adjustment.
        public static double SafeGateBaseline(double x, double y, double labelWidth,
            double width, double height, bool cockpit, bool hub)
        {
            if (!Finite(x) || !Finite(y) || !Finite(labelWidth) || !Finite(width)
                || !Finite(height) || labelWidth <= 0 || width <= 0 || height <= 0)
                return y;
            if (cockpit) return y; // CSS hides status/abilities in cockpit.
            Box status = new Box(20, height - 166, 330, 146);
            Box skills = new Box(width - 366, height - 20 - 72 - (hub ? 0 : 68), 346, 72);
            Box weapons = hub ? default : new Box(width - 366, height - 80, 346, 60);
            double baseline = y;
            for (int pass = 0; pass < 3; pass++)
            {
                Box label = new Box(x - labelWidth / 2 - 5, baseline - 17, labelWidth + 10, 22);
                double top = double.PositiveInfinity;
                if (Overlap(label, status)) top = Math.Min(top, status.Y);
                if (Overlap(label, skills)) top = Math.Min(top, skills.Y);
                if (Overlap(label, weapons)) top = Math.Min(top, weapons.Y);
                if (double.IsPositiveInfinity(top)) break;
                // The background ends at baseline+5; leave eight logical pixels clear,
                // then re-check in case clearing weapons stepped onto skills.
                double lifted = Math.Max(18, top - 8 - 5);
                if (lifted >= baseline) break;
                baseline = lifted;
            }
            return baseline;
        }

        // The browser labelSlot runs before our native-only panel lift. A lifted
        // gate can land ON an earlier capital/gate label which the source slot
        // had already cleared. Search upward in original 18px slot increments;
        // do not change the projected marker/arrow or an already-safe baseline.
        public static double SafeGateSlot(double x, double y, double labelWidth,
            double width, double height, bool cockpit, bool hub, Box[] prior, int count)
        {
            double baseline = SafeGateBaseline(x, y, labelWidth, width, height, cockpit, hub);
            if (baseline == y || prior == null || count <= 0) return baseline;
            count = Math.Min(count, prior.Length);
            for (int slot = 0; slot <= count && baseline >= 18; slot++)
            {
                bool collision = false;
                for (int i = 0; i < count; i++)
                    if (Math.Abs(prior[i].X - x) < (prior[i].Width + labelWidth) / 2 + 6
                        && Math.Abs(prior[i].Y - baseline) < 17)
                    { collision = true; break; }
                if (!collision) return baseline;
                if (baseline - 18 < 18) break; // keep a readable original-screen inset
                baseline -= 18;
            }
            // Crowded top rail: leave a native-readable label in its safe panel
            // slot rather than hide the in-world cue or shove it beyond the edge.
            return baseline;
        }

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
