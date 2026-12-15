using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using static Qub3.Native.UtilityObjectPresentation;
static class Checks
{
    static int count;
    static void Eq(bool ok,string description) { count++; if(!ok) throw new Exception(description); }
    static JArray Wall(int team=2) => new JArray("w",7,1,2,3,0,0,1,0,1,0,team,.5);
    static JArray Mine(int team=4,int armed=1) => new JArray("m",7,10,20,30,team,armed);
    static JArray Beacon(int team=2,double hp=.6) => new JArray("b",7,4,5,6,team,hp);
    static JArray Tether() => new JArray("t",11,12);
    static JObject Frame(params JToken[] rows) => new JObject { ["t"]="s",["ts"]=123456,
        ["s"]=new JArray(new JArray(11,1,2,3)),["ob"]=new JArray(rows) };
    static void Main()
    {
        var p=new UtilityObjectPresentation();
        var scope=new Scope(4,55,7); var wrong=new Scope(4,55,8);
        var frame=Frame(Wall(), Mine(), Beacon(), Tether());
        Eq(!p.Replace(frame,scope,true,2) && p.Count==0,"unbound cannot create");
        p.Bind(scope);
        Eq(!p.Replace(frame,scope,false,2) && p.Count==0,"not admitted cannot create");
        Eq(!p.Replace(frame,wrong,true,2) && p.Count==0,"wrong mid denies");
        Eq(!p.Replace(frame,new Scope(5,55,7),true,2),"wrong generation denies");
        Eq(!p.Replace(frame,new Scope(4,56,7),true,2),"wrong epoch denies");
        Eq(p.Replace(frame,scope,true,2) && p.Count==4 && p.PendingBirths==2,"atomic four schema admission");
        Eq(p.TryGet("w7",out var wall) && wall.Type==Kind.Wall && wall.Color==AllyColor
            && wall.Position.X==1 && wall.Normal.Z==1 && wall.Up.Y==1
            && Math.Abs(wall.WallFillOpacity-.18)<1e-9 && wall.WallWireOpacity==.55,
            "source wall plane and team+health opacity");
        Eq(p.TryGet("m7",out var mine) && mine.Color==EnemyMineColor
            && mine.Armed && Math.Abs(mine.MineOpacity(0)-.55)<1e-9,
            "server-visible opponent mine blinking source color");
        Eq(p.TryGet("b7",out var beacon) && beacon.Color==AllyColor
            && Math.Abs(beacon.BeaconOpacity-.72)<1e-9,"source recall health opacity");
        Eq(p.TryGet("t11",out var tether) && tether.To==12 && tether.Color==TetherColor,
            "onObj tether uses from ID key, not global id");
        Eq(p.TryDequeueBirth(out var born) && born.Type==Kind.Wall && born.Color==0x7fd8ff
            && Birth.Size==8 && Birth.Life==.3 && p.TryDequeueBirth(out born)
            && born.Type==Kind.Beacon && born.Color==0x6dffa0 && !p.TryDequeueBirth(out _),
            "only newly created walls and beacons emit source flash");
        var ships=new Dictionary<int,Endpoint>();
        var a=new object(); var b=new object();
        ships[11]=new Endpoint(11,4,scope,a,true,new V3(1,2,3));
        ships[12]=new Endpoint(12,9,scope,b,true,new V3(8,5,2));
        Eq(p.TryTether(tether,ships,out V3 from,out V3 to)
            && from.X==1 && to.X==8,"live accepted tether endpoints");
        ships[12]=new Endpoint(12,9,scope,b,false,new V3(8,5,2));
        Eq(!p.TryTether(tether,ships,out _,out _),"dead target hidden");
        ships[12]=new Endpoint(12,9,wrong,b,true,new V3(8,5,2));
        Eq(!p.TryTether(tether,ships,out _,out _),"stale match target hidden");
        ships.Remove(12);
        Eq(!p.TryTether(tether,ships,out _,out _),"missing/hidden target never inferred");
        var invalid=Frame(Wall(),new JArray("m",8,1,2,3,4,double.NaN));
        Eq(!p.Replace(invalid,scope,true,2) && p.Count==4 && p.PendingBirths==0,
            "one malformed row cannot partially replace or emit flash");
        Eq(!p.Replace(Frame(Wall(),Wall()),scope,true,2) && p.Count==4,
            "duplicate canonical key rejects whole frame");
        Eq(!p.Replace(Frame(new JArray("q",2,1)),scope,true,2),"unknown kind rejects whole frame");
        var bad=Frame(Wall());bad["mid"]=8;
        Eq(!p.Replace(bad,scope,true,2) && p.Count==4,"contradictory optional MID rejected");
        bad=Frame(Wall());bad["ob"]=JValue.CreateNull();
        Eq(!p.Replace(bad,scope,true,2) && p.Count==4,"explicit malformed null is not omission");
        bad=Frame(Wall());bad.Remove("s");
        Eq(!p.Replace(bad,scope,true,2) && p.Count==4,"incomplete snapshot cannot retire objects");
        Eq(!p.Replace(Frame(new JArray("w",7,1,2,3,0,0,1,0,0,1,2,1.01)),scope,true,2),
            "out of range wall health rejected");
        Eq(!p.Replace(Frame(new JArray("w",7,1,2,3,0,0,1,0,0,1,2,.5)),scope,true,2),
            "parallel normal and up rejected");
        Eq(!p.Replace(Frame(new JArray("m",7,1,2,3,2,2)),scope,true,2),
            "mine armed state must be source bit");
        Eq(!p.Replace(Frame(new JArray("t",11)),scope,true,2),"missing tether endpoint rejected");
        var tooMany=new JArray();for(int i=1;i<=Capacity+1;i++)tooMany.Add(new JArray("m",i,1,2,3,2,0));
        bad=Frame();bad["ob"]=tooMany;
        Eq(!p.Replace(bad,scope,true,2) && p.Count==4,"bounded object cap rejects whole frame");
        // Null *property* means no objects in the source server snapshot, not an error.
        bad=Frame();bad.Remove("ob");
        Eq(p.Replace(bad,scope,true,2) && p.Count==0,"omitted ob retires all four kinds");
        Eq(!p.TryTether(tether,ships,out _,out _),"retired tether cannot reuse stale row");
        p.Bind(new Scope(5,56,8));
        Eq(!p.Replace(frame,scope,true,2) && p.Count==0 && p.PendingBirths==0,
            "match bind clears old state and denies old scope");
        Eq(p.Replace(Frame(new JArray("m",9,0,0,0,2,0)),new Scope(5,56,8),true,2)
            && p.TryGet("m9",out mine) && !mine.Armed && mine.MineOpacity(99)==.3,
            "own unarmed mine remains dim");
        Console.WriteLine("PASS "+count+" utility snapshot/source checks");
    }
}
