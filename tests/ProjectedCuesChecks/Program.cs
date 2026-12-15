using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

// Actual all-installed-Core and Runtime presentation geometry, C#9. No Unity/Node service.
static class Program
{
    static int checks, shipOn, gateOn, offscreen;
    static void Need(bool ok, string what) { checks++; if (!ok) throw new Exception(what); }
    static void Near(double a, double b, string name)
        => Need(Math.Abs(a - b) < 1e-7 * Math.Max(1, Math.Abs(b)), name + ": " + a + " vs " + b);
    static void Geometry(JObject trace)
    {
        foreach (JObject row in (JArray)trace["fixtures"])
        {
            string kind = (string)row["kind"];
            double x = (double)row["x"], y = (double)row["y"], depth = (double)row["depth"];
            double cx = (double)row["cameraX"], cy = (double)row["cameraY"];
            if (kind == "enemy" || kind == "ally")
            {
                bool on = TargetHudGeometry.TryBracket("fighter", (double)row["distance"],
                    depth, x, y, 1280, 720, out double sz);
                Need(on == (bool)row["bracket"], "unchanged original nonselected actor bracket " + kind);
                if (kind == "ally") Need((string)row["color"] == "#3ee8d2", "source allied bracket tint");
                if (on)
                {
                    shipOn++;
                    Near(sz, Math.Max(9, Math.Min(44, (double)row["radius"] * 700 /
                        (double)row["distance"])), "original actor halfSize");
                    Need(row["arrowData"].Type == JTokenType.Null, "on-screen actor does not get edge arrow");
                    if ((string)row["nearby"] != null)
                        Need((string)row["nearby"] == "Nearby ◆" && (double)row["distance"] < 450,
                            "source engine-off nearby human ally name/diamond");
                }
                else
                {
                    if (kind == "ally")
                    {
                        Need(!(bool)row["arrow"] && row["arrowData"].Type == JTokenType.Null,
                            "source never draws offscreen ally arrow");
                        continue;
                    }
                    offscreen++;
                    Need((bool)row["arrow"] && row["arrowData"] is JObject, "original enemy edge arrow");
                    var arrow = row["arrowData"];
                    Need(ProjectedHudCues.TryEdge(cx, cy, 1280, 720, out double ex,
                        out double ey, out double angle), "valid camera point edge arrow");
                    Near(ex, (double)arrow["x"], "enemy arrow x");
                    Near(ey, (double)arrow["y"], "enemy arrow y");
                    Near(angle, (double)arrow["angle"], "enemy arrow angle");
                    Near((double)arrow["alpha"], .75, "source nonselected arrow alpha");
                }
            }
            else
            {
                string to = (string)row["to"];
                bool on = ProjectedHudCues.TryMark(x, y, depth, 1280, 720);
                Need(on == (bool)row["on"], "unchanged source gate strict mark bounds " + to);
                Need((string)row["label"] == SectorNavigation.GateLabel(to, (double)row["distance"]),
                    "actual sector geometry emits exact source name/risk/Math.round metres");
                if (to == "rim")
                    Need((string)row["color"] == "#ff5a4a" &&
                        ((string)row["label"]).Contains("cargo at risk"), "original PVP gate tint/risk");
                else Need((string)row["color"] == "#9fd8ff", "original non-PVP gate tint");
                if (on)
                {
                    gateOn++;
                    Need(row["arrow"].Type == JTokenType.Null, "projected gate no edge arrow");
                }
                else
                {
                    Need(row["arrow"] is JObject, "source behind/offscreen gate receives edge arrow");
                    var arrow = row["arrow"];
                    Need(ProjectedHudCues.TryEdge(cx, cy, 1280, 720,
                        out double ex, out double ey, out double angle), "valid source gate camera point");
                    Near(ex, (double)arrow["x"], "gate arrow x");
                    Near(ey, (double)arrow["y"], "gate arrow y");
                    Near(angle, (double)arrow["angle"], "gate arrow angle");
                    Near((double)arrow["alpha"], .9, "original gate alpha");
                }
                Need(((string)row["label"]).StartsWith("Gate to " + SectorNavigation.SectorName(to)),
                    "source gate destination uses accepted SectorNavigation naming");
            }
        }
        Need(shipOn > 50 && gateOn > 100 && offscreen > 100,
            "source-positive ship/gate/offscreen coverage");
        foreach (JObject row in (JArray)trace["negative"])
            Need(!(bool)row["drawn"] && !(bool)row["arrow"],
                "browser hidden/engine-off/dead enemy withholds both bracket/arrow: " + row["kind"]);
        Need(!ProjectedHudCues.TryMark(28, 60, 2, 1280, 720)
            && !ProjectedHudCues.TryMark(40, 40, 2, 1280, 720)
            && !ProjectedHudCues.TryMark(40, 60, 1, 1280, 720)
            && !ProjectedHudCues.TryMark(double.NaN, 60, 2, 1280, 720),
            "strict28/40/depth/finite gate bounds");
        Need(!ProjectedHudCues.TryEdge(double.NaN, 1, 1280, 720, out _, out _, out _)
            && !ProjectedHudCues.TryEdge(1, double.PositiveInfinity, 1280, 720, out _, out _, out _),
            "no fabricated bearing for malformed camera-relative offsets");
        Need(ProjectedHudCues.LabelsOverlap(100, 100, 50, 150, 100, 50)
            && !ProjectedHudCues.LabelsOverlap(100, 100, 50, 160, 100, 50)
            && !ProjectedHudCues.LabelsOverlap(100, 100, 50, 150, 117, 50),
            "browser labelSlot exact strict 6/17 overlap predicates");
        Need(ProjectedHudCues.TryEdge(0, 0, 1280, 720, out double ax, out double ay, out double a)
            && Math.Abs(a-Math.PI)<1e-12 && Math.Abs(ax-28)<1e-12 && Math.Abs(ay-360)<1e-12,
            "original zero-camera offset fallback is left arrow, not guessed forward");
        // Independent semantic wrong variants must disagree with original fixtures.
        Need(ProjectedHudCues.TryMark(29, 41, 1.1, 1280, 720)
            && ProjectedHudCues.TryMark(29, 41, 1.1, 80, 72),
            "source narrow-height edge marker and mutation 30px inset or >=2 would fail");
        Need(ProjectedHudCues.TryEdge(-100, 70, 1280, 720, out double backX,
            out _, out _) && backX < 640, "mutation projected-screen bearing for behind would fail");
        Console.WriteLine("Original browser drawHUD geometry " + shipOn + " brackets / " + gateOn
            + " projected gates / " + offscreen + " remote arrows");
    }

    static JObject Ship(int id) => new JObject {
        ["id"]=id, ["team"]=id==9 ? 1 : 0,
        ["name"]=id==7 ? "Local" : id==10 ? "Friendly" : "Enemy",
        ["sp"]=1, ["human"]=id==10,
        ["lo"]=new JObject { ["hull"]="fighter", ["wep"]="laser", ["wep2"]="rocket", ["shd"]="adaptive" },
        ["p"]=new JArray(0,0,id==7 ? 1000 : 500),["v"]=new JArray(0,0,0),
        ["q"]=new JArray(0,0,0,1),["thr"]=0,["alive"]=true
    };
    static JArray Row(int id, JToken flags, JToken vx = null) => new JArray(id,0,0, id==7 ? 1000 : 500,
        0,0,0,1,vx ?? new JValue(20),0,0,700,400,flags,0,0);
    static void Ingress()
    {
        using var session = new Session("http://127.0.0.1:1", 4) { Connected = true, Generation = 1 };
        var game = new Game(session);
        void Send(JObject message, double now, int? generation = null)
        {
            session.Incoming.Enqueue(new InboundFrame(generation ?? session.Generation, message));
            game.Pump(now);
            Need(!game.Fatal, "actual all-Core Game admission: " + game.ProtocolFault);
        }
        var flight = JObject.Parse("{'speed':120,'turn':1.8,'radius':3,'hub':true,'free':0,'boosting':false,'handling':{'turn':1,'brake':1}}");
        Send(new JObject { ["t"]="welcome",["pid"]="cues-offline",["prof"]=new JObject(),
            ["protocol"]=new JObject { ["name"]="qub3-native",["major"]=1,["minor"]=4,
                ["features"]=new JArray("sector-travel","combat-fire") } },1);
        Send(new JObject { ["t"]="match",["mid"]=23,["mode"]="hub",["sector"]="hub",
            ["you"]=7,["nativeFlight"]=flight,["ships"]=new JArray(Ship(7),Ship(9),Ship(10)) },2);
        Send(new JObject { ["t"]="nw",["begin"]=true,["mid"]=23,["mode"]="hub",
            ["sector"]="hub",["bodyCount"]=0,["voxelIntegers"]=0,["bound"]=3300,
            ["voxelSize"]=1.5,["torus"]=new JObject { ["R"]=81,["r"]=13 },
            ["gates"]=new JArray(),["clouds"]=new JArray() },2.1);
        Send(new JObject { ["t"]="nw",["end"]=true,["mid"]=23 },2.2);
        Send(new JObject { ["t"]="m",["sp"]=1,["ack"]=0,["p"]=new JArray(0,0,1000),
            ["v"]=new JArray(0,0,0),["q"]=new JArray(0,0,0,1),["av"]=new JArray(0,0,0),
            ["be"]=1,["bcd"]=0,["thr"]=0,["eo"]=false,
            ["sk"]=new JArray(0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0),["nativeFlight"]=flight },2.3);
        JObject Snap(int flags, int stamp, JToken otherFlags = null, JToken vx = null) =>
            new JObject { ["t"]="s",["ts"]=stamp,["s"]=new JArray(Row(7,1),Row(9,otherFlags ?? new JValue(flags),vx),Row(10,4097)) };
        Need(!ProjectedHudCues.TryActor(game,9,3,out _,out _,out _), "no pre-snapshot pose/clock");
        Send(Snap(1,200000),4);
        Send(Snap(1,200200),4.2);
        Need(ProjectedHudCues.TryActor(game,9,4.23,out var ship,out var pose,out bool enemy)
            && enemy && pose != null && ship.ScopeSpawn==1, "typed admitted enemy pose projects");
        Need(!ProjectedHudCues.TryActor(game,7,4.23,out _,out _,out _), "own actor never remote");
        Send(Snap(4097,200300),4.3);
        Need(!ProjectedHudCues.TryActor(game,9,4.35,out _,out _,out _),
            "browser hides engine-off enemy, not merely stops targeting");
        Need(ProjectedHudCues.TryActor(game,10,4.35,out var friendlyShip,out _,out bool friendly)
            && !friendly && friendlyShip.Team==0 && friendlyShip.Human==true,
            "source keeps server-admitted engine-off human ally visible");
        Send(Snap(1,200400, new JValue("1")),4.4);
        Need(!ProjectedHudCues.TryActor(game,9,4.45,out _,out _,out _), "string-like flags cannot reuse stale1");
        Send(Snap(1,200500, null,JValue.CreateNull()),4.5);
        Need(!ProjectedHudCues.TryActor(game,9,4.55,out _,out _,out _), "missing V blocks old pose");
        Send(Snap(129,200600),4.6);
        Need(!ProjectedHudCues.TryActor(game,9,4.65,out _,out _,out _), "enemy cloak blocks marker");
        Send(Snap(0,200700),4.7);
        Need(!ProjectedHudCues.TryActor(game,9,4.75,out _,out _,out _), "latest dead blocks marker");
        Send(Snap(1,200800),4.8);
        Need(ProjectedHudCues.TryActor(game,9,4.85,out _,out _,out _), "fresh uncensored sample restores marker");
        Send(Snap(4097,200900),4.9,session.Generation-1);
        Need(ProjectedHudCues.TryActor(game,9,4.85,out _,out _,out _), "stale generation cannot hide current actor");
        session.Generation++;
        Need(!ProjectedHudCues.TryActor(game,9,4.95,out _,out _,out _), "generation mismatch before Pump blocks marker");
        game.Pump(5);
        Need(!ProjectedHudCues.TryActor(game,9,5.05,out _,out _,out _), "reset blocks stale actor reference");
        var world=new World { Ready=true, Mid=23, Gates = new JArray { new JObject {
            ["to"]="rim",["p"]=new JArray(100,0,0) } } };
        var nav=new SectorNavigation();
        nav.Update(world,"hub",new V3(0,0,0),Q4.Identity,true,4);
        Need(nav.Matches(world,"hub") && nav.Gates.Count==1 &&
            nav.Gates[0].Label=="Gate to Black Rim · cargo at risk · 100 m",
            "actual validated authoritative world gate label and PVP risk");
        nav.Update(world,"hub",new V3(0,0,0),Q4.Identity,true,3);
        Need(nav.Matches(world,"hub") && nav.Gates.Count==1,
            "clock regression rebuilds in same authoritative world, no stale names");
        world.Gates = new JArray { new JObject { ["to"]="rim",["p"]=new JArray("100",0,0) } };
        nav.Update(world,"hub",new V3(0,0,0),Q4.Identity,true,5);
        Need(!nav.Visible && nav.Gates.Count==0 && !nav.Matches(world,"hub"),
            "malformed position withholds entire gate batch");
        Console.WriteLine("Actual admitted Game: typed enemy/ally/engine/dead/cloak/malformed V/flags/stale/generation; world gate refusal");
    }

    static void Main(string[] args)
    {
        if (args.Length!=1 || !File.Exists(args[0])) throw new Exception("Provide own disposable original browser trace");
        Geometry(JObject.Parse(File.ReadAllText(args[0])));
        Ingress();
        Console.WriteLine("PASS " + checks + " source/Core projected-cue checks");
    }
}
