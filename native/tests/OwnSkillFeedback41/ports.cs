using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;
using UnityEngine;
namespace UnityEngine {
 public class Object{public bool dead;public static implicit operator bool(Object o)=>o!=null&&!o.dead;}
 public struct Vector3{public static Vector3 zero=>default;}
 public class Transform{public void SetParent(Transform p,bool b){}}
 public static class Time{public static double realtimeSinceStartupAsDouble=2;}
 public class GameObject:Object{public static bool Fail;public Transform transform=new Transform();public GameObject(string n){}public void SetActive(bool a){}public T AddComponent<T>()where T:new(){if(Fail)throw new Exception("optional allocation port failure");return new T();}}
}
namespace Qub3.UnityClient {
 public static class OwnedUnityResources{public static void Release(GameObject p){p.dead=true;}}
 public sealed class NativeSkillBursts:IDisposable {
  public static bool Fail;public static int Created,Disposed;public SkillBurstPresentation Model;
  public NativeSkillBursts(Func<double> r){if(Fail)throw new Exception("optional visual port failure");Created++;Model=new SkillBurstPresentation(r);}
  public void BeginScope(int g,long e,int m,int s,SkillBurstPresentation.Quality q)=>Model.BeginScope(g,e,m,s,q);
  public bool AcceptOwn(Game g,Game.OwnSkillActivation f)=>Model.AcceptOwn(g,f);
  public void Dispose(){Disposed++;Model.Clear();}
 }
 public sealed class NativeSkillAudio:UnityEngine.Object {
  public readonly SourceSkillAudioGate Gate=new SourceSkillAudioGate();public static List<string> Played=new List<string>();public static int Retired;
  public void Retire(){Retired++;Gate.Retire();}public void SetBus(bool m){}
  public bool Play(string key,SkillAudioActor issued,SkillAudioActor current,SkillAudioWorld world,bool own,Vector3? remote,Vector3 camera,double seconds,bool muted){if(!own||remote.HasValue)throw new Exception("own nonspatial contract");Gate.SetWorld(world);if(muted)return false;if(!Gate.TryPlay(key,issued,current,seconds,out var sound))return false;Played.Add(key+":"+sound);return true;}
 }
 public sealed class WorldView {
  readonly Dictionary<int,RemoteShip> boundActors=new Dictionary<int,RemoteShip>();GameObject root=new GameObject("synthetic scene");public Transform transform=new Transform();NativeVisualQuality visualQuality=NativeVisualQuality.High;
  // @fields@
  // @host@
  public WorldView(Game g){skillSceneWorld=g.World;boundActors[g.You]=g.Ships[g.You];}
  public void Display(Game g,V3 p)=>RecordCompletedOwnSkillVisual(g,p);
  public Game.OwnSkillVisualWitness Witness=>ownSkillVisual;
  public SkillBurstPresentation Model=>ownSkillBursts?.Model;
  public long Consumed=>ownSkillConsumedOrdinal;
  public bool HasAudio=>ownSkillAudio;
  public void Quality(NativeVisualQuality q){visualQuality=q;}
 }
 public sealed class AppPort {public Game game;public WorldView view;public bool EngineBusMuted;
  // @app@
  public void Bind(Game g,WorldView v){game=g;view=v;g.OwnSkillActivationFeedback+=OnOwnSkillActivation;}
  public void Tick(Command command){view.PrepareOwnSkillFeedbackFrame(game);try{game.Step(command);}finally{game.EndOwnSkillFeedbackFrame();}}
 }
}
static class Test {
 static int n;static void Check(bool v,string why){n++;if(!v)throw new Exception("FAIL "+why);}
 static JObject Lo(string hull)=>JObject.Parse("{hull:'"+hull+"',wep:'laser',wep2:'laser',shd:'adaptive',skin:'',trail:'',paint:2,trim:6,gearPaint:-1,eng:0}");
 sealed class F:IDisposable {
  public readonly Session S;public readonly Game G;public readonly WorldView V;public readonly AppPort App=new AppPort();public readonly V3 Visual=new V3(100,200,300);public List<Game.OwnSkillActivation> Facts=new List<Game.OwnSkillActivation>();
  public F(string hull="fighter",bool display=true,bool failFirst=false){NativeSkillAudio.Played.Clear();NativeSkillBursts.Created=NativeSkillBursts.Disposed=0;NativeSkillBursts.Fail=GameObject.Fail=false;
   S=new Session("http://127.0.0.1:1",5){Connected=true,Generation=1};G=new Game(S);G.Pump(.5);
   G.Accept(JObject.Parse("{t:'welcome',pid:'offline',prof:{callsign:'Offline'},protocol:{name:'qub3-native',major:1,minor:5,features:['hub-docking','sector-travel','combat-fire','skill-requests']}}"),1);
   G.Accept(new JObject{["t"]="match",["mid"]=701,["mode"]="hub",["sector"]="hub",["you"]=41,["ships"]=new JArray{new JObject{["id"]=41,["team"]=0,["name"]="Offline",["alive"]=true,["sp"]=1,["p"]=new JArray(0,0,0),["v"]=new JArray(1,2,3),["q"]=new JArray(0,0,0,1),["thr"]=0,["lo"]=Lo(hull),["st"]=JObject.Parse("{hp:100,sh:100}")}},["nativeFlight"]=JObject.Parse("{speed:80,turn:1,radius:3,hub:true,boosting:false,free:0,handling:{turn:1,brake:1}}")},1);
   G.World.Ready=true;
   G.Accept(JObject.Parse("{t:'m',ack:0,sp:1,p:[0,0,0],v:[1,2,3],av:[0,0,0],q:[0,0,0,1],be:1,bcd:0,thr:0,eo:false,gd:false,park:0,sk:[0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0],nativeFlight:{speed:80,turn:1,radius:3,hub:true,boosting:false,free:0,handling:{turn:1,brake:1}}}"),1.5);
   G.Predictor.State.Velocity=new V3(1,2,3);G.Predictor.State.Radius=3;
   Check(G.SkillRequestsSupported&&G.Playing&&G.LocalAlive&&G.IsAdmittedOwnActor(G.Ships[41]),"real private own/request admission scaffold Welcomed="+G.Welcomed+" Skill="+G.SkillRequestsSupported+" Playing="+G.Playing+" Alive="+G.LocalAlive+" Private="+G.IsAdmittedOwnActor(G.Ships[41])+" Note="+G.Note);V=new WorldView(G);
   if(failFirst)G.OwnSkillActivationFeedback+=_=>throw new Exception("optional first observer");
   G.OwnSkillActivationFeedback+=f=>{Check(f.Current(G),"fact current onlyduring private synchronous publication");Facts.Add(f);};App.Bind(G,V);
   if(display){V.Display(G,Visual);Check(V.Witness!=null,"completed-visual port witness");}
   G.SkillEdges.Observe(G.SkillScope,true,0,0);
  }
  public void Press(int bits)=>G.SkillEdges.Observe(G.SkillScope,true,0,bits);
  public void Tick()=>App.Tick(new Command{Throttle=1,Yaw=.5});
  public void Dispose(){V.RetireOwnSkillFeedback();S.Dispose();Check(NativeSkillBursts.Created==NativeSkillBursts.Disposed,"bounded shared burst cleanup");}
 }
 static JToken Fields(object value){if(value==null)return JValue.CreateNull();var type=value.GetType();if(type.IsPrimitive||type.IsEnum||value is string||value is decimal)return JToken.FromObject(value);if(value is Array a){var list=new JArray();foreach(var x in a)list.Add(Fields(x));return list;}var result=new JObject();foreach(var f in type.GetFields(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).OrderBy(x=>x.Name))result[f.Name]=Fields(f.GetValue(value));return result;}
 static void Main(){
  using(var f=new F()){f.Press(7);var before=f.G.Predictor.State.Position;f.Tick();Check(f.Facts.Count==3&&f.Facts.Select(x=>x.Use.Slot).SequenceEqual(new[]{0,1,2}),"actual successful selectedslot order");Check(f.Facts.Select(x=>x.Use.Key).SequenceEqual(new[]{"flare","repair","overcharge"}),"actual selectedsource keys");Check(f.Facts.All(x=>x.Use.Sequence==1&&x.Visual.Position.X==100&&x.Use.Velocity.X==1&&x.Use.Radius==3&&x.Use.Rotation.W==1),"realSeq/preflightgeometry/previousvisual notfuturepredictor");Check(f.G.Predictor.State.Position.X!=before.X||f.G.Predictor.State.Position.Y!=before.Y,"flight proceeds after feedback");Check(f.V.Model.ParticleCount==24&&f.V.Model.FlashCount==3,"reused leaf fullsource bursts");Check(NativeSkillAudio.Played.Count==3&&NativeSkillAudio.Played[2]=="overcharge:Overcharge","reusedownnonspatial audioaliases");Check(f.Facts.All(x=>!x.Current(f.G)),"cached facts expire aftersynchronous command");int count=NativeSkillAudio.Played.Count;f.V.ConsumeOwnSkillActivation(f.G,f.Facts[0],3,false);Check(count==NativeSkillAudio.Played.Count,"cached fact cannot resurrect");
   f.G.BeginOwnSkillFeedbackFrame(f.V.Witness);f.G.Predictor.Reconcile(JObject.Parse("{t:'m',ack:0,sp:1,p:[0,0,0],v:[1,2,3],av:[0,0,0],q:[0,0,0,1],be:1,bcd:0,thr:0,eo:false,gd:false,park:0,sk:[0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0],nativeFlight:{speed:80,turn:1,radius:3,hub:true,boosting:false,free:0,handling:{turn:1,brake:1}}}"));f.G.EndOwnSkillFeedbackFrame();Check(f.Facts.Count==3,"actual pending reconciliation replay neverpublishes");
  }
  using(var f=new F(display:false)){f.Press(1);f.Tick();Check(f.Facts.Count==0,"forward unknownvisual setup");f.V.Display(f.G,f.Visual);f.G.BeginOwnSkillFeedbackFrame(f.V.Witness);f.G.Predictor.Reconcile(JObject.Parse("{t:'m',ack:0,sp:1,p:[0,0,0],v:[1,2,3],av:[0,0,0],q:[0,0,0,1],be:1,bcd:0,thr:0,eo:false,gd:false,park:0,sk:[0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0],nativeFlight:{speed:80,turn:1,radius:3,hub:true,boosting:false,free:0,handling:{turn:1,brake:1}}}"));f.G.EndOwnSkillFeedbackFrame();Check(f.Facts.Count==0,"replay afterunknown forward cannot invent feedback");}
  using(var f=new F()){f.Press(1);f.Tick();var cached=f.Facts[0].Use;f.G.BeginOwnSkillFeedbackFrame(f.V.Witness);f.G.Predictor.SkillSucceeded(cached,false);f.G.EndOwnSkillFeedbackFrame();Check(f.Facts.Count==1,"cached Use outside real Predictor observation cannotrepublish");}
  using(var f=new F("anchor")){f.G.Predictor.State.Skill.Recall=5;f.G.Predictor.State.Skill.Tethered=2;f.Press(4);f.Tick();Check(f.G.Predictor.State.Skill.Cd[2]>.28&&f.G.Predictor.State.Skill.Cd[2]<.3&&f.Facts.Count==0,"recall+tether cooldownchange is NULL notactivation");}
  using(var f=new F()){f.G.Predictor.State.Skill.Cd[0]=5;f.Press(1);f.Tick();Check(f.Facts.Count==0,"cooldown refusal notactivation");}
  foreach(string mode in new[]{"unknown","generation","world","actor","loadout","dead","nonfinite"})using(var f=new F(display:mode!="unknown")){if(mode=="generation")f.S.Generation++;if(mode=="world")f.G.World=new World{Ready=true,Sector="hub"};if(mode=="actor"){var a=f.G.Ships[41];f.G.Ships[41]=new RemoteShip{Id=41,Hull=a.Hull,Loadout=a.Loadout,ScopeGeneration=1,ScopeWorldEpoch=f.G.WorldEpoch,ScopeMid=f.G.MatchMid,ScopeSpawn=1};}if(mode=="loadout")f.G.Ships[41].Loadout=(JObject)f.G.Ships[41].Loadout.DeepClone();if(mode=="dead")f.G.Accept(new JObject{["t"]="s",["ts"]=2000,["s"]=new JArray{new JArray(41,0,0,0,0,0,0,1,0,0,0,0,0,0,0,3,0,0,0,0,0,0)}},2);if(mode=="nonfinite")f.V.Display(f.G,new V3(double.NaN,0,0));f.Press(1);f.Tick();Check(f.Facts.Count==0&&NativeSkillAudio.Played.Count==0,mode+" refuses unknown/wrong visual scope");}
  using(var f=new F()){f.G.OwnSkillActivationFeedback+=fact=>{f.V.ConsumeOwnSkillActivation(f.G,fact,3,false);f.G.Predictor.SkillSucceeded(fact.Use,false);};f.Press(1);f.Tick();Check(f.Facts.Count==1&&f.V.Model.ParticleCount==24&&NativeSkillAudio.Played.Count==1,"command/slot+consumerordinal duplicate once");}
  using(var f=new F(failFirst:true)){f.G.OwnSkillActivationFeedback+=_=>throw new Exception("optional observer");bool ran=false;f.G.OwnSkillActivationFeedback+=_=>ran=true;f.Press(1);f.Tick();Check(f.G.Predictor.Sequence==1&&f.G.Predictor.Pending.Count==1&&f.Facts.Count==1&&ran,"callback failure no flight/wire/sequence veto");}
  using(var f=new F()){NativeSkillBursts.Fail=GameObject.Fail=true;f.Press(1);f.Tick();Check(f.G.Predictor.Sequence==1&&f.Facts.Count==1&&!f.V.HasAudio,"allocation ports failure contained, no gameplayveto");f.V.ConsumeOwnSkillActivation(f.G,f.Facts[0],3,false);Check(!f.V.HasAudio,"failure doesnotreplay");}
  using(var f=new F()){f.Press(1);f.Tick();var old=f.V.Model;f.G.Accept(new JObject{["t"]="e",["mid"]=f.G.MatchMid,["e"]=new JArray{new JArray("lo",41,Lo("fighter"),new JObject())}},2);f.V.SyncOwnSkillFeedbackScope(f.G,false);Check(f.V.Model==null&&!f.V.HasAudio&&f.V.Witness==null,"actual lo event retires own scope/resources");}
  using(var f=new F()){f.App.EngineBusMuted=true;f.Press(1);f.Tick();Check(f.Facts.Count==1&&f.V.Model.ParticleCount==24&&NativeSkillAudio.Played.Count==0,"muted audio doesnot suppress sourcevisuals orplay");}
  foreach(string mode in new[]{"left","fatal","disconnect","generation","world","death"})using(var f=new F()){f.Press(1);f.Tick();var witness=f.V.Witness;if(mode=="left")f.G.Accept(new JObject{["t"]="left",["prof"]=new JObject()},2);if(mode=="fatal")f.G.Accept(new JObject{["t"]="refused",["msg"]="offline"},2);if(mode=="disconnect")f.S.Connected=false;if(mode=="generation")f.S.Generation++;if(mode=="world")f.G.World=new World{Ready=true,Sector="hub"};if(mode=="death")f.G.Accept(new JObject{["t"]="s",["ts"]=2000,["s"]=new JArray{new JArray(41,0,0,0,0,0,0,1,0,0,0,0,0,0,0,3,0,0,0,0,0,0)}},2);f.V.SyncOwnSkillFeedbackScope(f.G,false);Check(f.V.Model==null&&!f.V.HasAudio&&f.V.Witness==null,mode+" retires owned effects");if(mode=="death"){f.G.Accept(new JObject{["t"]="s",["ts"]=2100,["s"]=new JArray{new JArray(41,0,0,0,0,0,0,1,0,0,0,100,100,1,0,0,0,0,0,0,0,0)}},2.1);Check(!witness.Current(f.G),"alive snapshot cannot resurrect old life visual");}}
  using(var f=new F()){f.G.Accept(new JObject{["t"]="e",["mid"]=f.G.MatchMid,["e"]=new JArray{new JArray("sk",41,"flare")}},2);Check(f.Facts.Count==0&&NativeSkillAudio.Played.Count==0,"raw legacy sk doesnotpublishown activation");}
  using(var f=new F()){f.V.Quality(NativeVisualQuality.Low);f.Press(1);f.Tick();Check(f.V.Model.ParticleCount==10&&Math.Abs(f.V.Model.GetFlash(0).Size-20.25)<1e-8,"source lowquality uses shared reducedcounts/flashscale");}
  using(var f=new F("sapper")){f.Press(4);f.Tick();Check(f.Facts[0].Use.Key=="mines"&&f.V.Model.ParticleCount==0&&f.V.Model.FlashCount==0&&NativeSkillAudio.Played.SequenceEqual(new[]{"mines:Deploy"}),"own mines is original audioonly cue not spawned mines");}
  using(var f=new F("furnace")){f.Press(4);f.Tick();Check(f.Facts[0].Use.Key=="vent"&&f.V.Model.ParticleCount==0&&f.V.Model.FlashCount==0&&!f.V.HasAudio,"vent selected success has no skillFx one-shot/outcome");}
  var model=new SkillBurstPresentation(()=>.4);model.BeginScope(1,1,1,1,SkillBurstPresentation.Quality.High);Check(!model.Accept(new SkillBurstPresentation.AcceptedEvent{Type=SkillBurstPresentation.Kind.Skill,Skill="flare",Generation=1,WorldEpoch=1,MatchId=1,OwnSpawn=1,ActorId=41,ActorSpawn=1,CurrentActorSpawn=1,EventId=1,VisualAdmission=true,RemoteActor=false,Alive=true,Position=new V3(),Velocity=new V3(),Rotation=Q4.Identity,Radius=3}),"old remoteKindSkill gate still rejectsown");
  foreach(var pair in SkillPresentation.HullSkill){var s=new FlightSkillState{Hull=pair.Key};Check(s.Use(2,true)==pair.Value,"source-selected branch "+pair.Key);Check(s.Use(2,true)==null,"cooldown null "+pair.Key);}
  // Actual old/new pure Flight state differential; optional callbacks never change mutations.
  foreach(string hull in SkillPresentation.HullSkill.Keys){var old=new Baseline.FlightState{Position=new V3(1,2,3),Velocity=new V3(4,5,6),Radius=3,Speed=80,Turn=1,Skill=new Baseline.FlightSkillState{Hull=hull}};var now=new FlightState{Position=new V3(1,2,3),Velocity=new V3(4,5,6),Radius=3,Speed=80,Turn=1,Skill=new FlightSkillState{Hull=hull}};for(int i=0;i<3;i++){var c=new Command{Seq=i+1,Throttle=.7,Yaw=.2,Pitch=.3,SkillMask=28};var b=new Baseline.Command{Seq=i+1,Throttle=.7,Yaw=.2,Pitch=.3,SkillMask=28};Baseline.Flight.Advance(old,b);Flight.Advance(now,c,_=>throw new Exception("optional"));Check(JToken.DeepEquals(Fields(old),Fields(now)),"pre-feature physics+allskillmutations bytevalueequivalent "+hull+" "+i);}}
  Console.WriteLine("PASS source41 actualCore/verbatimshipping host+App syntheticports "+n+" checks; no Unity/GUI/speaker/player.");
 }
}
