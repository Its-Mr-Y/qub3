using System;
using Qub3.Native;
using System.Collections.Generic;
using static Qub3.Native.SourceDeathParticlePolicy;
static class Test
{
    static int n;
    static void Check(bool pass, string name) { n++; if (!pass) throw new Exception(name); }
    static Death Event(object actor, bool accepted = true, bool swallowed = false, int spawn = 2,
        int generation = 7, long epoch = 13, int mid = 19) => new Death(generation, epoch, mid,
        spawn, 42, actor, new V3(10000, 20, -100), Q4.Identity,
        new V3(4, 0, -2), 2, 8, accepted, swallowed);
    static void Main()
    {
        var p = new SourceDeathParticlePolicy();
        var actor = new object();
        var vox = new[] { new Voxel(1, 0, 0, .2, .7, .9), new Voxel(2, 0, 0, .3, .5, .8),
            new Voxel(3, 0, 0, .4, .2, .1) };
        Func<double> random = () => .5;
        Check(!p.Accept(Event(actor), vox, Quality.High, random), "unbound event denied");
        p.Bind(7,13,19);
        Check(!p.Accept(Event(actor,accepted:false),vox,Quality.High,random), "not accepted denied");
        Check(!p.Accept(Event(actor,generation:8),vox,Quality.High,random), "stale generation denied");
        Check(!p.Accept(Event(actor,epoch:14),vox,Quality.High,random), "stale epoch denied");
        Check(!p.Accept(Event(actor,mid:20),vox,Quality.High,random), "stale match denied");
        Check(!p.Accept(Event(actor,spawn:-1),vox,Quality.High,random), "unknown spawn denied");
        Check(!p.Accept(Event(actor),new[]{new Voxel(1,2,3,double.NaN,0,0)},Quality.High,random), "bad colored voxel denied");
        Check(!p.Accept(Event(actor),new[]{new Voxel(double.NaN,2,3,1,0,0)},Quality.High,random), "NaN voxel coordinate denied");
        Check(p.ParticleCount==0 && p.FlashCount==0, "invalid attempts no side effects");
        Check(p.Accept(Event(actor),vox,Quality.High,random), "accepted death");
        Check(p.ParticleCount==43 && p.FlashCount==2, "three colored debris plus forty sparks two flashes");
        var first=p.GetParticle(0);
        Check(Math.Abs(first.Position.X-10000.42)<1e-9 && Math.Abs(first.Velocity.X-21)<1e-9
            && Math.Abs(first.Velocity.Z+1)<1e-9, "source voxel scale and half inherited velocity");
        Check(Math.Abs(first.Size-.336)<1e-9 && Math.Abs(first.Life-2.6)<1e-9
            && Math.Abs(first.Max-2.6)<1e-9 && first.R==.2 && first.G==.7, "voxel color/lifetime/size");
        Check(p.GetFlash(0).Color==0xffb060 && p.GetFlash(0).Size==112 &&
            p.GetFlash(1).Color==0xffffff && p.GetFlash(1).Size==48, "two source flashes");
        Check(!p.Accept(Event(actor),vox,Quality.High,random) && p.ParticleCount==43,
            "duplicate same actor/spawn denied");
        p.Tick(.5);
        var moved=p.GetParticle(0);
        Check(Math.Abs(moved.Velocity.X-21*Math.Exp(-.125))<1e-9 &&
            Math.Abs(moved.Position.X-(10000.42+moved.Velocity.X*.5))<1e-9 &&
            Math.Abs(p.GetFlash(0).Life-.2)<1e-9 && p.GetFlash(1).Life==0, "source drag Euler/flash expiry");
        p.Tick(4);
        Check(p.ParticleCount==0 && p.GetFlash(0).Life==0, "expiry frees all live particles");
        Check(p.Accept(Event(actor,spawn:3,swallowed:true), vox, Quality.Low, random) && p.ParticleCount==0
            && p.GetFlash(0).Life==0, "swallowed skips voxel and flash");
        p.Bind(7,13,20);
        Check(p.ParticleCount==0 && p.FlashCount==0 && p.Accept(Event(actor,mid:20),vox,Quality.Low,random)
            && p.ParticleCount==17, "match resets tombstones; low has 14 sparks");
        Check(Math.Abs(p.GetFlash(0).Size-84)<1e-9 && Math.Abs(p.GetFlash(1).Size-36)<1e-9,
            "low flashes scale .75");
        var big = new List<Voxel>(); for(int i=0;i<1000;i++)big.Add(new Voxel(i,0,0,1,1,1));
        p.Bind(8,14,21);
        Check(p.Accept(Event(new object(),generation:8,epoch:14,mid:21),big,Quality.Medium,random)
            && p.ParticleCount==103, "floor(1000/60)=16 stride =>63 voxels plus 40 sparks");
        p.Bind(9,15,22);
        Check(p.Accept(Event(new object(),generation:9,epoch:15,mid:22),Array.Empty<Voxel>(),Quality.High,random)
            && p.ParticleCount==40 && p.FlashCount==2, "capital all=[] produces sparks/flashes only");
        p.Bind(12,17,24);
        var small = new Death(12,17,24,2,70,new object(),new V3(),Q4.Identity,
            new V3(),1,.2,true,false);
        Check(p.Accept(small,Array.Empty<Voxel>(),Quality.Low,random) && p.FlashCount==0,
            "low quality suppresses small flashes");
        p.Bind(13,18,25);
        Check(p.Accept(new Death(13,18,25,2,70,new object(),new V3(),Q4.Identity,
            new V3(),1,.2,true,false),Array.Empty<Voxel>(),Quality.High,random)
            && p.FlashCount==2, "high quality retains small flashes");
        p.Bind(14,19,26);
        Check(p.Accept(new Death(14,19,26,2,70,new object(),new V3(),Q4.Identity,
            new V3(),1,.2,true,false),Array.Empty<Voxel>(),Quality.Medium,() => .25)
            && p.FlashCount==0, "medium quality probabilistic small flash gate");
        p.Bind(10,16,23);
        for (int i=0;i<45;i++)
        {
            var a=new object();
            Check(p.Accept(new Death(10,16,23,i,100+i,a,new V3(),Q4.Identity,new V3(),1,8,true,false),
                big,Quality.High,random), "bounded repeated source deaths");
        }
        Check(p.ParticleCount<=ParticleCapacity && p.FlashCount<=FlashCapacity,
            "finite particle/flash buffers under stress");
        p.ForgetActor(100, new object());
        Check(p.TrackedDeaths==45, "wrong actor cannot erase identity tombstone");
        p.Bind(20,20,20);
        object firstActor = null;
        for(int id=1;id<=ActorCapacity;id++)
        {
            var actorId=new object(); if(id==1) firstActor=actorId;
            if(!p.Accept(new Death(20,20,20,1,id,actorId,new V3(),Q4.Identity,
                new V3(),1,1,true,true),Array.Empty<Voxel>(),Quality.Low,random))
                throw new Exception("actor pool failed at " + id);
        }
        Check(p.TrackedDeaths==ActorCapacity && p.ParticleCount==0,
            "finite identity tombstones and swallowed no debris");
        Check(!p.Accept(new Death(20,20,20,1,ActorCapacity+1,new object(),new V3(),Q4.Identity,
            new V3(),1,1,true,true),Array.Empty<Voxel>(),Quality.Low,random),
            "full identity pool denies new actor, not evicts token");
        p.ForgetActor(1,firstActor);
        Check(p.TrackedDeaths==ActorCapacity-1 && p.Accept(new Death(20,20,20,1,ActorCapacity+1,
            new object(),new V3(),Q4.Identity,new V3(),1,1,true,true),
            Array.Empty<Voxel>(),Quality.Low,random), "despawn frees exact old identity");
        p.Clear(); Check(p.ParticleCount==0 && p.FlashCount==0 &&
            !p.Accept(Event(actor),vox,Quality.High,random), "clear denies stale/unbound");
        Console.WriteLine("PASS " + n + " focused death particle policy checks");
    }
}
