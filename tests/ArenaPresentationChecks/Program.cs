using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;

// Executes every installed Core source; compares unchanged browser draw source
// output, then probes match-state validation without guessing Node outcomes.
static class Program
{
    static int count;
    static void Need(bool ok, string msg) { count++; if (!ok) throw new Exception(msg); }
    static void Close(double x, double y, string msg)
    {
        Need(Math.Abs(x-y) <= 1e-8 * Math.Max(1,Math.Abs(y)), msg + ": native " + x + " source " + y);
    }
    static JObject Begin(int mid, string mode = "dom") => new JObject
    {
        ["mid"] = mid,["mode"] = mode, ["ships"] = new JArray(new JObject { ["id"] = 7, ["team"] = 1 }),
        ["sc"] = new JArray(7, 9), ["cd"] = 13, ["goal"] = mode == "dom" ? 300 : 15,
        ["time"] = mode == "dom" ? 480 : 360, ["practice"] = true, ["skirmish"] = false,
        ["trial"] = JValue.CreateNull(),
        ["bc"] = mode == "dom" ? new JArray(new JArray(-1, 0, 0), new JArray(1, -.2, 1),new JArray(0,.5,2)) : new JArray(),
    };
    static JObject Snapshot(int mid, JToken beacons) => new JObject
    {
        ["mid"] = mid, ["sc"] = new JArray(11,13), ["tm"] = 217,
        ["cd"] = 2.5, ["bc"] = beacons,
    };
    static void Throws(Action action, string label)
    {
        bool rejected=false;
        try { action(); } catch (FormatException) { rejected=true; }
        Need(rejected,label);
    }
    static void Compare(JObject trace)
    {
        Need((string)trace["sky"]?["fog"]==ArenaPresentation.ArenaFog
            && (string)trace["sky"]?["sun"]==ArenaPresentation.ArenaSun,
            "source sectorLook(null) distinct arena fog and sunlight");
        Close((double)trace["sky"]?["intensity"],ArenaPresentation.ArenaSunIntensity,
            "source arena sunlight with existing LIGHT_SCALE");
        Need((string)trace["sky"]?["panorama"]=="qub3-skybox-4-b9d05f58.jpg",
            "browser arena falls back to original Hub panorama, NOT Hub light");
        foreach (JObject rock in (JArray)trace["rockRows"])
        {
            var col = ArenaPresentation.RockColor((int)rock["tint"],(int)rock["x"],(int)rock["y"],(int)rock["z"]);
            var rgb=(JArray)rock["rgb"];
            Close(col.Item1,(double)rgb[0],"source buildRocks red");
            Close(col.Item2,(double)rgb[1],"source buildRocks green");
            Close(col.Item3,(double)rgb[2],"source buildRocks blue");
        }
        foreach (JObject item in (JArray)trace["beacons"])
        {
            int team=(int)item["team"];
            var b=(JArray)new JArray(item["owner"], item["progress"], item["state"]);
            // Construct actual validated Core ingress, not a test-only beacon model.
            var m=Begin(24); m["bc"]=new JArray(b.DeepClone(),b.DeepClone(),b.DeepClone());
            var state=new CompetitiveMatchState();state.Begin(m,1,33,24,7);
            var real=state.Beacons[0];
            Need(ArenaPresentation.Look(real,team)==(string)item["look"],"source bcLook/team/contested");
            var css=(string)item["progressCss"];
            Need(css.Contains(ArenaPresentation.ProgressColor(real,team)),"original HUD progress side");
            Close(Math.Abs(real.Progress)*100,(double)item["progress"]<0 ? -(double)item["progress"]*100 : (double)item["progress"]*100,
                "source progress bar absolute percentage");
            Need(ArenaPresentation.Names[Array.IndexOf(ArenaPresentation.Names,(string)item["name"])]==(string)item["name"],
                "source beacon label");
            var p=(JArray)item["pos"];int index=Array.IndexOf(ArenaPresentation.Names,(string)item["name"]);
            Close(ArenaPresentation.Positions[index].X,(double)p[0],"source beacon x");
            Close(ArenaPresentation.Positions[index].Y,(double)p[1],"source beacon y");
            Close(ArenaPresentation.Positions[index].Z,(double)p[2],"source beacon z");
        }
        foreach (JObject item in (JArray)trace["scores"])
        {
            int team=(int)item["team"];
            Need((team==0 ? (int)item["score0"] : (int)item["score1"]).ToString()==(string)item["own"],"source team score order");
            Need((team==0 ? (int)item["score1"] : (int)item["score0"]).ToString()==(string)item["enemy"],"source opposing team order");
            Need(ArenaPresentation.Timer((int)item["time"])==(string)item["timer"],"source integer mm:ss");
        }
        foreach (JObject item in (JArray)trace["radar"])
        {
            var pos=(JArray)item["origin"]; var q=(JArray)item["q"];
            var org=new V3((double)pos[0],(double)pos[1],(double)pos[2]);
            var quat=new Q4((double)q[0],(double)q[1],(double)q[2],(double)q[3]);
            int i=0;
            foreach(JObject label in (JArray)item["labels"])
            {
                ArenaPresentation.Radar(ArenaPresentation.Positions[i],org,quat,640,720-78*.62-22,
                    1280,out double x,out double y,out _);
                Close(x,(double)label["x"],"actual original radar x");
                Close(y+4,(double)label["y"],"actual original radar baseline");
                Need((string)label["text"]==ArenaPresentation.Names[i],"source radar letter");
                i++;
            }
        }
        foreach(JObject row in (JArray)trace["tiers"])
            Need(ArenaPresentation.Tier((int)row["rating"])==(string)row["name"],"source shared.tier");
        foreach(JObject row in (JArray)trace["carry"])
        {
            int? value = row["value"].Type == JTokenType.Null ? (int?)null : (int)row["value"];
            bool selected = (bool)row["selected"];
            bool shown = row["recorded"].Type != JTokenType.Null;
            Need(ArenaPresentation.CarryVisible(value, selected)==shown,"source carry threshold and target-only low value");
            if (shown)
            {
                Need((string)row["recorded"]?["text"]=="carrying " + value.Value + " cr","original carry credit label");
                Close((double)row["recorded"]?["y"],360+22+28,"source carry bracket baseline");
            }
        }

    }
    static void Validation()
    {
        var state=new CompetitiveMatchState();state.Reset(8);
        Need(!state.InMatch && state.Beacons==null && state.Goal==null,"initial unknown is not neutral");
        var start=Begin(12);state.Begin(start,8,314,12,7);
        Need(state.Current(8,314,12) && !state.Current(7,314,12) && !state.Current(8,315,12)
            && !state.Current(8,314,13),"strict generation/world/MID");
        Need(state.SecondsKnown && state.Seconds==480 && state.Goal==300 && state.Practice==true
            && state.Beacons.Count==3 && state.Beacons[2].State==2,"accepted start/owner/progress/trial metadata");
        Need(ArenaPresentation.CanShow(state,8,314,12,"dom",true,true,true,false),"current admitted arena presentation");
        Need(!ArenaPresentation.CanShow(state,7,314,12,"dom",true,true,true,false)
            && !ArenaPresentation.CanShow(state,8,315,12,"dom",true,true,true,false)
            && !ArenaPresentation.CanShow(state,8,314,13,"dom",true,true,true,false)
            && !ArenaPresentation.CanShow(state,8,314,12,"hub",true,true,true,false)
            && !ArenaPresentation.CanShow(state,8,314,12,"dom",false,true,true,false)
            && !ArenaPresentation.CanShow(state,8,314,12,"dom",true,false,true,false)
            && !ArenaPresentation.CanShow(state,8,314,12,"dom",true,true,false,false)
            && !ArenaPresentation.CanShow(state,8,314,12,"dom",true,true,true,true),
            "stale MID/gen/world, Hub and overlay or unknown readiness suppress presentation");
        var malformed=Snapshot(12,new JArray(new JArray(-1,0,0),new JArray(1,2,1),new JArray(0,.4,0)));
        Throws(()=>state.Snapshot(malformed,8,314),"reject impossible progress");
        Need(state.Score0==7 && state.Beacons[1].Progress==-.2,"malformed snapshot cannot partly update score/objective");
        var valid=Snapshot(12,new JArray(new JArray(-1,0,0),new JArray(0,.2,1),new JArray(1,-.9,2)));
        state.Snapshot(valid,7,314);state.Snapshot(valid,8,313);
        Need(state.Score0==7 && state.Seconds==480,"stale generation/world cannot mutate accepted state");
        valid["mid"]=13;state.Snapshot(valid,8,314);
        Need(state.Score0==7,"wrong MID cannot mutate accepted state");
        valid["mid"]=12;state.Snapshot(valid,8,314);
        Need(state.Score0==11 && state.Score1==13 && state.Seconds==217 && state.Beacons[1].Progress==.2,
            "current snapshot updates only authoritative facts");
        var noBc=Snapshot(12,null);noBc.Remove("bc");state.Snapshot(noBc,8,314);
        Need(state.Beacons==null && state.Seconds==217,"missing objective withheld instead of reusing stale triple");
        foreach(var bad in new JArray[] {
            new JArray(new JArray(-1,0,0)),
            new JArray(new JArray(-2,0,0),new JArray(-1,0,0),new JArray(-1,0,0)),
            new JArray(new JArray(-1,"0",0),new JArray(-1,0,0),new JArray(-1,0,0)),
            new JArray(new JArray(-1,0,3),new JArray(-1,0,0),new JArray(-1,0,0)),
            new JArray(new JArray(-1,0),new JArray(-1,0,0),new JArray(-1,0,0)) })
        {
            var packet=Snapshot(12,bad);
            Throws(()=>state.Snapshot(packet,8,314),"invalid beacon owner/type/state/length/count");
            Need(state.Beacons==null && state.Score0==11,"invalid beacon does not mutate score");
        }
        var bogus=Snapshot(13,new JArray(new JArray(-1,"broken",0)));
        state.Snapshot(bogus,8,314);Need(state.Score0==11,"stale MID skipped before malformed objective parse");
        var newStart=Begin(14);newStart.Remove("bc");newStart.Remove("goal");newStart.Remove("time");
        state.Begin(newStart,8,315,14,7);
        Need(state.Beacons==null && !state.Goal.HasValue && !state.SecondsKnown,
            "new arena may not inherit old timer/capture/goal when source fields missing");
        state.RequestLeave();Need(state.Leaving && !ArenaPresentation.CanShow(state,8,315,14,"dom",true,true,true,false),
            "pending leave suppresses arena UI");
        state.Abandon();Need(!state.InMatch && state.Beacons==null && state.Goal==null,
            "leave resets arena presentation scope");
        var solo=Begin(15,"solo");state.Begin(solo,8,316,15,7);
        Need(state.Mode=="solo" && state.Beacons.Count==0,"non-dom has no captured objective");
        var wrong=Begin(16,"solo");wrong["bc"]=new JArray(new JArray(-1,0,0));
        Throws(()=>state.Begin(wrong,8,317,16,7),"solo may not receive forged objective triple");
        Need(state.Current(8,316,15),"invalid new start leaves prior accepted scope intact");
        var end = new JObject { ["mid"] = 15, ["mode"] = "solo", ["res"] = .5,
            ["d"] = -7, ["cr"] = 25, ["practice"] = false, ["skirmish"] = false,
            ["trial"] = JValue.CreateNull(), ["forfeit"] = false, ["sc"] = new JArray(5,5),
            ["prof"] = new JObject { ["solo"] = new JObject { ["rating"] = 1303 }, ["credits"] = 260 },
            ["rows"] = new JArray(new JObject { ["id"] = 7, ["team"] = 1, ["name"] = "Synthetic pilot",
                ["human"] = true, ["k"] = 2, ["a"] = 1, ["d"] = 0, ["c"] = 0, ["dmg"] = 1234 }) };
        Need(!state.End(end,8,317),"wrong world cannot accept result");
        end["mid"] = 16;Need(!state.End(end,8,316),"wrong MID cannot accept result");
        end["mid"] = 15;
        Need(state.End(end,8,316) && !state.InMatch && state.Beacons==null
            && state.Finished.Outcome==.5 && state.Finished.Delta==-7
            && state.Finished.Rating==1303 && state.Finished.Score1==5,
            "accepted draw/negative rating delta/credits/team scores are original end facts");
        Need(!ArenaPresentation.CanShow(state,8,316,15,"solo",true,true,true,false),
            "accepted end suppresses still-presented world scoreboard");
        state.Reset(9);Need(!state.InMatch && state.Beacons==null,"generation reset clears source HUD");
    }
    static void Main(string[] args)
    {
        if(args.Length!=1 || !File.Exists(args[0])) throw new Exception("Pass original-source oracle receipt");
        Compare(JObject.Parse(File.ReadAllText(args[0])));Validation();
        Console.WriteLine("PASS ArenaPresentationChecks " + count + " original-JS+installed-all-Core assertions, no Unity/player acceptance");
    }
}
