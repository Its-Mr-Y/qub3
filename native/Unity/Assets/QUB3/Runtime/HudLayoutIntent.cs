using System;

namespace Qub3.UnityClient
{
    /// <summary>
    /// Native presentation policy, NOT original CSS layout or font measurement.
    /// Navigation heights use the caller's raw-screen units; NoticeTop uses only
    /// NativeHUD's GUI.matrix logical units. Never combine the two coordinate spaces.
    /// </summary>
    public static class HudLayoutIntent
    {
        public const double CargoTop = 14,
            CargoHeight = 52,
            NoticeGap = 8;
        public const double NoticeHeight = 27;

        public static double NoticeTop(bool cargoVisible) =>
            cargoVisible ? CargoTop + CargoHeight + NoticeGap : 45;

        // Existing Draw row allocations: final gate requires y+42 <= height-5;
        // y starts at30 and advances44, hence base33 (not35). The original
        // native budget and clipping remain authoritative; no new controls or scroll UI.
        public const double NavigationBaseHeight = 33,
            ArrivalHeight = 24,
            GateHeight = 44;

        public readonly struct NavigationPlan
        {
            public readonly double Height;
            public readonly int GateRows;
            public readonly bool ShowArrival;
            public bool CanDraw => Height > 0;

            internal NavigationPlan(double height, int rows, bool arrival)
            {
                Height = height;
                GateRows = rows;
                ShowArrival = arrival;
            }
        }

        public static NavigationPlan Navigation(
            int gateCount,
            bool arrivalVisible,
            double maxHeight
        )
        {
            if (
                gateCount < 0
                || gateCount > SectorNavigation.MaxGates
                || double.IsNaN(maxHeight)
                || double.IsInfinity(maxHeight)
                || maxHeight < NavigationBaseHeight
            )
                return default;
            bool arrival = arrivalVisible && maxHeight >= NavigationBaseHeight + ArrivalHeight;
            double fixedHeight = NavigationBaseHeight + (arrival ? ArrivalHeight : 0);
            // Limit before conversion: even a huge finite caller budget cannot overflow int.
            int rows = (int)Math.Min(gateCount, Math.Floor((maxHeight - fixedHeight) / GateHeight));
            return new NavigationPlan(fixedHeight + rows * GateHeight, rows, arrival);
        }
    }
}
