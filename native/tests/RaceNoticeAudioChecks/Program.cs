using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.NoticeAssist;

// All actual Core/Game + SourceRace, offline synthetic recorded match and original
// browser race oracle. Runtime Unity audio output is deliberately not simulated.
static class RaceNoticeAudioChecks
{
    static int checks;
    static void Check(bool ok, string message)
    { ++checks; if (!ok) throw new InvalidOperationException(message); }
    static JObject Copy(JToken token) => (JObject)token.DeepClone();
    static JObject Race(string sector, int mid, int sp, string kind) => new JObject {
        ["t"] = "race", ["sector"] = sector, ["mid"] = mid, ["sp"] = sp, ["k"] = kind
    };
    static void Main(string[] args)
    {
        var oracle = JObject.Parse(File.ReadAllText(args[0]));
        var recorded = JObject.Parse(File.ReadAllText(args[1]));
        Check((string)oracle["schema"] == "original-race-source-v1", "actual browser oracle");
        var result = (JObject)((JArray)oracle["results"]).First(x => (string)x["sector"] == "haven");
        const string sector = "haven";
        using (var session = new Session("http://127.0.0.1:19212", 11))
        {
            // Real Connect increments the authenticated transport generation.
            // Synthetic offline fixtures must do the same for NoticeScope.Valid.
            session.Generation = 1;
            var game = new Game(session);
            game.Pump(0); session.Connected = true;
            var cues = new List<Game.AcceptedRaceCue>();
            var centers = new List<SourceRace.Message>();
            game.RaceTransitionAccepted += cues.Add;
            game.RaceMessageAccepted += centers.Add;
            void Feed(JObject msg, double now, int? generation = null)
            {
                session.Incoming.Enqueue(new InboundFrame(generation ?? session.Generation, msg));
                game.Pump(now);
            }
            var welcome = new JObject { ["t"]="welcome", ["pid"]="race-sound-offline", ["chatDisabled"]=false,
                ["prof"]=new JObject { ["callsign"]="Race Tester" },
                ["protocol"]=new JObject { ["name"]="qub3-native", ["major"]=1, ["minor"]=11,
                    ["features"]=new JArray("hub-flight","account-cookie","world-chunks","ack-replay","hub-docking",
                        "hub-services","sector-travel","combat-fire","skill-requests","fishing-intent",
                        "mining-intent","sector-social","competitive-match","salvage-intent","race-intent") } };
            Feed(welcome, 1);
            Check(game.Welcomed && game.RaceSupported, "verified race-intent");
            var match = Copy(recorded["trace"].First(x => (string)x["direction"]=="server"
                && (string)x["message"]?["t"]=="match")["message"]);
            match["mid"] = 42; match["mode"] = match["sector"] = sector;
            match["nativeFlight"]["free"] = 0; match["mined"] = new JArray();
            Feed(match, 2);
            int spawn = game.Predictor.Spawn;
            Feed(Copy(result["begin"]), 3);
            Feed(new JObject { ["t"]="nw", ["mid"]=42, ["end"]=true }, 4);
            var ownState = Copy(recorded["trace"].First(x => (string)x["direction"]=="server"
                && (string)x["message"]?["t"]=="m")["message"]);
            ownState["sp"] = spawn; ownState["ack"] = 0;
            ownState["nativeFlight"]["free"] = 0;
            ownState["nativeFlight"]["hub"] = false;
            Feed(ownState, 5);
            game.Ships.TryGetValue(game.You, out var actor);
            Check(game.Playing && game.World.Ready && game.Race.Track != null
                && game.IsAdmittedOwnActor(actor), "admitted actual own actor/course");
            JObject Go() { var m=Race(sector,42,spawn,"go");m["n"]=8;m["next"]=1;return m; }
            JObject Gate(int next, double at) { var m=Race(sector,42,spawn,"gate");
                m["next"]=next;m["at"]=at;return m; }
            var stale = Go(); stale["mid"]=41; Feed(stale,6);
            stale=Go();stale["sp"]=spawn+1;Feed(stale,6.1);
            stale=Go();stale["sector"]="rim";Feed(stale,6.2);
            Check(cues.Count==0 && centers.Count==0 && game.Race.AcceptedOrdinal==0,
                "stale MID/spawn/sector never accepted/cued");
            // Both accepted in ONE Pump; gate returns null but publishes typed cue.
            session.Incoming.Enqueue(new InboundFrame(session.Generation,Go()));
            session.Incoming.Enqueue(new InboundFrame(session.Generation,Gate(2,3)));
            game.Pump(7);
            Check(cues.Count==2 && centers.Count==1 && game.Race.LastMessage==null,
                "go+gate accepted same Pump, gate has null center");
            Check(cues[0].Transition.Kind==SourceRace.AcceptedKind.Go
                && cues[1].Transition.Kind==SourceRace.AcceptedKind.Gate
                && cues[0].Transition.Ordinal==1 && cues[1].Transition.Ordinal==2
                && cues[0].Current(game) && cues[1].Current(game)
                && ReferenceEquals(cues[0].Actor,actor) && ReferenceEquals(cues[1].World,game.World),
                "immutable course/own/scope and monotonic accepted ordinal");
            Check(cues[1].Transition.Next==2 && cues[1].Transition.Running
                && game.Race.Next==2 && game.Race.Split==3,
                "gate cue derives from actual successful race transition");
            var skipped=Gate(4,4); Feed(skipped,7.1);
            Feed(Gate(2,3),7.2); Feed(Go(),7.3);
            var early=Race(sector,42,spawn,"end");early["time"]=12;early["best"]=12;
            early["pb"]=true;early["medal"]=0;early["cr"]=1;early["rank"]=1;
            Feed(early,7.4);
            Check(cues.Count==2 && centers.Count==1 && game.Race.AcceptedOrdinal==2,
                "rejected skip/duplicate/go/early end never cue");
            var map = new [] { (SourceRace.AcceptedKind.Go,NoticeCue.RaceGo,NoticeSound.Step),
                (SourceRace.AcceptedKind.Gate,NoticeCue.RaceGate,NoticeSound.Ui),
                (SourceRace.AcceptedKind.End,NoticeCue.RaceEnd,NoticeSound.Cap),
                (SourceRace.AcceptedKind.Off,NoticeCue.RaceOff,NoticeSound.Lost) };
            foreach (var (kind,cue,sound) in map)
                Check(SourceNoticeAudioCatalog.TrySound(cue,out var mapped) && mapped==sound,
                    "source catalog " + kind + " -> " + sound);
            var scope = new NoticeScope(cues[0].Generation,cues[0].Epoch,cues[0].Mid,cues[0].Spawn);
            var gate = new SourceNoticeAudioGate();gate.SetCurrent(scope);
            bool goAllowed=gate.TryPlay(NoticeCue.RaceGo,scope,1,out var goSound);
            bool gateAllowed=gate.TryPlay(NoticeCue.RaceGate,scope,1,out var gateSound);
            bool gateDuplicate=gate.TryPlay(NoticeCue.RaceGate,scope,1,out _);
            Check(goAllowed && goSound==NoticeSound.Step && gateAllowed
                && gateSound==NoticeSound.Ui && !gateDuplicate,
                "typed scoped mapping, distinct sounds and debounce without device: scope="
                    +scope.Generation+"/"+scope.WorldEpoch+"/"+scope.MatchMid+"/"+scope.Spawn
                    +" valid="+scope.Valid+" go="+goAllowed+" gate="+gateAllowed+" dup="+gateDuplicate);
            for(int next=3;next<8;next++) Feed(Gate(next,next*4),8+next);
            Feed(Gate(0,32),18);
            Check(cues.Count==8 && cues[7].Transition.Next==0
                && cues[7].Transition.Ordinal==8 && centers.Count==1,
                "all authored gates accepted and none adds center text");
            var end=Race(sector,42,spawn,"end");end["time"]=75.125;end["best"]=75.125;
            end["pb"]=true;end["medal"]=2;end["cr"]=30;end["rank"]=1;
            Feed(end,19);Feed(end,19.1);
            Check(cues.Count==9 && cues[8].Transition.Kind==SourceRace.AcceptedKind.End
                && !cues[8].Transition.Running && centers.Count==2 && !game.Race.Running,
                "end once after last gate and existing center preserved");
            Feed(Go(),20);
            var off=Race(sector,42,spawn,"off");off["why"]="Time trial abandoned";
            Feed(off,21);Feed(off,21.1);
            Check(cues.Count==11 && cues[9].Transition.Kind==SourceRace.AcceptedKind.Go
                && cues[10].Transition.Kind==SourceRace.AcceptedKind.Off
                && centers.Count==4 && !game.Race.Running,
                "off once after real restart and original notice semantics");
            // A public dictionary replacement cannot impersonate private registration.
            var saved=game.Ships[game.You];
            game.Ships[game.You]=new RemoteShip { Id=saved.Id, ScopeGeneration=saved.ScopeGeneration,
                ScopeWorldEpoch=saved.ScopeWorldEpoch, ScopeMid=saved.ScopeMid, ScopeSpawn=saved.ScopeSpawn };
            Check(!cues[10].Current(game), "same-id forged actor cannot consume queued cue");
            Feed(Go(),21.5);
            Check(game.Race.Running && cues.Count==11,
                "original progression kept; no cue without privately admitted own actor");
            game.Ships[game.You]=saved;
            session.Generation++;game.Pump(22);
            Check(!cues[10].Current(game) && game.Race.Track==null,
                "retired generation cannot play/replay queued cue");
            gate.Retire();Check(!gate.TryPlay(NoticeCue.RaceOff,scope,22,out _),
                "retired audio scope never replays");
            Console.WriteLine("PASS " + checks
                + " actual-Core race transition/host assertions; go/gate/end/off typed cues, no audio device");
        }
    }
}
