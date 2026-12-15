using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Program
{
    static int checks;
    static void Check(bool yes,string why) { checks++; if(!yes) throw new Exception(why); }
    static JArray Objects(int you,int team) => new JArray {
        new JArray("w",7,1,2,3,0,0,1,0,1,0,team,.5),
        new JArray("m",7,10,20,30,team,1), new JArray("b",7,4,5,6,team,.6),
        new JArray("t",you,1) };
    static void Main(string[] args)
    {
        var trace=(JArray)JObject.Parse(File.ReadAllText(args[0]))["trace"];
        JObject Message(string kind) => (JObject)trace.Select(x=>x["message"]).First(x=>(string)x["t"]==kind).DeepClone();
        using var session = new Session("http://127.0.0.1:1"); // NO Connect, no network/API/server
        session.Generation=1;session.Connected=true;
        var game=new Game(session);game.Pump(0);game.Accept(Message("welcome"),0);
        var match=Message("match");int you=(int)match["you"];
        ((JObject)((JArray)match["ships"]).First(x=>(int)x["id"]==you))["prot"]=2.5;
        void World(double at) { game.Accept((JObject)match.DeepClone(),at); foreach(var f in trace.Select(x=>x["message"]).OfType<JObject>()) if((string)f["t"]=="nw") game.Accept((JObject)f.DeepClone(),at+.01); }
        World(1);Check(game.World.Ready && game.LocalAlive && !game.WorldPresentationCurrent,"match/world don't invent own ACK");
        JObject Snap(double time=1000,int? mid=null) {
            var m=Message("s");m["ts"]=time;if(mid.HasValue)m["mid"]=mid.Value;
            var own=(JArray)((JArray)m["s"]).First(x=>(int)x[0]==you);
            own[1]=101;own[2]=202;own[3]=303;own[8]=4;own[9]=5;own[10]=6;own[13]=5;
            m["ob"]=Objects(you,game.Ships[you].Team);return m;
        }
        game.Accept(Snap(),2);Check(game.UtilityObjects.Count==0 && !game.TryOwnStatusPose(out _,out _),"no snapshot presentation before ACK");
        var ack=Message("m");ack["sk"]=new JArray(0,0,0,0,4,0,0,6,0,7,0,0,0,0,0,0);
        game.Accept(ack,3);Check(game.WorldPresentationCurrent,"actual reconciled m ACK leases current actor/world");
        var ownActor=game.Ships[you];
        Check(game.SpawnShimmer.Read(game.ShimmerScope(ownActor),true,false,false,3.8).Visible,"only full match info supplies initial duration");
        game.Accept(Snap(),4);
        Check(game.UtilityObjects.Count==4 && game.UtilityObjects.PendingBirths==2,"accepted complete snapshot publishes all four source kinds");
        Check(game.TryOwnStatusPose(out var p,out var v) && p.X==101 && p.Y==202 && p.Z==303 && v.X==4 && v.Y==5 && v.Z==6,"finite own s pose copied, NOT prediction position");
        Check(game.Predictor.State.Position.X!=101,"own snapshot presentation does not move prediction");
        game.OwnStatusTimers(out var siege,out var repair,out var bulwark);
        Check(siege==7 && repair==4 && bulwark==6,"accepted m.sk actual source indexes");
        game.AdvanceWorldPresentation(.05);game.OwnStatusTimers(out siege,out repair,out bulwark);
        Check(siege==6.95 && repair==3.95 && bulwark==5.95,"source bounded RAF ticks presentation only");
        Check(game.Predictor.State.Skill.Siege==7 && game.Predictor.State.Skill.Repair==4,"presentation tick leaves flight skill state untouched");
        game.AdvanceWorldPresentation(double.NaN);game.OwnStatusTimers(out siege,out _,out _);Check(siege==6.95,"invalid dt cannot poison local timers");
        var wrong=Snap(2000,game.MatchMid+1);game.Accept(wrong,5);
        Check(game.UtilityObjects.Count==4 && game.TryOwnStatusPose(out p,out _) && p.X==101,"contradictory snapshot MID cannot publish presentation");
        var older=Snap(900);older["ob"]=new JArray();game.Accept(older,5.1);
        Check(game.UtilityObjects.Count==4,"older source timestamp cannot retire newer objects");
        var malformed=Snap(2001);malformed["ob"]=new JArray{new JArray("m",1,0,0,0,0,2)};game.Accept(malformed,6);
        Check(game.UtilityObjects.Count==0,"malformed utility schema never retained as a partially accepted world");
        var noOb=Snap(2002);noOb.Remove("ob");game.Accept(noOb,6.1);
        Check(game.UtilityObjects.Count==0,"original omitted ob is an empty replacement");
        var unfinite=Snap(2003);((JArray)unfinite["s"]).OfType<JArray>().First(x=>(int)x[0]==you)[1]=double.NaN;
        game.Accept(unfinite,6.2);Check(!game.TryOwnStatusPose(out _,out _),"nonfinite latest own snapshot invalidates previous smoke pose");
        game.Accept(Snap(2004),6.3);Check(game.UtilityObjects.Count==4,"fresh valid snapshot recovers utility model");
        var evil=(RemoteShip)Activator.CreateInstance(typeof(RemoteShip));evil.Id=you;
        game.Ships[you]=evil;Check(!game.WorldPresentationCurrent && !game.TryOwnStatusPose(out _,out _),"public dictionary replacement is not private admitted own actor");
        game.Ships[you]=ownActor;
        // Do NOT capture any raw e.sp duration, not even after ordinary m ACK. No per-event MID means unknown.
        game.Accept(new JObject{["t"]="e",["e"]=new JArray{new JArray("sp",you,0,0,0,0,0,0,0,2,999)}},7);
        Check(!game.WorldPresentationCurrent && !game.TryOwnStatusPose(out _,out _) && game.UtilityObjects.Count==0,"own spawn retires ACK lease/smoke/objects");
        var ack2=(JObject)ack.DeepClone();ack2["sp"]=2;game.Accept(ack2,7.1);
        Check(game.WorldPresentationCurrent && !game.SpawnShimmer.Read(game.ShimmerScope(ownActor),true,false,false,3.8).Visible,"m ACK never certifies raw delayed legacy sp duration");
        game.Accept(Snap(3000),7.2);Check(game.TryOwnStatusPose(out _,out _),"new same-life accepted snapshot required after respawn");
        game.Accept(new JObject{["t"]="e",["e"]=new JArray{new JArray("k",1,you)}},8);
        Check(!game.WorldPresentationCurrent && !game.TryOwnStatusPose(out _,out _) && game.UtilityObjects.Count==0,"death retires own effects without altering existing haptic callback");
        World(9);game.Accept(ack,10);game.Accept(Snap(4000),10.1);
        var remote=game.Ships[1];var addInfo=(JObject)((JArray)match["ships"]).First(x=>(int)x["id"]==1).DeepClone();addInfo["prot"]=2.5;addInfo["team"]=1-game.Ships[you].Team;
        game.Accept(new JObject{["t"]="e",["e"]=new JArray{new JArray("add",addInfo)}},11);
        remote=game.Ships[1];Check(!game.SpawnShimmer.Read(game.ShimmerScope(remote),true,false,false,190).Visible,"unscoped add info cannot mint duration");
        game.Accept(new JObject{["t"]="e",["mid"]=game.MatchMid,["e"]=new JArray{new JArray("add",addInfo.DeepClone())}},11.1);
        remote=game.Ships[1];Check(game.SpawnShimmer.Read(game.ShimmerScope(remote),true,false,false,190).Visible,"explicit current MID full add info can supply duration");
        var hidden=Snap(5000);var remoteRow=((JArray)hidden["s"]).OfType<JArray>().First(x=>(int)x[0]==1);remoteRow[13]=133;game.Accept(hidden,11.2);
        Check(!game.SpawnShimmer.Read(game.ShimmerScope(remote),true,false,false,190).Visible,"enemy hidden source flags suppress shimmer");
        game.Accept(new JObject{["t"]="left"},12);
        Check(!game.WorldPresentationCurrent && !game.TryOwnStatusPose(out _,out _) && game.SpawnShimmer.Count==0 && game.UtilityObjects.Count==0,"left clears every accepted world sidecar");
        World(13);game.Accept(ack,14);game.Accept(Snap(6000),14.1);session.Generation=2;
        Check(!game.WorldPresentationCurrent && !game.TryOwnStatusPose(out _,out _),"generation change revokes getters before next Pump");
        game.Pump(15);Check(game.SpawnShimmer.Count==0 && game.UtilityObjects.Count==0,"ordinary reconnect clears sidecars");
        session.Connected=true;game.Accept(Message("welcome"),16);World(17);game.Accept(ack,18);game.Accept(Snap(7000),18.1);
        Check(game.UtilityObjects.Count==4 && game.TryOwnStatusPose(out _,out _),"new session cannot reuse old state but can accept new ACK/snapshot");
        session.Incoming.Enqueue(new InboundFrame(session.Generation,new JObject{["t"]="s",["s"]=new JObject()}));
        game.Pump(19);
        Check(game.Fatal && game.UtilityObjects.Count==0 && game.SpawnShimmer.Count==0
            && !game.TryOwnStatusPose(out _,out _),"whole malformed frame fails closed and clears all sidecars");
        Console.WriteLine("PASS accepted-world Game sidecars: "+checks+" assertions; recorded synthetic world+scope/ACK/lifecycle, no server/player");
    }
}
