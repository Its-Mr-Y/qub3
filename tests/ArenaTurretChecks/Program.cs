using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

// Installed all-Core (not a standalone model) vs executed unchanged original JS.
static class Program
{
    static int count;
    static string oraclePath;
    static void Need(bool ok, string label) { count++; if (!ok) throw new Exception(label); }
    static void Close(double actual, double expected, string label)
    { Need(Math.Abs(actual - expected) < 1e-7 * Math.Max(1, Math.Abs(expected)), label + ": " + actual + " != " + expected); }
    static void Reject(Action action, string label)
    {
        bool rejected = false; try { action(); } catch (FormatException) { rejected = true; }
        Need(rejected, label);
    }
    static JObject Start(int mid) => new JObject
    {
        ["mode"]="dom",["ships"]=new JArray(new JObject {["id"]=7,["team"]=0},
            new JObject {["id"]=9,["team"]=1}), ["goal"]=300,["time"]=480,
        ["sc"]=new JArray(0,0),["cd"]=10,
        ["bc"]=new JArray(new JArray(-1,0,0),new JArray(-1,0,0),new JArray(-1,0,0)),
        ["mid"]=mid
    };
    static JObject Snap(int mid, JToken turrets, int ts = 1000)
    { var s=new JObject { ["mid"]=mid,["ts"]=ts,["sc"]=new JArray(2,3),["tm"]=47,["cd"]=0,
        ["bc"]=new JArray(new JArray(-1,0,0),new JArray(-1,0,0),new JArray(-1,0,0)) };
      if(turrets!=null)s["tu"]=turrets; return s; }
    static JObject Result(int mid) => new JObject { ["mid"]=mid,["mode"]="dom",["res"]=1,
        ["d"]=6,["cr"]=50,["practice"]=true,["skirmish"]=false,["forfeit"]=false,
        ["trial"]=JValue.CreateNull(),["sc"]=new JArray(300,200),
        ["prof"]=new JObject {["rating"]=1000,["credits"]=900,
            ["cargo"]=new JObject(),["vault"]=new JObject(),["tradeSeq"]=0},
        ["rows"]=new JArray(new JObject {["id"]=7,["team"]=0,["name"]="Disposable",
            ["human"]=true,["k"]=2,["a"]=0,["d"]=1,["c"]=0,["dmg"]=1200}) };
    static JArray Rows(params JToken[] rows) { var a=new JArray(); foreach(var row in rows)a.Add(row); return a; }
    static JArray Row(int id,int owner,int team,double hp,double time,int x=0) =>
        new JArray(id,x,0,0,team,hp,time,owner);
    static RemoteShip Actor(int id,int team,int generation,long epoch,int mid,int spawn) => new RemoteShip
    { Id=id,Team=team,ScopeGeneration=generation,ScopeWorldEpoch=epoch,ScopeMid=mid,ScopeSpawn=spawn };
    static void Original(JObject source)
    {
        var c=(JObject)source["sourceConstants"];
        Close(ArenaTurretPresentation.Lifetime,(double)c["turT"],"original turret lifetime");
        Close(ArenaTurretPresentation.RepairRadius,(double)c["turHr"],"original ally repair radius");
        Need((double)c["turHp"]==500,"source server health denominator (no client damage authority)");
        var g=(JObject)source["geometry"];
        Close(ArenaTurretPresentation.BaseWidth,(double)g["base"]["width"],"original base width");
        Close(ArenaTurretPresentation.BaseHeight,(double)g["base"]["height"],"original base height");
        Close(ArenaTurretPresentation.CoreWidth,(double)g["core"]["width"],"original core width");
        Close(ArenaTurretPresentation.CoreHeight,(double)g["core"]["height"],"original core height");
        Close(ArenaTurretPresentation.BarrelWidth,(double)g["barrel"]["width"],"original barrel width");
        Close(ArenaTurretPresentation.BarrelDepth,(double)g["barrel"]["depth"],"original barrel depth");
        Close(ArenaTurretPresentation.BarrelOffset,(double)g["barrelZ"],"original barrel offset; Unity reflects Z");
        Close(ArenaTurretPresentation.HeadHeight,(double)g["headY"],"original head height");
        Close(ArenaTurretPresentation.LegWidth,(double)g["legs"][0]["dimensions"]["width"],"original leg width");
        Close(ArenaTurretPresentation.LegDepth,(double)g["legs"][0]["dimensions"]["depth"],"original leg depth");
        foreach(JObject leg in (JArray)g["legs"])
        {
            Close(Math.Abs((double)leg["position"][0]),ArenaTurretPresentation.LegOffset,"original leg x offset");
            Close((double)leg["position"][1],ArenaTurretPresentation.LegHeight,"original leg height");
            Close(Math.Abs((double)leg["position"][2]),ArenaTurretPresentation.LegOffset,"original leg z offset");
        }
        Close((double)g["repair"]["radius"],ArenaTurretPresentation.RepairRadius,"source sphere geometry");
        Close((double)g["repairOpacity"],ArenaTurretPresentation.RepairOpacity,"source alpha (runtime additive approximation)");
        Need((int)g["repair"]["widthSegments"]==24 && (int)g["repair"]["heightSegments"]==16,"original repair sphere tessellation");
        Need((string)g["teamColor"]=="3ee8d2" && (bool)g["repairOnlyAllies"],"original source ally team core and field");
        foreach(JObject marker in (JArray)source["markers"])
        {
            if ((string)marker["shape"] != "square")continue;
            double x=(double)marker["x"] + (double)marker["w"]*.5;
            double worldX = x==640 ? 0 : 8;
            double distance=Math.Sqrt(2500+worldX*worldX);
            Close(ArenaTurretPresentation.MarkerSize(distance),(double)marker["w"],"original projected square size");
            Need((double)marker["lineWidth"]==1.4,"source stroked square width");
        }
        Need((string)source["team0"]["center"]["heading"]=="Victory"
            && (double)source["team0"]["over"]==1
            && (string)source["team1"]["center"]["heading"]=="Defeat"
            && (double)source["team1"]["over"]==0
            && (double)source["team1"]["center"]["seconds"]==3
            && (double)source["draw"]["over"]==.5
            && (string)source["draw"]["center"]["heading"]=="Draw",
            "executed original G.over and center writer for both teams");
    }
    static void Admission()
    {
        var ships = new Dictionary<int,RemoteShip> { [7]=Actor(7,0,4,31,12,1),[9]=Actor(9,1,4,31,12,3) };
        var state=new CompetitiveMatchState();state.Reset(4);
        Need(state.Phase==CompetitiveMatchState.SourcePhase.Unknown && state.Turrets==null && !state.OverOutcome.HasValue,
            "unadmitted phase/tu unknown, not inferred from Finished null");
        state.Begin(Start(12),4,31,12,7);
        Need(state.Phase==CompetitiveMatchState.SourcePhase.Active && state.Turrets.Count==0 && !state.OverOutcome.HasValue,
            "original startMatch clears G.tur and writes G.over exactly null");
        var eventTu=new JArray("tu",21,7,0,0,0);
        state.Event(eventTu,3,31,12,ships); state.Event(eventTu,4,32,12,ships); state.Event(eventTu,4,31,13,ships);
        Need(state.Turrets.Count==0,"event from other connection/world/MID never becomes a turret");
        state.Event(eventTu,4,31,12,ships);
        Need(state.Turrets.Count==1 && state.Turrets[0].Owner==7 && state.Turrets[0].Team==0
            && state.Turrets[0].Health==1 && state.Turrets[0].Seconds==20,
            "original tu event supplies actual server position/owner and source initial hp/timer");
        state.Event(new JArray("tu",21,7,100,0,0),4,31,12,ships);
        Need(state.Turrets[0].Position.X==0,"duplicate event must not reset original turret pose");
        var firstTurret=state.Turrets[0];
        Need(ArenaTurretPresentation.CurrentOwner(firstTurret,ships,4,31,12)
            && !ArenaTurretPresentation.CurrentOwner(firstTurret,ships,3,31,12)
            && !ArenaTurretPresentation.CurrentOwner(firstTurret,ships,4,32,12)
            && !ArenaTurretPresentation.CurrentOwner(firstTurret,ships,4,31,13),
            "exact owner instance/spawn and generation/world/MID gate");
        Need(!ArenaTurretPresentation.CurrentOwner(firstTurret, MakeGame(ships[7],state)),
            "unrelated Game scope cannot accept a raw turret state");
        var real = Snap(12,Rows(Row(21,7,0,.375,8.2),Row(22,9,1,.75,12.1,8)));
        state.Snapshot(real,4,31,ships);
        Need(state.Turrets.Count==2 && state.Turrets[0].Health==.375 && state.Turrets[1].Seconds==12.1
            && state.Turrets[1].Position.X==8 && state.TurretSourceMilliseconds==1000,
            "typed snapshot updates source turret positions, owner, team, health and time");
        var expected=(JArray)JObject.Parse(File.ReadAllText(oraclePath))["markers"];
        for (int i=0; i<2; i++)
        {
            var turret=state.Turrets[i];var box=(JObject)expected[i*3];
            var bar=(JObject)expected[i*3+1];var label=(JObject)expected[i*3+2];
            Close((double)bar["w"],(double)box["w"]*turret.Health,
                "executed drawTurrets hp fill uses actual normalized tu health");
            Need((string)label["text"]=="TURRET "+Math.Ceiling(turret.Seconds)+"s"
                && (string)box["color"]==(turret.Team==state.Team?"#3ee8d2":"#ff5a4c"),
                "executed drawTurrets timer ceil and own/opponent colors");
        }
        double first=state.Turrets[0].Seconds;
        var old=Snap(12,Rows(Row(21,7,0,1,15,500)),999);
        state.Snapshot(old,4,31,ships);
        Need(state.Turrets[0].Seconds==first && state.Score0==2,"stale source ts never overwrites later snapshot facts");
        var wrongMid=Snap(13,new JArray(new JArray(21,0,0,0,"bad",1,1,7)),1200);
        state.Snapshot(wrongMid,4,31,ships);
        state.Snapshot(wrongMid,4,32,ships);
        state.Snapshot(wrongMid,3,31,ships);
        Need(state.Turrets.Count==2,"stale MID/world/generation refused before parsing payload");
        foreach(var bad in new JToken[] {
            new JArray(new JArray(21,0,0,0,0,.3,2)), Rows(Row(21,7,2,.3,2)),
            Rows(Row(21,7,0,1.5,2)), Rows(Row(21,7,0,.3,21)),
            Rows(Row(21,7,0,.3,2),Row(21,7,0,.3,2)),
            new JArray(new JArray(21,"0",0,0,0,.3,2,7)),
            new JArray(new JArray(21,0,0,0,0,.3,2,-1)),
            new JArray(new JArray(21,0,0,0,0,.3,2,7,88)),
            JValue.CreateNull() })
        {
            var packet=Snap(12,bad,1001);
            Reject(()=>state.Snapshot(packet,4,31,ships),"malformed turret snapshot must be atomic");
            Need(state.Turrets.Count==2 && state.TurretSourceMilliseconds==1000 && state.Score0==2,
                "bad turret row cannot partly advance score/time/turret clock");
        }
        var unclocked=Snap(12,Rows(Row(21,7,0,.3,1)));unclocked.Remove("ts");
        Reject(()=>state.Snapshot(unclocked,4,31,ships),"unclocked turret row refused");
        var orphan=Snap(12,Rows(Row(21,99,0,.3,1)),1002);
        state.Snapshot(orphan,4,31,ships);
        Need(state.Turrets.Count==0,"unknown owner does not infer turret team/actor");
        state.Snapshot(Snap(12,Rows(Row(22,9,1,.75,12.1,8)),1003),4,31,ships);
        Need(state.Turrets.Count==1,"current owner row admitted after orphan");
        var oldOwner=state.Turrets[0];ships[9].ScopeSpawn++;
        Need(!ArenaTurretPresentation.CurrentOwner(oldOwner,ships,4,31,12),"respawn invalidates previous owner spawn");
        ships[9]=Actor(9,1,4,31,12,4);
        Need(!ArenaTurretPresentation.CurrentOwner(oldOwner,ships,4,31,12),
            "same id/new actor replacement not the old turret owner");
        var tx=new JArray("tx",22,0);state.Event(tx,4,31,12,ships);
        Need(state.Turrets.Count==0,"accepted tx removes turret immediately");
        state.Event(new JArray("over",1),4,32,12,ships);
        state.Event(new JArray("over",1),4,31,11,ships);
        Need(state.Phase==CompetitiveMatchState.SourcePhase.Active,"wrong epoch/MID cannot set G.over");
        foreach(var invalid in new JArray[] { new JArray("over"),new JArray("over","1"),
            new JArray("over",true),new JArray("over",.3),new JArray("over",1,0) })
        {
            Reject(()=>state.Event(invalid,4,31,12,ships),"malformed over outcome withheld");
            Need(state.Phase==CompetitiveMatchState.SourcePhase.Active,"bad over cannot update phase");
        }
        // Missing tu in an accepted source snap() means the original returned undefined
        // because there are no turrets; never leave a previous actor's turret visible.
        state.Snapshot(Snap(12,null,1004),4,31,ships);
        Need(state.Turrets!=null && state.Turrets.Count==0 && state.TurretSourceMilliseconds==1004,
            "source snapshot omission clears previous turret rows, not an origin turret");
        state.Event(new JArray("over",1),4,31,12,ships);
        Need(state.Phase==CompetitiveMatchState.SourcePhase.Over && state.OverOutcome==1,
            "only accepted server over writes G.over and source center outcome");
        state.Event(new JArray("over",0),4,31,12,ships);
        Need(state.OverOutcome==1,"duplicate over cannot rewrite accepted phase");
        var wrongEnd=Result(13);Need(!state.End(wrongEnd,4,31) && state.Phase==CompetitiveMatchState.SourcePhase.Over,
            "stale end never retires current phase");
        Need(state.End(Result(12),4,31) && state.Phase==CompetitiveMatchState.SourcePhase.Finished
            && !state.OverOutcome.HasValue && state.Turrets==null && state.Finished!=null,
            "accepted end retires over and all turret world metadata");
        state.Event(eventTu,4,31,12,ships);
        Need(state.Turrets==null,"late tu event cannot resurrect finished scope");
        state.Begin(Start(14),4,32,14,7);
        Need(state.Phase==CompetitiveMatchState.SourcePhase.Active && state.Turrets.Count==0,
            "new MID resets old over/turrets; no result absence heuristic");
        state.Event(new JArray("over",.5),4,32,14,ships);
        Need(state.Phase==CompetitiveMatchState.SourcePhase.Over && state.OverOutcome==.5,
            "accepted draw remains a distinct exact source outcome");
        state.Begin(Start(15),4,33,15,7);
        Need(state.Phase==CompetitiveMatchState.SourcePhase.Active && !state.OverOutcome.HasValue,
            "next accepted match clears draw without inferring from missing Finished");
        state.RequestLeave();state.Event(new JArray("over",0),4,33,15,ships);
        Need(state.Phase==CompetitiveMatchState.SourcePhase.Active && !ArenaPresentation.CanShow(
            state,4,33,15,"dom",true,true,true,false),
            "pending leave suppresses arena phase, turret and source HUD");
        state.Abandon();Need(state.Turrets==null && state.Phase==CompetitiveMatchState.SourcePhase.Unknown,
            "leave must not synthesize a new match phase");
        state.Reset(5);Need(state.Turrets==null && state.Phase==CompetitiveMatchState.SourcePhase.Unknown,
            "generation reset clears all presentation scope");
    }
    static Game MakeGame(RemoteShip actor,CompetitiveMatchState state)
    {
        // Deliberately unwelcomed/unready Game; proves free-floating match state
        // is insufficient for authoritative world presentation.
        var session=new Session("http://127.0.0.1:1",9);
        var game=new Game(session);
        game.Ships[actor.Id]=actor;
        Need(!ArenaTurretPresentation.CanShow(state,game,false),"no admitted Game/world/session never presents turret");
        session.Dispose();return game;
    }
    static JObject Ship(int id, int team) => new JObject
    {
        ["id"]=id,["team"]=team,["sp"]=1,["name"]=id==7?"Own":"Other",["human"]=id==7,
        ["lo"]=new JObject {["hull"]="fighter",["wep"]="laser",["wep2"]="rocket",["shd"]="adaptive"},
        ["p"]=new JArray(0,0,600),["q"]=new JArray(0,0,0,1),["v"]=new JArray(0,0,0),
        ["thr"]=0,["alive"]=true
    };
    static JArray ShipRow(int id) => new JArray(id,0,0,600,0,0,0,1,0,0,0,500,100,1,0,0,0,0,0,0,0,0);
    static void GameIngress(int minor)
    {
        // Real Game/Pump and shipping session generation, but *no transport*.
        // Every packet is disposable in-memory; no account/server/socket.
        using var session=new Session("http://127.0.0.1:1",minor) {Connected=true,Generation=6};
        var game=new Game(session);game.Pump(1);
        var bridge=new NativeSourceNoticeBridge(game,()=>false);
        game.WorldLoading += bridge.Retire;
        game.MatchAccepted += () => bridge.Match(1.2);
        game.OwnRegistrationAccepted += bridge.OwnRegistration;
        void Pump(JObject frame,double now,int? generation=null)
        {
            session.Incoming.Enqueue(new InboundFrame(generation ?? session.Generation,frame));
            game.Pump(now);
            Need(!game.Fatal,"actual Game/Pump accepted scoped arena frames: " + game.ProtocolFault);
        }
        var features=new JArray("hub-flight","account-cookie","world-chunks","ack-replay",
            "hub-docking","hub-services","sector-travel","combat-fire","skill-requests",
            "fishing-intent","mining-intent","sector-social","competitive-match");
        if (minor >= 10) features.Add("salvage-intent");
        if (minor >= 11) features.Add("race-intent");
        Pump(new JObject { ["t"]="welcome",["pid"]="disposable-turret",
            ["prof"]=new JObject {["callsign"]="Disposable"},["chatDisabled"]=false,
            ["protocol"]=new JObject {["name"]="qub3-native",["major"]=1,["minor"]=minor,
                ["features"]=features} },1.1);
        Need(game.CompetitiveSupported && game.Generation==6,"actual negotiated opt-in9/10/11 competitive host");
        var flight=JObject.Parse("{'speed':120,'turn':1.8,'radius':3,'hub':false,'free':0,'boosting':false,'handling':{'turn':1,'brake':1}}");
        var match=Start(40);match["t"]="match";match["sector"]="dom";
        match["you"]=7;match["nativeFlight"]=flight;match["ships"]=new JArray(Ship(7,0),Ship(9,1));
        Pump(match,1.2);
        Need(game.Matches.Phase==CompetitiveMatchState.SourcePhase.Active && !game.Playing
            && !ArenaTurretPresentation.CanShow(game.Matches,game,false),
            "start writes G.over null but waiting world/ACK does not display turret");
        Pump(new JObject { ["t"]="nw",["begin"]=true,["mid"]=40,["mode"]="dom",["sector"]="dom",
            ["bodyCount"]=0,["voxelIntegers"]=0,["bound"]=3300,["voxelSize"]=1.5,
            ["torus"]=new JObject {["R"]=81,["r"]=13},["gates"]=new JArray(),["clouds"]=new JArray() },1.3);
        Pump(new JObject { ["t"]="nw",["end"]=true,["mid"]=40 },1.4);
        Pump(new JObject { ["t"]="m",["sp"]=1,["ack"]=0,["p"]=new JArray(0,0,600),
            ["v"]=new JArray(0,0,0),["q"]=new JArray(0,0,0,1),["av"]=new JArray(0,0,0),
            ["be"]=1,["bcd"]=0,["thr"]=0,["eo"]=false,["nativeFlight"]=flight,
            ["sk"]=new JArray(0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0) },1.5);
        bridge.Frame(1.51);
        Need(bridge.HasCurrentNotice && game.Playing && game.World.Ready
            && ArenaTurretPresentation.CanShow(game.Matches,game,false)
            && !ArenaTurretPresentation.CanShow(game.Matches,game,true),
            "real ACK/world/session admits world; overlay suppresses HUD state");
        var acceptedWorld=game.World;
        game.World=new World {Ready=true,Sector="dom",CompetitiveArena=true,Mid=40};
        Need(!ArenaTurretPresentation.CanShow(game.Matches,game,false),
            "public ready world without authoritative epoch/MID completion cannot display turrets");
        game.World=acceptedWorld;
        Need(ArenaTurretPresentation.CanShow(game.Matches,game,false),
            "restored exact current world/epoch/MID re-admits source presentation");
        var sn=Snap(40,Rows(Row(42,9,1,.5,7,500)),200000);sn["t"]="s";
        sn["s"]=new JArray(ShipRow(7),ShipRow(9));
        Pump(sn,1.6);
        Need(game.Matches.Turrets.Count==1 && game.Matches.Turrets[0].Owner==9
            && game.Matches.Turrets[0].Position.X==500 && game.Matches.TurretSourceMilliseconds==200000,
            "actual Game/Pump accepts only current MID snapshot and owner row pose");
        var old=(JObject)sn.DeepClone();old["ts"]=200100;old["mid"]=39;
        old["tu"]=Rows(Row(42,9,1,.5,7,2000));Pump(old,1.7);
        Need(game.Matches.Turrets[0].Position.X==500,"Game/Pump refuses wrong MID before turret parse");
        sn["ts"]=200200;sn["tu"]=Rows(Row(42,9,1,.75,6,700));
        Pump(sn,1.8,session.Generation-1);
        Need(game.Matches.Turrets[0].Position.X==500,"session generation gate precedes Game/Pump parser");
        Pump(new JObject {["t"]="e",["mid"]=40,["e"]=new JArray {new JArray("sp",9,0,0,0,0,0,0,0,2)}},1.85);
        Need(game.Ships[9].ScopeSpawn==2
            && !ArenaTurretPresentation.CurrentOwner(game.Matches.Turrets[0],game),
            "actual remote respawn rejects old turret owner spawn");
        Pump(new JObject {["t"]="e",["mid"]=40,["e"]=new JArray {new JArray("tx",42,0)}},1.9);
        Need(game.Matches.Turrets.Count==0,"real e:tx removes source turret");
        Pump(new JObject {["t"]="e",["mid"]=40,["e"]=new JArray {new JArray("tu",43,9,77,0,5)}},1.95);
        Need(game.Matches.Turrets.Count==1 && game.Matches.Turrets[0].Position.X==77
            && game.Matches.Turrets[0].Seconds==ArenaTurretPresentation.Lifetime
            && game.Matches.Turrets[0].OwnerSpawn==2,
            "actual tu event uses original position and current owner, never skill cooldown/ship pose");
        // Original death writer requires a server kill fact AND numeric own countdown;
        // no center is inferred from simply missing a Finished result.
        Pump(new JObject {["t"]="e",["mid"]=40,["e"]=new JArray {new JArray("k",9,7)}},1.96);
        bridge.Frame(1.97);
        Need(!bridge.DeathCenterAdmitted,"kill without server respawnT never guesses death center");
        var dead=Snap(40,Rows(Row(43,9,1,.5,4,77)),200300);
        dead["t"]="s";
        var ownDead=ShipRow(7);ownDead[13]=0;ownDead[15]=2.2;
        dead["s"]=new JArray(ownDead,ShipRow(9));Pump(dead,1.98);
        bridge.Frame(1.99);
        Need(bridge.DeathCenterAdmitted && bridge.TrySnapshot(out var destroyed)
            && destroyed.CenterBig=="Destroyed" && destroyed.CenterSmall.Contains("respawn in 3"),
            "real accepted kill and countdown write original arena death center before over");
        Pump(new JObject {["t"]="e",["mid"]=40,["e"]=new JArray {new JArray("over",1)}},2.0);
        bridge.Frame(2.01);
        Need(game.Matches.Phase==CompetitiveMatchState.SourcePhase.Over && game.Matches.OverOutcome==1
            && !bridge.DeathCenterAdmitted && bridge.TrySnapshot(out var overNotice)
            && overNotice.CenterBig=="Victory" && overNotice.CenterSmall=="Match over",
            "real accepted e:over replaces death center with source Victory for own team");
        var end=Result(40);end["t"]="end";Pump(end,2.1);
        bridge.Frame(2.11);
        Need(!bridge.HasCurrentNotice && !bridge.TrySnapshot(out _)
            && !game.Playing && !ArenaTurretPresentation.CanShow(game.Matches,game,false)
            && game.Matches.Turrets==null && game.Matches.Phase==CompetitiveMatchState.SourcePhase.Finished,
            "real accepted end retires arena turret and death-center source scope");
        session.Generation++;game.Pump(2.2);
        Need(game.Matches.Phase==CompetitiveMatchState.SourcePhase.Unknown,
            "real reconnect generation resets old match and results phase");
    }
    static void Main(string[] args)
    {
        if (args.Length!=1 || !File.Exists(args[0])) throw new Exception("Pass own unchanged-source oracle JSON");
        oraclePath=args[0];
        Original(JObject.Parse(File.ReadAllText(args[0]))); Admission();
        foreach(int minor in new[] {9,10,11})GameIngress(minor);
        Console.WriteLine("PASS ArenaTurretChecks " + count + " executed-browser/all-installed-Core assertions; no Unity/player acceptance");
    }
}
