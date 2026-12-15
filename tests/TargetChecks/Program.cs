using System;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.ProposedTargetAdapter;
using Qub3.TargetProposal;

// Actual installed all-Core Game/Session/Predictor, disposable in-memory incoming/outgoing queues.
// No socket, authentication, renderer, Editor or accepted player state is claimed.
static class Program
{
    static int assertions;
    static void Need(bool b, string label) { assertions++; if(!b) throw new Exception(label); }
    static JArray Vec(V3 v) => new JArray(v.X,v.Y,v.Z);
    static JArray Rot(Q4 q) => new JArray(q.X,q.Y,q.Z,q.W);
    static JObject Flight() => JObject.Parse("{'speed':120,'turn':1.8,'radius':3,'hub':true,'free':0,'boosting':false,'handling':{'turn':1,'brake':1}}");
    static JObject Ship(int id,int spawn=1) => new JObject {
        ["id"]=id,["team"]=id==7?0:1,["name"]=id==7?"Local":"Enemy",
        ["sp"]=spawn,["lo"]=new JObject { ["hull"]="recon",["wep"]="kinetic",["wep2"]="rocket" },
        ["p"]=new JArray(id==7?0:32,0,id==7?1000:700),["v"]=new JArray(0,0,0),
        ["q"]=new JArray(0,0,0,1),["thr"]=0,["alive"]=true,["st"]=new JObject { ["hp"]=900,["sh"]=250 }
    };
    static JArray SnapRow(int id,int flags=1,JToken vx=null) => new JArray(id,id==7?0:32,0,id==7?1000:700,
        0,0,0,1,vx??new JValue(0),0,0,900,250,flags,0,0);
    static void Pump(Session s,Game g,JObject msg,double time,int? gen=null)
    {
        if(msg!=null)s.Incoming.Enqueue(new InboundFrame(gen??s.Generation,msg));
        g.Pump(time);
        Need(!g.Fatal,"valid input remains nonfatal: "+g.ProtocolFault);
    }
    static void PolicyBoundaries()
    {
        var self=new LocalTargetInput{Position=new V3(0,0,0),Rotation=Q4.Identity,Team=0,
            Alive=true,Hull="recon",Slot0Range=400,Slot1Range=600,LockX=1};
        var far=new TargetActor{Id=9,Team=1,Alive=true,EngineOff=false,Cloaked=false,
            Flare=false,PositionKnown=true,Position=new V3(0,0,-900),Hull="mirage"};
        var near=new TargetActor{Id=10,Team=1,Alive=true,EngineOff=false,Cloaked=false,
            Flare=false,PositionKnown=true,Position=new V3(0,0,-1800),Hull="recon"};
        var policy=new TargetPolicy();
        policy.Pick(self,new[]{far,near},false);
        Need(ReferenceEquals(policy.Selected,far),"source picker first eligible");
        near.Position=new V3(0,0,-585);
        policy.Pick(self,new[]{far,near},false);
        Need(ReferenceEquals(policy.Selected,near),"65 percent equality switches target");
        far.Position=near.Position;
        policy.Reset();policy.Pick(self,new[]{far,near},false);
        Need(ReferenceEquals(policy.Selected,far),"enumeration order wins equal score");
        far.Flare=true;policy.Pick(self,new[]{far,near},false);
        Need(ReferenceEquals(policy.Selected,far),"flare does not block picker");
        policy.AdvanceLock(self,.9);
        Need(policy.Locked==null && !policy.ShowLock,"flare blocks lock without revoking selection");
        far.Flare=false;far.Position=new V3(0,0,-100);
        policy.Pick(self,new[]{far,near},false);
        policy.AdvanceLock(self,.6);
        Need(policy.Locked==null && policy.Progress>0,"mirage denominator slows lock");
        policy.AdvanceLock(self,.3);
        Need(ReferenceEquals(policy.Locked,far),"source threshold after slowed lock");
        far.EngineOff=true;
        policy.BrowserInvalidate(far,true);
        Need(policy.Selected==null && policy.Locked==null,"source immediate engine off invalidation");
        far.EngineOff=false;far.Hull=null;
        policy.Pick(self,new[]{far,near},false);
        policy.AdvanceLock(self,1);
        Need(policy.Locked==null && !policy.LockInputsKnown,"unknown hull never grants lock");
    }
    static void ClockBoundaries(string output)
    {
        var clock=new JArray();
        foreach(double raw in new[]{0d,.001,.016,.05,.08,1d})
        {
            Need(TargetFrameClock.TrySeconds(raw,out var dt),"finite source HUD frame clock admitted");
            double expected=raw==0?.016:Math.Min(.05,raw);
            Need(Math.Abs(dt-expected)<1e-12,"source lock clock "+raw);
            clock.Add(new JObject{["rawSeconds"]=raw,["lockSeconds"]=dt});
        }
        foreach(double invalid in new[]{-.01,double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            Need(!TargetFrameClock.TrySeconds(invalid,out var dt) && dt==0,
                "invalid host clock withholds target advancement");
        var self=new LocalTargetInput{Position=new V3(),Rotation=Q4.Identity,Team=0,
            Alive=true,Hull="fighter",Slot0Range=500,Slot1Range=500,LockX=1};
        var other=new TargetActor{Id=9,Team=1,Alive=true,EngineOff=false,Cloaked=false,
            Flare=false,PositionKnown=true,Position=new V3(0,0,-100),Hull="fighter"};
        var policy=new TargetPolicy();policy.Pick(self,new[]{other},false);
        TargetFrameClock.TrySeconds(.08,out double longFrame);
        policy.AdvanceLock(self,longFrame);
        Need(Math.Abs(policy.Elapsed-.05)<1e-12,"80ms actual local lock progresses source .05, not flight .08");
        TargetFrameClock.TrySeconds(0,out double zeroFrame);
        policy.AdvanceLock(self,zeroFrame);
        Need(Math.Abs(policy.Elapsed-.066)<1e-12,"zero-step zero-raw lock progresses source fallback .016");
        Need(!TargetFrameClock.TrySeconds(-.01,out _)
            && Math.Abs(policy.Elapsed-.066)<1e-12,"negative raw clock never regresses or grants lock");
        File.WriteAllText(Path.ChangeExtension(output,".clock.json"),clock.ToString());
    }
    static void MainRun(string output)
    {
        using var session=new Session("http://127.0.0.1:1",4){Connected=true,Generation=1};
        var g=new Game(session);g.Pump(1);
        Pump(session,g,new JObject { ["t"]="welcome",["pid"]="target-fixture",["prof"]=new JObject{["callsign"]="Test"},
            ["protocol"]=new JObject{["name"]="qub3-native",["major"]=1,["minor"]=4,
                ["features"]=new JArray("sector-travel","combat-fire")}},1.1);
        Pump(session,g,new JObject{["t"]="match",["mid"]=23,["mode"]="hub",["sector"]="hub",["you"]=7,
            ["nativeFlight"]=Flight(),["ships"]=new JArray(Ship(7),Ship(9))},1.2);
        Pump(session,g,new JObject{["t"]="nw",["begin"]=true,["mid"]=23,["mode"]="hub",["sector"]="hub",
            ["bodyCount"]=0,["voxelIntegers"]=0,["bound"]=3300,["voxelSize"]=1.5,
            ["torus"]=new JObject{["R"]=81,["r"]=13},["gates"]=new JArray(),["clouds"]=new JArray()},1.3);
        Pump(session,g,new JObject{["t"]="nw",["end"]=true,["mid"]=23},1.4);
        Pump(session,g,new JObject{["t"]="m",["sp"]=1,["ack"]=0,["p"]=new JArray(0,0,1000),
            ["v"]=new JArray(0,0,0),["q"]=new JArray(0,0,0,1),["av"]=new JArray(0,0,0),
            ["be"]=1,["bcd"]=0,["thr"]=0,["eo"]=false,["sk"]=new JArray(0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0),["nativeFlight"]=Flight()},1.5);
        Need(g.CombatFireSupported && g.LocalAlive && g.Playing && g.World.Ready,"actual admitted own match");
        PolicyBoundaries();
        ClockBoundaries(output);
        Need(!ProposedTargetCombatFacts.TryResolve(g,out _,out var strict) && strict.Contains("lock-x"),"strict accepted lockX absent: "+strict);
        Need(ProposedBrowserTargetFacts.TryResolve(g,out var browser,out var reason) && browser.LockX==1,
            "explicit browser-local undefined||1 fallback "+reason);
        var own=g.Ships[7];
        var saved=own.Loadout;
        own.Loadout=(JObject)saved.DeepClone();own.Loadout["wep"]="not-a-source-weapon";
        Need(!ProposedBrowserTargetFacts.TryResolve(g,out _,out _),"unknown effective gun stays unknown");
        own.Loadout=(JObject)saved.DeepClone();own.Loadout.Remove("wep2");
        Need(!ProposedBrowserTargetFacts.TryResolve(g,out _,out _),"missing secondary cannot become default");
        own.Loadout=saved;
        using var target=new ProposedTargetAdapter(g,x=>ProposedBrowserTargetFacts.TryResolve(x,out var facts,out _)?facts:null);
        var outgoing=(ConcurrentQueue<string>)typeof(Session).GetField("outgoing",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(session);
        void Drain(int? expected, AdvisoryResult advisory=null)
        {
            while(outgoing.TryDequeue(out var wire))
            {
                var msg=JObject.Parse(wire);if((string)msg["t"]!="in")continue;
                Need(msg["tg"]?.Type==JTokenType.Integer && (int)msg["tg"]==expected,"scoped target field "+msg);
                Need((int)msg["mid"]==23 && (int)msg["sp"]==g.Predictor.Spawn,"match/spawn unchanged");
                if (advisory != null)
                {
                    var c=(JArray)msg["c"][0];
                    Need(Math.Abs((double)c[1]-advisory.Aim.Yaw)<1e-8 &&
                         Math.Abs((double)c[2]-advisory.Aim.Pitch)<1e-8,"actual wire includes source assisted steering");
                    for(int j=0;j<3;j++)
                    {
                        Need(Math.Abs((double)c[10+j]-advisory.Aim.Primary.Array()[j])<1e-8,
                            "actual wire primary target lead "+j);
                        Need(Math.Abs((double)c[13+j]-advisory.Aim.Secondary.Array()[j])<1e-8,
                            "actual wire secondary target lead "+j);
                    }
                }
            }
        }
        // Before any typed snapshot there is no position/flags provenance and no automatic target.
        target.CaptureAfterPump(1,1.5);
        g.Step(new Command{Yaw=.05,FirePrimary=true,FireAimPrimary=new V3(1,0,0),
            FireAimSecondary=new V3(-1,0,0)});
        Need(target.LastStep!=null && target.LastStep.AimKnown && target.LastStep.SelectedId==0,
            "source no-target per-step nose available without remote facts");
        g.Flush();Drain(0,target.LastStep);target.CompleteAfterSteps(1,.01);
        var frame=new JObject{["t"]="s",["ts"]=200000,
            ["s"]=new JArray(SnapRow(7),SnapRow(9))};
        Pump(session,g,frame,4);g.CaptureTetherOwnerFrame(4);
        Need(g.TryRemotePose(9,4,out var sampled) && sampled.Velocity.HasValue,"canonical remote sample");
        var trace=new JArray();
        for(int i=0;i<60;i++)
        {
            double time=4+i*.02;
            Pump(session,g,null,time);g.CaptureTetherOwnerFrame(time);
            Need(g.TryRemotePose(9,time,out sampled) && sampled.Velocity.HasValue,"fresh same-clock remote sample");
            target.CaptureAfterPump(i+2,time);
            var pre=g.Predictor.State.Copy();
            var command=new Command{Yaw=0,Pitch=0,FirePrimary=true,FireSecondary=true,
                FireAimPrimary=CombatAim.Nose(pre.Rotation),FireAimSecondary=CombatAim.Nose(pre.Rotation),FireTimeMs=200000};
            g.Step(command);
            var step=target.LastStep;
            Need(step!=null && step.SelectedId==9 && step.AimKnown,"actual target picker and known aim");
            g.Flush();Drain(9,step);
            var post=g.Predictor.State.Copy();
            var done=target.CompleteAfterSteps(i+2,.02);
            Need(done.FrameKnown && done.SelectedId==9 && done.LeadPosition.HasValue,"poststep lead and selection");
            trace.Add(new JObject{["preP"]=Vec(pre.Position),["preV"]=Vec(pre.Velocity),["preQ"]=Rot(pre.Rotation),
                ["postP"]=Vec(post.Position),["postV"]=Vec(post.Velocity),["postQ"]=Rot(post.Rotation),["targetP"]=Vec(sampled.P),
                ["targetV"]=Vec(sampled.Velocity.Value),["selected"]=step.SelectedId,
                ["lockedBefore"]=step.LockedId,["lockedAfter"]=done.LockedId,
                ["progress"]=done.LockProgress,["primary"]=Vec(step.Aim.Primary),["secondary"]=Vec(step.Aim.Secondary),
                ["yaw"]=step.Aim.Yaw,["pitch"]=step.Aim.Pitch,["lead"]=Vec(done.LeadPosition.Value)});
            if(i==0)Need(done.LockedId==0,"not locked immediately");
            if(i==59)Need(done.LockedId==9,"lock after source threshold");
        }
        // No fixed step: browser still advances lock and recomputes projected lead after all steps.
        Pump(session,g,null,5.21);g.CaptureTetherOwnerFrame(5.21);
        target.CaptureAfterPump(62,5.21);
        Need(TargetFrameClock.TrySeconds(0,out var emptyFrameDt) && emptyFrameDt==.016,
            "zero-raw actual Game frame uses source HUD fallback");
        var empty=target.CompleteAfterSteps(62,emptyFrameDt);
        Need(empty.AcceptedSteps==0 && empty.SelectedId==9 && empty.LockedId==9
            && empty.LeadPosition.HasValue && target.CurrentSelectedForWire()==0,
            "zero-step lock/HUD continues, but no new command may send an old id");
        // Same Pump off/on must invalidate existing lock before a later on snapshot overwrites flags.
        var off=new JObject{["t"]="s",["ts"]=201300,["s"]=new JArray{SnapRow(9,4097)}};
        var on=new JObject{["t"]="s",["ts"]=201310,["s"]=new JArray{SnapRow(9)}};
        session.Incoming.Enqueue(new InboundFrame(1,off));session.Incoming.Enqueue(new InboundFrame(1,on));
        Pump(session,g,null,5.3);g.CaptureTetherOwnerFrame(5.3);
        target.CaptureAfterPump(63,5.3);
        Need(target.CurrentSelectedForWire()==0,"zero-step does not send stale selection");
        g.Step(new Command{Yaw=0,FirePrimary=true,FireAimPrimary=CombatAim.Nose(g.Predictor.State.Rotation)});
        Need(target.LastStep!=null && target.LastStep.SelectedId==9 && target.LastStep.LockedId==0,
            "engine off invalidates same-Pump lock before a new pick");
        g.Flush();Drain(9);
        target.CompleteAfterSteps(63,0);
        // Unknown velocity/flags, cloak, hidden, lifecycle, stale generation all suppress target emission.
        string[] negatives={"unknown-v","unknown-flags","cloak","dead","stale-generation","wrong-spawn","wrong-reference"};
        for(int index=0;index<negatives.Length;index++)
        {
            string kind=negatives[index];
            target.Suspend();
            Pump(session,g,new JObject{["t"]="s",["ts"]=201400+index*30,
                ["s"]=new JArray{SnapRow(9)}},5.31+index*.03);
            if(kind=="unknown-v")g.Ships[9].Samples[g.Ships[9].Samples.Count-1].Velocity=null;
            else if(kind=="unknown-flags")g.Ships[9].SnapshotFlags=null;
            else if(kind=="cloak")g.Ships[9].Hidden=true;
            else if(kind=="dead")g.Ships[9].SnapshotFlags=0;
            else if(kind=="stale-generation")g.Ships[9].ScopeGeneration++;
            else if(kind=="wrong-spawn")g.Ships[7].ScopeSpawn++;
            else g.Ships[9]=new RemoteShip{Id=9,Team=1};
            target.CaptureAfterPump(64+index,5.31+index*.03);
            Need(target.CurrentSelectedForWire()==0,"reject "+kind);
            target.CompleteAfterSteps(64+index,0);
            if(kind=="wrong-spawn")g.Ships[7].ScopeSpawn--;
        }
        // Reconnect and stale generation cannot preserve target by reused id or stale Flush.
        target.Suspend();session.Generation++;g.Pump(6);
        Need(target.CurrentSelectedForWire()==0,"generation reset");
        Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,trace.ToString());
        var catalog=new JArray();
        foreach(var hull in new[]{"interceptor","recon","fighter","engineer","lancer","frigate",
            "harpoon","mirage","aegis","prism","sapper","breaker","breacher","anchor","oracle","furnace"})
            foreach(var primary in new[]{"laser","kinetic","rocket","mag"})
                foreach(var secondary in new[]{"laser","kinetic","rocket","mag"})
                    foreach(var siege in new[]{0,1})
                    {
                        Need(SourceCombatCatalog.TryEvaluateKnown(hull,primary,secondary,siege,1,
                            out var known,out _),"source catalog has known exact tuple");
                        catalog.Add(new JObject{["hull"]=hull,["primary"]=primary,["secondary"]=secondary,
                            ["siege"]=siege,["range0"]=known.Slot0Range,["range1"]=known.Slot1Range,
                            ["speed0"]=known.PrimarySpeed,["speed1"]=known.SecondarySpeed});
                    }
        File.WriteAllText(Path.ChangeExtension(output,".facts.json"),catalog.ToString());
        Console.WriteLine($"PASS TargetChecks: {assertions} assertions, {trace.Count} admitted frames; original comparison trace {output}");
    }
    static int Main(string[] args)
    {try {MainRun(args.Length>0?args[0]:"/tmp/qub3-target-trace.json");return 0;}
     catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
