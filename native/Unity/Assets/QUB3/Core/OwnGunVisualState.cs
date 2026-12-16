using System;

namespace Qub3.Native
{
    // Own visual-state prerequisite, never an input, damage, hit or permission grant.
    // Host calls AFTER admitted Game.Step and post-flight pose, with accepted m.w
    // for each reconciliation; replay advances internal cadence but emits no visual.
    public sealed class OwnGunVisualState
    {
        public const double StepSeconds = 1.0 / 60;
        public sealed class Scope
        {
            public int Generation, MatchId, Spawn;
            public long WorldEpoch;
        }
        public sealed class Telemetry
        {
            public double HeatPrimary,HeatSecondary,FirePrimary,FireSecondary;
            public bool OverheatedPrimary,OverheatedSecondary;
            public int SidePrimary,SideSecondary;
        }
        public sealed class CommandFacts
        {
            public Scope Scope;
            public long Sequence;
            public bool Replay, Live, FirePermission, FishingTool, MiningTool;
            public bool FirePrimary,FireSecondary;
            // Host must prove CURRENT accepted loadout and fit facts. No nominal fallback.
            public bool LoadoutVerified, FitVerified, PostFlightPoseKnown;
            public string Hull,WeaponPrimary,WeaponSecondary;
            public double? AcceptedHeatFactor, OverchargeAfterSkillTick, SiegeAfterSkillTick;
            public V3 Position,Velocity,PrimaryAim,SecondaryAim;
            public Q4 Rotation;
        }
        public enum Decision { Unknown, NotRequested, Fired, ReplayOnly, BeamHold, NotReady }
        public sealed class Visual
        {
            public readonly Decision Result;
            public readonly int Slot, Side;
            public readonly string WeaponKey;
            public readonly V3 Muzzle,Velocity,Aim;
            public readonly Q4 MuzzleRotation; // accepted post-flight ship rotation (source g mount)
            public readonly double Heat,Cooldown,Size,Life;
            public readonly int Color;
            public readonly bool Beam,Rocket,Overheated;
            internal Visual(Decision result,int slot,string weapon,int side,V3 muzzle,V3 velocity,V3 aim,Q4 muzzleRotation,
                double heat,double cooldown,double size,double life,int color,bool beam,bool rocket,bool overheated)
            {Result=result;Slot=slot;WeaponKey=weapon;Side=side;Muzzle=muzzle;Velocity=velocity;Aim=aim;MuzzleRotation=muzzleRotation;
             Heat=heat;Cooldown=cooldown;Size=size;Life=life;Color=color;Beam=beam;Rocket=rocket;Overheated=overheated;}
            // A hold only refreshes an ALREADY active beam with unexpired TTL; this
            // leaf has no renderer beam registry and must not spawn a beam here.
            public bool MayDraw => Result==Decision.Fired;
            public bool MayRefreshHeldBeam => Result==Decision.BeamHold && !Overheated;
        }
        public sealed class Result
        {
            public readonly Visual Primary,Secondary;
            internal Result(Visual primary,Visual secondary){Primary=primary;Secondary=secondary;}
        }
        struct Gun
        {
            public double Heat,FireT;
            public bool Overheated;
            public int Side;
        }
        Gun primary,secondary;
        Scope active;
        bool known;
        long lastAck,lastSeq;
        public bool Known => known;
        public long LastSequence => lastSeq;
        public long LastAcceptedAck => lastAck;
        public Telemetry Current => !known ? null : new Telemetry {
            HeatPrimary=primary.Heat,HeatSecondary=secondary.Heat,
            FirePrimary=primary.FireT,FireSecondary=secondary.FireT,
            OverheatedPrimary=primary.Overheated,OverheatedSecondary=secondary.Overheated,
            SidePrimary=primary.Side,SideSecondary=secondary.Side
        };
        static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n) && Math.Abs(n)<=1e9;
        static bool Finite(V3 p) => Finite(p.X)&&Finite(p.Y)&&Finite(p.Z);
        static bool Valid(Q4 q) => Finite(q.X)&&Finite(q.Y)&&Finite(q.Z)&&Finite(q.W)
            && Math.Abs(q.X*q.X+q.Y*q.Y+q.Z*q.Z+q.W*q.W-1)<.01;
        static bool Same(Scope a,Scope b) => a!=null&&b!=null&&a.Generation==b.Generation
            && a.WorldEpoch==b.WorldEpoch&&a.MatchId==b.MatchId&&a.Spawn==b.Spawn;
        static bool Valid(Scope s) => s!=null&&s.Generation>=0&&s.WorldEpoch>=0&&s.MatchId>=0&&s.Spawn>=0;
        public bool BeginScope(Scope s)
        {
            if (!Valid(s)) {Clear();return false;}
            if (!Same(active,s))
            {
                active=new Scope {Generation=s.Generation,WorldEpoch=s.WorldEpoch,MatchId=s.MatchId,Spawn=s.Spawn};
                primary=secondary=default;known=false;lastAck=lastSeq=0;
            }
            return true;
        }
        public void Clear() {active=null;primary=secondary=default;known=false;lastAck=lastSeq=0;}
        static bool Valid(Telemetry t) => t!=null && Finite(t.HeatPrimary)&&Finite(t.HeatSecondary)
            && Finite(t.FirePrimary)&&Finite(t.FireSecondary)&&t.HeatPrimary>=0&&t.HeatSecondary>=0
            && (t.SidePrimary==1||t.SidePrimary==-1)&&(t.SideSecondary==1||t.SideSecondary==-1);
        // The original WeaponReadout retains optional m.w for display; this prediction
        // model requires a FRESH typed anchor for every accepted reconciliation.
        // Missing or malformed m.w cannot authorize replay or a new visual shot.
        public bool AcceptTelemetry(Scope scope,Telemetry t,long ack,bool pendingWillReplay)
        {
            if (!Same(active,scope) || ack<0 || ack>9007199254740991L || (known&&ack<lastAck)) return false;
            if (t==null)
            {
                known=false; // Missing m.w is not a fresh authoritative rewind anchor.
                return false;
            }
            if (!Valid(t)) {known=false;return false;}
            primary=new Gun{Heat=t.HeatPrimary,FireT=t.FirePrimary,Overheated=t.OverheatedPrimary,Side=t.SidePrimary};
            secondary=new Gun{Heat=t.HeatSecondary,FireT=t.FireSecondary,Overheated=t.OverheatedSecondary,Side=t.SideSecondary};
            known=true;lastAck=lastSeq=ack;return true;
        }
        public static double ShotRandom(long sequence,int slot,int sample)
        {
            if (sequence<0||sequence>9007199254740991L || slot!=0&&slot!=1 || sample<0||sample>16)
                throw new ArgumentOutOfRangeException(nameof(sequence));
            uint state=unchecked((uint)sequence*2654435761u) ^ (slot==1?0x9e3779b9u:0x85ebca6bu);
            double value=0;
            for(int i=0;i<=sample;i++)
            {
                state=unchecked(state+0x6d2b79f5u);
                uint t=unchecked((state ^ (state>>15)) * (1u|state));
                t=unchecked((t+unchecked((t^(t>>7))*(61u|t))) ^ t);
                value=(double)(t^(t>>14))/4294967296.0;
            }
            return value;
        }
        public static V3 Aim(Q4 rotation,V3 candidate)
        {
            V3 nose=rotation.Rotate(new V3(0,0,-1));
            if (!Finite(candidate)) return nose;
            double length=candidate.Length;
            if (length<.5||length>1.5||!Finite(length)) return nose;
            return nose.Dot(candidate)/length<OwnGunSourceCatalog.AimConeCosine?nose:candidate/length;
        }
        void Cool()
        {
            primary.FireT-=StepSeconds;secondary.FireT-=StepSeconds;
            primary.Heat=Math.Max(0,primary.Heat-StepSeconds*OwnGunSourceCatalog.CoolingPerSecond);
            secondary.Heat=Math.Max(0,secondary.Heat-StepSeconds*OwnGunSourceCatalog.CoolingPerSecond);
            if (primary.Overheated&&primary.Heat<.35) primary.Overheated=false;
            if (secondary.Overheated&&secondary.Heat<.35) secondary.Overheated=false;
        }
        static Visual None(Decision d,int slot,Gun gun,string key) => new Visual(d,slot,key,gun.Side,
            new V3(),new V3(),new V3(),default,gun.Heat,gun.FireT,0,0,0,false,false,gun.Overheated);
        static Result UnknownResult => new Result(None(Decision.Unknown,0,default,null),None(Decision.Unknown,1,default,null));
        public Result Advance(CommandFacts c)
        {
            if (c==null || !known || !Same(active,c.Scope) || c.Sequence<=0 || c.Sequence>9007199254740991L
                || c.Sequence!=lastSeq+1 || !c.Live || !c.PostFlightPoseKnown
                || !c.LoadoutVerified || !c.FitVerified || !c.AcceptedHeatFactor.HasValue
                || !c.OverchargeAfterSkillTick.HasValue || !c.SiegeAfterSkillTick.HasValue
                || !Finite(c.AcceptedHeatFactor.Value)||c.AcceptedHeatFactor.Value<=0
                || !Finite(c.OverchargeAfterSkillTick.Value)||c.OverchargeAfterSkillTick.Value<0
                || !Finite(c.SiegeAfterSkillTick.Value)||c.SiegeAfterSkillTick.Value<0
                || !Finite(c.Position)||!Finite(c.Velocity)||!Valid(c.Rotation)
                || !OwnGunSourceCatalog.Hulls.TryGetValue(c.Hull ?? "",out var hull)
                || !OwnGunSourceCatalog.Weapons.TryGetValue(c.WeaponPrimary ?? "",out var first)
                || !OwnGunSourceCatalog.Weapons.TryGetValue(c.WeaponSecondary ?? "",out var second)
                || (c.FishingTool||c.MiningTool) && (c.FirePrimary||c.FireSecondary))
            {known=false;return UnknownResult;}
            // The host already applied original input admission: denied fire bits are
            // false, regardless of raw key/held state. Even a quiet tick cools guns.
            Cool();lastSeq=c.Sequence;
            bool canFire=c.FirePermission && !c.FishingTool && !c.MiningTool;
            var primaryDecision=Fire(c,0,first,hull,canFire&&c.FirePrimary);
            var secondaryDecision=Fire(c,1,second,hull,canFire&&c.FireSecondary);
            return new Result(primaryDecision,secondaryDecision);
        }
        Visual Fire(CommandFacts c,int slot,OwnGunSourceCatalog.Weapon weapon,OwnGunSourceCatalog.Hull hull,bool asked)
        {
            Gun gun=slot==0?primary:secondary;
            if (!asked) return None(Decision.NotRequested,slot,gun,weapon.Key);
            V3 aim=Aim(c.Rotation,slot==0?c.PrimaryAim:c.SecondaryAim);
            if (gun.Overheated || gun.FireT>0)
                return new Visual(!c.Replay&&weapon.Beam&&!gun.Overheated?Decision.BeamHold:Decision.NotReady,slot,weapon.Key,gun.Side,
                    new V3(),new V3(),aim,c.Rotation,gun.Heat,gun.FireT,weapon.Size,weapon.Life,weapon.Color,weapon.Beam,weapon.Rocket,gun.Overheated);
            double rate=c.OverchargeAfterSkillTick.Value>0?weapon.Rate/OwnGunSourceCatalog.OverchargeRate:weapon.Rate;
            gun.FireT=Math.Max(gun.FireT,-StepSeconds)+rate;
            gun.Side=slot==0?-1:1;
            V3 mount=hull.Mount(0)*OwnGunSourceCatalog.Voxel;
            mount=new V3(mount.X*gun.Side,mount.Y,mount.Z)*hull.Size;
            V3 muzzle=c.Position+c.Rotation.Rotate(mount);
            V3 aimPoint=c.Position+aim*250;
            V3 direction=(aimPoint-muzzle).Unit;
            if (direction.Length<0.5) direction=aim;
            if (weapon.Spread!=0)
            {
                // Three randoms in exact source slot/sequence order, then normalize.
                direction=new V3(direction.X+(ShotRandom(c.Sequence,slot,0)*2-1)*weapon.Spread,
                    direction.Y+(ShotRandom(c.Sequence,slot,1)*2-1)*weapon.Spread,
                    direction.Z+(ShotRandom(c.Sequence,slot,2)*2-1)*weapon.Spread).Unit;
            }
            V3 velocity=direction*(weapon.Speed*(c.SiegeAfterSkillTick.Value>0?OwnGunSourceCatalog.SiegeProjectile:1))+c.Velocity;
            double heat=c.OverchargeAfterSkillTick.Value>0?0:weapon.Heat*c.AcceptedHeatFactor.Value
                *(c.SiegeAfterSkillTick.Value>0?OwnGunSourceCatalog.SiegeHeat:1);
            gun.Heat+=heat;
            if (gun.Heat>=1) {gun.Heat=1;gun.Overheated=true;}
            if(slot==0)primary=gun;else secondary=gun;
            return new Visual(c.Replay?Decision.ReplayOnly:Decision.Fired,slot,weapon.Key,gun.Side,
                muzzle,velocity,aim,c.Rotation,gun.Heat,gun.FireT,weapon.Size,weapon.Life,weapon.Color,weapon.Beam,weapon.Rocket,gun.Overheated);
        }
    }
}
