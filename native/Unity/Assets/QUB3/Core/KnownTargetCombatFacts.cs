// Known numeric source facts only; browser-local policy and strict accepted resolver are separate.
using System;
namespace Qub3.Native.ProposedTargetAdapter
{
    public sealed class KnownTargetCombatFacts
    {
        public readonly string Hull;
        public readonly double Slot0Range, Slot1Range, PrimarySpeed, SecondarySpeed, LockX;
        public KnownTargetCombatFacts(string hull,double slot0Range,double slot1Range,double primarySpeed,double secondarySpeed,double lockX)
        {
            if(string.IsNullOrWhiteSpace(hull))throw new ArgumentException("Known hull required");
            foreach(double x in new[]{slot0Range,slot1Range,primarySpeed,secondarySpeed,lockX})
                if(double.IsNaN(x)||double.IsInfinity(x))throw new ArgumentException("Known finite facts required");
            if(slot0Range<0||slot1Range<0||primarySpeed<=0||secondarySpeed<=0)throw new ArgumentOutOfRangeException("Invalid known ranges/speeds");
            Hull=hull;Slot0Range=slot0Range;Slot1Range=slot1Range;PrimarySpeed=primarySpeed;SecondarySpeed=secondarySpeed;LockX=lockX;
        }
    }
}
