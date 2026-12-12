// Opt-in original browser-local facts policy. NOT server aura/accepted authoritative LockX.
using Qub3.Native;
namespace Qub3.Native.ProposedTargetAdapter
{
    public static class ProposedBrowserTargetFacts
    {
        // Original build's client fragments never assign/receive lockX. shared.lockStep's
        // (s.lockX || 1) is therefore exactly 1 locally. Server aura 1.15 is NOT imitated.
        // Initial newShip.sgT is undefined (>0 is false); skillReset sets it to0.
        // setSkillState retains the current value for legacy <11 rows;
        // current predicted Siege (including activation/tick) is the local browser input.
        // Re-audit this policy if original client skill/lock ingress changes.
        public static bool TryResolve(Game game,out KnownTargetCombatFacts facts,out string reason)
        {
            facts=null;
            if(!ProposedTargetCombatFacts.TryResolveDefinitions(game,out var definitions,out reason))return false;
            if(!game.Session.Connected || game.Generation!=game.Session.Generation || !game.World.Ready
                || !game.LocalAlive)
            { reason="browser-own-frame-not-admitted";return false; }
            var skill=game.Predictor.State.Skill;
            if(skill==null || skill.Hull!=definitions.Hull)
            { reason="browser-own-skill-hull-unknown-or-mismatched";return false; }
            return SourceCombatCatalog.TryEvaluateKnown(definitions.Hull,definitions.PrimaryId,
                definitions.SecondaryId,skill.Siege,1,out facts,out reason);
        }
    }
}
