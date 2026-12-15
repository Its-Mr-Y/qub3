namespace Qub3.Native
{
    // Source updateHud warn line: "Edge of the sector" within 60 units of the sector bound
    // (G.bound = SECTORS[sector].size). Presentation only.
    public static class SectorEdgeWarning
    {
        public const string Text = "Edge of the sector";
        public const double Margin = 60;
        public static bool Active(bool inSector, bool alive, double distanceFromOrigin, double bound)
            => inSector && alive && bound > 0 && distanceFromOrigin > bound - Margin;
    }
}
