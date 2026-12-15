using System;
using Qub3.Native.AudioPreview;

namespace Qub3.Native
{
    // _partB.js SFX and skillFx. Pure read-only source aliases; no local ability intent.
    public enum SkillSound { Flare, Repair, Dash, Overcharge, Cloak, Siege, Deploy,
        Missile, Bulwark, Ready, LockWarning }
    public readonly struct SkillAudioWorld : IEquatable<SkillAudioWorld>
    {
        public readonly int Generation, MatchMid;
        public readonly long Epoch;
        public SkillAudioWorld(int generation,long epoch,int matchMid)
        { Generation=generation;Epoch=epoch;MatchMid=matchMid; }
        public bool Valid => Generation>0&&Epoch>=0&&MatchMid>=0;
        public bool Equals(SkillAudioWorld w) => Generation==w.Generation&&Epoch==w.Epoch&&MatchMid==w.MatchMid;
        public override bool Equals(object obj) => obj is SkillAudioWorld w&&Equals(w);
        public override int GetHashCode() => (Generation*397)^Epoch.GetHashCode()^MatchMid;
    }
    public readonly struct SkillAudioActor : IEquatable<SkillAudioActor>
    {
        public readonly SkillAudioWorld World;
        public readonly int ActorId, Spawn;
        public SkillAudioActor(SkillAudioWorld world,int actorId,int spawn)
        { World=world;ActorId=actorId;Spawn=spawn; }
        public bool Valid => World.Valid&&ActorId>0&&Spawn>=0;
        public bool Equals(SkillAudioActor a) => World.Equals(a.World)&&ActorId==a.ActorId&&Spawn==a.Spawn;
        public override bool Equals(object obj) => obj is SkillAudioActor a&&Equals(a);
        public override int GetHashCode() => World.GetHashCode()^(ActorId*31)^Spawn;
    }

    public static class SourceSkillAudioCatalog
    {
        // Source voice/noise default sends .25/.3 and WebAudio filter/delay parameters.
        // Random IR/noise and compressor are not PCM-bit-identical native resources.
        public static readonly SoundPart[][] Parts = {
            new[] { new SoundPart(SoundWave.Noise,SoundFilter.Highpass,3200,900,.55,.22,send:.3),
                    new SoundPart(SoundWave.Triangle,SoundFilter.None,900,260,.32,.05) },
            new[] { new SoundPart(SoundWave.Sine,SoundFilter.None,520,880,.35,.06),
                    new SoundPart(SoundWave.Sine,SoundFilter.None,780,1320,.35,.035,delay:.08) },
            new[] { new SoundPart(SoundWave.Noise,SoundFilter.Bandpass,300,1800,.35,.3,q:1.5,send:.3),
                    new SoundPart(SoundWave.Sawtooth,SoundFilter.Lowpass,90,240,.3,.07,cutoff:1200) },
            new[] { new SoundPart(SoundWave.Square,SoundFilter.Lowpass,220,660,.25,.045,cutoff:2500),
                    new SoundPart(SoundWave.Square,SoundFilter.Lowpass,330,990,.2,.03,delay:.06,cutoff:2500) },
            new[] { new SoundPart(SoundWave.Noise,SoundFilter.Bandpass,2400,300,.6,.16,q:3,send:.3),
                    new SoundPart(SoundWave.Sine,SoundFilter.None,700,180,.55,.05) },
            new[] { new SoundPart(SoundWave.Sawtooth,SoundFilter.Lowpass,70,55,.5,.09,cutoff:600),
                    new SoundPart(SoundWave.Noise,SoundFilter.Lowpass,500,120,.25,.2,send:.3),
                    new SoundPart(SoundWave.Square,SoundFilter.Lowpass,140,140,.12,.04,delay:.35,cutoff:900) },
            new[] { new SoundPart(SoundWave.Triangle,SoundFilter.None,260,520,.2,.07),
                    new SoundPart(SoundWave.Triangle,SoundFilter.None,390,780,.2,.05,delay:.12),
                    new SoundPart(SoundWave.Noise,SoundFilter.Highpass,2000,2000,.15,.12,send:.3) },
            new[] { new SoundPart(SoundWave.Square,SoundFilter.Lowpass,1700,1700,.05,.055,cutoff:5000) },
            new[] { new SoundPart(SoundWave.Sine,SoundFilter.None,160,90,.6,.14),
                    new SoundPart(SoundWave.Triangle,SoundFilter.None,320,180,.5,.05) },
            new[] { new SoundPart(SoundWave.Sine,SoundFilter.None,880,1320,.08,.025) },
            new[] { new SoundPart(SoundWave.Square,SoundFilter.Lowpass,1150,1150,.07,.04,cutoff:4000) },
        };
        // Exact skillFx aliases, including no audio for vent. The caller must prove
        // that the ability event was already admitted for this exact actor life.
        public static bool TrySound(string key,out SkillSound sound)
        {
            switch(key) {
                case "flare":sound=SkillSound.Flare;return true;
                case "repair":sound=SkillSound.Repair;return true;
                case "dash":case "ram":sound=SkillSound.Dash;return true;
                case "overcharge":case "shift":sound=SkillSound.Overcharge;return true;
                case "cloak":case "phantom":sound=SkillSound.Cloak;return true;
                case "siege":case "emp":sound=SkillSound.Siege;return true;
                case "deploy":case "mines":sound=SkillSound.Deploy;return true;
                case "tether":sound=SkillSound.Missile;return true;
                case "wall":case "bulwark":sound=SkillSound.Bulwark;return true;
                case "recall":sound=SkillSound.Ready;return true;
                case "scan":sound=SkillSound.LockWarning;return true;
                default:sound=default;return false; // vent has no sound in original.
            }
        }
    }
    public sealed class SourceSkillAudioGate
    {
        readonly double[] last=new double[SourceSkillAudioCatalog.Parts.Length];
        SkillAudioWorld world;
        bool hasWorld;
        public void Retire() { hasWorld=false;for(int i=0;i<last.Length;i++) last[i]=double.NegativeInfinity; }
        public void SetWorld(SkillAudioWorld current)
        {
            if(!current.Valid) { if(hasWorld)Retire();return; }
            if(hasWorld&&world.Equals(current))return;
            Retire();world=current;hasWorld=true;
        }
        public bool TryPlay(string skill,SkillAudioActor issued,SkillAudioActor current,double seconds,out SkillSound sound)
        {
            sound=default;
            if(!hasWorld||!issued.Valid||!issued.Equals(current)||!issued.World.Equals(world)
                ||double.IsNaN(seconds)||double.IsInfinity(seconds)||seconds<0
                ||!SourceSkillAudioCatalog.TrySound(skill,out sound))return false;
            int i=(int)sound;
            if(seconds-last[i]<.035)return false; // source lastS is keyed by sound, NOT by actor.
            last[i]=seconds;return true;
        }
    }
}
