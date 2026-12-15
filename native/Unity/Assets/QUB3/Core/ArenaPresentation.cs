using System;

namespace Qub3.Native
{
    // Source shared.js BEACONS, _partB.js beaconCol/bcLook/hudDOM/radar.
    // Presentation only: accepted triples and own accepted team; no local objective
    // capture, outcome, terrain collision or score simulation.
    public static class ArenaPresentation
    {
        public const string ArenaFog = "#0a0e1c", ArenaSun = "#ffe4c4";
        public const double ArenaSunIntensity = 1.15;
        public const double Radius = 70;
        public const int Count = 3;
        public static readonly string[] Names = { "A", "B", "C" };
        public static readonly V3[] Positions =
        {
            new V3(-600, 40, 60), new V3(0, 0, 0), new V3(600, -40, -60),
        };
        public const string Neutral = "#8899aa", Ally = "#3ee8d2", Enemy = "#ff5a4c", Capture = "#ffd23d";

        // No client-side capture/outcome. A missing start, wrong scope, pending
        // leave, unknown world or active UI overlay cannot paint source HUD.
        public static bool CanShow(CompetitiveMatchState state, int generation, long epoch, int mid,
            string sector, bool connected, bool playing, bool worldReady, bool overlay) =>
            state != null && state.InMatch && !state.Leaving && connected && playing
            && worldReady && !overlay && state.Mode == sector && CompetitiveMatchState.Arena(sector)
            && state.Current(generation, epoch, mid);
        public static string Look(CompetitiveMatchState.Beacon b, int team) =>
            b.State == 1 ? Capture : Owner(b.Owner, team);
        public static string Owner(int owner, int team) =>
            owner < 0 ? Neutral : owner == team ? Ally : Enemy;
        // Source progress bar's signed side: team 0 grows right, team 1 left.
        public static string ProgressColor(CompetitiveMatchState.Beacon b, int team) =>
            (b.Progress > 0) == (team == 0) ? Ally : Enemy;
        static readonly double[,] RockTints =
        {
            { .36, .33, .31 }, { .30, .31, .34 },
            { .42, .36, .30 }, { .26, .27, .30 },
        };
        static uint Hash(int x, int y, int z) => unchecked((uint)((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)));
        public static (double, double, double) RockColor(int tint, int x, int y, int z)
        {
            if (tint < 0 || tint > 3) throw new ArgumentOutOfRangeException(nameof(tint));
            double j = .8 + (Hash(x, y, z) % 9) * .045;
            double dk = Hash(x + 3, y - 5, z) % 23 == 0 ? .72 : 1;
            return (RockTints[tint, 0] * j * dk, RockTints[tint, 1] * j * dk, RockTints[tint, 2] * j * dk);
        }
        public static string Timer(int seconds) =>
            (seconds / 60).ToString() + ":" + (seconds % 60).ToString("00");
        // _partB.js drawHUD: source projects low-value cargo only for P.tgt.
        public static bool CarryVisible(int? acceptedCredits, bool selected) =>
            acceptedCredits.HasValue && acceptedCredits.Value > 0
            && (selected || acceptedCredits.Value >= 150);
        public static string Tier(int rating) => rating >= 1700 ? "Qubite" : rating >= 1500 ? "Diamond"
            : rating >= 1300 ? "Gold" : rating >= 1100 ? "Silver" : "Bronze";
        public static string ModeName(string mode) => mode == "solo" ? "Ranked 1v1"
            : mode == "duel" ? "Hub duel" : mode == "dom" ? "Domination"
            : mode == "tdm" ? "Team Deathmatch" : null;
        // Original radar: world quaternion inverse, 800m range, 78px ellipse
        // with out-of-range vertical compression. Returns CSS coordinates.
        public static void Radar(V3 point, V3 origin, Q4 rotation, double cx, double cy,
            double width, out double x, out double y, out double baseY)
        {
            var qi = new Q4(-rotation.X, -rotation.Y, -rotation.Z, rotation.W);
            var v = qi.Rotate(point - origin) / 800;
            double xx = v.X, zz = v.Z, yy = v.Y;
            double length = Math.Sqrt(xx * xx + zz * zz);
            if (length > 1)
            {
                xx /= length; zz /= length;
                yy = Math.Max(-1, Math.Min(1, yy)) * .4;
            }
            double radius = Math.Min(78, width * .09);
            x = cx + xx * radius;
            baseY = cy + zz * radius * .6;
            y = baseY - yy * radius * .8;
        }
    }
}
