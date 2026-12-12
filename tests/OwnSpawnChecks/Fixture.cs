using System;
using System.Collections.Concurrent;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;

// Explicit offline scaffolding: no socket, auth, server or downloaded-world proof.
// Incoming frames use the actual Session queue and actual Game parser/reconciliation.
sealed class Fixture : IDisposable
{
    public readonly Session Session;
    public readonly Game Game;
    public int Mid = 7;
    double now = 10;
    public int InputPackets { get; private set; }

    public Fixture(int minor = 4)
    {
        Session = new Session("http://127.0.0.1:1", minor) { Connected = true, Generation = 1 };
        Game = new Game(Session);
        Game.Pump(0);
        Welcome();
        Match(1, true);
        Self(1, 0);
        Drain();
    }
    static JObject Flight() => JObject.Parse(@"{
        'speed':120,'turn':1.8,'radius':3,'hub':true,'free':0,
        'boosting':false,'handling':{'turn':1,'brake':1}}");
    public static JObject Info(int id, int spawn) => new JObject
    {
        ["id"] = id, ["team"] = id == 1 ? 0 : 1, ["name"] = "Offline identity fixture",
        ["sp"] = spawn, ["lo"] = new JObject { ["hull"] = "interceptor", ["wep"] = "laser", ["wep2"] = "rocket" },
        ["p"] = new JArray(id == 1 ? 0 : 100, 0, 1000), ["v"] = new JArray(0, 0, 0),
        ["q"] = new JArray(0, 0, 0, 1), ["thr"] = 0, ["alive"] = true,
        ["st"] = new JObject { ["hp"] = 900, ["sh"] = 250 }
    };
    public void Welcome() => Put(new JObject
    {
        ["t"] = "welcome", ["pid"] = "offline-own-spawn-fixture",
        ["prof"] = new JObject { ["callsign"] = "Offline identity fixture" },
        ["protocol"] = new JObject
        {
            ["name"] = "qub3-native", ["major"] = 1, ["minor"] = Session.RequestedMinor,
            ["features"] = new JArray("sector-travel", "combat-fire", "skill-requests")
        }
    });
    public void Put(JObject message, int? generation = null)
    {
        Session.Incoming.Enqueue(new InboundFrame(generation ?? Session.Generation, message));
        Pump();
    }
    public void Pump()
    {
        Game.Pump(now += .02);
        Program.Need(!Game.Fatal, "parser remains nonfatal: " + Game.ProtocolFault);
    }
    public void Match(int spawn, bool ready)
    {
        Put(new JObject
        {
            ["t"] = "match", ["mid"] = ++Mid, ["mode"] = "hub", ["sector"] = "hub",
            ["you"] = 1, ["nativeFlight"] = Flight(),
            ["ships"] = new JArray(Info(1, spawn), Info(2, spawn + 10))
        });
        if (ready) World();
    }
    public void World()
    {
        Put(new JObject
        {
            ["t"] = "nw", ["begin"] = true, ["mid"] = Mid, ["mode"] = "hub", ["sector"] = "hub",
            ["bodyCount"] = 0, ["voxelIntegers"] = 0, ["bound"] = 3300, ["voxelSize"] = 1.5,
            ["torus"] = new JObject { ["R"] = 81, ["r"] = 13 },
            ["gates"] = new JArray(), ["clouds"] = new JArray()
        });
        Put(new JObject { ["t"] = "nw", ["end"] = true, ["mid"] = Mid });
    }
    public JObject Message(int spawn, long ack) => new JObject
    {
        ["t"] = "m", ["sp"] = spawn, ["ack"] = ack,
        ["p"] = new JArray(0, 0, 1000), ["v"] = new JArray(0, 0, 0), ["q"] = new JArray(0, 0, 0, 1),
        ["av"] = new JArray(0, 0, 0), ["be"] = 1, ["bcd"] = 0, ["thr"] = 0,
        ["eo"] = false, ["nativeFlight"] = Flight()
    };
    public void Self(int spawn, long ack) => Put(Message(spawn, ack));
    public void Events(params JArray[] events) => Put(new JObject { ["t"] = "e", ["e"] = new JArray(events) });
    public void Spawn(int id, int spawn) => Events(new JArray("sp", id, 0, 0, 1000, 0, 0, 0, 1, spawn, 2.5, .8, 0, 0, 0));
    public void Snapshot(bool alive = true) => Put(new JObject
    {
        ["t"] = "s", ["ts"] = 1000000 + now * 1000,
        ["s"] = new JArray(
            new JArray(1, 0, 0, 1000, 0, 0, 0, 1, 0, 0, 0, alive ? 900 : 0, 250, alive ? 1 : 0, 0, 0),
            new JArray(2, 100, 0, 1000, 0, 0, 0, 1, 0, 0, 0, 900, 250, 1, 0, 0))
    });
    public void Step(double yaw)
    {
        Game.CaptureTetherOwnerFrame(now);
        Game.Step(new Command { Yaw = yaw, Pitch = .002, Throttle = .1, FirePrimary = true });
        Game.Flush();
        Drain();
    }
    void Drain()
    {
        var queue = (ConcurrentQueue<string>)typeof(Session)
            .GetField("outgoing", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Session);
        while (queue.TryDequeue(out string text))
        {
            var message = JObject.Parse(text);
            if ((string)message["t"] != "in") continue;
            InputPackets++;
            if (Game.CombatFireSupported)
                Program.Need((int)message["tg"] == 0, "target remains zero");
            else
                Program.Need(message["tg"] == null, "older protocol gains no target field");
            if (Game.SectorTravelSupported)
                Program.Need((int)message["mid"] == Game.MatchMid, "serialized MID unchanged");
            else
                Program.Need(message["mid"] == null, "default Hub protocol gains no MID field");
            Program.Need((int)message["sp"] == Game.Predictor.Spawn, "serialized spawn unchanged");
        }
    }
    public void Aligned(int spawn, string label)
    {
        Program.Need(Game.Predictor.Spawn == spawn, label + " predictor admission");
        Program.Need(Game.Ships.TryGetValue(Game.You, out var actor), label + " actual actor exists");
        Program.Need(actor.ScopeSpawn == spawn, label + " own scope identity");
    }
    public void Dispose() => Session.Dispose();
}
