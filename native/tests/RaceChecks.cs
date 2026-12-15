using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class RaceChecks
{
    static int checks;
    static void Check(bool result, string name) { ++checks; if (!result) throw new Exception(name); }
    static JObject Copy(JToken value) => (JObject)value.DeepClone();
    static JObject Event(string t, string sector, int mid, int sp) => new JObject {
        ["t"] = t, ["sector"] = sector, ["mid"] = mid, ["sp"] = sp };
    static bool Throws(Action action)
    {
        try { action(); return false; } catch (Exception e) when (!(e is OutOfMemoryException)) { return true; }
    }
    sealed class Harness : IDisposable
    {
        public Session Session;
        public Game Game;
        public int Spawn;
        public int CenterCount;
        public SourceRace.Message LastCenter;
        public Harness(string sector, JObject recorded, JObject begin)
        {
            Session = new Session("http://127.0.0.1:19212", 11);
            Game = new Game(Session);
            Game.Pump(0);
            Session.Connected = true;
            Game.RaceMessageAccepted += message => { CenterCount++; LastCenter = message; };
            Feed(new JObject { ["t"]="welcome", ["pid"]="race-test-pilot", ["chatDisabled"]=false, ["prof"]=new JObject { ["callsign"]="Race Tester" },
                ["protocol"] = new JObject { ["name"]="qub3-native",["major"]=1,["minor"]=11,
                    ["features"]=new JArray("hub-flight","account-cookie","world-chunks","ack-replay","hub-docking",
                        "hub-services","sector-travel","combat-fire","skill-requests","fishing-intent",
                        "mining-intent","sector-social","competitive-match","salvage-intent","race-intent") } }, 1);
            Check(Game.Welcomed && Game.RaceSupported, "accepted explicit11 capability");
            var match = Recorded(recorded,"match");
            match["mid"] = 42; match["mode"] = match["sector"] = sector;
            match["nativeFlight"]["free"] = 0;
            match["mined"] = new JArray();
            Feed(match, 2);
            Check(!Game.Fatal && !Game.Playing && Game.Sector == sector, "accepted match but no world/ACK");
            Spawn = Game.Predictor.Spawn;
            var world = Copy(begin);
            Feed(world, 3);
            Check(Game.World.RaceCourse != null && !Game.Playing, "read authored course before end");
            Feed(new JObject { ["t"]="nw", ["mid"]=42, ["end"]=true }, 4);
            Check(Game.World.Ready && !Game.Playing, "no race rendering enabled before self state");
            var self = Recorded(recorded,"m"); self["sp"] = Spawn; self["ack"] = 0;
            self["nativeFlight"]["free"] = 0; self["nativeFlight"]["hub"] = false;
            Feed(self, 5);
            Check(Game.Playing && Game.Race.Track != null && !Game.Race.Running, "ack admits source course");
        }
        static JObject Recorded(JObject source, string kind) => Copy(((JArray)source["trace"])
            .First(x => (string)x["direction"] == "server" && (string)x["message"]?["t"] == kind)["message"]);
        public void Feed(JObject message, double now, int? generation = null)
        {
            Session.Incoming.Enqueue(new InboundFrame(generation ?? Session.Generation, message));
            Game.Pump(now);
        }
        public void Dispose() => Session.Dispose();
    }
    static void Run(string sourcePath, string recordedPath)
    {
        var source = JObject.Parse(File.ReadAllText(sourcePath));
        var recorded = JObject.Parse(File.ReadAllText(recordedPath));
        Check((string)source["schema"] == "original-race-source-v1", "executed original source oracle");
        foreach (int serverMinor in new[] { 7, 11 })
        {
            using (var session = new Session("http://127.0.0.1:19212",11))
            {
                var game = new Game(session); game.Pump(0); session.Connected=true;
                var welcome=new JObject { ["t"]="welcome",["pid"]="race-capability-negative", ["chatDisabled"]=false,
                    ["prof"]=new JObject { ["callsign"]="Race Tester" },
                    ["protocol"]=new JObject { ["name"]="qub3-native",["major"]=1,
                        ["minor"]=serverMinor,["features"]=new JArray("hub-flight","account-cookie","world-chunks","ack-replay","hub-docking",
                            "hub-services","sector-travel","combat-fire","skill-requests","fishing-intent",
                            "mining-intent","sector-social","competitive-match","salvage-intent") } };
                session.Incoming.Enqueue(new InboundFrame(session.Generation,welcome));game.Pump(1);
                Check(game.Fatal && !game.RaceSupported && !game.Welcomed && game.Race.Track==null,
                    "explicit11 refuses downgrade/missing race-intent before any world");
            }
        }
        foreach (JObject c in (JArray)source["results"])
        {
            string sector = (string)c["sector"];
            var course = SourceRace.ReadCourse(c["course"], sector, (double)c["begin"]["bound"]);
            Check(course.Name == (string)c["course"]["name"] && course.Tag == (string)c["course"]["tag"], "source names " + sector);
            for (int i = 0; i < course.Gates.Length; i++)
            {
                var sourceGate = c["course"]["gates"][i];
                var g = course.Gates[i];
                Check(g.Center.X == (double)sourceGate["c"][0] && g.Center.Y == (double)sourceGate["c"][1]
                    && g.Center.Z == (double)sourceGate["c"][2] && g.Radius == (double)sourceGate["r"]
                    && g.Normal.Z == (double)sourceGate["n"][2], "server authored gate position/normal/radius " + sector + "/" + i);
            }
            string[] formats = {"0:00.000","0:01.235","1:00.000","1:01.230","2:20.000"};
            double[] times = {0,1.2345,59.9995,61.23,140};
            for (int i = 0; i < times.Length; i++)
                Check(SourceRace.Format(times[i]) == formats[i] && formats[i] == (string)c["format"][i], "actual fmtRace " + i);
            Check(SourceRace.Risk(sector) == (string)c["risk"] && SourceRace.Medal(0) == "gold",
                "source risk and medal " + sector);
            Check(Throws(() => SourceRace.ReadCourse(null,sector,4000)), "missing course cannot render");
            Check(Throws(() => SourceRace.ReadCourse(c["course"],"hub",4000)), "Hub cannot receive race course");
            foreach (var changed in new Action<JObject>[] {
                x => x["gates"][0]["n"][0] = "bad", x => x["gates"][0]["r"] = -1,
                x => x["gates"][0]["c"][0] = 9999999,
                x => x["gates"][0]["n"] = new JArray(0,0,0),
                x => ((JArray)x["gates"]).RemoveAt(0), x => x["par"][0] = 100000,
            })
            {
                var bad=Copy(c["course"]); changed(bad);
                Check(Throws(() => SourceRace.ReadCourse(bad,sector,4000)), "malformed metadata withheld " + sector);
            }
            var visualClock = new SourceRace(); visualClock.Begin(course);
            var clockGo=Event("race",sector,42,12);clockGo["k"]="go";clockGo["n"]=course.Gates.Length;clockGo["next"]=1;
            visualClock.AcceptRace(clockGo,100,80);
            Check(Math.Abs(visualClock.Clock(100).Value-.04)<1e-9,
                "source raceMsg uses half of accepted ping only for visual clock");
            var clockGate=Event("race",sector,42,12);clockGate["k"]="gate";clockGate["next"]=2;clockGate["at"]=3;
            visualClock.AcceptRace(clockGate,105,80);
            Check(Math.Abs(visualClock.Clock(105).Value-3.04)<1e-9,
                "server gate at re-anchors source visual clock with half ping");
            using (var h = new Harness(sector, recorded, Copy(c["begin"])))
            {
                var game = h.Game;
                JObject Board() => Copy(c["rboard"]);
                var board = Board(); board["mid"] = 41; h.Feed(board,6);
                Check(!game.Race.BoardKnown, "previous match board rejected even same sector");
                board = Board(); board["sp"] = h.Spawn+1; h.Feed(board,6.1);
                Check(!game.Race.BoardKnown, "future spawn board rejected");
                board = Board(); board["sector"] = "hub"; h.Feed(board,6.2);
                Check(!game.Race.BoardKnown, "other sector board rejected");
                board = Board(); board.Remove("mid"); h.Feed(board,6.3);
                Check(!game.Race.BoardKnown, "unscoped board rejected");
                board = Board(); board["sp"] = h.Spawn; h.Feed(board,6.4);
                Check(game.Race.BoardKnown && game.Race.Top.Length == 1 && game.Race.Top[0].Time == 53.125
                    && game.Race.PersonalBest == 75.125 && game.Race.BoardMedal == 2,
                    "accepted scoped leaderboard/PB/medal");
                var start = Event("race",sector,42,h.Spawn); start["k"]="go"; start["n"]=course.Gates.Length; start["next"]=1;
                var stale = Copy(start); stale["mid"] = 41; h.Feed(stale,7);
                Check(!game.Race.Running && h.CenterCount==0, "stale go cannot fabricate run");
                stale = Copy(start); stale["sp"] = h.Spawn+1; h.Feed(stale,7.1);
                Check(!game.Race.Running, "future go cannot fabricate run");
                stale = Copy(start); stale["sector"] = "rim" == sector ? "haven" : "rim"; h.Feed(stale,7.2);
                Check(!game.Race.Running, "other sector go cannot fabricate run");
                h.Feed(Copy(start),8);
                Check(game.Race.Running && game.Race.Next==1 && h.CenterCount==1
                    && h.LastCenter.Heading==(string)c["go"][0] && h.LastCenter.Detail==(string)c["go"][1],
                    "source go center accepted in publication order");
                double previous = game.Race.Clock(8.5).Value;
                var wrong = Event("race",sector,42,h.Spawn); wrong["k"]="gate"; wrong["next"]=3;wrong["at"]=3.1;
                h.Feed(wrong,9);
                Check(game.Race.Next==1 && game.Race.Clock(9).Value > previous, "skipped gate cannot advance run");
                var unknown = Copy(wrong); unknown["k"]="grant"; h.Feed(unknown,9.1);
                Check(game.Race.Running && h.CenterCount==1, "unknown race kind cannot grant outcome");
                var premature=Event("race",sector,42,h.Spawn); premature["k"]="end";
                premature["time"]=1; premature["best"]=1;premature["medal"]=0;
                premature["pb"]=true;premature["cr"]=100000;premature["rank"]=1;
                h.Feed(premature,9.2);
                Check(game.Race.Running && h.CenterCount==1, "premature fabricated finish rejected");
                for (int i=2;i<course.Gates.Length;i++)
                {
                    var gate=Event("race",sector,42,h.Spawn); gate["k"]="gate";gate["next"]=i;gate["at"]=i*4d;
                    h.Feed(gate,10+i);
                    Check(game.Race.Next==i && game.Race.Split==i*4d
                        && game.Race.SplitVisible(10+i+.5),"accepted gate/split " + sector + "/" + i);
                    Check(!game.Race.SplitVisible(10+i+2),"source 1.8s split expiry");
                }
                var finishGate=Event("race",sector,42,h.Spawn);
                finishGate["k"]="gate";finishGate["next"]=0;finishGate["at"]=course.Gates.Length*4d;
                h.Feed(finishGate,49);
                Check(game.Race.Next==0 && game.Race.Split==course.Gates.Length*4d,
                    "original raceStep publishes next=0 before finish; gold ring is now the marker");
                var end=Event("race",sector,42,h.Spawn);
                end["k"]="end";end["time"]=75.125;end["pb"]=true;end["best"]=75.125;
                end["medal"]=2;end["cr"]=30;end["rank"]=1;
                h.Feed(end,50);
                Check(!game.Race.Running && h.CenterCount==2 && h.LastCenter.Heading==(string)c["finished"][0]
                    && h.LastCenter.Detail==(string)c["finished"][1] && h.LastCenter.Seconds==6,
                    "source end/medal/PB/reward/rank are accepted server text only");
                Check(game.Race.PersonalBest==75.125 && game.Station.Profile == null,
                    "end does not locally grant profile credits or mutate board; await rboard/prof");
                h.Feed(Copy(start),60);
                var off=Event("race",sector,42,h.Spawn); off["k"]="off";off["why"]="Time trial abandoned: out of time.";
                h.Feed(off,61);
                Check(!game.Race.Running && h.LastCenter.Heading==(string)c["off"][0]
                    && h.LastCenter.Detail==(string)c["off"][1] && h.LastCenter.Seconds==3.5,
                    "server off reason matches source center");
                int centers=h.CenterCount;
                h.Feed(Copy(off),62);
                Check(h.CenterCount==centers,"duplicate off cannot fabricate a result");
                h.Feed(Copy(start),63, h.Session.Generation-1);
                Check(!game.Race.Running && h.CenterCount==centers,"stale transport generation ignored");
                h.Feed(Copy(start),64);
                Check(game.Race.Running, "current generation may start a new run");
                h.Session.Generation++;
                h.Game.Pump(65);
                Check(!game.Race.Running && !game.Race.BoardKnown && game.Race.Track==null,
                    "generation change retires active run and board");
                h.Feed(Copy(end),66,h.Session.Generation-1);
                Check(!game.Race.Running && h.CenterCount==centers+1,
                    "previous-generation outcome cannot publish after reconnect");
            }
            using (var bad = new Harness(sector, recorded, Copy(c["begin"])))
            {
                var board=Copy(c["rboard"]);board["sp"]=bad.Spawn;
                board["pb"]=new JObject { ["forged"] = true };
                bad.Feed(board,70);
                Check(bad.Game.Fatal && !bad.Game.Playing && !bad.Game.World.Ready
                    && !bad.Game.Race.BoardKnown && bad.Game.Race.Track==null,
                    "malformed scoped board fails closed and clears the world");
            }
            using (var badRows = new Harness(sector, recorded, Copy(c["begin"])))
            {
                var board=Copy(c["rboard"]);board["sp"]=badRows.Spawn;
                board["top"]=new JObject { ["clientRanks"] = true };
                badRows.Feed(board,71);
                Check(badRows.Game.Fatal && !badRows.Game.Race.BoardKnown,
                    "malformed leaderboard shape cannot retain an apparently current board");
            }
            var strict = new World {StrictSector=true,RaceExpected=true};
            strict.BeginSectorEpoch(99,42);
            var missing=Copy(c["begin"]); missing.Remove("raceCourse");
            Check(Throws(() => strict.Read(missing)) && !strict.Ready,
                "negotiated11 cannot replace authoritative sector course with client generated route");
        }
        Console.WriteLine("PASS " + checks + " all-Core race course/event/board/clock/sector/generation assertions");
    }
    public static int Main(string[] args)
    {
        try { Run(args[0],args[1]); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
