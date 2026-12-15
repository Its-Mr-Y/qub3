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
        var visuals=new List<Game.OwnGunCommandVisual>();game.OwnGunCommandAccepted+=v=>visuals.Add(v);
        var initial=game.Predictor.State.Copy();
        var fire=new Command {FirePrimary=true,FireAimPrimary=new V3(0,0,-1)};
        game.Step(fire);
        var admitted=game.Predictor.Pending[0];
        var originalWire=admitted.Wire().ToString(Newtonsoft.Json.Formatting.None);
        var expected=initial.Copy();Flight.Advance(expected,admitted);game.World.Collide(expected);
        expected.Skill.Tick(Flight.Step);
        Check(game.Predictor.Sequence==1 && game.Predictor.Pending.Count==1 && admitted.FirePrimary
            && admitted.Wire().ToString(Newtonsoft.Json.Formatting.None)==originalWire,"no command/wire mutation");
        Check((game.Predictor.State.Position-expected.Position).Length<1e-9
            && (game.Predictor.State.Velocity-expected.Velocity).Length<1e-9
            && game.Predictor.State.Skill.Siege==expected.Skill.Siege,"no flight/collision/skill mutation");
        Check(visuals.Count==1 && visuals[0].Current(game)
            && visuals[0].Primary.Result==OwnGunVisualState.Decision.Fired
            && visuals[0].Secondary.Result==OwnGunVisualState.Decision.NotRequested
            && visuals[0].Sequence==1 && visuals[0].Primary.Beam,"real admitted command emits one typed shot");
        Check(Math.Abs(game.OwnGun.Current.HeatPrimary-.038)<1e-8,
            "explicit empty current ship up means heat factor 1 despite account cool3");
        // Awaiting ACK: m.w reanchors before replay; replay must not emit a second shot.
        game.Step(fire);int published=visuals.Count;Check(published==2 && visuals[1].Primary.Result==OwnGunVisualState.Decision.BeamHold,
            "beam hold may only refresh an existing beam; never another Fired");
        var rewind=(JObject)m.DeepClone();rewind["w"]=new JArray(0,0,0,0,0,1,1);
        game.Accept(rewind,2.1);
        Check(visuals.Count==published && game.OwnGun.LastSequence==2
            && Math.Abs(game.OwnGun.Current.HeatPrimary-(.038-.24/60))<1e-8,
            "accepted m.w before replay of two pending commands, no replay emission");
        Check(!visuals[0].Current(game),"new accepted ACK/reanchor retires old witness");
        // Stale, future and malformed ACK never move gameplay ACK or anchor our model.
        var invalid=(JObject)rewind.DeepClone();invalid["ack"]=3;
        var prevAck=game.Predictor.LastAck;game.Accept(invalid,2.2);
        Check(game.Predictor.LastAck==prevAck && game.OwnGun.LastSequence==2,"future ACK rejected before callback");
        // Missing telemetry cannot turn pending prediction into invented base heat.
        var absent=(JObject)rewind.DeepClone();absent.Remove("w");game.Accept(absent,2.3);
        int count=visuals.Count;game.Step(fire);Check(!game.OwnGun.Known && visuals.Count==count,
            "missing m.w refuses speculative fire, even when command is admitted");
        var anchor=(JObject)m.DeepClone();anchor["ack"]=game.Predictor.Sequence;anchor["w"]=new JArray(0,0,0,0,0,1,1);
        game.Accept(anchor,2.4);Check(game.OwnGun.Known && game.OwnGun.LastSequence==game.Predictor.Sequence,
            "fresh matching m.w recovers after absent sample");
        // Explicit wrong MID and a mismatched private actor each refuse prediction.
        var wrong=(JObject)anchor.DeepClone();wrong["mid"]=game.MatchMid+1;
        game.Accept(wrong,2.5);Check(!game.OwnGun.Known,"wrong explicit MID refuses gun anchor");
        game.Accept(anchor,2.6);var own=game.Ships[you];game.Ships[you]=new RemoteShip{Id=you};
        count=visuals.Count;game.Step(fire);Check(visuals.Count==count,"dictionary actor replacement cannot mint visuals");
        game.Ships[you]=own;
        // Legacy e.lo without MID: current private actor/world binds effective
        // weapon + ship up; an explicit contradictory MID must never rebind.
        var lo=(JObject)ship["lo"].DeepClone();lo["wep"]="kinetic";
        var refit=new JObject { ["t"]="e",
            ["e"]=new JArray { new JArray("lo",you,lo,new JObject { ["cool"]=3 }) } };
        game.Accept(refit,3);Check(!game.OwnGun.Known && !visuals[0].Current(game),"refit retires model and old visuals");
        anchor["ack"]=game.Predictor.Sequence;game.Accept(anchor,3.1);
        count=visuals.Count;game.Step(fire);
        Check(visuals.Count==count+1 && visuals.Last().Primary.WeaponKey=="kinetic"
            && Math.Abs(game.OwnGun.Current.HeatPrimary-(.05*.76))<1e-8,
            "new effective refit and current ship cool3 only after fresh m.w");
        // Existing source tool admission must never become gun fire.
        var tool=new Command {MiningTool=true,FirePrimary=true};
        count=visuals.Count;game.Step(tool);
        Check(visuals.Count==count && !game.Predictor.Pending.Last().FirePrimary,
            "denied mining tool is not silently reinterpreted as a shot");
        var malformed=(JObject)anchor.DeepClone();malformed["ack"]=game.Predictor.Sequence;
        malformed["w"]=new JArray(2,0,0,0,0,1,1); // legacy readout accepts; gun bridge does not
        game.Accept(malformed,3.15);
        Check(game.Weapons.Known && !game.OwnGun.Known,
            "bad gun heat refuses bridge without moving authoritative readout policy");
        var newLoadout=(JObject)lo.DeepClone();
        var badUp=new JObject { ["cool"]="3" };
        game.Accept(new JObject { ["t"]="e",["mid"]=game.MatchMid,
            ["e"]=new JArray { new JArray("lo",you,newLoadout,badUp) } },3.16);
        anchor["ack"]=game.Predictor.Sequence;game.Accept((JObject)anchor.DeepClone(),3.17);
        Check(!game.OwnGun.Known,"malformed ship cool refuses bridge, not account/profile fallback");
        game.Accept(new JObject { ["t"]="e",["mid"]=game.MatchMid,
            ["e"]=new JArray { new JArray("lo",you,newLoadout,new JObject { ["cool"]=2.9 }) } },3.18);
        game.Accept((JObject)anchor.DeepClone(),3.19);
        Check(game.OwnGun.Known,"explicit numeric ship cool uses source cleanUp floor (2.9 -> 2)");
        game.Step(fire);
        Check(Math.Abs(game.OwnGun.Current.HeatPrimary-(.05*.84))<1e-8,
            "current ship cool 2.9 floor2 gives .84, not profile level3");
        // Explicit death and generation retirement, without any renderer/echo suppression.
        game.Accept(new JObject { ["t"]="e",["mid"]=game.MatchMid,
            ["e"]=new JArray { new JArray("k",1,you) } },3.2);
        count=visuals.Count;game.Step(fire);
        Check(visuals.Count==count && !game.OwnGun.Known && !visuals.Last().Current(game),
            "death retires gun model and denies commands");
        // An accepted world leave retires even a fresh anchor. No renderer registry exists.
        game.Accept(new JObject { ["t"]="left" },3.3);
        Check(!game.OwnGun.Known && !visuals.Last().Current(game),"world leave retires the old ship facts and witness");
        var missingUp=(JObject)match.DeepClone();missingUp["mid"]=game.MatchMid+1;
        ((JObject)((JArray)missingUp["ships"]).First(x=>(int)x["id"]==you)).Remove("up");
        long priorEpoch=game.WorldEpoch;
        game.Accept(missingUp,3.4);
        Check(game.WorldEpoch>priorEpoch && !game.OwnGun.Known,
            "next world/life never reuses earlier current-ship heat or visual witness");
        game.Accept(new JObject { ["t"]="nw",["begin"]=true,["mid"]=game.MatchMid,
            ["mode"]="hub",["sector"]="hub",["bound"]=3300,["voxelSize"]=1.5,
            ["torus"]=new JObject { ["R"]=81,["r"]=13 },["gates"]=new JArray(),
            ["clouds"]=new JArray(),["bodyCount"]=0,["voxelIntegers"]=0 },3.5);
        game.Accept(new JObject { ["t"]="nw",["end"]=true,["mid"]=game.MatchMid },3.51);
        game.Accept((JObject)m.DeepClone(),3.6);
        count=visuals.Count;game.Step(fire);
        Check(game.Playing && !game.OwnGun.Known && visuals.Count==count,
            "missing ship up object refuses even a valid m.w and real new fire command");
        session.Generation=2;game.Pump(4);
        Check(!game.OwnGun.Known && !visuals.Last().Current(game),"new generation retires all old witnesses");
        Console.WriteLine("PASS actual Game + Predictor own-gun bridge: "+checks+" assertions; no socket/player/renderer");
    }
}
