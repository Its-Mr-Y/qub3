// Strict accepted-numeric resolver; absent server lockX remains unknown, not a default aura.
using System;
using Newtonsoft.Json.Linq;
namespace Qub3.Native.ProposedTargetAdapter
{
    public sealed class KnownOwnWeaponDefinitions
    {
        public readonly string Hull, PrimaryId, SecondaryId;
        public readonly SourceWeaponDefinition Primary, Secondary;
        internal KnownOwnWeaponDefinitions(string hull, string primaryId, string secondaryId,
            SourceWeaponDefinition primary, SourceWeaponDefinition secondary)
        { Hull=hull;PrimaryId=primaryId;SecondaryId=secondaryId;Primary=primary;Secondary=secondary; }
    }
    public sealed class KnownOwnWeaponFacts
    {
        public readonly string Hull;
        public readonly double Slot0Range, Slot1Range, PrimarySpeed, SecondarySpeed;
        internal KnownOwnWeaponFacts(KnownOwnWeaponDefinitions d,double siege)
        {
            Hull=d.Hull;double mult=siege>0?SourceCombatCatalog.SiegeProjectile:1;
            Slot0Range=d.Primary.BaseRange*mult;Slot1Range=d.Secondary.BaseRange*mult;
            PrimarySpeed=d.Primary.Beam?SourceCombatCatalog.BeamSpeed:d.Primary.Speed*mult;
            SecondarySpeed=d.Secondary.Beam?SourceCombatCatalog.BeamSpeed:d.Secondary.Speed*mult;
        }
    }
    public static class ProposedTargetCombatFacts
    {
        // Complete contract fails CLOSED: the captured Game has no accepted numeric LockX.
        public static bool TryResolve(Game game, out KnownTargetCombatFacts facts, out string reason)
        {
            facts=null;
            if (!TryResolveWeapons(game,out var weapons,out reason)) return false;
            reason="lock-x-not-ingested: server aura is not accepted client numeric metadata";
            return false;
        }

        // Current srange/pspd known subset. OwnerKnown is NOT a Siege value: it is a
        // sufficient existing witness that a >=16-field skill row was accepted on this
        // exact prediction clone, and thus index 9 was explicitly present. Legacy 11..15
        // can also carry Siege but lose that provenance; reject rather than guess zero.
        public static bool TryResolveWeapons(Game game,out KnownOwnWeaponFacts facts,out string reason)
        {
            facts=null;
            if (!TryResolveDefinitions(game,out var definitions,out reason)) return false;
            var skill=game.Predictor.State.Skill;
            if (skill==null || !skill.HasAcceptedState)
            {reason="siege-unknown: no accepted own skill state";return false;}
            if (skill.Hull!=definitions.Hull)
            {reason="siege-unknown: skill/loadout hull mismatch";return false;}
            if (!Finite(skill.Siege) || skill.Siege<0)
            {reason="siege-invalid: finite nonnegative timer required";return false;}
            if (!skill.OwnerKnown)
            {reason="siege-presence-unknown: no sufficient accepted >=16-field row witness";return false;}
            facts=new KnownOwnWeaponFacts(definitions,skill.Siege);reason=null;return true;
        }

        // Usable known subset. These are BASE WEAPON DEFINITIONS for the ALREADY EFFECTIVE
        // accepted lo. They are NOT current srange/pspd when Siege presence is unknown.
        // No fit/profile/label/catalog-negotiation lookups and no cleanLo fallback.
        public static bool TryResolveDefinitions(Game game, out KnownOwnWeaponDefinitions facts, out string reason)
        {
            facts=null;
            if (game==null) {reason="game-missing";return false;}
            if (!game.Welcomed || !game.Playing || game.Fatal || game.Generation<0 || game.MatchMid<0)
            {reason="own-match-not-accepted";return false;}
            if (!game.Ships.TryGetValue(game.You,out var own) || own==null || own.Id!=game.You)
            {reason="own-ship-missing";return false;}
            if (own.ScopeGeneration!=game.Generation || own.ScopeWorldEpoch!=game.WorldEpoch
                || own.ScopeMid!=game.MatchMid || own.ScopeSpawn!=game.Predictor.Spawn)
            {reason="own-ship-scope-mismatch";return false;}
            if (own.Team<0) {reason="own-team-invalid";return false;}
            JObject lo=own.Loadout;
            if (!Text(lo,"hull",out var hull) || !SourceCombatCatalog.IsHull(hull) || own.Hull!=hull)
            {reason="own-effective-hull-unknown-or-mismatched";return false;}
            if (!Text(lo,"wep",out var first) || !SourceCombatCatalog.TryWeapon(first,out var primary))
            {reason="own-effective-primary-unknown";return false;}
            if (!Text(lo,"wep2",out var second) || !SourceCombatCatalog.TryWeapon(second,out var secondary))
            {reason="own-effective-secondary-unknown";return false;}
            facts=new KnownOwnWeaponDefinitions(hull,first,second,primary,secondary);
            reason=null;return true;
        }
        static bool Text(JObject lo,string key,out string value)
        { value=lo?[key]?.Type==JTokenType.String ? (string)lo[key] : null;return !string.IsNullOrWhiteSpace(value); }
        static bool Finite(double x)=>!double.IsNaN(x)&&!double.IsInfinity(x);
    }
}
