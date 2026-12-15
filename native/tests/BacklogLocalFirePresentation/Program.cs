using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Program
{
    static int checks;
    static void Check(bool value, string reason) { checks++; if (!value) throw new Exception(reason); }
    static void Main(string[] args)
    {
        var trace=(JArray)JObject.Parse(File.ReadAllText(args[0]))["trace"];
        JObject Frame(string type) => (JObject)trace.Select(x=>x["message"]).First(x=>(string)x["t"]==type).DeepClone();
        // Existing offline recorded shapes; opt in the source's REAL 1.4 capability,
        // with explicit fixture fields required by the current 1.3 flight parser.
        using var session=new Session("http://127.0.0.1:1",4); // never Connect/serve/API
        session.Generation=1;session.Connected=true;
        var game=new Game(session);game.Pump(0);
        var welcome=Frame("welcome");welcome["protocol"]["minor"]=4;
        welcome["protocol"]["features"]=new JArray("hub-flight","account-cookie","world-chunks",
            "ack-replay","sector-travel","combat-fire");
        if (welcome["prof"]["up"] is JObject accountUp) accountUp["cool"]=3;
        game.Accept(welcome,0);
        var match=Frame("match");int you=(int)match["you"];
        var ship=(JObject)((JArray)match["ships"]).First(x=>(int)x["id"]==you);
        ship["up"]=new JObject(); // ranked/practice effective up even when account cool=3
        match["sector"]="hub";match["nativeFlight"]["free"]=0;
        game.Accept(match,1);
        // Current protocol requires declared world counts; an EMPTY test world
        // avoids inventing an old recording's missing source identities/chunks.
        game.Accept(new JObject { ["t"]="nw",["begin"]=true,["mid"]=game.MatchMid,
            ["mode"]="hub",["sector"]="hub",["bound"]=3300,["voxelSize"]=1.5,
            ["torus"]=new JObject { ["R"]=81,["r"]=13 },["gates"]=new JArray(),
            ["clouds"]=new JArray(),["bodyCount"]=0,["voxelIntegers"]=0 },1.1);
        game.Accept(new JObject { ["t"]="nw",["end"]=true,["mid"]=game.MatchMid },1.2);
        Check(game.World.Ready && game.CombatFireSupported && game.LocalAlive,"real world and combat admission");
        var m=Frame("m");m["nativeFlight"]["free"]=0;
        game.Accept((JObject)m.DeepClone(),2);
        Check(game.Playing && game.OwnGun.Known && game.OwnGun.LastAcceptedAck==0,"m.w anchored at real first accepted ACK");
        var policy = new LocalFirePresentation();
        double clock = 2.01;
        var published = new List<Game.OwnGunCommandVisual>();
        int actualBorn=0;
        game.OwnGunCommandAccepted += record => {
            Check(record.Current(game),"birth witness must be current inside callback");
            published.Add(record);
            actualBorn += policy.Accept(game,record,clock);
        };
        var fire=new Command {FirePrimary=true,FireAimPrimary=new V3(0,0,-1)};
        game.Step(fire);
        Check(published.Count==1 && actualBorn==1 && policy.BeamCount==1
            && policy.BoltCount==0 && policy.GetBeam(0).SideOffset>0,"first committed laser creates one active beam");
        Check(published[0].Primary.MayDraw && published[0].Primary.WeaponKey=="laser"
            && SourceProjectileVisualPolicy.Admit(published[0].Primary),"source laser facts match actual typed command");
        clock=2.02;
        game.Step(fire);
        Check(published.Count==2 && !published[1].Primary.MayDraw
            && published[1].Primary.MayRefreshHeldBeam && actualBorn==1 && policy.BeamCount==1,
            "held beam refreshes but never mints a second birth");
        policy.Sync(game,2.191);
        Check(policy.BeamCount==0 && policy.Accept(game,published[1],2.192)==0
            && policy.BeamCount==0,"expired beam cannot be resurrected by stale hold");
        clock=2.193;game.Step(fire);
        Check(published.Last().Primary.MayRefreshHeldBeam && actualBorn==1
            && policy.BeamCount==0,"fresh held command cannot create an expired beam");
        var anchor=(JObject)m.DeepClone();anchor["ack"]=game.Predictor.Sequence;
        anchor["w"]=new JArray(0,0,0,0,0,1,1);
        game.Accept(anchor,2.2);
        Check(!published[0].Current(game) && policy.Accept(game,published[0],2.21)==0,
            "new ACK retires birth witness, not born projectile lease");
        var lo=(JObject)ship["lo"].DeepClone();lo["wep"]="kinetic";
        game.Accept(new JObject { ["t"]="e",["e"]=new JArray {
            new JArray("lo",you,lo,new JObject { ["cool"]=0 }) } },2.3);
        Check(policy.BeamCount==0,"refit refuses old laser beam");
        anchor["ack"]=game.Predictor.Sequence;game.Accept((JObject)anchor.DeepClone(),2.4);
        clock=2.5;game.Step(fire);
        Check(actualBorn==2 && policy.BoltCount==1
            && published.Last().Primary.WeaponKey=="kinetic"
            && Math.Abs(policy.GetBolt(0).Life-.68)<1e-12,
            "real accepted current kinetic shot creates one source-lifetime bolt");
        var bolt=policy.GetBolt(0);
        anchor["ack"]=game.Predictor.Sequence;game.Accept((JObject)anchor.DeepClone(),2.55);
        policy.Sync(game,2.56);
        Check(!published.Last().Current(game) && policy.BoltCount==1
            && policy.GetBolt(0).Muzzle.X==bolt.Muzzle.X,
            "ordinary accepted ACK revision cannot erase a born bolt");
        int count=published.Count;
        game.Step(new Command { MiningTool=true,FirePrimary=true });
        Check(published.Count==count && policy.BoltCount==1,
            "tool-denied command does not mint fire or delete existing born bolt");
        policy.Sync(game,3.181);
        Check(policy.BoltCount==0,"born bolt expires at source lifetime");
        Check(!policy.EchoSuppressionEnabled && !SourceProjectileVisualPolicy.SuppressReceivedEcho(
            true,true,true,false),"no sequence/spawn on own server echo: preserve accepted f/bz");
        // Wrong generation and death retire old world/actor/life, not merely the ACK.
        anchor["ack"]=game.Predictor.Sequence;game.Accept((JObject)anchor.DeepClone(),3.19);
        clock=3.2;game.Step(fire);
        Check(policy.BoltCount==1,"fresh admission creates a second born kinetic bolt");
        session.Generation=2;policy.Sync(game,3.21);
        Check(policy.BeamCount==0 && policy.BoltCount==0,"generation reset clears live renderer scope");
        Console.WriteLine("PASS source local fire lifecycle: "+checks+" assertions; offline recorded input, no socket/player/Unity");
    }
}
