// Source-only actual Game/Session/Core regression. No Session.Run, HTTP, or Unity.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class RespawnBatchChecks
{
    static int assertions;
    static void Check(bool ok, string why)
    {
        assertions++;
        if (!ok) throw new Exception("SpawnBatch: " + why);
    }
    static JObject Copy(JObject x) => (JObject)x.DeepClone();
    static JObject Recorded(JObject rows, string type) => Copy((JObject)((JArray)rows["trace"])
        .First(x => (string)x["direction"] == "server" && (string)x["message"]?["t"] == type)["message"]);
    static JObject Snap(JObject initial, int spawn, long ack)
    {
        var m = Copy(initial);
        m.Remove("step");
        m["t"] = "m";
        m["sp"] = spawn;
        m["ack"] = ack;
        return m;
    }
    sealed class Rig : IDisposable
    {
        public readonly Session Session;
        public readonly Game Game;
        readonly JObject recorded, station, strict;
        readonly JObject section, first;
        public int Mid, Spawn;
        public double Clock;
        public Rig(string root, string worlds)
        {
            recorded = JObject.Parse(File.ReadAllText(Path.Combine(root, "native/fixtures/recorded-session.json")));
            station = JObject.Parse(File.ReadAllText(Path.Combine(root, "native/fixtures/recorded-station.json")));
            strict = JObject.Parse(File.ReadAllText(worlds));
            var oracle = JObject.Parse(File.ReadAllText(Path.Combine(root, "native/fixtures/sector-movement.json")));
            Check((bool)recorded["synthetic"] && (bool)station["synthetic"] && (bool)strict["synthetic"],
                "synthetic original fixture only");
            section = (JObject)((JArray)oracle["sections"])[0];
            first = (JObject)((JArray)section["cases"])[0];
            Session = new Session("http://127.0.0.1:1", 3) { Generation = 1, Connected = true };
            Game = new Game(Session, VerifiedFitCatalog.Hash);
            Welcome();
        }
        public JObject Initial => (JObject)first["initial"];
        public void Welcome()
        {
            var w = Copy((JObject)((JArray)station["frames"])
                .First(x => (string)x["message"]?["t"] == "welcome")["message"]);
            w["protocol"] = new JObject {
                ["name"] = "qub3-native", ["major"] = 1, ["minor"] = 3,
                ["catalogHash"] = VerifiedFitCatalog.Hash,
                ["features"] = new JArray("hub-flight", "account-cookie", "world-chunks", "ack-replay",
                    "hub-docking", "hub-services", "sector-travel"),
            };
            Receive(w);
        }
        public void Receive(JObject frame, int? generation = null)
        {
            Session.Incoming.Enqueue(new InboundFrame(generation ?? Session.Generation, frame));
            Game.Pump(Clock += .001);
            Check(!Game.Fatal, "synthetic Core frame accepted " + Game.ProtocolFault);
        }
        public void Begin(int mid, int spawn)
        {
            Mid = mid; Spawn = spawn;
            var match = Recorded(recorded, "match");
            match["mid"] = mid;
            match["mode"] = match["sector"] = section["mode"].DeepClone();
            var own = Copy((JObject)((JArray)match["ships"]).First(x => (int)x["id"] == (int)match["you"]));
            foreach (var key in new[] { "p", "q", "v", "thr", "eo", "gd", "park" })
                own[key] = Initial[key].DeepClone();
            own["sp"] = spawn;
            match["ships"] = new JArray(own);
            match["nativeFlight"] = Initial["nativeFlight"].DeepClone();
            match["mined"] = new JArray();
            Receive(match);
            foreach (JObject frame in (JArray)strict["worlds"][(string)section["mode"]])
            {
                var chunk = Copy(frame);
                chunk["mid"] = mid;
                Receive(chunk);
            }
            Receive(Snap(Initial, spawn, 0));
            Check(Game.Playing && Game.LocalAlive && Game.World.Ready && Game.MatchMid == mid
                && Game.IsAdmittedOwnActor(Game.Ships[Game.You]), "real current own Game/world scope");
            Drain();
        }
        public List<JObject> Drain()
        {
            var outgoing = (ConcurrentQueue<string>)typeof(Session)
                .GetField("outgoing", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Session);
            var frames = new List<JObject>();
            while (outgoing.TryDequeue(out var data)) frames.Add(JObject.Parse(data));
            return frames;
        }
        public void Dispose() { Session.Dispose(); }
    }
    static JArray OneInput(Rig r, int spawn, int mid)
    {
        var msgs = r.Drain().Where(x => (string)x["t"] == "in").ToList();
        Check(msgs.Count == 1, "one bounded input batch");
        Check((int)msgs[0]["sp"] == spawn && (int)msgs[0]["mid"] == mid,
            "current spawn and match on the wire");
        var rows = (JArray)msgs[0]["c"];
        Check(rows.Count == 2, "ordinary two-command source batch retained");
        return rows;
    }
    static void Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("repo root and original-exported strict-worlds JSON required");
        using (var r = new Rig(args[0], args[1]))
        {
            r.Begin(44, 1);
            long epoch = r.Game.WorldEpoch;
            // SAME spawn: authoritative ACK must not delete an ordinary unsent odd command.
            r.Game.Step(new Command { Throttle = .731, Yaw = .11 });
            Check(!r.Drain().Any(x => (string)x["t"] == "in"), "old odd batch unsent");
            r.Receive(Snap(r.Initial, 1, 0));
            r.Game.Step(new Command { Brake = true, Throttle = .123 });
            var oldRows = OneInput(r, 1, 44);
            Check((long)oldRows[0][0] == 1 && (long)oldRows[1][0] == 2
                && Math.Abs((double)oldRows[0][6] - .731) < 1e-12
                && Math.Abs((double)oldRows[1][6] - .123) < 1e-12,
                "same-spawn ACK preserves both original commands and seq order");
            r.Receive(Snap(r.Initial, 1, 2));
            Check(r.Game.Predictor.Pending.Count == 0 && r.Game.Predictor.Sequence == 2,
                "ordinary ACK drains only acknowledged prediction");
            // Confirmed independent counterexample: old spawn1 odd command must never
            // be emitted in new spawn2 batch merely because both use sequence 1.
            r.Game.Step(new Command { Throttle = .731, Yaw = .11 });
            Check(!r.Drain().Any(x => (string)x["t"] == "in"), "old spawn odd batch unsent");
            var oldSeq = r.Game.Predictor.Sequence;
            r.Receive(Snap(r.Initial, 2, 0));
            Check(r.Game.Predictor.Spawn == 2 && r.Game.Predictor.Pending.Count == 0
                && r.Game.Predictor.Sequence == 0 && r.Game.MatchMid == 44
                && r.Game.WorldEpoch == epoch && r.Game.Generation == r.Session.Generation
                && r.Game.IsAdmittedOwnActor(r.Game.Ships[r.Game.You]),
                "accepted spawn resets predictor and rebinds admitted own actor");
            Check(!r.Drain().Any(x => (string)x["t"] == "in"), "spawn reset does not emit queued old command");
            r.Game.Step(new Command { Brake = true, Throttle = .123, MiningTool = true, FirePrimary = true });
            Check(!r.Drain().Any(x => (string)x["t"] == "in"),
                "new spawn first command stays odd, old command did not fill batch");
            var delayedOldAck = Snap(r.Initial, 1, oldSeq);
            delayedOldAck["p"] = new JArray(9001, 9002, 9003);
            var before = r.Game.Predictor.State.Position;
            r.Receive(delayedOldAck);
            Check(r.Game.Predictor.Spawn == 2 && r.Game.Predictor.Sequence == 1
                && r.Game.Predictor.Pending.Count == 1
                && (r.Game.Predictor.State.Position - before).Length == 0,
                "delayed old-spawn ACK cannot rewrite new pose or queued command");
            r.Game.Step(new Command { Throttle = .456 });
            var fresh = OneInput(r, 2, 44);
            Check((long)fresh[0][0] == 1 && (long)fresh[1][0] == 2
                && Math.Abs((double)fresh[0][6] - .123) < 1e-12
                && Math.Abs((double)fresh[1][6] - .456) < 1e-12
                && !fresh.Any(c => Math.Abs((double)c[6] - .731) < 1e-12)
                && ((int)fresh[0][8] & 35) == 0 && ((int)fresh[0][8] & 64) == 64,
                "no old command in new-spawn batch; denied mining never becomes gun");
            // Another odd command must be retired by the already-supported next-MID reset.
            r.Game.Step(new Command { Throttle = .731, Yaw = .11 });
            Check(!r.Drain().Any(x => (string)x["t"] == "in"), "old match odd batch unsent");
            r.Begin(55, 3);
            Check(r.Game.WorldEpoch > epoch && r.Game.MatchMid == 55
                && r.Game.Predictor.Spawn == 3 && r.Game.Predictor.Sequence == 0,
                "next match disjoint epoch, MID, spawn and command scope");
            r.Game.Step(new Command { Brake = true });
            Check(!r.Drain().Any(x => (string)x["t"] == "in"), "next match first command stays odd");
            r.Game.Step(new Command { Throttle = .343 });
            Check(OneInput(r, 3, 55).All(c => Math.Abs((double)c[6] - .731) > 1e-12),
                "next-MID batch contains no prior-match command");
            // Same-pilot generation recovery and stale inbound generation remain disjoint.
            var oldEpoch = r.Game.WorldEpoch;
            r.Game.Step(new Command { Throttle = .731 });
            r.Session.Generation = 2;
            r.Session.Incoming.Enqueue(new InboundFrame(1, Snap(r.Initial, 77, 123)));
            r.Welcome();
            r.Begin(66, 4);
            Check(r.Game.Generation == 2 && r.Game.WorldEpoch > oldEpoch
                && r.Game.MatchMid == 66 && r.Game.Predictor.Spawn == 4,
                "reconnect resets generation, epoch, match and predictor");
            r.Game.Step(new Command { Throttle = .123 });
            Check(!r.Drain().Any(x => (string)x["t"] == "in"), "reconnected first input stays odd");
            r.Game.Step(new Command { Brake = true });
            var recovered = OneInput(r, 4, 66);
            Check((long)recovered[0][0] == 1 && (long)recovered[1][0] == 2
                && Math.Abs((double)recovered[0][6] - .123) < 1e-12,
                "reconnect only sends its fresh generation input");
        }
        Console.WriteLine("PASS actual all-Core respawn batch assertions=" + assertions +
            " old-spawn rejected, ordinary ACK/two-row batch preserved, reconnect/MID scoped; networkSent=false");
    }
}
