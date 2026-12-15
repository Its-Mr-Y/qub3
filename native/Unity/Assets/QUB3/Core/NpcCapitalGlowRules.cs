using System;

namespace Qub3.Native
{
    // Browser buildCapital: engine sprite at local z=170, colour by kind; _partB scale r*(.5+thr*.5+boost*.9)*flicker, r=190.
    public static class NpcCapitalGlowRules
    {
        public const double Radius = 190, SocketZ = 170, FallbackThrottle = .5;
        public static string ColorHex(string npcKind) => npcKind == "dreadnought" ? "#ff493b" : "#70ffe7";
        public static double Scale(double? throttle, bool boosting, double flicker01) =>
            Radius * (.5 + Math.Max(0, throttle ?? FallbackThrottle) * .5 + (boosting ? .9 : 0)) * (.9 + flicker01 * .2);
    }
}
