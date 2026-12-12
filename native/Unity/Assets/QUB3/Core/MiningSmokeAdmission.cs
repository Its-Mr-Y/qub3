#if DEVELOPMENT_BUILD || UNITY_EDITOR
using Qub3.Native.Proposed.MiningAdapter;

namespace Qub3.Native
{
    // Development observer's read-only scope. Never supplies permission to Game.Step.
    // Recheck before each observation; no predicted ray or receipt can restore a lost scope.
    public sealed class MiningSmokeAdmission
    {
        readonly Game game;
        readonly World world;
        readonly int generation, mid, spawn, ship, stationRevision;
        readonly long epoch;
        readonly string pilot, sector;
        bool retired;
        MiningSmokeAdmission(Game g)
        {
            game = g; world = g.World; generation = g.Generation; mid = g.MatchMid;
            epoch = g.WorldEpoch; spawn = g.Predictor.Spawn; ship = g.You;
            pilot = g.PilotId; sector = g.Sector; stationRevision = g.Station.Revision;
        }
        public static bool TryTake(Game g, out MiningSmokeAdmission scope)
        {
            scope = null;
            // Hub has no asteroid bodies, yet ORIGINAL 1.7 mine intent can be admitted
            // there for the whale. FishingScopeCurrent is intentionally NOT used.
            if (g == null || !g.MiningSupported || g.Session.RequestedMinor != 7
                || !g.MiningInputAllowed || !MiningFrameCapture.Ready(g)
                || !ProposedMiningWorldBridge.TryCapture(g.World, out _, out _)) return false;
            scope = new MiningSmokeAdmission(g);
            return true;
        }
        public bool IsCurrent
        {
            get
            {
                if (retired) return false;
                bool current = game != null && game.MiningSupported
            && game.Session.RequestedMinor == 7 && game.MiningInputAllowed
            && MiningFrameCapture.Ready(game) && ReferenceEquals(world, game.World)
            && generation == game.Generation && mid == game.MatchMid && epoch == game.WorldEpoch
            && spawn == game.Predictor.Spawn && ship == game.You && pilot == game.PilotId
            && sector == game.Sector && stationRevision == game.Station.Revision
            && ProposedMiningWorldBridge.TryCapture(game.World, out _, out _);
                if (!current) retired = true; // terminal: reattaching old World cannot resurrect a lease
                return current;
            }
        }
    }
}
#endif
