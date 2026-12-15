using System;

namespace Qub3.Native
{
    // Display-only source beamWorld / hitsWorld query over an already published,
    // parser-owned World. Never grants hits, damage or authoritative beam echoes.
    public static class OwnBeamWorldClip
    {
        public enum Outcome { KnownFull, Clipped, UnknownInput, UnavailableWorld, InvalidBody, BudgetExceeded }
        public readonly struct Result
        {
            public readonly Outcome Status;
            public readonly double Length;
            internal Result(Outcome status,double length=0) { Status=status; Length=length; }
            public bool MayDraw => Status==Outcome.KnownFull || Status==Outcome.Clipped;
        }
        const int MaxProbes = 65536;
        const int MaxBodies = 512;
        const int Bisects = 13;
        static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x) && Math.Abs(x)<=1e7;
        static bool Finite(V3 p) => Finite(p.X)&&Finite(p.Y)&&Finite(p.Z);
        static double Clamp(double x,double a,double b) => Math.Max(a,Math.Min(b,x));
        static int JsRound(double x) => (int)Math.Floor(x+.5);
        static double Sq(V3 p) => p.Dot(p);
        static V3 Point(V3 origin,V3 direction,double t) => origin+direction*t;
        static double Radius(Body body) => body.Kind=="voxels" && body.SourceKind=="asteroid"
            ? body.Field.CenteredRadius : body.Radius;
        static bool WorldReady(World world) => world!=null && world.HasValidatedOwnedPublication
            && world.Edits.IsValid && world.Edits.Ready && world.Edits.MatchId==world.Mid
            && world.Edits.WorldEpoch>0 && world.DeclaredBodyCount==world.Bodies.Count
            && world.DownloadVoxelIntegersExpected==world.DownloadVoxelIntegersReceived
            && world.VoxelSize==1.5 && world.Bodies.Count<=MaxBodies && world.TorusRadius>0
            && world.TorusTube>0 && Finite(world.TorusRadius) && Finite(world.TorusTube);
        static bool ValidBody(World w,Body b,int index)
        {
            if(b==null || b.Id!=index || !b.OwnedBy(w) || !Finite(b.Position)
                || !Finite(b.Radius) || b.Radius<0 || !Finite(b.Half)) return false;
            if(b.Kind=="voxels")
            {
                if(b.SourceKind=="asteroid") return b.Field!=null && b.Field.IsCurrent
                    && b.Field.FieldId==b.SourceId && b.Field.WireBodyId==index
                    && b.OwnsSolid(b.Field) && Finite(b.Field.CenteredRadius);
                if(b.SourceKind=="hulk") return b.Field==null && b.Voxels.Count%4==0;
                return false;
            }
            if(b.Kind=="box") return b.Half.X>=0 && b.Half.Y>=0 && b.Half.Z>=0;
            return b.Kind=="sphere" || b.Kind=="core" || b.Kind=="ring" || b.Kind=="halo";
        }
        // Browser hubBoxHit: segment against all three accepted axis-aligned half extents.
        static bool BoxHit(Body b,V3 start,V3 end)
        {
            double lo=0,hi=1;V3 d=end-start, p=start-b.Position;
            for(int k=0;k<3;k++)
            {
                double x=k==0?p.X:k==1?p.Y:p.Z,
                    step=k==0?d.X:k==1?d.Y:d.Z,
                    half=k==0?b.Half.X:k==1?b.Half.Y:b.Half.Z;
                if(Math.Abs(step)<1e-9) {if(x< -half || x>half)return false;continue;}
                double a=(-half-x)/step,c=(half-x)/step;
                if(a>c) {double t=a;a=c;c=t;}
                lo=Math.Max(lo,a);hi=Math.Min(hi,c);if(lo>hi)return false;
            }
            return true;
        }
        static bool HaloInside(V3 p)
        {
            double rad=Math.Sqrt(p.X*p.X+p.Z*p.Z), dx=rad-330,dy=p.Y-550;
            return Math.Sqrt(dx*dx+dy*dy)<6;
        }
        static bool RingInside(World w,V3 p)
        {
            double rad=Math.Sqrt(p.X*p.X+p.Z*p.Z),dx=rad-w.TorusRadius;
            return Math.Sqrt(dx*dx+p.Y*p.Y)<w.TorusTube;
        }
        // Source hitsWorld() tests one rock's q->p segment, then its global ring fallback.
        // The per-query probe cap prevents a costly voxel scene from stalling rendering.
        static bool? Hits(World w,Body b,V3 o,V3 p,ref int budget)
        {
            if(b.Kind=="core" || b.Kind=="ring" || b.Kind=="halo")
            {
                int n=Math.Max(1,(int)Math.Ceiling((p-o).Length/4));
                if(n>budget)return null;
                for(int i=0;i<=n;i++)
                {
                    if(--budget<0)return null;
                    V3 sample=o+(p-o)*(i/(double)n);
                    bool inside=b.Kind=="halo"?HaloInside(sample)
                        : World.RevolvedDistance(sample,b.Kind=="core",out _)<0;
                    if(inside)return true;
                }
            }
            else if(b.Kind=="box") {if(--budget<0)return null;if(BoxHit(b,o,p))return true;}
            else if(b.Kind=="sphere") {if(--budget<0)return null;if(Sq(p-b.Position)<b.Radius*b.Radius)return true;}
            else if(b.Kind=="voxels" && Radius(b)>0)
            {
                V3 d=p-o,c=b.Position-o;double len=d.Length,r=Radius(b);
                double t=len>0?Clamp(c.Dot(d)/Sq(d),0,1):0;
                if(Sq(o+d*t-b.Position)<=r*r)
                {
                    double k0=0,k1=1;
                    if(len>r)
                    {
                        double bq=(o-b.Position).Dot(d)/len,cq=Sq(c)-r*r,h=bq*bq-cq;
                        if(h>=0)
                        {
                            double sqrt=Math.Sqrt(h);
                            k0=Clamp((-bq-sqrt)/len,0,1);
                            k1=Clamp((-bq+sqrt)/len,0,1);
                        }
                        else { if(--budget<0)return null; return RingInside(w,p); }
                    }
                    if(k1>=k0)
                    {
                        int n=Math.Max(1,(int)Math.Ceiling(len*(k1-k0)/(.75)));
                        if(n>budget)return null;
                        for(int i=0;i<=n;i++)
                        {
                            if(--budget<0)return null;
                            double k=k0+(k1-k0)*i/n;
                            V3 v=(o+d*k-b.Position)/1.5;
                            if(b.Solid.Contains((JsRound(v.X),JsRound(v.Y),JsRound(v.Z))))return true;
                        }
                    }
                }
            }
            if(--budget<0)return null;
            return RingInside(w,p);
        }
        // Bolt presentation: does this frame's flight segment enter any accepted body?
        public static bool Blocks(World world, V3 from, V3 to)
        {
            if(!Finite(from) || !Finite(to) || !WorldReady(world))return false;
            int budget=MaxProbes;
            for(int i=0;i<world.Bodies.Count;i++)
            {
                Body b=world.Bodies[i];
                if(!ValidBody(world,b,i))continue;
                bool? hit=Hits(world,b,from,to,ref budget);
                if(!hit.HasValue)return false;
                if(hit.Value)return true;
            }
            return false;
        }
        public static Result Evaluate(World world,V3 origin,V3 direction,double range)
        {
            if(!Finite(origin) || !Finite(direction) || !Finite(range) || range<0 || range>850
                || Math.Abs(Sq(direction)-1)>1e-6 || !Finite(Point(origin,direction,range)))
                return new Result(Outcome.UnknownInput);
            if(!WorldReady(world))return new Result(Outcome.UnavailableWorld);
            object witness=world.ChangeWitness,edit=world.Edits.ChangeWitness;
            double best=range;int budget=MaxProbes;
            for(int i=0;i<world.Bodies.Count;i++)
            {
                Body b=world.Bodies[i];
                if(!ValidBody(world,b,i))return new Result(Outcome.InvalidBody);
                double r=Radius(b);V3 c=b.Position-origin;
                if(r>0)
                {
                    double t=c.Dot(direction);
                    if(t< -r || t>best+r || Sq(c)-t*t>r*r)continue;
                    if(b.Kind=="sphere")
                    {
                        double t0=Math.Max(0,t-Math.Sqrt(Math.Max(0,r*r-(Sq(c)-t*t))));
                        if(t0<best)best=t0;
                        continue;
                    }
                }
                // Voxel / Hub structure: browser's 13 segment-hit bisections; no
                // asteroid-only mining approximation or invented impact point.
                bool? hit=Hits(world,b,origin,Point(origin,direction,best),ref budget);
                if(!hit.HasValue)return new Result(Outcome.BudgetExceeded);
                if(!hit.Value)continue;
                double lo=0,hi=best;
                for(int step=0;step<Bisects;step++)
                {
                    hit=Hits(world,b,origin,Point(origin,direction,(lo+hi)/2),ref budget);
                    if(!hit.HasValue)return new Result(Outcome.BudgetExceeded);
                    if(hit.Value)hi=(lo+hi)/2;
                    else lo=(lo+hi)/2;
                }
                best=hi;
            }
            // A publication or accepted edit during the query makes even a former
            // hit stale. Keep it invisible rather than display an invented endpoint.
            if(!ReferenceEquals(witness,world.ChangeWitness)
                || !ReferenceEquals(edit,world.Edits.ChangeWitness) || !WorldReady(world))
                return new Result(Outcome.UnavailableWorld);
            return new Result(best<range?Outcome.Clipped:Outcome.KnownFull,best);
        }
    }
}
