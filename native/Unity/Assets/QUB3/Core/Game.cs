using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    public sealed class RemoteSample
    {
        public double Received;
        public V3 P;
        public Q4 Q;
        public bool Alive,
            GearDown;
    }

    public sealed class RemoteShip
    {
        public int Id;
        public JObject Loadout;
        public string Npc,
            Livery;
        public int Hp,
            HpMax,
            ShieldMax;
        public string Name,
            Hull;
        public readonly List<RemoteSample> Samples = new List<RemoteSample>();

        public void Add(RemoteSample sample)
        {
            Samples.Add(sample);
            if (Samples.Count > 16)
                Samples.RemoveAt(0);
        }

        public RemoteSample Pose(double now)
        {
            if (Samples.Count == 0)
                return null;
            double t = now - .13;
            RemoteSample a = Samples[0],
                b = a;
            foreach (var s in Samples)
            {
                if (s.Received <= t)
                    a = s;
                if (s.Received > t)
                {
                    b = s;
                    break;
                }
                b = s;
            }
            double f =
                b.Received > a.Received
                    ? Math.Max(0, Math.Min(1, (t - a.Received) / (b.Received - a.Received)))
                    : 0;
            // Both transforms use the browser's 130 ms interpolation delay.
            return new RemoteSample
            {
                P = a.P + (b.P - a.P) * f,
                Q = Q4.Slerp(a.Q, b.Q, f),
                Alive = b.Alive,
                GearDown = b.GearDown,
            };
        }
    }

    public sealed class Game
    {
        public readonly Session Session;
        public readonly Predictor Predictor = new Predictor();
        public readonly Station Station = new Station();
        readonly string serviceCatalogHash;
        public World World = new World();
        public readonly Dictionary<int, RemoteShip> Ships = new Dictionary<int, RemoteShip>();
        public bool Playing,
            Welcomed,
            Fatal;
        public bool DockingSupported,
            ConfirmedDock,
            ServerParked,
            ServerGearDown;
        public bool Docked =>
            Playing
            && Session.Connected
            && DockingSupported
            && ConfirmedDock
            && Predictor.State.GearDown;
        public string PilotId,
            Note = "",
            Callsign = "";
        public int You,
            Generation = -1;
        public int Hp,
            Shield;

        // Authoritative presentation signal only; not the browser's speculative kill animation.
        public bool LocalAlive { get; private set; }
        public double LastMessage;
        double serverTime,
            serverReceived;

        public double ServerMilliseconds(double now) =>
            serverTime > 0
                ? serverTime + (now - serverReceived) * 1000
                : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public JObject Whale;
        public event Action WorldChanged;
        readonly List<Command> batch = new List<Command>();

        public Game(Session session, string expectedCatalogHash = null)
        {
            Session = session;
            serviceCatalogHash = expectedCatalogHash;
        }

        void ResetConnection(int generation)
        {
            Generation = generation;
            LocalAlive = false;
            Playing =
                Welcomed =
                ConfirmedDock =
                DockingSupported =
                ServerParked =
                ServerGearDown =
                    false;
            Station.Reset();
            batch.Clear();
            Ships.Clear();
            World = new World();
            Predictor.World = World;
            Predictor.Reset(0);
        }

        public void Pump(double now)
        {
            if (Generation != Session.Generation)
                ResetConnection(Session.Generation);
            if (!Session.Connected)
            {
                Playing = false;
                batch.Clear();
            }
            Station.Tick(now);
            int count = 0;
            while (count++ < 2048 && Session.Incoming.TryDequeue(out InboundFrame frame))
            {
                if (frame.Generation != Session.Generation)
                    continue;
                if (Generation != frame.Generation)
                    ResetConnection(frame.Generation);
                LastMessage = now;
                try
                {
                    Accept(frame.Message, now);
                }
                catch (Exception e) when (!(e is OutOfMemoryException))
                {
                    // Fail closed: a bad event/world must not leave old flight/dock permission active.
                    ResetConnection(Generation);
                    Fatal = true;
                    Note = "Malformed native protocol message";
                    Session.Dispose();
                    break;
                }
            }
        }

        public void Accept(JObject m, double now)
        {
            switch ((string)m["t"])
            {
                case "refused":
                    Fatal = true;
                    Note = (string)m["msg"];
                    Session.Dispose();
                    Playing = false;
                    break;
                case "welcome":
                    var p = m["protocol"];
                    if (
                        p == null
                        || (string)p["name"] != "qub3-native"
                        || (int)p["major"] != 1
                        || (int)p["minor"] < 0
                        || (int)p["minor"] > 2
                    )
                    {
                        Fatal = true;
                        Note = "Unsupported server protocol";
                        Session.Dispose();
                        return;
                    }
                    string id = (string)m["pid"];
                    if (PilotId != null && PilotId != id)
                    {
                        Fatal = true;
                        Note = "Pilot changed on reconnect; stopped";
                        Session.Dispose();
                        return;
                    }
                    DockingSupported =
                        (int)p["minor"] >= 1
                        && (p["features"] as JArray)
                            ?.ToObject<List<string>>()
                            .Contains("hub-docking") == true;
                    Station.Negotiate((JObject)p, serviceCatalogHash);
                    if (Station.Supported || m["prof"]?["cargo"] is JObject)
                        Station.Accept(m);
                    ConfirmedDock = false;
                    PilotId = id;
                    Callsign = (string)m["prof"]["callsign"];
                    Welcomed = true;
                    Session.Status = "Entering Hub";
                    Session.Send(new JObject { ["t"] = "sector", ["s"] = "hub" });
                    break;
                case "match":
                    if ((string)m["mode"] != "hub")
                    {
                        Fatal = true;
                        Note = "This slice supports Hub only";
                        Session.Dispose();
                        return;
                    }
                    Station.LeaveDock();
                    LocalAlive = false;
                    Playing = ConfirmedDock = ServerParked = ServerGearDown = false;
                    World = new World();
                    Predictor.World = World;
                    You = (int)m["you"];
                    Ships.Clear();
                    foreach (JObject ship in (JArray)m["ships"])
                    {
                        AddShip(ship, now);
                        if ((int)ship["id"] == You)
                        {
                            Predictor.Reset((int)ship["sp"]);
                            Predictor.State = new FlightState
                            {
                                Position = FlightState.Vector(ship["p"]),
                                Velocity = FlightState.Vector(ship["v"]),
                                Rotation = FlightState.Quaternion(ship["q"]),
                                Throttle = (double)ship["thr"],
                                GearDown = (bool?)ship["gd"] ?? false,
                                Parked = ((int?)ship["park"] ?? 0) > 0,
                            };
                            Predictor.State.Metadata((JObject)m["nativeFlight"]);
                        }
                    }
                    Whale = m["whale"] as JObject;
                    break;
                case "nw":
                    World.Read(m);
                    if ((bool?)m["end"] == true)
                    {
                        Predictor.World = World;
                        WorldChanged?.Invoke();
                        Session.Status = "Hub · waiting for authoritative state";
                    }
                    break;
                case "m":
                    if (World.Ready && Predictor.Reconcile(m))
                    {
                        bool wasDocked = ConfirmedDock;
                        ServerParked = ((int?)m["park"] ?? 0) > 0;
                        ServerGearDown = (bool?)m["gd"] == true;
                        ConfirmedDock = DockingSupported && ServerParked && ServerGearDown;
                        if (wasDocked && !ConfirmedDock)
                            Station.LeaveDock();
                        Playing = true;
                        Session.Status = "Hub · online";
                    }
                    break;
                case "s":
                    if (m["ts"] != null)
                    {
                        serverTime = (double)m["ts"];
                        serverReceived = now;
                    }
                    Whale = m["whale"] as JObject;
                    foreach (JArray row in (JArray)m["s"])
                    {
                        int id2 = (int)row[0],
                            flags = (int)row[13];
                        if (Ships.TryGetValue(id2, out var stats))
                        {
                            stats.Hp = (int)row[11];
                            if (stats.HpMax < stats.Hp)
                                stats.HpMax = stats.Hp;
                        }
                        if (id2 == You)
                        {
                            LocalAlive = (flags & 1) != 0;
                            Hp = (int)row[11];
                            Shield = (int)row[12];
                            continue;
                        }
                        if (Ships.TryGetValue(id2, out RemoteShip ship))
                            ship.Add(
                                new RemoteSample
                                {
                                    Received = now,
                                    P = new V3((double)row[1], (double)row[2], (double)row[3]),
                                    Q = new Q4(
                                        (double)row[4],
                                        (double)row[5],
                                        (double)row[6],
                                        (double)row[7]
                                    ),
                                    Alive = (flags & 1) != 0 && (flags & 128) == 0,
                                    GearDown = (flags & 8192) != 0,
                                }
                            );
                    }
                    break;
                case "e":
                    foreach (JArray e in (JArray)m["e"])
                    {
                        if ((string)e[0] == "add")
                            AddShip((JObject)e[1], now);
                        else if (
                            (string)e[0] == "lo"
                            && Ships.TryGetValue((int)e[1], out var updated)
                        )
                        {
                            updated.Loadout = (JObject)e[2];
                            updated.Hull = (string)e[2]["hull"];
                            if (e.Count > 5 && e[5] is JObject limits)
                            {
                                updated.HpMax = (int)limits["hp"];
                                updated.ShieldMax = (int)limits["sh"];
                            }
                        }
                        else if (
                            (string)e[0] == "livery"
                            && Ships.TryGetValue((int)e[1], out var painted)
                        )
                        {
                            painted.Livery = (string)e[2];
                        }
                        else if ((string)e[0] == "rem")
                        {
                            if ((int)e[1] == You)
                                LocalAlive = false;
                            Ships.Remove((int)e[1]);
                        }
                        else if ((string)e[0] == "k" && (int)e[2] == You)
                            LocalAlive = false;
                        else if ((string)e[0] == "sp" && (int)e[1] == You)
                        {
                            LocalAlive = true;
                            Station.LeaveDock();
                            ConfirmedDock = false;
                            Predictor.Reset((int)e[9]);
                            batch.Clear();
                            Playing = false;
                        }
                    }
                    break;
                case "cg":
                    if (m["st"] is JObject limits2 && Ships.TryGetValue(You, out var localStats))
                    {
                        localStats.HpMax = (int)limits2["hp"];
                        localStats.ShieldMax = (int)limits2["sh"];
                    }
                    if (m["receipt"] != null && !Predictor.State.GearDown)
                    {
                        var withoutOldReceipt = (JObject)m.DeepClone();
                        withoutOldReceipt.Remove("receipt");
                        Station.Accept(withoutOldReceipt);
                    }
                    else
                        Station.Accept(m);
                    break;
                case "prof":
                case "orderBook":
                case "liveryEquipped":
                    Station.Accept(m);
                    break;
                case "note":
                    Station.Accept(m);
                    Note = (string)m["msg"];
                    break;
                case "left":
                    LocalAlive = false;
                    Playing = false;
                    Note = "Left flight";
                    break;
            }
        }

        void AddShip(JObject j, double now)
        {
            if ((int)j["id"] == You)
                LocalAlive = (bool)j["alive"];
            var s = new RemoteShip
            {
                Id = (int)j["id"],
                HpMax = (int?)j["st"]?["hp"] ?? 0,
                ShieldMax = (int?)j["st"]?["sh"] ?? 0,
                Name = (string)j["name"],
                Loadout = (JObject)j["lo"],
                Npc = (string)j["npc"],
                Livery = (string)j["livery"],
                Hull = (string)j["lo"]["hull"],
            };
            s.Add(
                new RemoteSample
                {
                    Received = now,
                    P = FlightState.Vector(j["p"]),
                    Q = FlightState.Quaternion(j["q"]),
                    Alive = (bool)j["alive"],
                    GearDown = (bool?)j["gd"] ?? false,
                }
            );
            Ships[s.Id] = s;
        }

        public void Step(Command command)
        {
            if (!Playing || !Session.Connected)
                return;
            command.GearDown &= DockingSupported;
            if (!command.GearDown)
            {
                if (ConfirmedDock)
                    Station.LeaveDock();
                ConfirmedDock = false;
            }
            batch.Add(Predictor.Predict(command));
            if (batch.Count >= 2)
                Flush();
        }

        public void Flush()
        {
            if (batch.Count == 0)
                return;
            var commands = new JArray();
            foreach (var c in batch)
                commands.Add(c.Wire());
            Session.Send(
                new JObject
                {
                    ["t"] = "in",
                    ["sp"] = Predictor.Spawn,
                    ["c"] = commands,
                }
            );
            batch.Clear();
        }

        public bool Service(JObject request, double now)
        {
            if (!Station.TryRequest(request, Docked, Session.Connected, now, out var wire))
                return false;
            Session.Send(wire);
            return true;
        }

        public void Reconnect()
        {
            Playing = ConfirmedDock = false;
            Station.Reset();
            batch.Clear();
            Session.Reconnect();
        }
    }
}
