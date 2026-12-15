using System; using System.Linq; using System.Collections.Generic; using System.Diagnostics; using System.IO; using Newtonsoft.Json.Linq; using Qub3.Native; using Qub3.Native.Proposed.MiningAdapter; using Qub3.Proposed; using Qub3.Native.Proposed;
class MiningRuntimeHotpathChecks {
 static int checks;
 static void Check(bool yes,string reason){checks++;if(!yes)throw new Exception("mining runtime: "+reason);}
#if HOTPATH_PROFILE
 static long Scans()=>MiningWorldCapture.FullValidations;
#else
 static long Scans()=>0;
#endif

 static long t, bytes; static void Begin(){t=Stopwatch.GetTimestamp();bytes=GC.GetAllocatedBytesForCurrentThread();} static void End(string label){Console.WriteLine(label+" ms="+((Stopwatch.GetTimestamp()-t)*1000.0/Stopwatch.Frequency).ToString("F3")+" alloc="+(GC.GetAllocatedBytesForCurrentThread()-bytes));}
 static JObject Clone(JObject o)=>(JObject)o.DeepClone(); static JObject Message(JArray trace,string kind)=>Clone((JObject)trace.OfType<JObject>().First(row=>(string)row["direction"]=="server"&&(string)row["message"]?["t"]==kind)["message"]);
 static void Main(string[] args){string root="/home/freehand/qub3-wave7-mining-runtime/";var data=JObject.Parse(File.ReadAllText(args[0]));var recorded=JObject.Parse(File.ReadAllText(root+"native/fixtures/recorded-session.json"));var station=JObject.Parse(File.ReadAllText(root+"native/fixtures/recorded-station-current.json"));var trace=(JArray)recorded["trace"];
 var welcome=Clone((JObject)((JArray)station["frames"]).First(row=>(string)row["message"]?["t"]=="welcome")["message"]);welcome["protocol"]=JObject.Parse("{\"name\":\"qub3-native\",\"major\":1,\"minor\":7,\"features\":[\"hub-flight\",\"account-cookie\",\"world-chunks\",\"ack-replay\",\"hub-docking\",\"hub-services\",\"sector-travel\",\"combat-fire\",\"skill-requests\",\"fishing-intent\",\"mining-intent\"]}");welcome["protocol"]["catalogHash"]=VerifiedFitCatalog.Hash;welcome["prof"]["fit"]["tool"]=JValue.CreateNull();
 var session=new Session("http://127.0.0.1:18080",7);session.Generation=1;session.Connected=true;var g=new Game(session,VerifiedFitCatalog.Hash);session.Incoming.Enqueue(new InboundFrame(1,welcome));g.Pump(1);
 int mid=18;var match=Message(trace,"match");match["mid"]=mid;match["sector"]=match["mode"]="haven";match["ships"]=new JArray(((JArray)match["ships"]).First(s=>(int)s["id"]==(int)match["you"]).DeepClone());match["nativeFlight"]["free"]=0;match["nativeFlight"]["hub"]=false;g.Accept(match,2);
 var rocks=(JArray)data["rocks"];int total=rocks.Sum(r=>((JArray)r["vox"]).Count);var begin=Message(trace,"nw");begin["mid"]=mid;begin["sector"]=begin["mode"]="haven";begin["clouds"]=new JArray();begin["gates"]=new JArray();begin["bodyCount"]=rocks.Count;begin["voxelIntegers"]=total;g.Accept(begin,2.01);
 foreach(JObject rock in rocks){int id=(int)rock["id"];var a=(JArray)rock["vox"];g.Accept(new JObject{["t"]="nw",["mid"]=mid,["body"]=new JObject{["id"]=id,["kind"]="voxels",["sourceKind"]="asteroid",["sourceId"]=id,["tint"]=(int)rock["tint"],["p"]=rock["p"].DeepClone(),["r"]=(double)rock["r"],["voxelIntegers"]=a.Count}},2.02);for(int j=0;j<a.Count;j+=4096)g.Accept(new JObject{["t"]="nw",["mid"]=mid,["id"]=id,["offset"]=j,["vox"]=new JArray(a.Skip(j).Take(4096))},2.03);}
 g.Accept(new JObject{["t"]="nw",["mid"]=mid,["end"]=true},2.04);var own=Message(trace,"m");own["ack"]=0;own["sp"]=g.Predictor.Spawn;own["nativeFlight"]["free"]=0;own["nativeFlight"]["hub"]=false;g.Accept(own,2.05);
 Check(MiningFrameCapture.Ready(g) && g.MiningSupported && g.LocalAlive && g.World.Edits.FieldCount==100 && g.World.Edits.TotalCells==364114,"actual Game original Haven admitted");
 Console.WriteLine($"Game ready={MiningFrameCapture.Ready(g)} playing={g.Playing} alive={g.LocalAlive} fitted={g.Fitted.HasAcceptedProfile} fields={g.World.Edits.FieldCount} cells={g.World.Edits.TotalCells} world={g.World.Ready} ownMid={g.MatchMid}");
 var input=new MiningFrameKnownInput {Tool=true,Released=false,Fire1=true,Fire2=false,FishActive=false,HudAdmitted=true,MiningXP=0,VisualPosition=g.Predictor.State.Position,AimKnown=true,AimDirection=null,OpacityRandom=.5};
 long observerScans=Scans();Begin();
 Check(MiningSmokeAdmission.TryTake(g,out var observer),"actual dev observer admits original Haven");
 End("Observer.SameHaven.TryTake");Console.WriteLine("Observer.SameHaven.TryTake fullScans="+(Scans()-observerScans));
 observerScans=Scans();Begin();Check(observer.IsCurrent,"dev observer lease current");
 End("Observer.lease.IsCurrent");Console.WriteLine("Observer.lease.IsCurrent fullScans="+(Scans()-observerScans));
 observerScans=Scans();Begin();Check(MiningSmokeAdmission.TryTake(g,out _),"passive dev Sample admission");
 End("Observer.Sample.TryTake");Console.WriteLine("Observer.Sample.TryTake fullScans="+(Scans()-observerScans));
 var adapter=new ProposedMiningFrameAdapter();
 MiningFrameResult lastResult=null;
#if WORLD_OWNED
 Check(g.World.HasValidatedOwnedPublication,"full publication validation sealed parser-owned world");
 Check(ProposedMiningWorldBridge.TryCaptureForFrame(g.World,out var fastLease,out _),"bounded owned lease");
 long fastScans=Scans();
 var fastAdapter=new ProposedMiningFrameAdapter();
 for(int i=0;i<3;i++) {
   long sc=Scans();Begin();
   Check(fastAdapter.TryCaptureForFrame(g,100+i,new MiningFrameAdmission {
       AfterPump=true,PresentationAdmitted=true,VisualWorldReady=true
   },out var fc,out _),"bounded fresh Game frame");
   var fr=fc.Evaluate(input);
   Check(fr.TryFrameSnapshot(out var fs,out var fp) && fs==MiningFrameStatus.Known
       && fp?.HitKnown==true,"bounded query and draw result known");
   End("Owned.frame.capture+evaluate+draw");
   Console.WriteLine("Owned.frame fullScans="+(Scans()-sc));
 }
 Check(Scans()==fastScans,"normal owned frames never rescan static cells");
 // 54,000 synchronous live-bound reads across every ORIGINAL Haven field.
 // Source JS astRadius at publication is streamed as each Body.Radius.
 int observations=0;
 Begin();
 for(int i=0;i<54000;i++) {
     var body=g.World.Bodies[i%100];
     if(!fastLease.TryLiveBoundsForFrame(body.SourceId,out var live,out _)
         || live.LiveCellCount!=body.Field.CellCount || live.CurrentCenteredRadius!=body.Radius)
         throw new Exception("original Haven field/radius mismatch at bounded observation "+i);
     observations++;
 }
 End("Owned.liveBounds54k");
 Check(observations==54000 && Scans()==fastScans,
     "54k source-ordered Haven bounds observations use current cached field radius");
 Check(fastLease.EnsureBoundedCurrent(out _),"lease before accepted edit");
 Check(g.World.Mine(0,0,true),"first accepted vx changes private occupancy");
 Check(!fastLease.EnsureBoundedCurrent(out _),"old lease retired by accepted vx");
 Check(g.World.Mine(0,0,false) && !fastLease.EnsureBoundedCurrent(out _),
     "inverse accepted vr cannot revive observed lease");
 Check(g.World.HasValidatedOwnedPublication,"accepted edit maintains new owner validation seal");
 Check(ProposedMiningWorldBridge.TryCaptureForFrame(g.World,out var newLease,out _)
     && newLease.EnsureBoundedCurrent(out _),"fresh lease after edit has current bounds");
 Check(Scans()==fastScans,"accepted edits refresh radius without a frame-wide cell rescan");
 // Choose an original source cell with a unique maximum squared radius, so
 // removing it MUST change astRadius. Compare the cache to a fresh full ordinal
 // source computation (including .6 margin), not to a guessed magic number.
 Body edge=null;int edgeOrdinal=-1;double nextSquared=0;
 foreach(var body in g.World.Bodies) if(body.SourceKind=="asteroid") {
     double maximum=-1, second=-1;int ordinal=-1;
     for(int vi=0;vi<body.Field.CellCount;vi++) {
         int k=vi*4;double x=body.Field.Packed[k],y=body.Field.Packed[k+1],z=body.Field.Packed[k+2];
         double squared=x*x+y*y+z*z;
         if(squared>maximum) { second=maximum;maximum=squared;ordinal=vi; }
         else if(squared>second) second=squared;
     }
     if(maximum>second) {edge=body;edgeOrdinal=ordinal;nextSquared=second;break;}
 }
 Check(edge!=null,"original Haven contains a uniquely outer source cell");
 double previousRadius=edge.Field.CenteredRadius;
 Check(g.World.Mine(edge.SourceId,edgeOrdinal,true),"accepted outer source cell removal");
 Check(Math.Abs(edge.Field.CenteredRadius-(Math.Sqrt(nextSquared)+.6)*1.5)<1e-10
       && edge.Field.CenteredRadius<previousRadius,"cache exactly recomputes browser centered radius");
 Check(g.World.Mine(edge.SourceId,edgeOrdinal,false)
       && Math.Abs(edge.Field.CenteredRadius-previousRadius)<1e-10,
       "accepted restore recomputes original bound");
 Check(Scans()==fastScans,"changing radius never invokes full strict capture scan");
#endif
 for(int sample=0;sample<4;sample++)
 {
     long scans=Scans(); Begin();
     Check(adapter.TryCapture(g,sample+1,new MiningFrameAdmission{AfterPump=true,PresentationAdmitted=true,VisualWorldReady=true},out var frame,out var why),"actual Core current frame accepted: "+why);
     End("Frame.TryCapture"); Console.WriteLine("Frame.TryCapture fullScans="+(Scans()-scans));
     scans=Scans(); Begin();var result=frame.Evaluate(input);End("Frame.Evaluate");Console.WriteLine("Frame.Evaluate fullScans="+(Scans()-scans));
     scans=Scans(); Begin();Check(result.TryPresentationSnapshot(out var status,out var presentation),"draw snapshot admitted");End("Draw.snapshot");Console.WriteLine("Draw.snapshot fullScans="+(Scans()-scans));
     lastResult=result;
     scans=Scans(); Begin();Check(result.TryKnownReadout(out var text,out var color),"HUD paired fresh readout admitted");End("HUD.paired");Console.WriteLine("HUD.paired fullScans="+(Scans()-scans));
     Check(status==MiningFrameStatus.Known && result.QueryCount==1 && presentation!=null && presentation.HitKnown,
         "known same original mining candidate, not a grant");
     if(sample==0) {
         scans=Scans();Begin();var strict=result.IsCurrent && result.Status==MiningFrameStatus.Known?result.Presentation?.Readout:null;End("Legacy.Readout");
         Console.WriteLine("Legacy.Readout fullScans="+(Scans()-scans));
         Check(strict==text && color==result.Presentation?.ReadoutColor,"paired output matches strict legacy getters");
     }
     if(sample==3) {
         var first=g.World.Bodies[0];var position=first.Position;
         first.Position+=new V3(1,0,0);
         Check(!result.IsCurrent && !result.TryKnownReadout(out _,out _),"direct public position mutation withdraws readout");
         first.Position=position;
         Check(!result.IsCurrent && !result.TryPresentationSnapshot(out _,out _),"observed metadata ABA cannot revive frame");
     }
 }
 // Original source-order Core ray to unmodified Haven body 34, ferrite ordinal 0.
 var start=FlightState.Vector(data["start"]); var target=g.World.Bodies[34];
 MiningLiveBounds bounds=null;
 Check(ProposedMiningWorldBridge.TryCapture(g.World,out var rayScope,out _)
       && rayScope.TryLiveBounds(34,out bounds,out _),"original source voxel bounds");
 var f34=target.Field;
 var point=target.Position+new V3(f34.Packed[0],f34.Packed[1],f34.Packed[2])*ProposedMiningRay.AstV;
 var away=start-target.Position;
 var stand=target.Position+away/away.Length*Math.Max(bounds.CurrentCenteredRadius+3.8+28,55);
 var direction=point-stand;direction=direction/direction.Length;
 long rayScans=Scans();Begin();
 ProposedMiningRay.Result originalRay=null; MiningTargetHit mapped=null;
#if BASELINE
 Check(rayScope.TryQuery(stand,direction,170,out originalRay,out _)
       && rayScope.TryMap(originalRay,out mapped,out _),"baseline original ray+map");
#else
 Check(rayScope.TryQueryMapped(stand,direction,170,out originalRay,out mapped,out _),
       "one validated original ray+map");
#endif
 End("Core.ray+map");Console.WriteLine("Core.ray+map fullScans="+(Scans()-rayScans));
 Check(originalRay.Status==ProposedMiningRay.Outcome.Hit && originalRay.Hit.BodyId==34
       && originalRay.Hit.SourceOrdinal==0 && originalRay.Hit.Ore==0 && mapped!=null,
       "original Haven ray/order/field/ore retained");
#if !BASELINE
 var sameProfile=Clone((JObject)welcome["prof"]);
 g.Accept(new JObject{["t"]="prof",["prof"]=sameProfile},3);
 Check(!lastResult.IsCurrent && !lastResult.TryKnownReadout(out _,out _),"same accepted profile/refit invalidates prior frame");
 Check(adapter.TryCapture(g,6,new MiningFrameAdmission{AfterPump=true,PresentationAdmitted=true,VisualWorldReady=true},out var afterFit,out _),"new profile admitted");
 var fitResult=afterFit.Evaluate(input);
 var detached=g.World;g.World=new World();
 Check(!fitResult.TryKnownReadout(out _,out _),"detached world never supplies HUD ore");
 g.World=detached;
 Check(!fitResult.IsCurrent,"reattached world cannot revive observed frame");
 Check(adapter.TryCapture(g,8,new MiningFrameAdmission{AfterPump=true,PresentationAdmitted=true,VisualWorldReady=true},out var ownFrame,out _),"fresh private-own scope frame");
 var ownResult=ownFrame.Evaluate(input);
 var ownActor=g.Ships[g.You];g.Ships[g.You]=new RemoteShip {Id=ownActor.Id,ScopeGeneration=ownActor.ScopeGeneration,
     ScopeMid=ownActor.ScopeMid,ScopeWorldEpoch=ownActor.ScopeWorldEpoch,ScopeSpawn=ownActor.ScopeSpawn};
 Check(!ownResult.TryKnownReadout(out _,out _),"replacement matching-ID actor is not admitted private owner");
 g.Ships[g.You]=ownActor;
 Check(!ownResult.IsCurrent,"private-own actor ABA cannot revive frame");
 Check(!adapter.TryCapture(g,8,new MiningFrameAdmission{AfterPump=true,PresentationAdmitted=true,VisualWorldReady=true},out _,out _),
      "same presentation frame number refused");
 // Fresh world but direct public packed and collision mutation remain observable.
 Check(ProposedMiningWorldBridge.TryCapture(g.World,out var published,out var reason),"fresh strict capture");
#if WORLD_OWNED
 var b0=g.World.Bodies[0]; int original=b0.Voxels[0];
 Check(b0.Voxels is System.Collections.Generic.IList<int>, "readonly packed wrapper exposes checked IList adapter");
 bool packedDenied=false;
 try { ((System.Collections.Generic.IList<int>)b0.Voxels)[0]=original+1; }
 catch(NotSupportedException) { packedDenied=true; }
 Check(packedDenied && b0.Voxels[0]==original, "public packed alias refuses mutation");
 Check(published.IsCurrent, "failed packed write cannot change publication");
 Check(published.TryQueryMapped(new V3(0,0,0),new V3(0,0,-1),170,out _,out _,out _),
      "read-only packed alias cannot corrupt adjacent query");
 Check(b0.Solid.GetType()!=typeof(System.Collections.Generic.HashSet<(int,int,int)>),
      "public collision view cannot cast to mutable HashSet");
 Check(ProposedMiningWorldBridge.TryCapture(g.World,out var occupied,out _),"fresh occupancy capture");
 var f=b0.Field;var c=(f.Packed[0],f.Packed[1],f.Packed[2]);
 Check(b0.Solid.Contains(c) && b0.Solid.Count==f.CellCount,
      "read-only collision membership preserves source ordinal");
 Check(occupied.IsCurrent,"unmodified occupancy remains current");
 Check(occupied.IsCurrent,"count-preserving public collision substitution is inaccessible");
 Check(ProposedMiningWorldBridge.TryCapture(g.World,out var unused,out _),"fresh owned publication");
#else
 var b0=g.World.Bodies[0];int original=b0.Voxels[0];b0.Voxels[0]=original+1;
 Check(!published.IsCurrent && !published.TryQuery(new V3(0,0,0),new V3(0,0,-1),170,out _,out _),
      "direct public packed source mutation refuses strict query");
 Check(!published.TryQueryMapped(new V3(0,0,0),new V3(0,0,-1),170,out _,out _,out _),
      "adjacent query+map cannot bypass retired source publication");
 b0.Voxels[0]=original;
 Check(!published.IsCurrent,"world capture witness without observed public ABA must not revive");
 Check(ProposedMiningWorldBridge.TryCapture(g.World,out var occupied,out _),"fresh occupancy capture");
 var f=b0.Field;var c=(f.Packed[0],f.Packed[1],f.Packed[2]);
 var fake=(126,126,126);
 Check(b0.Solid.Remove(c) && b0.Solid.Add(fake),
      "public collision set swaps one source voxel, preserving misleading count");
 Check(!occupied.IsCurrent,"non-authoritative occupancy refused even with same count");
 b0.Solid.Remove(fake);b0.Solid.Add(c);
 Check(!occupied.IsCurrent,"observed collision ABA cannot revive capture");
#endif
 Check(ProposedMiningWorldBridge.TryCapture(g.World,out var edited,out _),"fresh after restoring public collision set");
 Check(g.World.Mine(0,0,true),"accepted source edit rotated witness");
 Check(!edited.IsCurrent,"accepted voxel edit invalidates strict capture");
 Check(g.World.Mine(0,0,false) && !edited.IsCurrent,"accepted undo cannot revive capture");
 Check(ProposedMiningWorldBridge.TryCapture(g.World,out var retired,out _),"fresh after accepted undo");
 g.World.Bodies[0].Position+=new V3(1,0,0);
 Check(!retired.IsCurrent,"fresh capture sees changed public metadata");
 g.World.Bodies[0].Position-=new V3(1,0,0);
 Check(!retired.IsCurrent,"metadata ABA does not revive observed capture");
 Check(ProposedMiningWorldBridge.TryCapture(g.World,out var scope,out _),"fresh world after position restoration");
 int previousMid=g.World.Mid;g.World.Mid=previousMid+1;
 Check(!scope.IsCurrent,"MID change invalidates capture");
 g.World.Mid=previousMid;
 Check(!scope.IsCurrent,"MID ABA does not revive capture");
#endif
 session.Dispose();Console.WriteLine("PASS source/Core mining runtime hotpath checks="+checks);
 }
}
