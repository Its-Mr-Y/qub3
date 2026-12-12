// PROPOSED, NOT INSTALLED. Known immutable source-scene snapshots; no World/Host adapter.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Qub3.Native.ProposedFishingRope
{
    public enum FishingRockKind { Sphere, Voxels, Box, HubCore, HubRing, HubHalo }

    public sealed class FishingRock
    {
        public V3 Center { get; }
        // Caller MUST supply CURRENT source a.r, including zero after complete mining.
        public double Radius { get; }
        public FishingRockKind Kind { get; }
        public V3 Half { get; }
        public bool Hulk { get; }
        internal readonly int[] Cells;
        internal readonly Dictionary<int,int> Index;
        internal readonly HashSet<int> Removed;
        public int VoxelCount => Cells == null ? 0 : Cells.Length / 4;
        public IReadOnlyList<int> PackedVoxels => Cells == null ? Array.Empty<int>() : Array.AsReadOnly(Cells);
        public IReadOnlyCollection<int> RemovedSourceOrdinals => Array.AsReadOnly(Removed.OrderBy(x => x).ToArray());

        // packedVoxels is EXACT source packVox.vox (sorted, unique, x/y/z/material quadruples),
        // NOT arbitrary pre-pack generator cells. Removals refer to post-pack SOURCE ordinals.
        // Hulk removals are retained but ignored, exactly as goneOf. No IDs are inferred.
        public FishingRock(FishingRockKind kind, V3 center, double currentRadius,
            V3? half = null, int[] packedVoxels = null, IEnumerable<int> removedSourceOrdinals = null, bool hulk = false)
        {
            Known.Vector(center); Known.Number(currentRadius);
            if (!Enum.IsDefined(typeof(FishingRockKind), kind)) throw new NotSupportedException("Unknown rock shape");
            Kind = kind; Center = center; Radius = currentRadius; Hulk = hulk;
            Removed = new HashSet<int>(removedSourceOrdinals ?? Array.Empty<int>());
            if (kind == FishingRockKind.Box)
            {
                if (!half.HasValue) throw new ArgumentException("Box half extents required");
                Known.Vector(half.Value); Half = half.Value;
                if (Half.X < 0 || Half.Y < 0 || Half.Z < 0) throw new ArgumentException("Negative box extents");
            }
            if (kind == FishingRockKind.Voxels)
            {
                if (packedVoxels == null || packedVoxels.Length % 4 != 0) throw new ArgumentException("Complete source packed voxels required");
                Cells = (int[])packedVoxels.Clone(); Index = new Dictionary<int,int>();
                int previous = -1;
                for (int i=0; i<VoxelCount; i++)
                {
                    for (int j=0;j<4;j++) if (Cells[4*i+j] < -128 || Cells[4*i+j] > 127) throw new NotSupportedException("Source Int8 domain required");
                    int key = Key(Cells[4*i],Cells[4*i+1],Cells[4*i+2]);
                    if (key <= previous) throw new ArgumentException("Not exact sorted unique packVox output");
                    previous=key; Index.Add(key,i);
                }
                foreach (int i in Removed) if (i<0 || i>=VoxelCount) throw new ArgumentException("Unknown removed source ordinal");
            }
            else if (packedVoxels != null || Removed.Count != 0 || hulk) throw new ArgumentException("Voxel data on nonvoxel body");
        }
        internal static int Key(int x,int y,int z) => ((x+128)<<16)|((y+128)<<8)|(z+128);
        internal bool Gone(int i) => !Hulk && Removed.Contains(i);
    }

    public sealed class FishingShip
    {
        // This token must be the exact SAME reference used for owner, not an ID or boxed value.
        public object Identity { get; }
        public V3 Position { get; }
        public V3? PreviousPosition { get; }
        public double Radius { get; }
        public bool Alive { get; }
        public bool Decoy { get; }
        public FishingShip(object identity, V3 position, double radius, bool alive, bool decoy, V3? previousPosition)
        {
            if (identity == null || identity.GetType().IsValueType || identity is string)
                throw new ArgumentException("Stable reference identity required (not ID/string/value)");
            Known.Vector(position); Known.Number(radius);
            if (previousPosition.HasValue) Known.Vector(previousPosition.Value);
            Identity=identity; Position=position; Radius=radius; Alive=alive; Decoy=decoy; PreviousPosition=previousPosition;
        }
    }

    internal static class Known
    {
        internal static void Number(double x) { if (double.IsNaN(x)||double.IsInfinity(x)) throw new ArgumentException("UNKNOWN/nonfinite scene data"); }
        internal static void Vector(V3 v) { Number(v.X); Number(v.Y); Number(v.Z); }
        internal static void Query(V3 a,V3 b,double r) { Vector(a);Vector(b);Number(r);if(r<0)throw new ArgumentOutOfRangeException(nameof(r)); }
    }

    public sealed class ProposedFishingCollisionScene : IFishingRopeScene
    {
        public const double AsteroidVoxelSize = 1.5;
        readonly FishingRock[] rocks;
        readonly FishingShip[] ships;
        readonly object owner;
        public IReadOnlyList<FishingRock> Rocks => Array.AsReadOnly(rocks);
        public IReadOnlyList<FishingShip> Ships => Array.AsReadOnly(ships);
        // Explicit empty collections mean known empty; null is UNKNOWN and throws.
        public ProposedFishingCollisionScene(IEnumerable<FishingRock> rocks, IEnumerable<FishingShip> ships, object owner)
        {
            if (rocks == null || ships == null) throw new ArgumentNullException("Known scene collections required");
            this.rocks=rocks.ToArray(); this.ships=ships.ToArray(); this.owner=owner;
            if (this.rocks.Any(x=>x==null)||this.ships.Any(x=>x==null)) throw new ArgumentException("Unknown collider");
            var tokens = new HashSet<object>(ReferenceComparer.Instance);
            foreach(var s in this.ships) if(!tokens.Add(s.Identity)) throw new ArgumentException("Duplicate source ship identity");
            if(owner!=null && (owner.GetType().IsValueType || owner is string)) throw new ArgumentException("Owner requires exact reference identity");
        }
        sealed class ReferenceComparer : IEqualityComparer<object>
        {
            internal static readonly ReferenceComparer Instance = new ReferenceComparer();
            public new bool Equals(object a,object b)=>ReferenceEquals(a,b);
            public int GetHashCode(object x)=>System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(x);
        }
        bool Eligible(FishingShip s)=>!ReferenceEquals(s.Identity,owner)&&s.Alive&&!s.Decoy;
        public bool HasMovingShip => ships.Any(s=>Eligible(s)&&s.PreviousPosition.HasValue&&Sq(s.PreviousPosition.Value-s.Position)>1e-8);
        public IFishingRopeScene CullForDetour(V3 from,V3 to,double budget)
        {
            Known.Query(from,to,budget);
            return new ProposedFishingCollisionScene(
                rocks.Where(r=>(r.Center-from).Length+(r.Center-to).Length <= budget+2*(r.Radius+1.5+(.4+.02))),
                ships.Where(s=>Eligible(s)&&(s.Position-from).Length+(s.Position-to).Length <= budget+2*(s.Radius+(.4+.02))),owner);
        }
        static double Sq(V3 v)=>v.Dot(v);
        static double Clamp(double x,double lo,double hi)=>x<lo?lo:x>hi?hi:x;
        static double Get(V3 v,int k)=>k==0?v.X:k==1?v.Y:v.Z;
        static V3 Axis(int k,double sign)=>k==0?new V3(sign,0,0):k==1?new V3(0,sign,0):new V3(0,0,sign);
        static V3 AddScalar(V3 a,double v)=>a+new V3(v,v,v);
        static V3 Normalize(V3 v) { double n=v.Length; return v/(n==0?1:n); }
        sealed class Hit { internal double T,Depth; internal V3 N,Travel; }

        // Source's two traversal branches are intentionally distinct. In scan mode LineBlocked
        // does NOT range-filter; Move does. Lookup limits exclude -128 and +127 exactly.
        static bool Cells(FishingRock r,V3 a,V3 b,double h,bool move,Func<int,V3,bool> visit)
        {
            double[] lo=new double[3],hi=new double[3];
            for(int k=0;k<3;k++)
            {
                lo[k]=Math.Ceiling((Math.Min(Get(a,k),Get(b,k))-Get(r.Center,k)-h)/1.5);
                hi[k]=Math.Floor((Math.Max(Get(a,k),Get(b,k))-Get(r.Center,k)+h)/1.5);
            }
            if((hi[0]-lo[0]+1)*(hi[1]-lo[1]+1)*(hi[2]-lo[2]+1)<r.VoxelCount)
            {
                for(int x=(int)Math.Max(-127,Math.Min(127,lo[0])); x<=Math.Min(126,hi[0]);x++)
                    for(int y=(int)Math.Max(-127,Math.Min(127,lo[1]));y<=Math.Min(126,hi[1]);y++)
                        for(int z=(int)Math.Max(-127,Math.Min(127,lo[2]));z<=Math.Min(126,hi[2]);z++)
                            if(r.Index.TryGetValue(FishingRock.Key(x,y,z),out int i)&&!r.Gone(i)&&visit(i,r.Center+new V3(x*1.5,y*1.5,z*1.5)))return true;
            }
            else for(int i=0;i<r.VoxelCount;i++)
            {
                int x=r.Cells[i*4],y=r.Cells[i*4+1],z=r.Cells[i*4+2];
                if(move&&(x<lo[0]||x>hi[0]||y<lo[1]||y>hi[1]||z<lo[2]||z>hi[2]))continue;
                if(!r.Gone(i)&&visit(i,r.Center+new V3(x*1.5,y*1.5,z*1.5)))return true;
            }
            return false;
        }
        static bool SegmentSphere(V3 a,V3 d,double len,V3 c,double r)
        {
            double u=len!=0?Clamp((c-a).Dot(d)/len,0,1):0;
            return Sq(a+d*u-c)<r*r-1e-8;
        }
        static bool SegmentBox(V3 a,V3 d,V3 c,V3 half)
        {
            double lo=0,hi=1;
            for(int k=0;k<3;k++)
            {
                double h=Get(half,k),v=Get(d,k),p=Get(a,k),center=Get(c,k);
                if(Math.Abs(v)<1e-12) { if(Math.Abs(p-center)>=h-1e-8)return false;continue; }
                double u=(center-h-p)/v,w=(center+h-p)/v;
                if(u>w)(u,w)=(w,u);
                lo=Math.Max(lo,u);hi=Math.Min(hi,w);
                if(lo>=hi-1e-9)return false;
            }
            return hi>1e-8&&lo<1-1e-8;
        }
        public bool LineBlocked(V3 from,V3 to,double radius)
        {
            Known.Query(from,to,radius);
            V3 d=to-from;double len=Sq(d);
            foreach(var r in rocks)
            {
                if(r.Radius==0||!SegmentSphere(from,d,len,r.Center,r.Radius+radius+1.5))continue;
                if(IsHub(r)) { if(HubSweep(from,to,r,radius)!=null)return true;continue; }
                if(r.Kind==FishingRockKind.Box) { if(SegmentBox(from,d,r.Center,AddScalar(r.Half,radius)))return true;continue; }
                if(r.Kind==FishingRockKind.Sphere) { if(SegmentSphere(from,d,len,r.Center,r.Radius+radius))return true;continue; }
                double h=.75+radius;
                if(Cells(r,from,to,h,false,(i,c)=>SegmentBox(from,d,c,new V3(h,h,h))))return true;
            }
            return ships.Any(s=>Eligible(s)&&s.Radius>0&&SegmentSphere(from,d,len,s.Position,s.Radius+radius));
        }
        static bool IsHub(FishingRock r)=>r.Kind==FishingRockKind.HubCore||r.Kind==FishingRockKind.HubRing||r.Kind==FishingRockKind.HubHalo;

        public V3 Move(V3 from,V3 to,bool moving,double radius,Action<V3,V3> onTravel=null)
        {
            Known.Query(from,to,radius);
            V3 p=from,goal=to;const double skin=.002;double time=0;
            for(int pass=0;pass<8;pass++)
            {
                V3 delta=goal-p;Hit best=null;
                void Keep(Hit h) { if(h!=null&&(best==null||h.T<best.T))best=h; }
                void Box(V3 c,V3 extents)
                {
                    V3 rel=p-c;double enter=0,leave=1,sign=0,depth=double.PositiveInfinity,exitSign=1;
                    int axis=-1,exitAxis=0;bool inside=true;
                    for(int k=0;k<3;k++)
                    {
                        double half=Get(extents,k),r=Get(rel,k),v=Get(delta,k),gap=half-Math.Abs(r);
                        if(gap<=0)inside=false;
                        if(gap<depth) { depth=gap;exitAxis=k;exitSign=r==0?1:Math.Sign(r); }
                        if(Math.Abs(v)<1e-12) { if(Math.Abs(r)>=half)return;continue; }
                        double lo=(-half-r)/v,hi=(half-r)/v,sg=-1;
                        if(lo>hi) { (lo,hi)=(hi,lo);sg=1; }
                        if(lo>=enter) { enter=lo;axis=k;sign=sg; }
                        leave=Math.Min(leave,hi);if(enter>leave)return;
                    }
                    if(inside) { Keep(new Hit { T=0,N=Axis(exitAxis,exitSign),Depth=depth });return; }
                    if(axis>=0&&enter>=0&&enter<=1&&leave>=0)Keep(new Hit { T=enter,N=Axis(axis,sign) });
                }
                void Sphere(V3 start,V3 end,double r)
                {
                    V3 travel=end-start,rel=p-start,v=delta-travel;double c=Sq(rel)-r*r;
                    if(c<0)
                    {
                        double d=rel.Length;Keep(new Hit { T=0,N=d>1e-9?rel/d:new V3(0,1,0),Depth=r-d,Travel=travel });return;
                    }
                    double a=Sq(v),b=rel.Dot(v),disc=b*b-a*c;
                    if(a<1e-12||b>=0||disc<0)return;
                    double t=(-b-Math.Sqrt(disc))/a;
                    if(t<0||t>1)return;
                    Keep(new Hit { T=t,N=Normalize(rel+v*t),Travel=travel });
                }
                foreach(var r in rocks)
                {
                    if(r.Radius==0)continue;
                    double bound=r.Radius+radius+1.5,segment=Sq(delta),u=segment!=0?Clamp((r.Center-p).Dot(delta)/segment,0,1):0;
                    if(Sq(p+delta*u-r.Center)>bound*bound)continue;
                    if(IsHub(r)) { Keep(HubSweep(p,goal,r,radius));continue; }
                    if(r.Kind==FishingRockKind.Box) { Box(r.Center,AddScalar(r.Half,radius));continue; }
                    if(r.Kind==FishingRockKind.Sphere) { Sphere(r.Center,r.Center,r.Radius+radius);continue; }
                    double h=.75+radius;
                    Cells(r,p,goal,h,true,(i,c)=>{Box(c,new V3(h,h,h));return false;});
                }
                foreach(var s in ships)
                {
                    if(!Eligible(s)||!(s.Radius>0))continue;
                    V3 start=moving&&s.PreviousPosition.HasValue?s.PreviousPosition.Value+(s.Position-s.PreviousPosition.Value)*time:s.Position;
                    Sphere(start,s.Position,s.Radius+radius);
                }
                if(best==null) { onTravel?.Invoke(p,goal);return goal; }
                onTravel?.Invoke(p,p+delta*best.T);
                p=p+delta*best.T+best.N*(best.Depth+skin);
                V3 rest=delta*(1-best.T),travel=best.Travel*(1-best.T);
                double into=(rest-travel).Dot(best.N);
                if(into<0)rest=rest+best.N*(-into);
                goal=p+rest;time+=(1-time)*best.T;
            }
            return p;
        }

        static Hit HubSweep(V3 start,V3 end,FishingRock body,double radius)
        {
            V3 delta=end-start,point=start;double length=delta.Length,travel=0;
            double Clearance(out V3 n)=>HubDistance(point,body.Kind,out n)-radius;
            while(true)
            {
                double gap=Clearance(out _);
                if(gap<=1e-6) { Clearance(out V3 n);return new Hit { T=length!=0?travel/length:0,N=n,Depth=Math.Max(0,-gap) }; }
                if(travel==length||gap>length-travel)return null;
                travel=Math.Min(length,travel+Math.Max(gap,.1));point=start+delta*(travel/length);
            }
        }
        // Fixed WORLD-space original Hub surfaces; Center is only the broadphase bound.
        public static double HubDistance(V3 p,FishingRockKind kind,out V3 normal)
        {
            Known.Vector(p);
            if(kind==FishingRockKind.HubHalo)
            {
                double rad=Hypot(p.X,p.Z);if(rad==0)rad=1e-6;
                double dr=rad-330,y=p.Y-550,d=Hypot(dr,y);if(d==0)d=1e-6;
                normal=new V3((p.X/rad*dr)/d,y/d,(p.Z/rad*dr)/d);return d-6;
            }
            if(kind!=FishingRockKind.HubCore&&kind!=FishingRockKind.HubRing)throw new NotSupportedException("Not a Hub surface");
            bool core=kind==FishingRockKind.HubCore;double r=Hypot(p.X,p.Z);
            double[,] v=core?new double[,]{{0,-500},{18,-500},{230,250},{18,1000},{0,1000}}:new double[,]{{460,-24},{620,-24},{620,0},{460,0}};
            double best=double.PositiveInfinity,nr=0,ny=1;bool inside=false;int count=v.GetLength(0);
            for(int i=0,j=count-1;i<count;j=i++)
            {
                double ax=v[j,0],ay=v[j,1],bx=v[i,0],by=v[i,1],dx=bx-ax,dy=by-ay;
                double t=Clamp(((r-ax)*dx+(p.Y-ay)*dy)/(dx*dx+dy*dy),0,1),x=r-ax-t*dx,y=p.Y-ay-t*dy,d=Hypot(x,y);
                if(d<best&&!(core&&ax==0&&bx==0)) {best=d;nr=x;ny=y;}
                if((ay>p.Y)!=(by>p.Y)&&r<(bx-ax)*(p.Y-ay)/(by-ay)+ax)inside=!inside;
            }
            if(core)inside=p.Y>=-500&&p.Y<=1000&&r<230-Math.Abs(p.Y-250)*212/750;
            double sign=inside?-1:1,len=Hypot(nr,ny);if(len==0)len=1;
            normal=new V3(r!=0?((sign*nr/len)*p.X)/r:sign*nr/len,sign*ny/len,r!=0?((sign*nr/len)*p.Z)/r:0);
            return best*sign;
        }
        // Math.hypot's scaled domain, rather than overflowing x*x+y*y for known finite coordinates.
        static double Hypot(double x,double y)
        {
            double a=Math.Max(Math.Abs(x),Math.Abs(y));if(a==0)return 0;
            return a*Math.Sqrt((x/a)*(x/a)+(y/a)*(y/a));
        }
        public static FishingRock[] OriginalHubCatalog()
        {
            var list=new List<FishingRock>();
            for(int i=0;i<16;i++)
            {
                double a=i*Math.PI/8,x=604*Math.Sin(a),z=604*Math.Cos(a);
                list.Add(new FishingRock(FishingRockKind.Box,new V3(x,-38,z),Math.Sqrt(8*8+28*28+8*8)/2,new V3(4,14,4)));
                list.Add(new FishingRock(FishingRockKind.Box,new V3(x,-54,z),Math.Sqrt(10*10+3*3+10*10)/2,new V3(5,1.5,5)));
            }
            list.Add(new FishingRock(FishingRockKind.HubHalo,new V3(0,550,0),336));
            list.Add(new FishingRock(FishingRockKind.HubCore,new V3(0,250,0),800));
            list.Add(new FishingRock(FishingRockKind.HubRing,new V3(0,-12,0),625));return list.ToArray();
        }
    }
}
