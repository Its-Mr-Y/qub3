using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

internal static class Program
{
    static int passed;
    static void Check(bool ok,string message)
    {
        if (!ok) throw new Exception("spawn shimmer: " + message);
        Console.WriteLine("PASS " + ++passed + " " + message);
    }
    static JArray Sp(int id,int spawn,object time) => new JArray("sp",id,1,2,3,0,0,0,1,spawn,
        time == null ? JValue.CreateNull() : JToken.FromObject(time));
    static SpawnProtectionPresentation.Scope Scope(int id,object actor,int spawn=1,int generation=2,int mid=3,long epoch=4)
        => new SpawnProtectionPresentation.Scope(id,actor,generation,mid,epoch,spawn);
    static void Main()
    {
        var p=new SpawnProtectionPresentation();
        object remote=new object(), own=new object();
        var r=Scope(2,remote); var self=Scope(1,own);
        Check(p.CaptureInfo(r,false,true,new JValue(10.0)),"remote full info.prot duration accepted");
        Check(p.Advance(.016),"one browser-bounded visual frame accepted");
        var f=p.Read(r,true,false,false,3);
        double left=10-.016;
        Check(f.Visible && Math.Abs(f.Left-left)<1e-12 && Math.Abs(f.Span-10)<1e-12
            && Math.Abs(f.Radius-3*(4+.25*Math.Sin(.016*9)))<1e-12
            && Math.Abs(f.Opacity-(left/10)*(.3+.12*Math.Sin(.016*13)))<1e-12,
            "exact source radius and independent remaining/span opacity after frame");
        Check(p.CaptureSnapshot(r,new JValue(1),false) && !p.Read(r,true,false,false,3).Visible,
            "remote source flag4 off hides before visual timer expires");
        Check(p.CaptureSnapshot(r,new JValue(5),false) && p.Read(r,true,false,false,3).Visible,
            "remote protection flag4 on enables only with admitted duration");
        Check(p.CaptureSnapshot(r,new JValue(5),true) && !p.Read(r,true,false,false,3).Visible,
            "enemy concealment masks shimmer without inventing a pose");
        Check(p.Advance(.05) && p.CaptureSnapshot(r,new JValue(5),false)
            && p.Read(r,true,false,false,3).Visible,"hidden timer progresses; revealed current actor can render");
        Check(!p.Read(r,true,true,false,3).Visible && !p.Read(r,false,false,false,3).Visible,
            "menu/hidden geometry masks sprite without changing protection");
        Check(p.CaptureInfo(self,true,true,null)==false && p.CaptureSnapshot(self,new JValue(5),false)
            && !p.Read(self,true,false,false,3).Visible,
            "own authoritative flag4 alone cannot invent missing source duration");
        Check(p.CaptureInfo(self,true,true,new JValue(2.5)) && p.CaptureSnapshot(self,new JValue(1),false)
            && p.Read(self,true,false,false,3).Visible,
            "own duration remains visually active even after server flag4 drops");
        Check(!p.Read(self,true,false,true,3).Visible && p.Read(self,true,false,false,3).Visible,
            "own cockpit hides ship shimmer; regular chase displays it");
        var next=Scope(2,remote,2);
        Check(p.CaptureSpawn(next,Sp(2,2,2.5)) && !p.Read(r,true,false,false,3).Visible
            && p.Read(next,true,false,false,3).Visible,"admitted higher spawn supersedes old actor life");
        Check(!p.CaptureSpawn(next,Sp(2,2,2.5)),"duplicate same-spawn event never re-arms countdown");
        Check(!p.CaptureSpawn(Scope(2,remote,3),Sp(999,3,2.5))
            && !p.Read(next,true,false,false,3).Visible,"wrong-id new spawn refuses and retires old life");
        var afterBad=Scope(2,remote,3);
        Check(!p.CaptureSpawn(Scope(2,remote,4),Sp(2,4,double.PositiveInfinity))
            && !p.Read(afterBad,true,false,false,3).Visible,"nonfinite event refuses, never inherits prior sprite");
        var malformedType=Sp(2,5,2.5); malformedType[0]=new JObject { ["unexpected"] = true };
        Check(!p.CaptureSpawn(Scope(2,remote,5),malformedType),
            "malformed event kind refuses without casting exception");
        var explicitNull=Sp(2,6,null);
        Check(!p.CaptureSpawn(Scope(2,remote,6),explicitNull),"present null e[10] cannot invoke missing-field default");
        var huge=Sp(2,7,2.5); huge[1]=new JValue(9223372036854775807L);
        Check(!p.CaptureSpawn(Scope(2,remote,7),huge),
            "oversized event id refuses without exception or stale glow");
        var omit=Sp(2,8,0); omit.RemoveAt(10);
        var omittedScope=Scope(2,remote,8);
        Check(p.CaptureSpawn(omittedScope,omit) && p.Read(omittedScope,true,false,false,3).Span==2.5,
            "original sp 2.5 default only for exactly omitted accepted e[10]");
        double before=p.Read(omittedScope,true,false,false,3).Left;
        Check(!p.Advance(double.NaN) && !p.Advance(.5)
            && p.Read(omittedScope,true,false,false,3).Left==before,
            "malformed/non-browser dt never ages protection");
        Check(p.CaptureSnapshot(omittedScope,new JValue(4),false)
            && !p.Read(omittedScope,true,false,false,3).Visible,
            "dead snapshot clears countdown even with flag4");
        object replacement=new object(); var replaced=Scope(2,replacement,8);
        Check(p.CaptureInfo(replaced,false,true,new JValue(1.0))
            && !p.Read(omittedScope,true,false,false,3).Visible
            && p.Read(replaced,true,false,false,3).Visible,
            "same-id same-spawn actor replacement never inherits prior fact");
        p.Remove(2,remote);
        Check(p.Read(replaced,true,false,false,3).Visible,"stale actor removal cannot remove replacement");
        p.Death(replaced);
        Check(!p.Read(replaced,true,false,false,3).Visible,
            "accepted death event immediately retires sprite without inferring immunity");
        p.Remove(2,replacement);
        Check(!p.Read(replaced,true,false,false,3).Visible,"current removal clears owned visual fact");
        var dead=Scope(7,new object());
        Check(p.CaptureInfo(dead,false,false,new JValue(2.5))
            && p.CaptureSnapshot(dead,new JValue(5),false)
            && !p.Read(dead,true,false,false,3).Visible,
            "dead full info duration cannot revive from flag alone without accepted spawn");
        Check(!p.CaptureInfo(Scope(4,new object(),1,2,3,-1),false,true,new JValue(1)),
            "invalid world scope refuses data");
        var unknownRemote=Scope(9,new object());
        Check(!p.CaptureInfo(unknownRemote,false,true,new JValue(double.NaN))
            && p.CaptureSnapshot(unknownRemote,new JValue(5),false)
            && !p.Read(unknownRemote,true,false,false,3).Visible,
            "remote positive flag with nonfinite/missing info duration stays unknown");
        var shortLife=Scope(10,new object());
        Check(p.CaptureInfo(shortLife,false,true,new JValue(0.02))
            && p.Read(shortLife,true,false,false,3).Visible && p.Advance(.05)
            && !p.Read(shortLife,true,false,false,3).Visible,
            "exact frame expiry hides positive duration without HP/shield inference");
        var zero=Scope(11,new object());
        Check(p.CaptureInfo(zero,false,true,new JValue(0))
            && p.CaptureSnapshot(zero,new JValue(5),false)
            && !p.Read(zero,true,false,false,3).Visible,
            "explicit zero duration stays invisible despite protection flag");
        p.Clear();
        Check(p.Count==0 && !p.Read(self,true,false,false,3).Visible,
            "reconnect/world reset clears all protection and elapsed phase");
        Console.WriteLine("PASS total="+passed+" installed Core source checks");
    }
}
