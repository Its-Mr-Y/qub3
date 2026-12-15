using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.Proposed.MiningAdapter;

static class Program
{
    static int checks;
    static void Check(bool yes, string why) { checks++; if (!yes) throw new Exception("readout cache: " + why); }
    static JObject Clone(JObject o) => (JObject)o.DeepClone();
    static JObject Frame(JArray trace, string kind) => Clone((JObject)trace.OfType<JObject>()
        .First(x => (string)x["direction"] == "server" && (string)x["message"]?["t"] == kind)["message"]);
    static void Main(string[] args)
    {
        var trace = (JArray)JObject.Parse(File.ReadAllText(args[0]))["trace"];
        var station = (JArray)JObject.Parse(File.ReadAllText(args[1]))["frames"];
        var welcome = Clone((JObject)station.First(x => (string)x["message"]?["t"] == "welcome")["message"]);
        welcome["protocol"] = JObject.Parse("{\"name\":\"qub3-native\",\"major\":1,\"minor\":7,\"features\":[\"hub-flight\",\"account-cookie\",\"world-chunks\",\"ack-replay\",\"hub-docking\",\"hub-services\",\"sector-travel\",\"combat-fire\",\"skill-requests\",\"fishing-intent\",\"mining-intent\"]}");
        welcome["protocol"]["catalogHash"] = VerifiedFitCatalog.Hash;
        welcome["prof"]["fit"]["tool"] = JValue.CreateNull();
        using var session = new Session("http://127.0.0.1:1", 7); // never Connect or call server
        session.Generation = 1; session.Connected = true;
        var game = new Game(session, VerifiedFitCatalog.Hash);
        session.Incoming.Enqueue(new InboundFrame(1,welcome));game.Pump(1);
        var match = Frame(trace,"match");var own = Frame(trace,"m");
        int mid = 104;
        match["mid"] = mid; match["mode"] = match["sector"] = "haven";
        match["ships"] = new JArray(((JArray)match["ships"])
            .First(x => (int)x["id"] == (int)match["you"]).DeepClone());
        match["nativeFlight"]["free"] = 0; match["nativeFlight"]["hub"] = false;
        game.Accept(match,2);
        var initial = FlightState.Vector(own["p"]);
        var q = FlightState.Quaternion(own["q"]);
        var at = initial + q.Rotate(new V3(0,0,-28));
        var begin = Frame(trace,"nw");begin["mid"] = mid;
        begin["mode"] = begin["sector"] = "haven";
        begin["gates"] = new JArray();begin["clouds"] = new JArray();
        begin["bodyCount"] = 1;begin["voxelIntegers"] = 4;
        game.Accept(begin,2.01);
        game.Accept(new JObject { ["t"]="nw",["mid"]=mid,["body"]=new JObject {
            ["id"]=0,["kind"]="voxels",["sourceKind"]="asteroid",["sourceId"] = 0,
            ["voxelIntegers"]=4,["tint"]=0,["p"]=new JArray(at.X,at.Y,at.Z),["r"]=2
        } },2.02);
        game.Accept(new JObject { ["t"]="nw",["mid"]=mid,["id"]=0,["offset"]=0,
            ["vox"]=new JArray(0,0,0,0) },2.03);
        game.Accept(new JObject { ["t"]="nw",["mid"]=mid,["end"]=true },2.04);
        own["ack"]=0;own["sp"]=game.Predictor.Spawn;
        own["nativeFlight"]["free"]=0;own["nativeFlight"]["hub"]=false;
        game.Accept(own,2.05);
        Check(MiningFrameCapture.Ready(game) && game.World.HasValidatedOwnedPublication
            && game.Fitted.HasAcceptedProfile && game.World.Edits.FieldCount==1,
            "actual accepted parser-owned one-cell sector with authenticated known fit");
        var adapter = new ProposedMiningFrameAdapter(); long frameId=0;
        MiningFrameResult Capture()
        {
            Check(adapter.TryCaptureForFrame(game,++frameId,new MiningFrameAdmission {
                AfterPump=true,PresentationAdmitted=true,VisualWorldReady=true },out var frame,out var reason),
                "actual completed game frame: "+reason);
            var result = frame.Evaluate(new MiningFrameKnownInput {
                Tool=true,Released=true,Fire1=false,Fire2=false,FishActive=false,HudAdmitted=true,
                MiningXP=0,VisualPosition=game.Predictor.State.Position,AimKnown=true,AimDirection=null,
                OpacityRandom=.5 });
            Check(result.TryFrameSnapshot(out var status,out var presented)
                && status==MiningFrameStatus.Known && presented!=null,
                "frame evaluated and presentation validated before cached read");
            return result;
        }
        var r = Capture();
        Check(r.QueryCount==1,"real source mining ray evaluated once for first frame");
        Check(r.TryFrameSnapshot(out _,out var completed),"paired result captured at Update boundary");
        string expectedText=completed.Readout,expectedColor=completed.ReadoutColor;
        long strictBefore=MiningFrameCapture.FullWorldReadChecks;
        for(int i=0;i<30;i++)
        {
            Check(r.CompletedReadoutCurrent,"repeated Layout/Repaint/HUD read stays current");
            // Host copied these immutable values at Draw, not through legacy getters.
            Check(expectedText==completed.Readout && expectedColor==completed.ReadoutColor,
                "paired completed readout remains immutable for this frame");
        }
        Check(MiningFrameCapture.FullWorldReadChecks==strictBefore,
            "30 completed HUD reads entered ZERO full world occupancy validators");
        Check(r.TryKnownReadout(out var oldText,out var oldColor)
            && expectedText==oldText && expectedColor==oldColor
            && MiningFrameCapture.FullWorldReadChecks>strictBefore,
            "strict legacy getter still validates whole world and returns identical paired values");
        var pose=game.Predictor.State.Position;
        game.Predictor.State.Position+=new V3(1,0,0);
        Check(!r.CompletedReadoutCurrent,"same-frame pose change immediately invalidates cached readout");
        game.Predictor.State.Position=pose;
        Check(!r.CompletedReadoutCurrent,"pose change/restore cannot resurrect observed result");
        var fit = Clone((JObject)welcome["prof"]);
        r=Capture();var changed=Clone(fit);changed["fit"]["tool"]="rig1";
        game.Accept(new JObject { ["t"]="prof",["prof"]=changed },2.06);
        Check(!r.CompletedReadoutCurrent,"fit change invalidates same completed readout");
        game.Accept(new JObject { ["t"]="prof",["prof"]=fit },2.07);
        Check(!r.CompletedReadoutCurrent,"fit restored cannot revive observed cache");
        r=Capture();
        Check(game.World.Mine(0,0,true),"actual authoritative vx changes private occupancy");
        Check(!r.CompletedReadoutCurrent,"accepted vx edit token invalidates cached readout without occupancy walk");
        Check(game.World.Mine(0,0,false) && !r.CompletedReadoutCurrent,
            "accepted vr cannot revive prior cache after witness change");
        r=Capture();session.Generation=2;
        Check(!r.CompletedReadoutCurrent,"new session generation invalidates cached readout");
        session.Generation=1;
        r=Capture();var bornSpawn=game.Predictor.Spawn;
        game.Predictor.Spawn=bornSpawn+1;
        Check(!r.CompletedReadoutCurrent,"spawn change invalidates cached frame immediately");
        game.Predictor.Spawn=bornSpawn;
        Check(!r.CompletedReadoutCurrent,"spawn rollback cannot revive observed cache");
        r=Capture();var attachedWorld=game.World;
        game.World=new World();
        Check(!r.CompletedReadoutCurrent,"world replacement invalidates cached frame immediately");
        game.World=attachedWorld;
        Check(!r.CompletedReadoutCurrent,"world reattachment cannot revive observed cache");
        r=Capture();var body=game.World.Bodies[0];var before=body.Position;
        body.Position+=new V3(1,0,0);
        Check(!r.CompletedReadoutCurrent,"external published world body mutation invalidates immediately");
        body.Position=before;
        Check(!r.CompletedReadoutCurrent,"world edit/restore cannot resurrect poisoned cache");
        Console.WriteLine("PASS mining completed readout cache: "+checks+" checks, strictWalks="
            +MiningFrameCapture.FullWorldReadChecks+", repeatedHudStrictWalks=0");
    }
}
