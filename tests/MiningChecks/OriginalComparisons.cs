// Reviewed composition harness, adapted for first published World/Edits nonreusing witness.
using System;
using System.IO;
using System.Reflection;
using System.Collections.Concurrent;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Proposed;
using Qub3.Native.Proposed;
using Qub3.Native.Proposed.MiningAdapter;
class Program {
 static int checks,queries,displays,edits,bounds;
 static void Need(bool x,string s){checks++;if(!x)throw new Exception(s);}
 static void Near(double a,double b,string s)=>Need(!double.IsNaN(a)&&!double.IsInfinity(a)&&Math.Abs(a-b)<=1e-8*Math.Max(1,Math.Abs(b)),s+": "+a+" != "+b);
 static V3 V(JToken x)=>new V3((double)x[0],(double)x[1],(double)x[2]);
 static JArray A(V3 v)=>new JArray(v.X,v.Y,v.Z);
 static void Vector(V3 a,JToken x,string s){Near(a.X,(double)x[0],s+"X");Near(a.Y,(double)x[1],s+"Y");Near(a.Z,(double)x[2],s+"Z");}
 static JObject Flight()=>JObject.Parse(@"{'speed':100,'turn':2,'radius':3,'hub':false,'boosting':false,'free':0,'handling':{'turn':1,'brake':1}}");
 internal static JObject Profile(double xp)=>new JObject{["callsign"]="Controlled Mining Fixture",["cargo"]=new JObject(),["vault"]=new JObject(),["tradeSeq"]=0,["credits"]=0,["skills"]=new JObject{["mining"]=xp},["fit"]=new JObject{["tool"]=JValue.CreateNull(),["util"]=JValue.CreateNull(),["mod"]=JValue.CreateNull(),["gun1"]=JValue.CreateNull(),["gun2"]=JValue.CreateNull()}};
 internal sealed class Harness:IDisposable {
  public readonly Session S;public readonly Game G;public readonly ProposedMiningFrameAdapter Adapter=new ProposedMiningFrameAdapter();public long Frame;public int Notifications;
  public Harness(JObject w,int minor=3){S=new Session("http://127.0.0.1:1",minor){Connected=true,Generation=1};G=new Game(S,SourceMiningCatalog.SharedSha256);G.Pump(0);G.VoxelChanged+=(f,i,r)=>Notifications++;
   Put(new JObject{["t"]="welcome",["pid"]="root-offline-mining",["prof"]=Profile(0),["protocol"]=new JObject{["name"]="qub3-native",["major"]=1,["minor"]=minor,["catalogHash"]=SourceMiningCatalog.SharedSha256,["features"]=minor==8 ?
    new JArray("hub-flight","account-cookie","world-chunks","ack-replay","hub-docking","hub-services","sector-travel","combat-fire","skill-requests","fishing-intent","mining-intent","sector-social") : minor==7 ?
    new JArray("hub-docking","sector-travel","hub-services","combat-fire","skill-requests","fishing-intent","mining-intent") : new JArray("sector-travel","hub-services")},["chatDisabled"]=false});
   Match(w);
  }
  public void Send(JObject m)=>S.Incoming.Enqueue(new InboundFrame(S.Generation,m));
  public void Pump(){G.Pump(1);Need(!G.Fatal,"actual accepted parser nonfatal: "+G.ProtocolFault);}
  public void Put(JObject m){Send(m);Pump();}
  public void Match(JObject w){var p=(JArray)w["phases"][0]["cases"][0]["o"];Send(new JObject{["t"]="match",["mode"]=w["sector"].DeepClone(),["sector"]=w["sector"].DeepClone(),["mid"]=w["mid"].DeepClone(),["you"]=1,["nativeFlight"]=Flight(),["ships"]=new JArray{new JObject{["id"]=1,["name"]="Offline Mining",["team"]=0,["sp"]=1,["alive"]=true,["lo"]=new JObject{["hull"]="interceptor",["wep"]="laser",["wep2"]="rocket"},["p"]=p.DeepClone(),["v"]=new JArray(0,0,0),["q"]=new JArray(0,0,0,1),["thr"]=0,["st"]=new JObject{["hp"]=900,["sh"]=250}}}});foreach(JObject f in (JArray)w["frames"])Send((JObject)f.DeepClone());Pump();Motion(V(p),0,false);Need(G.Playing&&G.LocalAlive&&G.World.Ready,"actual Game ready/live");}
  public void Motion(V3 p,double xp,bool whale){Send(new JObject{["t"]="prof",["prof"]=Profile(xp)});Send(new JObject{["t"]="m",["sp"]=1,["ack"]=0,["p"]=A(p),["v"]=new JArray(0,0,0),["av"]=new JArray(0,0,0),["q"]=new JArray(0,0,0,1),["be"]=1,["bcd"]=0,["thr"]=0,["eo"]=false,["nativeFlight"]=Flight()});Send(new JObject{["t"]="s",["ts"]=1000000,["whale"]=whale?new JObject():null,["s"]=new JArray{new JArray(1,p.X,p.Y,p.Z,0,0,0,1,0,0,0,900,250,1,0,0)}});Pump();}
  public void Apply(JArray e){var rows=new JArray();foreach(JArray x in e)rows.Add(new JArray((bool)x[2]?"vx":"vr",(int)x[0],(int)x[1]));Send(new JObject{["t"]="e",["e"]=rows});Pump();}
  public MiningFrameCapture Capture(){Need(Adapter.TryCapture(G,++Frame,new MiningFrameAdmission{AfterPump=true,PresentationAdmitted=true,VisualWorldReady=true},out var c,out var why),"current capture "+why);return c;}
  public void Dispose(){Adapter.Retire();S.Dispose();}
 }
 internal static MiningFrameKnownInput Known(Harness h,JToken q){var p=q["presentation"];var s=p["spec"];return new MiningFrameKnownInput{Tool=true,Released=(bool)s["released"],Fire1=(bool)s["fire1"],Fire2=(bool)s["fire2"],FishActive=false,HudAdmitted=(bool)p["expected"]["hudAdmitted"],MiningXP=(double)h.G.Station.Profile["skills"]["mining"],VisualPosition=V(s["visual"]),AimKnown=true,AimDirection=V(q["d"]),OpacityRandom=.25,WhaleKnowledge=MiningWhaleKnowledge.KnownNoActualView};}
 static void Display(Harness h,JToken q){var p=q["presentation"];var s=p["spec"];var e=p["expected"];h.Motion(V(q["o"]),(double)s["xp"],(bool)s["whale"]);var capture=h.Capture();var result=capture.Evaluate(Known(h,q));Need(result.Status==MiningFrameStatus.Known,"known source presentation: "+result.Reason);Need(result.QueryCount==1,"one fresh query per presentation");var final=result.Presentation;Need(final!=null&&final.HitKnown,"known exact hit/miss");Need(final.Beam.Visible==(bool)e["visible"],"original beam visibility");var ray=e["rays"][0];Vector(final.QueryOrigin,ray["o"],"source predicted origin");Vector(final.QueryDirection,ray["d"],"source aim direction");Near(final.QueryRange.Value,(double)ray["range"],"source query range");var text=e["texts"].FirstOrDefault();Need(final.Readout==(text==null?null:(string)text["text"]),"source HUD readout");Need(final.ReadoutColor==(text==null?null:(string)text["color"]),"source readout color");if(final.Beam.Visible){Vector(final.Beam.Midpoint,e["mid"],"source beam midpoint");Near(final.Beam.Length,(double)e["length"],"source beam length");Near(final.Beam.Opacity,(double)e["opacity"],"source opacity");var quat=e["q"];Near(final.Beam.RotationFromUp.X,(double)quat[0],"source qX");Near(final.Beam.RotationFromUp.Y,(double)quat[1],"source qY");Near(final.Beam.RotationFromUp.Z,(double)quat[2],"source qZ");Near(final.Beam.RotationFromUp.W,(double)quat[3],"source qW");foreach(var color in e["particleColors"])Need(final.HeldHitParticleColor==(int)color,"ore zero truthiness color");}displays++;}
 static void WorldCase(JObject w){using var h=new Harness(w);Need(ProposedMiningWorldBridge.TryCapture(h.G.World,out var bridge,out var why),"actual published world bridge "+why);var radii=h.G.World.Bodies.ToDictionary(x=>x.Id,x=>x.Radius);MiningFrameResult previous=null;
  foreach(JObject phase in (JArray)w["phases"]){var es=(JArray)phase["edits"];h.Apply(es);edits+=es.Count;if(es.Count>0){Need(!bridge.IsCurrent,"accepted edits retire captured witness");Need(ProposedMiningWorldBridge.TryCapture(h.G.World,out bridge,out why),"recapture after edit "+why);}else Need(bridge.IsCurrent,"unmodified publication remains current");
   foreach(JObject b in (JArray)phase["expectedLiveBounds"]){Need(bridge.TryLiveBounds((int)b["sourceId"],out var live,out why),"known current live bounds "+why);Need(live.LiveCellCount==(int)b["count"],"actual remaining source ordinal count");Near(live.CurrentCenteredRadius,(double)b["centeredRadius"],"original centered astRadius");Need(live.WireBodyId==(int)b["wireBodyId"]&&live.SourceId==(int)b["sourceId"],"wire ID not source ID");Need(live.HasOccupiedExtents==((int)b["count"]>0),"known empty vs unknown bounds");if(live.HasOccupiedExtents){Vector(live.LocalMin,b["rawMin"],"raw source minimum");Vector(live.LocalMax,b["rawMax"],"raw source maximum");}bounds++;}
   foreach(var b in h.G.World.Bodies)Near(b.Radius,radii[b.Id],"mining adapter never mutates collision/LOD radius");
   foreach(JObject q in (JArray)phase["cases"]){Need(bridge.TryQuery(V(q["o"]),V(q["d"]),(double)q["range"],out var ray,out why),"actual fresh query "+why);var e=q["expected"];bool hit=e.Type!=JTokenType.Null;Need(ray.Status==(hit?ProposedMiningRay.Outcome.Hit:ProposedMiningRay.Outcome.Miss),"original ray hit/miss");if(hit){Need(bridge.TryMap(ray,out var mapped,out why),"actual candidate mapping "+why);Need(ray.Hit.SourceId==(int)e["sourceId"]&&ray.Hit.SourceOrdinal==(int)e["index"],"source field/ordinal");Need(mapped.Ore==(int)e["ore"],"ore incl zero");Near(mapped.Metres,(double)e["t"],"original ray distance");}else Need(!bridge.TryMap(ray,out _,out _),"known Miss handled explicitly not mapped to hit");queries++;if(q["presentation"].Type!=JTokenType.Null)Display(h,q);}
  }
  Need(h.Notifications==editsFor(w),"actual Game VoxelChanged only authoritative changes");
  // Real Game replacement can leave old World published; the Game frame must still retire.
  var sample=(JObject)w["phases"][0]["cases"].First(x=>x["presentation"].Type!=JTokenType.Null);h.Motion(V(sample["o"]),0,false);var old=h.Capture();previous=old.Evaluate(Known(h,sample));var detached=h.G.World;h.Match(w);Need(detached.Ready&&detached.Edits.IsValid,"actual old world can stay standalone published after replacement");Need(!old.IsCurrent&&!previous.IsCurrent&&previous.Presentation==null,"old result cannot survive actual Game.World replacement");Need(ProposedMiningWorldBridge.TryCapture(detached,out _,out _),"world-only bridge cannot know owner replacement, caller guard matters");
 }
 static JObject Fit(string id){var fit=(JObject)Profile(0)["fit"].DeepClone();fit["tool"]=id==null?JValue.CreateNull():new JValue(id);return fit;}
 static void CommandCase(JObject w,int minor){using var h=new Harness(w,minor);var p=(JObject)w["phases"][0]["cases"][0];h.Motion(V(p["o"]),0,false);Need(h.G.MiningSupported&&h.G.MiningInputAllowed,"7 accepted world+known empty tool");
   var queue=(ConcurrentQueue<string>)typeof(Session).GetField("outgoing",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(h.S);
   void AssertWire(Command c,int flags){h.G.Step(c);h.G.Flush();var input=queue.Select(x=>JObject.Parse(x)).Last(x=>(string)x["t"]=="in");var row=(JArray)input["c"][0];Need(((int)row[8]&35)==flags,"actual Game.Step and Flush tool/fire bits: "+row);Need(row.Count==(flags==0?9:16),"source command columns");}
   var cmd=new Command{FirePrimary=true,MiningTool=true,FireTimeMs=1000,FireAimPrimary=new V3(0,0,-1),FireAimSecondary=new V3(0,0,-1)};
   AssertWire(cmd,33);
   cmd.FirePrimary=false;cmd.FireSecondary=true;AssertWire(cmd,34);
   var admittedOwn=h.G.Ships[h.G.You];
   h.G.Ships[h.G.You]=new RemoteShip{Id=admittedOwn.Id,ScopeGeneration=admittedOwn.ScopeGeneration,
     ScopeMid=admittedOwn.ScopeMid,ScopeWorldEpoch=admittedOwn.ScopeWorldEpoch,ScopeSpawn=admittedOwn.ScopeSpawn};
   Need(!h.G.MiningInputAllowed,"forged matching-scope public actor cannot enable mining");
   h.G.Ships[h.G.You]=admittedOwn;
   var materials=new JObject{["ferrite"]=3,["lumen"]=0,["pyrene"]=0,["qubite"]=0,["scrap"]=2,["circuitry"]=0,["core"]=0,["prism"]=0,["hcore"]=0};
   h.Put(new JObject{["t"]="cg",["cargo"]=materials,["vault"]=new JObject(),["credits"]=0,["tradeSeq"]=0,["skills"]=new JObject{["mining"]=1.5},["fit"]=Fit(null)});
   Need(h.G.TryMiningXP(out var xp)&&xp==1.5,"accepted original fractional mining XP");
   Need(h.G.TryMiningCargoText(out var cargoText)&&cargoText.Contains("ferrite ×3")&&cargoText.Contains("scrap ×2"),"accepted Node ore/salvage cargo");
   materials.Remove("scrap");h.Put(new JObject{["t"]="cg",["cargo"]=materials,["vault"]=new JObject(),["credits"]=0,["tradeSeq"]=0,["fit"]=Fit(null)});
   Need(!h.G.TryMiningCargoText(out _),"missing salvage count stays unknown");
   h.Put(new JObject{["t"]="cg",["cargo"]=new JObject(),["vault"]=new JObject(),["credits"]=0,["tradeSeq"]=0,["fit"]=Fit("rig1")});
   Need(!h.G.MiningInputAllowed,"fitted fishing rig never mining permission");
   Need(h.G.FishingSupported&&h.G.FishingInputAllowed,"7 retains admitted source rig path");
   AssertWire(new Command{FishingTool=true,FirePrimary=true,FireSecondary=true,FireAimPrimary=new V3(0,0,-1),FireAimSecondary=new V3(0,0,-1)},33);
   AssertWire(new Command{FishingTool=true,MiningTool=true,FirePrimary=true,FireAimPrimary=new V3(0,0,-1),FireAimSecondary=new V3(0,0,-1)},0);
   cmd.FirePrimary=true;cmd.FireSecondary=false;AssertWire(cmd,0); // stale tool intent cannot become a gun shot
   h.Put(new JObject{["t"]="cg",["cargo"]=new JObject(),["vault"]=new JObject(),["credits"]=0,["tradeSeq"]=0,["fit"]=Fit("mlaser2")});
   Need(h.G.MiningInputAllowed,"fitted source mining laser accepts tool");
   AssertWire(new Command{FishingTool=true,FirePrimary=true,FireAimPrimary=new V3(0,0,-1),FireAimSecondary=new V3(0,0,-1)},0);
   h.G.World=new World();Need(!h.G.MiningInputAllowed,"replacement world invalidates tool permission");
 }
 // Strict Hub declaration with no ore/salvage fields tests the *scope* boundary;
 // original Hub source instead has n=0 asteroids and hulk source shapes (JS oracle).
 static void HubCase(JObject original,int minor){using var h=new Harness(original,minor);int mid=(int)original["mid"]+100;
  var world=new JObject{["sector"]="hub",["mid"]=mid,["frames"]=new JArray{
   new JObject{["t"]="nw",["begin"]=true,["mid"]=mid,["sector"]="hub",["mode"]="hub",
     ["bound"]=3300,["voxelSize"]=1.5,["torus"]=new JObject{["R"]=81,["r"]=13},
     ["gates"]=new JArray(),["clouds"]=new JArray(),["bodyCount"]=0,["voxelIntegers"]=0},
   new JObject{["t"]="nw",["end"]=true,["mid"]=mid}},
   ["phases"]=new JArray{new JObject{["cases"]=new JArray{new JObject{["o"]=new JArray(0,0,600)}}}}};
  h.Match(world);
  Need(h.G.Sector=="hub"&&h.G.World.Ready&&h.G.World.Edits.Ready
   &&h.G.World.Edits.FieldCount==0&&h.G.World.DeclaredBodyCount==0,
   "real Game accepted strict Hub no-fields publication, not a fabricated unscoped permission");
  Need(h.G.MiningSupported&&h.G.MiningInputAllowed&& !h.G.FishingInputAllowed,
   "only native7 admitted local scoped Hub owner with accepted known empty standard laser can tool");
  var queue=(ConcurrentQueue<string>)typeof(Session).GetField("outgoing",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(h.S);
  void Wire(Command cmd,int expected){h.G.Step(cmd);h.G.Flush();var row=(JArray)queue.Select(x=>JObject.Parse(x))
    .Last(x=>(string)x["t"]=="in")["c"][0];Need(((int)row[8]&35)==expected,"Hub real Game7 tool/fire flags: "+row);}
  Wire(new Command{MiningTool=true,FirePrimary=true},33);
  Wire(new Command{MiningTool=true,FireSecondary=true},34);
  Wire(new Command{FishingTool=true,FirePrimary=true,FireSecondary=true},0);
  Wire(new Command{MiningTool=true,FishingTool=true,FirePrimary=true},0);
  h.Put(new JObject{["t"]="cg",["cargo"]=new JObject(),["vault"]=new JObject(),["credits"]=0,["tradeSeq"]=0,["fit"]=Fit("mlaser3")});
  Need(h.G.MiningInputAllowed,"accepted original upgraded laser preserves Hub permission");
  Wire(new Command{MiningTool=true,FireSecondary=true},34);
  h.Put(new JObject{["t"]="cg",["cargo"]=new JObject(),["vault"]=new JObject(),["credits"]=0,["tradeSeq"]=0,["fit"]=Fit("rig1")});
  Need(!h.G.MiningInputAllowed&&!h.G.FishingInputAllowed,"Hub fishing rig cannot grant mining or Hub fish");
  Wire(new Command{MiningTool=true,FirePrimary=true},0);
  Wire(new Command{FishingTool=true,FirePrimary=true},0);
  h.Put(new JObject{["t"]="cg",["cargo"]=new JObject(),["vault"]=new JObject(),["credits"]=0,["tradeSeq"]=0,["fit"]=Fit(null)});
  h.Put(new JObject{["t"]="cg",["cargo"]=new JObject(),["vault"]=new JObject(),["credits"]=0,["tradeSeq"]=0,
    ["fit"]=new JObject{["gun1"]=JValue.CreateNull(),["gun2"]=JValue.CreateNull()}});
  Need(!h.G.MiningInputAllowed,"accepted incomplete Hub fit never infers missing standard laser");
  Wire(new Command{MiningTool=true,FirePrimary=true},0);
  h.Put(new JObject{["t"]="cg",["cargo"]=new JObject(),["vault"]=new JObject(),["credits"]=0,["tradeSeq"]=0,["fit"]=Fit(null)});
  var current=h.G.World;h.G.World=new World{Ready=true,StrictSector=true};
  Need(!h.G.MiningInputAllowed,"Hub new wrong World owner never grants even when marked ready");
  h.G.World=current;
  var ship=h.G.Ships[h.G.You];h.G.Ships[h.G.You]=new RemoteShip{Id=ship.Id,ScopeGeneration=ship.ScopeGeneration,
    ScopeMid=ship.ScopeMid,ScopeWorldEpoch=ship.ScopeWorldEpoch,ScopeSpawn=ship.ScopeSpawn};
  Need(!h.G.MiningInputAllowed,"forged matching-scope Hub actor never admits mining");
  h.G.Ships[h.G.You]=ship;
  h.S.Generation++;h.G.Pump(2);
  Need(!h.G.MiningInputAllowed&&!h.G.MiningSupported,"stale generation withdraws Hub tool");
 }
 static int editsFor(JObject w)=>((JArray)w["phases"]).Sum(x=>((JArray)x["edits"]).Count);
 static int Main(string[] args){try{var oracle=JObject.Parse(File.ReadAllText(args[0]));foreach(JObject w in (JArray)oracle["worlds"])WorldCase(w);foreach(int minor in new[]{7,8}){CommandCase((JObject)oracle["worlds"][0],minor);HubCase((JObject)oracle["worlds"][0],minor);}var report=new JObject{["status"]="PASS",["assertions"]=checks,["queries"]=queries,["originalPresentations"]=displays,["liveBoundsObservations"]=bounds,["authoritativeEdits"]=edits,["scope"]="actual installed all-Core+offlineSession/Game parser/currentWorld/edits+newbridges+unchangedminingleaves+Game7/8 guarded command/profile checks; original controlled3asteroids/1hulk fixtures with valid heterogeneous reorder, supplied current callerUI/visual/XP/whale-view knowledge; not normalflight/Match/wholephysics/Unity/renderer/input device/live authority/performance"};File.WriteAllText(args[1],report.ToString()+"\n");Console.WriteLine(report);return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
