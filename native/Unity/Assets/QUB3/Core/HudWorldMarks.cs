using System;

namespace Qub3.Native
{
    // Browser world-HUD mark rules (public/_client.js hud(): wrecks, peachFieldMarkers).
    public static class HudWorldMarks
    {
        public const double WreckRange = 600, OverhangMinDistance = 120;
        public static bool WreckVisible(double distance) => !double.IsNaN(distance) && distance < WreckRange;
        public static string WreckLabel(int items, double distance) =>
            "Wreck · " + items + " item" + (items == 1 ? "" : "s") + " · " + Math.Round(distance, MidpointRounding.AwayFromZero) + " m";
        public static string OverhangLabel(double distance) =>
            "Haven overhang · " + Math.Round(distance, MidpointRounding.AwayFromZero) + " m";
        /// <summary>Overhang hint: rig fitted, Peachskip level reached, nearest unmined site farther than 120 m, nothing in progress.</summary>
        public static bool OverhangVisible(bool rig, int fishingLevel, int peachLevel, bool siteKnown, bool fishing,
            bool offer, double distanceToSite) =>
            rig && fishingLevel >= peachLevel && siteKnown && !fishing && !offer && distanceToSite > OverhangMinDistance;
    }
}
