using System;

namespace Qub3.Native
{
    // Source: public/_partB.js bracket/drawHUD/targetHUD and shared.js through.
    // Read-only browser-local presentation: never a server target/lock/hit assertion.
    public static class TargetHudGeometry
    {
        public static bool TryRadius(string hull, out double radius)
        {
            // shared.setLoadout: s.r = HULLS[lo.hull].r * HULLS[lo.hull].size.
            switch (hull)
            {
                case "interceptor": radius = 3.1 * .85; return true;
                case "recon": radius = 3.3 * .88; return true;
                case "fighter": radius = 3.8; return true;
                case "engineer": radius = 4.2 * 1.15; return true;
                case "lancer": radius = 4.6 * 1.2; return true;
                case "frigate": radius = 5.2 * 1.25; return true;
                case "harpoon": radius = 4; return true;
                case "mirage": radius = 3.3 * .88; return true;
                case "aegis": radius = 4.9 * 1.25; return true;
                case "prism": radius = 3.7; return true;
                case "sapper": radius = 4.2; return true;
                case "breaker": radius = 3.9; return true;
                case "breacher": radius = 4.7 * 1.2; return true;
                case "anchor": radius = 3.4 * .9; return true;
                case "oracle": radius = 3.8; return true;
                case "furnace": radius = 4.4 * 1.15; return true;
                default: radius = 0; return false;
            }
        }

        public static bool TryBracket(string hull, double distance, double cameraDepth,
            double x, double y, double width, double height, out double halfSize)
        {
            halfSize = 0;
            if (!TryRadius(hull, out double radius) || !Finite(distance) || distance <= 0
                || !Finite(cameraDepth) || !Finite(x) || !Finite(y)
                || !Finite(width) || !Finite(height) || width <= 32 || height <= 32)
                return false;
            // Original behind: camera-space z > -1; on: strict sixteen-pixel inset.
            if (cameraDepth < 1 || x <= 16 || x >= width - 16 || y <= 16 || y >= height - 16)
                return false;
            halfSize = Clamp(radius * 700 / distance, 9, 44);
            return true;
        }

        public static double CornerLength(double halfSize) => halfSize * .38;
        public static double DiamondRadius(double halfSize, double progress) =>
            (halfSize * 2.4 + 16) + ((halfSize * 1.15 + 6) - (halfSize * 2.4 + 16)) * Clamp(progress, 0, 1);
        public static int DistanceLabel(double distance) => (int)Math.Floor(distance + .5); // JS Math.round, positive only.
        public static double Clamp(double value, double low, double high) => Math.Max(low, Math.Min(high, value));
        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        public static bool TryBars(int? shield, int? hp, double maxShield, double maxHp,
            bool admittedMaxima, out double shieldFill, out double hullFill)
        {
            shieldFill = hullFill = 0;
            if (!admittedMaxima || !shield.HasValue || !hp.HasValue || !Finite(maxShield)
                || !Finite(maxHp) || maxShield < 0 || maxHp <= 0) return false;
            // Source clamps s.sh/s.st.sh. A genuinely accepted zero shield maximum gives zero fill,
            // not NaN; unknown maxima do NOT pretend to be zero.
            shieldFill = maxShield == 0 ? 0 : Clamp(shield.Value / maxShield, 0, 1);
            hullFill = Clamp(hp.Value / maxHp, 0, 1);
            return true;
        }

        public static bool TryShield(string id, out string name)
        {
            switch (id)
            {
                case "refractor": name = "Refractor Shield"; return true;
                case "deflector": name = "Deflector Shield"; return true;
                case "blast": name = "Blast Shield"; return true;
                case "adaptive": name = "Adaptive Shield"; return true;
                default: name = null; return false;
            }
        }

        public static bool TryThroughPercent(string weapon, string shield, out int percent)
        {
            percent = 0;
            if (!TryShield(shield, out _)) return false;
            double l = 0, k = 0, x = 0;
            switch (weapon)
            {
                case "laser":
                case "medbeam": l = 1; break;
                case "kinetic":
                case "flak":
                case "gatling": k = 1; break;
                case "rocket": x = 1; break;
                case "plasma": l = 0.35; x = 0.65; break;
                case "arc": l = 0.85; k = 0.15; break;
                case "mag": l = k = x = 1.0 / 3.0; break;
                default: return false;
            }
            double rl, rk, rx;
            switch (shield)
            {
                case "refractor": rl = .7; rk = rx = .15; break;
                case "deflector": rk = .7; rl = rx = .15; break;
                case "blast": rx = .7; rl = rk = .15; break;
                default: rl = rk = rx = .33; break;
            }
            percent = (int)Math.Floor((l * (1 - rl) + k * (1 - rk) + x * (1 - rx)) * 100 + .5);
            return true;
        }

        public static bool TryClassification(string npc, bool? human, out string label)
        {
            switch (npc)
            {
                case "dreadnought": label = "Capital ship"; return true;
                case "guardian": label = "Hub patrol"; return true;
                case "civilian": label = "Civilian"; return true;
            }
            label = human.HasValue ? (human.Value ? "Pilot" : "AI") : null;
            return label != null;
        }
    }
}
