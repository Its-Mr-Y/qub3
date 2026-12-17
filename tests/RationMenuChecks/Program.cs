using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

// GUI/session dependencies are test doubles; the two complete render bodies,
// Escape toggle branch, Resume row and CloseMenu body are extracted unchanged.
static class Program {
  static int checks;
  static void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
  static void Main(string[] args) {
    var cases = JArray.Parse(System.IO.File.ReadAllText(args[0]));
    foreach (JObject row in cases) foreach (float width in new[]{480f,800f}) foreach (bool docked in new[]{false,true}) {
      var game = new GameModel { BioState = row["snapshot"] as JObject, Docked = docked };
      var menu = new MenuProbe { game=game };
      menu.Escape(); Check(menu.menu, "Escape opens menu: "+row["name"]);
      menu.Render(width); Check(menu.Rows.Count == 11 && menu.Rows.ContainsKey("cargo"), "all navigation and utility rows render");
      bool active = (bool)row["active"];
      Check(menu.Notes[0].Contains("Bastion Broth") == active, "correct flight ration telemetry");
      menu.DrawResume(); menu.Rows["resume"]();
      Check(!menu.menu && menu.Resets == 2, "Resume closes and neutralizes input");
      menu.Escape(); menu.Render(width); menu.Escape();
      Check(!menu.menu && menu.Resets == 4, "Escape closes after menu rendering");
      var station = new StationProbe { game=game, contentWidth=width };
      station.Render(); Check(station.Entries == 6 && station.Cards == 6, "complete station Deck renders");
      Check(station.Status.Contains("Bastion Broth") == active, "correct station ration telemetry");
      if (row["wire"] is JObject wire) {
        Check((string)wire["buff"]?["name"] == (active ? "Cryomoss Bastion Broth" : null),
          "retained v32.4 lookup tolerates actual native wire snapshot");
      }
    }
    // Exercise the retained Game.cs receiver on actual candidate-native wire rows.
    var retained = new RetainedGameProbe();
    JObject activeWire = null;
    foreach (JObject row in cases) if ((bool)row["active"]) activeWire = (JObject)row["wire"];
    Check(activeWire != null, "active wire fixture exists");
    foreach (JObject row in cases) if (row["wire"] is JObject wire && !(bool)row["active"]) {
      retained.Receive(activeWire, 10);
      var previous = retained.BioState;
      Check((string)previous["buff"]?["name"] == "Cryomoss Bastion Broth", "retained active payload intact");
      retained.Receive(wire, 20);
      Check(!Object.ReferenceEquals(previous, retained.BioState), "retained receiver replaces snapshot");
      Check(retained.BioState["buff"] == null && (string)retained.BioState["buff"]?["name"] == null,
        "retained absent buff clears previous active or expired data");
      Check(retained.BioStateReceivedAt == 20 && JToken.DeepEquals(retained.BioState, wire), "retained snapshot exact");
      var cloned = (JObject)wire.DeepClone();
      retained.Receive(cloned, 30); cloned["probe"] = true;
      Check(retained.BioState["probe"] == null, "retained receiver deep clones input");
    }
    retained.Receive(activeWire, 40);
    var accepted = retained.BioState;
    foreach (int gate in new[]{0,1,2}) {
      retained.Welcomed = gate != 0; retained.Session.Connected = gate != 1;
      retained.Generation = gate == 2 ? 2 : 1;
      retained.Receive(new JObject { ["t"]="bio_state" }, 50);
      Check(Object.ReferenceEquals(accepted, retained.BioState) && retained.BioStateReceivedAt == 40,
        "retained receiver rejects unwelcomed, disconnected or stale session");
    }
    bool reproduced=false;
    try { var j=JObject.Parse("{\"buff\":null}"); var unused=(string)j["buff"]?["name"]; }
    catch (InvalidOperationException) { reproduced=true; }
    Check(reproduced, "negative control reproduces the original JValue exception");
    Console.WriteLine("PASS "+checks+" ration/menu host checks (GUI stubs; not a visual player test)");
  }
}
class GameModel {
  public bool Fatal=false, Docked, Welcomed=true, Playing=true, LocalAlive=true;
  public string Sector="hub", Callsign="Synthetic pilot";
  public int Hp=100, Shield=100;
  public JObject BioState, PilotProgression;
  public StationModel Station=new StationModel();
  public MatchesModel Matches=new MatchesModel();
  public QuestsModel Quests;
}
class StationModel { public bool Supported=true; public JObject Profile=JObject.Parse("{\"credits\":12,\"rating\":1000,\"lo\":{\"hull\":\"fighter\"}}"); }
class MatchesModel { public bool Queued=false; }
class QuestsModel { public int ClaimableQuestCount=0; }
class SessionModel { public bool Connected=true; }
class SettingsModel { public void OpenPanel(){} }
class StarMapModel { public void SetOpen(bool v,GameModel g){} }
class NativeAccountUI { public enum Form {Password,SignIn}; public Form Current; public void Switch(Form f){Current=f;} }
class Color {}
class GUILayoutOption {}
static class GUILayout {
  public static GUILayoutOption Width(float x)=>null; public static GUILayoutOption Height(float x)=>null;
  public static void Space(float x){} public static void BeginHorizontal(){} public static void EndHorizontal(){}
  public static void BeginVertical(params GUILayoutOption[] x){} public static void EndVertical(){} public static void FlexibleSpace(){}
}
static class Mathf { public static float Floor(float x)=>(float)Math.Floor(x); }
static class NativeUiTheme { public static Color Gold,Secondary,Border; public static string Hex(Color c)=>"#fff"; }
static class NativeMmoPanel {
  public static void ResolveRankTier(int r,out string name,out Color c,out int a,out int b){name="Rookie";c=null;a=b=0;}
  public static int CountReadyBioPlots(GameModel g)=>0;
}
static class CompetitiveMatchState { public static bool Arena(string s)=>false; }
static class NativeMenuSkin {public static object Nav,Button,Primary;}
partial class MenuProbe {
  public GameModel game; public bool menu,hostFailed=false,FlightControlsReady=true,HumanBoardAvailable=true;
  bool pilotWasFocused,menuOpenedThisFrame,menuFocusRequested,menuClearFocus; string pilotError,selectedRowId; int selected;
  object mmoPanel=new object(),pilotGuide=new object(); SessionModel session=new SessionModel();
  SettingsModel settings=new SettingsModel(); StarMapModel starMap=new StarMapModel(); NativeAccountUI accounts=new NativeAccountUI();
  public Dictionary<string,Action> Rows=new Dictionary<string,Action>(); public List<string> Notes=new List<string>(); public int Resets;
  public void Render(float width){Rows.Clear();Notes.Clear();DrawMenuNav(width);}
  void MenuNote(string s){Notes.Add(s);} void ResetOverlayInput(){Resets++;} void ResetLeaveArm(){}
  string NavCaption(string a,string b,bool c)=>a; string FormatSectorName(string s)=>s;
  void MenuRowButton(string id,string text,object style,bool enabled,Action action,params GUILayoutOption[] o){Rows[id]=action;}
  struct Vector2 { public static Vector2 zero => default; } Vector2 menuScroll;
  void OpenCargo(){} string DeckControlHint(bool docked)=>"Controls";
  void OpenStationPage(int page){} void OpenBioLabFromMenu(){} void OpenPvpHubFromMenu(){} void OpenPilotGearFromMenu(){}
  void OpenHumanBoard(){} void OpenPilotGuide(){}
}
class AppModel {public void ToggleBioLabFromDock(){} public void ToggleRankedPvpFromDock(){} public void TogglePilotFromDock(){} public void OpenDockGuide(){} public void OpenPilotGuide(){}}
partial class StationProbe {
  public GameModel game; public float contentWidth; public int Entries,Cards; public string Status;
  JObject profile=>game.Station.Profile; JObject Catalog=JObject.Parse("{\"HULLS\":{\"fighter\":{\"name\":\"Fighter\"}}}");
  object small,btn; AppModel app=new AppModel(); public void Render(){Deck();}
  string Name(string s)=>s; double Number(JToken n)=>n==null?0:(double)n;
  void Text(string s,object style){Status=s;} void Gap(float f){} float Column(float w,int n,int gap)=>w/n;
  void RowStart(){} void RowEnd(){} void Divider(Color c){} bool Button(string a,string b,object c,bool d,bool e)=>false;
  void Defer(Action a){} void MenuEntry(string a,string b,string c,int d,float e){Entries++;}
  void MenuActionEntry(string a,string b,string c,Action d,float e,bool f){Entries++;}
  void RimLossCard(){Cards++;} void PinnedOrderCard(){Cards++;} void ReceiptCard(){Cards++;}
  void CargoCard(){Cards++;} void ProjectsCard(float w){Cards++;} void PilotCards(){Cards++;}
}

// Only dependencies are doubles. Receive is the complete extracted retained source arm.
partial class RetainedGameProbe {
  public bool Welcomed=true; public int Generation=1;
  public RetainedSession Session=new RetainedSession();
  public JObject BioState; public double BioStateReceivedAt, BioNoticeUntil, GearNoticeUntil, LastSkimmedAt;
  public string BioNotice, GearNotice, LastSkimmedText;
}
class RetainedSession { public bool Connected=true; public int Generation=1; }
