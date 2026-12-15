using System;

namespace Qub3.Native
{
    // Presentation only. Source drawHUD: cursorR=.3*min(W,H), six-pixel cursor,
    // source .abil orders the skill row above the weapon row with an eight-pixel gap.
    // Native card sizes remain readability approximations, not CSS pixel parity.
    public static class FlightHudGeometry
    {
        public const double SkillHeight = 72,
            WeaponHeight = 60,
            RowGap = 8,
            Bottom = 20;

        public static double SkillTop(double height, bool hub) =>
            height - Bottom - SkillHeight - (hub ? 0 : WeaponHeight + RowGap);

        public static double WeaponTop(double height) => height - Bottom - WeaponHeight;

        public static void Cursor(
            double width,
            double height,
            double normalizedX,
            double normalizedY,
            out double x,
            out double y,
            out double radius
        )
        {
            radius = Math.Min(width, height) * .3;
            x = width * .5 + normalizedX * radius;
            y = height * .5 + normalizedY * radius;
        }
    }
}
