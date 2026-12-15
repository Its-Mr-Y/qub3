// Actual Game/World/Core receive test; recorded disposable source envelopes and deliberately
// synthetic tiny asteroid + scoped v1.10 MID mutations, never a network/server fixture.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Program
{
    static int checks;
    static void Check(bool ok, string why) { checks++; if (!ok) throw new Exception(why); }
    static JObject Clone(JObject x) => (JObject)x.DeepClone();
    static void Main(string[] args)
    {
        var trace=(JArray)JObject.Parse(File.ReadAllText(args[0]))["trace"];
        JObject Frame(string t) => Clone((JObject)trace.First(x => (string)x["message"]?["t"] == t)["message"]);
        var station=(JArray)JObject.Parse(File.ReadAllText(args[1]))["frames"];
        var welcome=Clone((JObject)station.First(x => (string)x["message"]?["t"] == "welcome")["message"]);
        welcome["protocol"]=JObject.Parse("{\"name\":\"qub3-native\",\"major\":1,\"minor\":10,\"features\":[\"hub-flight\",\"account-cookie\",\"world-chunks\",\"ack-replay\",\"hub-docking\",\"hub-services\",\"sector-travel\",\"combat-fire\",\"skill-requests\",\"fishing-intent\",\"mining-intent\",\"sector-social\",\"competitive-match\",\"salvage-intent\"]}");
        welcome["protocol"]["catalogHash"]=VerifiedFitCatalog.Hash;
        welcome["chatDisabled"]=false;
        using var session=new Session("http://127.0.0.1:1",10); // never Connect
        session.Generation=1;session.Connected=true;
        var game=new Game(session, VerifiedFitCatalog.Hash); game.Pump(0);
        game.Accept(welcome,0); Check(game.MiningSupported && game.CombatFireSupported,"actual version10 negotiation");
        var cuts=new List<MiningHarvestCut>();var blasts=new List<Game.AcceptedProjectileBlast>();
        game.MiningHarvestAccepted+=cuts.Add; game.ProjectileBlastAccepted+=blasts.Add;
        var match=Frame("match");int you=(int)match["you"];
        match["mode"]=match["sector"]="haven";match["mid"]=77;match["mined"]=new JArray();
        match["nativeFlight"]["free"]=0;match["nativeFlight"]["hub"]=false;
        match["wrecks"]=new JArray();
        game.Accept(match,1);
        var begin=Frame("nw"); begin["mid"]=77;begin["mode"]=begin["sector"]="haven";
        begin["clouds"]=new JArray();begin["bodyCount"]=1;begin["voxelIntegers"]=8;
        game.Accept(begin,1.1);
        game.Accept(new JObject { ["t"]="nw",["mid"]=77,["body"]=new JObject {
            ["id"]=0,["kind"]="voxels",["sourceKind"]="asteroid",["sourceId"]=4,
            ["voxelIntegers"]=8,["tint"]=0,["p"]=new JArray(100,20,30),["r"]=2 } },1.11);
        game.Accept(new JObject { ["t"]="nw",["mid"]=77,["id"]=0,["offset"]=0,
            ["vox"]=new JArray(2,-1,3,2,0,0,0,0) },1.12);
        // Loading vx changes authoritative pending edit, but may never publish feedback.
        var vx=(JArray)new JArray("vx",4,0,you);
        JObject Event(JArray e, int? mid=77) { var m=new JObject { ["t"]="e", ["e"]=new JArray { e } };
            if (mid.HasValue) m["mid"]=mid.Value; return m; }
        game.Accept(Event(vx),1.13);
        Check(cuts.Count==0 && !game.World.Ready,"loading edit does not publish a cut");
        game.Accept(new JObject { ["t"]="nw",["mid"]=77,["end"]=true },1.14);
        var state=Frame("m");state["ack"]=0;state["nativeFlight"]["free"]=0;state["nativeFlight"]["hub"]=false;
        game.Accept(state,1.15);
        Check(game.World.Edits.TryGetField(4,out var field),"authoritative field exists");
        Check(game.Playing && game.World.Ready && field.IsRemoved(0),"loaded world applies previous edit without new event");
        game.Accept(Event(vx),1.16);Check(cuts.Count==0,"loading edit duplicate no feedback");
        var vr=new JArray("vr",4,0);game.Accept(Event(vr),1.17);
        Check(cuts.Count==0 && !field.IsRemoved(0),"restore never publishes cut");
        var noMid=Event(vx,null);game.Accept(noMid,1.18);
        Check(cuts.Count==0 && field.IsRemoved(0),"unMID legacy vx changes world but cannot mint scoped cut");
        game.Accept(Event(vr),1.19);
        var wrong=Event(vx,78);game.Accept(wrong,1.2);
        Check(cuts.Count==0 && field.IsRemoved(0),"contradictory-MID vx cannot publish scoped cut");
        game.Accept(Event(vr),1.21);
        var before=game.World.WriterWitness;
        game.Accept(Event(vx),1.22);
        Check(cuts.Count==1 && field.IsRemoved(0) && !ReferenceEquals(before,game.World.WriterWitness),
            "real changed World.Mine publishes one typed cut");
        var cut=cuts[0];var body=game.World.Bodies[0];
        Check(cut.MinerId==you && cut.OwnMiner && cut.Material==2 && cut.FieldId==4 && cut.VoxelIndex==0
            && Math.Abs(cut.WorldPoint.X-((double)100+2*1.5))<1e-9
            && Math.Abs(cut.WorldPoint.Y-(20-1.5))<1e-9 && Math.Abs(cut.WorldPoint.Z-34.5)<1e-9
            && ReferenceEquals(cut.WorldIdentity,game.World) && ReferenceEquals(cut.FieldIdentity,body.Field)
            && ReferenceEquals(cut.WriterWitness,game.World.WriterWitness),
            "pre-removal packed xyz/material, current body center, exact current writer");
        game.Accept(Event(vx),1.23);Check(cuts.Count==1,"duplicate same cell refused");
        // Out-of-range is already a fatal strict-sector parser error; never feed it into
        // this continuing positive case or weaken the existing fail-closed validator.
        game.Accept(Event(new JArray("vr",4,1)),1.25);
        game.Accept(Event(new JArray("vx",4,1,you+101)),1.26);
        Check(cuts.Count==2 && !cuts[1].OwnMiner && cuts[1].MinerId==you+101
            && cuts[1].Material==0,"remote miner from typed event, no own sound guess");
        game.Accept(Event(new JArray("b",0,11,22,33,4),null),1.27);
        game.Accept(Event(new JArray("b",0,11,22,33,4),78),1.28);
        game.Accept(Event(new JArray("b",0,11,22,33,0)),1.29);
        game.Accept(Event(new JArray("b",0,11,22,33,"4")),1.3);
        game.Accept(Event(new JArray("b",0,11,22,33,double.NaN)),1.31);
        Check(blasts.Count==0,"unMID/wrongMID/invalid blast radius refused");
        game.Accept(Event(new JArray("b",0,11,22,33,4)),1.32);
        Check(blasts.Count==1 && blasts[0].Radius==4 && blasts[0].Point.X==11
            && blasts[0].Generation==game.Generation && blasts[0].Epoch==game.WorldEpoch
            && blasts[0].Mid==game.MatchMid && ReferenceEquals(blasts[0].WorldIdentity,game.World),
            "accepted b point/radius retained from same receive lease, not ImpactSound");
        // Optional host failure cannot undo an already authoritative world mutation.
        game.Accept(Event(new JArray("vr",4,1)),1.33);
        Action<MiningHarvestCut> badCut = _ => throw new InvalidOperationException("synthetic renderer failure");
        game.MiningHarvestAccepted += badCut;
        game.Accept(Event(new JArray("vx",4,1,you)),1.34);
        game.MiningHarvestAccepted -= badCut;
        Check(field.IsRemoved(1) && cuts.Count==3,"optional mining callback cannot reject changed world");
        Action<Game.AcceptedProjectileBlast> badBlast = _ => throw new InvalidOperationException("synthetic visual failure");
        game.ProjectileBlastAccepted += badBlast;
        game.Accept(Event(new JArray("b",0,11,22,33,2)),1.35);
        game.ProjectileBlastAccepted -= badBlast;
        Check(blasts.Count==2,"optional blast callback cannot reject admitted sound/visual");
        bool fatalIndex=false;
        try { game.Accept(Event(new JArray("vx",4,999,you)),1.36); }
        catch (InvalidOperationException) { fatalIndex=true; }
        Check(fatalIndex && cuts.Count==3,"strict out-of-range parser still refuses, no visual bypass");
        game.Accept(new JObject { ["t"]="left" },2);
        game.Accept(Event(new JArray("b",0,11,22,33,4)),2.01);
        Check(blasts.Count==2 && cuts.Count==3,"left retires blasts and cuts");
        Console.WriteLine("PASS actual compiled Game mining/blast: "+checks+" assertions, synthetic scoped 1.10 voxel + immutable recorded envelopes; no server/player");
    }
}
