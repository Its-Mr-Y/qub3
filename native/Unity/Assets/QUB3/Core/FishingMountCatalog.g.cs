// PROPOSED NOT INSTALLED. Generated only from pinned shared.js HULLS/GEAR_DEPTH/GEAR_SKIN_DEPTH.
using System.Collections.Generic;
namespace Qub3.Native.ProposedFishing
{
    public static class FishingMountCatalog
    {
        static readonly Dictionary<string,double> Radius = new Dictionary<string,double> {
            { "interceptor", 3.1d },
            { "recon", 3.3d },
            { "fighter", 3.8d },
            { "engineer", 4.2d },
            { "lancer", 4.6d },
            { "frigate", 5.2d },
            { "harpoon", 4d },
            { "mirage", 3.3d },
            { "aegis", 4.9d },
            { "prism", 3.7d },
            { "sapper", 4.2d },
            { "breaker", 3.9d },
            { "breacher", 4.7d },
            { "anchor", 3.4d },
            { "oracle", 3.8d },
            { "furnace", 4.4d },
        };
        static readonly Dictionary<string,double> Size = new Dictionary<string,double> {
            { "interceptor", 0.85d },
            { "recon", 0.88d },
            { "fighter", 1d },
            { "engineer", 1.15d },
            { "lancer", 1.2d },
            { "frigate", 1.25d },
            { "harpoon", 1d },
            { "mirage", 0.88d },
            { "aegis", 1.25d },
            { "prism", 1d },
            { "sapper", 1d },
            { "breaker", 1d },
            { "breacher", 1.2d },
            { "anchor", 0.9d },
            { "oracle", 1d },
            { "furnace", 1.15d },
        };
        static readonly Dictionary<string,double> Depth = new Dictionary<string,double> {
            { "interceptor", 0.84d },
            { "fighter", 1.05d },
            { "frigate", 1.05d },
            { "recon", 0.42d },
            { "mirage", 0.21d },
            { "engineer", 1.05d },
            { "lancer", 0.63d },
            { "harpoon", 0.63d },
            { "aegis", 1.47d },
            { "prism", 0.84d },
            { "sapper", 1.26d },
            { "breaker", 2.1d },
            { "breacher", 1.05d },
            { "anchor", 1.05d },
            { "oracle", 0.63d },
            { "furnace", 1.05d },
        };
        static readonly Dictionary<string,double> SkinDepth = new Dictionary<string,double> {
            { "frog", 0.345749185338823d },
            { "bee", 0.3625019293031114d },
            { "strawberry", 0.44538107239509667d },
            { "carrot", 0.23934743828716037d },
            { "eggplant", 0.28473762619870374d },
            { "pea-pod", 0.2729946284683507d },
        };
        // S.setLoadout: s.r = HULLS[s.lo.hull].r * HULLS[s.lo.hull].size.
        // Unknown remote hull cannot be substituted with fishAnchor's browser-only fallback.
        public static bool TrySourceRadius(string hull, out double radius)
        {
            radius = 0;
            if (hull == null || !Radius.TryGetValue(hull, out double r)
                || !Size.TryGetValue(hull, out double size)) return false;
            radius = r * size;
            return true;
        }
        public static V3 Anchor(string hull, string skin, string winch, V3 pos, Q4 q)
        {
            double r, size, depth;
            if (hull == null || !Radius.TryGetValue(hull, out r)) r = Radius["fighter"];
            if (hull == null || !Size.TryGetValue(hull, out size)) size = Size["fighter"];
            if (skin != null && SkinDepth.TryGetValue(skin, out depth)) depth *= r;
            else if (hull == null || !Depth.TryGetValue(hull, out depth)) depth = 1.05;
            int side = winch == "port" ? -1 : winch == "starboard" ? 1 : 0;
            return q.Rotate(new V3(side * r * size * .58, -depth * size - .24, .3)) + pos;
        }
    }
}
