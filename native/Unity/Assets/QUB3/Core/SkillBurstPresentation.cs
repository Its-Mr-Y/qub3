using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // Receive-only source skillFx/onEvent visual snapshots. The host must supply
    // admitted current-scope typed facts; never feed an unguarded e array or replay tick.
    public sealed class SkillBurstPresentation
    {
        public enum Quality { Low, Medium, High }
        public enum Kind { Skill, Emp, Scan, VentPulse, Teleport }
        public sealed class AcceptedEvent
        {
            public Kind Type;
            public string Skill;
            public int Generation, MatchId, OwnSpawn, ActorId, ActorSpawn, CurrentActorSpawn;
            public long WorldEpoch, EventId; // unique admitted packet/event ordinal, never a held-input tick
            public bool VisualAdmission, RemoteActor, Alive;
            public V3 Position, NewPosition, Velocity;
            public Q4 Rotation;
            public double Radius, Strength;
        }
        public struct Particle
        {
            public V3 Position, Velocity;
            public double Life, Max, Size, Drag, Ax, Ay;
            public int Color, ActorId, ActorSpawn;
            public double VisualSize => Size * Math.Min(1, Life / Max * 1.6);
            public double Age => Max - Life;
        }
        public struct Flash
        {
            public V3 Position;
            public double Life, Max, Size;
            public int Color, ActorId, ActorSpawn;
            public double VisualSize => Size * (1.3 - Life / Max * .3);
            public double Opacity => Life / Max;
        }
        public struct Ring
        {
            public V3 Position;
            public double Age, Life, Radius;
            public int Color, ActorId, ActorSpawn;
            public double VisualRadius => Math.Max(.01, Radius * Math.Sqrt(Age / Life));
            public double Opacity => .35 * (1 - Age / Life);
        }
        // Browser source 'skillFx': numbers/palettes/normalization are encoded once
        // and tested by executing the actual JS body with synthetic accepted actors.
        public sealed class Definition
        {
            public readonly string Key;
            public readonly double FlashRadius, FlashLife;
            public readonly int FlashColor, LowCount, FullCount;
            public readonly string ParticleKind;
            public Definition(string key,double radius,int color,double life,int low,int full,string particle)
            { Key=key;FlashRadius=radius;FlashColor=color;FlashLife=life;LowCount=low;FullCount=full;ParticleKind=particle; }
        }
        public static readonly IReadOnlyDictionary<string,Definition> Catalog = new Dictionary<string,Definition>(StringComparer.Ordinal)
        {
            {"flare",new Definition("flare",9,0xfff0c0,.35,10,24,"flare")},
            {"repair",new Definition("repair",5,0x6dffa0,.35,0,0,null)},
            {"dash",new Definition("dash",6,0xffe0b0,.25,6,14,"dash")},
            {"overcharge",new Definition("overcharge",5,0xc9a2ff,.35,0,0,null)},
            {"cloak",new Definition("cloak",4,0x9fd8ff,.3,10,28,"cloak")},
            {"siege",new Definition("siege",6,0xff9a3d,.4,8,20,"siege")},
            {"deploy",new Definition("deploy",4,0x6dffa0,.3,0,0,null)},
            {"tether",new Definition("tether",3,0xffd23d,.3,0,0,null)},
            {"phantom",new Definition("phantom",5,0x9fd8ff,.35,0,0,null)},
            {"wall",new Definition("wall",4,0x7fd8ff,.3,0,0,null)},
            {"shift",new Definition("shift",4,0xc9a2ff,.35,6,16,"shift")},
            {"mines",new Definition("mines",0,0,0,0,0,null)}, // source deliberately has audio only
            {"emp",new Definition("emp",7,0x8fb8ff,.45,0,0,null)},
            {"ram",new Definition("ram",4,0xffb060,.3,0,0,null)},
            {"recall",new Definition("recall",3,0x6dffa0,.3,0,0,null)},
            {"scan",new Definition("scan",5,0x7fe0d4,.4,0,0,null)},
            {"vent",new Definition("vent",0,0,0,0,0,null)}, // no one-shot visual
            {"bulwark",new Definition("bulwark",12,0x5fb4ff,.5,12,30,"bulwark")},
        };
        readonly Particle[] particles;
        readonly Flash[] flashes;
        readonly Ring[] rings;
        readonly Func<double> random;
        readonly Dictionary<int,int> actorSpawns = new Dictionary<int,int>();
        int particleCount, flashCount, ringCount;
        int generation=-1,mid=-1,ownSpawn=-1;
        long epoch=-1,lastEventId;
        Quality quality;
        public int ParticleCount => particleCount;
        public int FlashCount => flashCount;
        public int RingCount => ringCount;
        public long LastAcceptedEventId => lastEventId;
        public SkillBurstPresentation(Func<double> rng, int particleCapacity=192,int flashCapacity=48,int ringCapacity=16)
        {
            if (rng==null) throw new ArgumentNullException(nameof(rng));
            if (particleCapacity<1 || particleCapacity>1023 || flashCapacity<1 || flashCapacity>1023
                || ringCapacity<1 || ringCapacity>1023) throw new ArgumentOutOfRangeException(nameof(particleCapacity));
            random=rng;particles=new Particle[particleCapacity];flashes=new Flash[flashCapacity];rings=new Ring[ringCapacity];
        }
        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v) && Math.Abs(v)<=1e9;
        static bool Finite(V3 v) => Finite(v.X)&&Finite(v.Y)&&Finite(v.Z);
        static bool Finite(Q4 q) => Finite(q.X)&&Finite(q.Y)&&Finite(q.Z)&&Finite(q.W)
            && Math.Abs(q.X*q.X+q.Y*q.Y+q.Z*q.Z+q.W*q.W-1)<.01;
        double U()
        {
            double v=random();
            if (double.IsNaN(v) || double.IsInfinity(v) || v<0 || v>=1)
                throw new InvalidOperationException("Visual RNG must return [0,1)");
            return v;
        }
        double R(double min,double max) => min+(max-min)*U();
        public void BeginScope(int g,long worldEpoch,int matchId,int currentOwnSpawn,Quality q)
        {
            if (g<0 || worldEpoch<0 || matchId<0 || currentOwnSpawn<0)
                throw new ArgumentException("Incomplete accepted world/own spawn scope");
            if (g!=generation || worldEpoch!=epoch || matchId!=mid || currentOwnSpawn!=ownSpawn)
            {
                particleCount=flashCount=ringCount=0;lastEventId=0;actorSpawns.Clear();
                generation=g;epoch=worldEpoch;mid=matchId;ownSpawn=currentOwnSpawn;
            }
            quality=q;
        }
        public void Clear()
        {
            particleCount=flashCount=ringCount=0;actorSpawns.Clear();
            generation=mid=ownSpawn=-1;epoch=-1;lastEventId=0;
        }
        // Existing typed remote spawn/remove bridge must call this on actor removal.
        // A newer accepted spawn also retires only that actor's older-life visuals.
        public void RetireActor(int actorId)
        {
            actorSpawns.Remove(actorId);
            RetireOlder(actorId,int.MaxValue);
        }
        void RetireOlder(int actorId,int nextSpawn)
        {
            for(int i=particleCount-1;i>=0;i--)
                if(particles[i].ActorId==actorId && particles[i].ActorSpawn<nextSpawn)
                    particles[i]=particles[--particleCount];
            for(int i=flashCount-1;i>=0;i--)
                if(flashes[i].ActorId==actorId && flashes[i].ActorSpawn<nextSpawn)
                    flashes[i]=flashes[--flashCount];
            for(int i=ringCount-1;i>=0;i--)
                if(rings[i].ActorId==actorId && rings[i].ActorSpawn<nextSpawn)
                    rings[i]=rings[--ringCount];
        }
        public Particle GetParticle(int index) => index>=0 && index<particleCount ? particles[index] : throw new ArgumentOutOfRangeException(nameof(index));
        public Flash GetFlash(int index) => index>=0 && index<flashCount ? flashes[index] : throw new ArgumentOutOfRangeException(nameof(index));
        public Ring GetRing(int index) => index>=0 && index<ringCount ? rings[index] : throw new ArgumentOutOfRangeException(nameof(index));
        public bool Accept(AcceptedEvent e)
        {
            if (!ValidEvent(e)) return false;
            // Do not retire prior life until this event's type and shape are admitted.
            if (e.Type==Kind.Skill)
            {
                // Browser onEvent.sk renders only live REMOTE actors. The own optimistic
                // non-replayed applyCmd hook is distinct and NOT fabricated by this leaf.
                if (!e.RemoteActor || !e.Alive || !Finite(e.Velocity) || !Finite(e.Rotation)
                    || !Catalog.TryGetValue(e.Skill ?? "",out var spec)) return false;
                EmitSkill(e,spec);
                return true;
            }
            if (e.Type==Kind.Teleport)
            {
                if (!Finite(e.NewPosition)) return false;
                AdmitActor(e);lastEventId=e.EventId;
                SpawnFlash(e,e.Position,10,0x6dffa0,.35);
                SpawnFlash(e,e.NewPosition,10,0x6dffa0,.35);
                return true; // never changes actual actor pose
            }
            if (e.Type==Kind.VentPulse && (!Finite(e.Strength) || e.Strength<0)) return false;
            if (e.Type!=Kind.Emp && e.Type!=Kind.Scan && e.Type!=Kind.VentPulse) return false;
            AdmitActor(e);lastEventId=e.EventId;
            if (e.Type==Kind.Emp) SpawnRing(e,e.Position,180,0x8fb8ff,.6);
            if (e.Type==Kind.Scan) SpawnRing(e,e.Position,650,0x7fe0d4,1.1);
            if (e.Type==Kind.VentPulse)
            {
                SpawnRing(e,e.Position,120,0xff8a3d,.45);
                SpawnFlash(e,e.Position,8+16*Math.Min(1,e.Strength),0xff8a3d,.4);
            }
            return true;
        }
        bool ValidEvent(AcceptedEvent e)
        {
            if (e==null || !e.VisualAdmission || generation<0 || e.Generation!=generation || e.WorldEpoch!=epoch
                || e.MatchId!=mid || e.OwnSpawn!=ownSpawn || e.ActorId<0 || e.ActorSpawn<0
                || e.CurrentActorSpawn!=e.ActorSpawn
                || e.EventId<=lastEventId || !Finite(e.Position) || !Finite(e.Radius) || e.Radius<=0 || e.Radius>10000)
                return false;
            if (actorSpawns.TryGetValue(e.ActorId,out int prior) && e.ActorSpawn<prior) return false;
            if (!actorSpawns.ContainsKey(e.ActorId) && actorSpawns.Count>=256) return false;
            return true;
        }
        void EmitSkill(AcceptedEvent e,Definition spec)
        {
            AdmitActor(e); lastEventId=e.EventId;
            if (spec.FlashRadius>0) SpawnFlash(e,e.Position,e.Radius*spec.FlashRadius,spec.FlashColor,spec.FlashLife);
            for (int i=0;i<(quality==Quality.Low?spec.LowCount:spec.FullCount);i++) SpawnSkillParticle(e,spec.ParticleKind);
        }
        // Separate OWN optimistic adapter. Existing remote Accept gate is unchanged.
        // A bool/RemoteActor flag cannot authenticate this path: the live private Game
        // publication reference and synchronous command/frame lease must match.
        public bool AcceptOwn(Game game,Game.OwnSkillActivation fact)
        {
            if (fact==null || !fact.Current(game)) return false;
            var v=fact.Visual; var use=fact.Use;
            var e=new AcceptedEvent { Type=Kind.Skill,Skill=use.Key,Generation=v.Generation,
                WorldEpoch=v.Epoch,MatchId=v.Mid,OwnSpawn=v.Spawn,ActorId=v.Actor.Id,
                ActorSpawn=v.Spawn,CurrentActorSpawn=game.Predictor.Spawn,EventId=fact.Ordinal,
                VisualAdmission=true,RemoteActor=false,Alive=true,Position=v.Position,
                Velocity=use.Velocity,Rotation=use.Rotation,Radius=use.Radius };
            if (!ValidEvent(e) || !Finite(e.Velocity) || !Finite(e.Rotation)
                || !Catalog.TryGetValue(e.Skill??"",out var spec)) return false;
            EmitSkill(e,spec); return true;
        }
        void AdmitActor(AcceptedEvent e)
        {
            if (actorSpawns.TryGetValue(e.ActorId,out int old) && e.ActorSpawn>old)
                RetireOlder(e.ActorId,e.ActorSpawn);
            actorSpawns[e.ActorId]=e.ActorSpawn;
        }
        void SpawnFlash(AcceptedEvent e,V3 p,double size,int color,double life)
        {
            if (quality!=Quality.High && size<4 && (quality==Quality.Low || U()<.5)) return;
            if (quality==Quality.Low) size*=.75;
            if (flashCount==flashes.Length) return; // bounded private pool: no unbounded scene materials
            flashes[flashCount++]=new Flash {Position=p,Size=size,Color=color,Life=life,Max=life,ActorId=e.ActorId,ActorSpawn=e.ActorSpawn};
        }
        void SpawnRing(AcceptedEvent e,V3 p,double radius,int color,double life)
        {
            if (quality==Quality.Low && ringCount>3 || ringCount==rings.Length) return;
            rings[ringCount++]=new Ring {Position=p,Radius=radius,Color=color,Life=life,Age=0,ActorId=e.ActorId,ActorSpawn=e.ActorSpawn};
        }
        void SpawnParticle(AcceptedEvent e,V3 p,V3 v,double life,double size,int color,double drag)
        {
            var particle=new Particle {Position=p,Velocity=v,Life=life,Max=life,Size=size,Color=color,Drag=drag,Ax=R(-4,4),Ay=R(-4,4),ActorId=e.ActorId,ActorSpawn=e.ActorSpawn};
            int cap=Math.Min(particles.Length,quality==Quality.Low?96:quality==Quality.Medium?144:192);
            int i=particleCount<cap?particleCount++:(int)(U()*particleCount); // source replaces random active particle
            particles[i]=particle;
        }
        V3 Direction(double x,double y,double z,bool normalize)
        {
            V3 v=new V3(x,y,z);
            return normalize ? v.Unit : v;
        }
        void SpawnSkillParticle(AcceptedEvent e,string kind)
        {
            if (kind==null) return;
            V3 v;double life,size,drag;int color;
            switch(kind)
            {
                case "flare":
                    v=e.Rotation.Rotate(Direction(R(-1,1),R(-.6,1),R(.2,1),true))*R(22,60)+e.Velocity*.35;
                    life=R(1.2,2.4);size=R(.6,1.2);
                    color=new[]{0xffffff,0xfff0b0,0xffb060}[(int)(U()*3)];drag=.5;break;
                case "dash":
                    v=e.Rotation.Rotate(Direction(R(-1,1),R(-1,1),R(1,3),false))*14;
                    life=.5;size=R(.5,.9);color=0xffd9a0;drag=1.5;break;
                case "cloak":
                    v=Direction(R(-1,1),R(-1,1),R(-1,1),true)*R(4,14);
                    life=R(.4,.9);size=R(.4,.8);color=0x9fd8ff;drag=1.2;break;
                case "siege":
                    v=Direction(R(-1,1),R(-.3,.3),R(-1,1),true)*R(20,40);
                    life=.5;size=R(.4,.8);color=0xff9a3d;drag=1.6;break;
                case "shift":
                    v=Direction(R(-1,1),R(-1,1),R(-1,1),true)*R(6,16);
                    life=R(.3,.6);size=R(.3,.6);
                    color=new[]{0x9ff4ff,0xffd27a,0xff8a3d}[(int)(U()*3)];drag=1.2;break;
                case "bulwark":
                    v=Direction(R(-1,1),R(-1,1),R(-1,1),true)*R(40,70);
                    life=.6;size=R(.5,.9);color=0x5fb4ff;drag=2.5;break;
                default: return;
            }
            SpawnParticle(e,e.Position,v,life,size,color,drag);
        }
        public void Tick(double dt)
        {
            if (double.IsNaN(dt) || double.IsInfinity(dt) || dt<0) throw new ArgumentOutOfRangeException(nameof(dt));
            for(int i=particleCount-1;i>=0;i--)
            {
                var p=particles[i];p.Life-=dt;
                if(p.Life<=0) {particles[i]=particles[--particleCount];continue;}
                p.Velocity=p.Velocity*Math.Exp(-p.Drag*dt);p.Position=p.Position+p.Velocity*dt;
                particles[i]=p;
            }
            for(int i=flashCount-1;i>=0;i--)
            {var f=flashes[i];f.Life-=dt;if(f.Life<=0)flashes[i]=flashes[--flashCount];else flashes[i]=f;}
            for(int i=ringCount-1;i>=0;i--)
            {var r=rings[i];r.Age+=dt;if(r.Age>=r.Life)rings[i]=rings[--ringCount];else rings[i]=r;}
        }
    }
}
