// Source-generated narrow facts catalog. shared.js SHA256 5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa
// CRAFT labels are deliberately NOT consumed. See source-oracle.cjs and REPORT.md.
using System;
namespace Qub3.Native.ProposedTargetAdapter
{
    public sealed class SourceWeaponDefinition
    {
        public readonly bool Beam;
        public readonly double Speed, Life, BeamRange;
        internal SourceWeaponDefinition(bool beam,double speed,double life,double range)
        {Beam=beam;Speed=speed;Life=life;BeamRange=range;}
        public double BaseRange => Beam ? BeamRange : Speed*Life;
    }
    public static class SourceCombatCatalog
    {
        public const string SharedSha256="5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa";
        public const double BeamSpeed=1000000.0, SiegeProjectile=1.35;
        public static bool IsHull(string id)
        { switch(id) { case "interceptor": case "recon": case "fighter": case "engineer": case "lancer": case "frigate": case "harpoon": case "mirage": case "aegis": case "prism": case "sapper": case "breaker": case "breacher": case "anchor": case "oracle": case "furnace": return true; default:return false; } }
        public static bool TryWeapon(string id,out SourceWeaponDefinition definition)
        { definition=null;switch(id)
            {
                case "laser": definition=new SourceWeaponDefinition(true,700.0,1.22,850.0);return true;
                case "kinetic": definition=new SourceWeaponDefinition(false,560.0,0.68,0.0);return true;
                case "rocket": definition=new SourceWeaponDefinition(false,280.0,2.15,0.0);return true;
                case "mag": definition=new SourceWeaponDefinition(false,1400.0,0.75,0.0);return true;
                case "flak": definition=new SourceWeaponDefinition(false,620.0,0.58,0.0);return true;
                case "plasma":
                case "mortar": definition=new SourceWeaponDefinition(false,340.0,1.85,0.0);return true;
                case "arc": definition=new SourceWeaponDefinition(false,920.0,0.85,0.0);return true;
                case "gatling": definition=new SourceWeaponDefinition(false,660.0,0.64,0.0);return true;
                case "medbeam": definition=new SourceWeaponDefinition(true,750.0,1.0,750.0);return true;
                default:return false;
            }
        }
        // Pure evaluation ONLY when caller ALREADY KNOWS every input; NOT an ingress shim.
        public static bool TryEvaluateKnown(string hull,string primary,string secondary,double siege,double lockX,
            out KnownTargetCombatFacts facts,out string reason)
        {
            facts=null;
            if(!IsHull(hull)){reason="hull-unknown";return false;}
            if(!TryWeapon(primary,out var p)||!TryWeapon(secondary,out var s))
            {reason="weapon-unknown";return false;}
            if(double.IsNaN(siege)||double.IsInfinity(siege)||siege<0)
            {reason="siege-invalid";return false;}
            if(double.IsNaN(lockX)||double.IsInfinity(lockX)||lockX<=0)
            {reason="lock-x-invalid";return false;}
            double mult=siege>0?SiegeProjectile:1;
            facts=new KnownTargetCombatFacts(hull,p.BaseRange*mult,s.BaseRange*mult,
                p.Beam?BeamSpeed:p.Speed*mult,s.Beam?BeamSpeed:s.Speed*mult,lockX);
            reason=null;return true;
        }
    }
}
