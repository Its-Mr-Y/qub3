using System;

namespace Qub3.Native
{
    // Browser reticle heat rings (_partB.js arc()), OVERHEATED label and "Weapons overheated" warning.
    public static class WeaponHeatPresentation
    {
        public const double PrimaryStartRad = Math.PI * 0.6;
        public const double SecondaryStartRad = Math.PI * 1.6;
        public const double SweepRad = Math.PI * 0.8;
        public const string OverheatedLabel = "OVERHEATED";
        public const string BothHotWarning = "Weapons overheated";

        public static double Clamp(double h) => h < 0 ? 0 : h > 1 ? 1 : h;

        // 0 = cyan, 1 = orange, 2 = red
        public static int Band(double heat, bool hot)
        {
            heat = Clamp(heat);
            return hot || heat > 0.85 ? 2 : heat > 0.6 ? 1 : 0;
        }

        public static double Alpha(bool hot, double t) => hot ? 0.3 + 0.7 * (0.5 + 0.5 * Math.Sin(t * 18)) : 1;

        public static bool ShowLabel(bool hot1, bool hot2) => hot1 || hot2;
        public static string Warning(bool hot1, bool hot2) => hot1 && hot2 ? BothHotWarning : "";
    }
}
