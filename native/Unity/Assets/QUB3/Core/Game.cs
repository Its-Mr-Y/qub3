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
        public int Id, Team; // Exact nonnegative authoritative info.team; never a float/bool cast.
        public bool Hidden; // Enemy cloak: never interpolate blanked wire coordinates.
        public JObject Loadout;
        public string Npc,
            Livery;
        public int Hp = -1; // Unknown until an authoritative snapshot; no invented initial damage.
        public double HpMax, ShieldMax; // Exact server maxima, including fractional fit/pirate multipliers.
        public double AppearanceHpMax; // Original browser rendering denominator, never a health/readout authority.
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
        // Receive-only; commands and authoritative combat remain server-owned.
        public readonly CombatPresentation Combat = new CombatPresentation();
        public readonly SkillPresentation Skills = new SkillPresentation();
        readonly FittedPresentation fitted = new FittedPresentation();
        public IFittedFitView Fitted => fitted;
        public readonly SkillRequestEdges SkillEdges = new SkillRequestEdges();
        public readonly Station Station = new Station();
        readonly string serviceCatalogHash;
        public World World = new World();
        public readonly Dictionary<int, RemoteShip> Ships = new Dictionary<int, RemoteShip>();
        public bool Playing,
            Welcomed,
            Fatal;
        public bool SectorTravelSupported;
        public bool CombatFireSupported { get; private set; }
        public bool SkillRequestsSupported { get; private set; }
        public SkillRequestEdges.Scope SkillScope => new SkillRequestEdges.Scope(
            Generation, WorldEpoch, MatchMid, You, Predictor.Spawn);
        public string Sector = "hub";
        JObject rimWarning, warningView;
        // Stable presentation identity across frames; detached from private server-authored payload.
        public JObject PendingRimWarning => warningView;
        void ClearRimWarning() { rimWarning = warningView = null; }
        int warningMid;
        JArray initialMined;
        int matchMid = -1;
        long worldEpoch;
        public int MatchMid => matchMid;
        public long WorldEpoch => worldEpoch;
        V3 lastAuthoritativePosition;
        bool hasAuthoritativePosition;
        public bool DockingSupported,
            ConfirmedDock,
            ServerParked,
            ServerGearDown;
        public bool Docked =>
            Playing
            && Session.Connected
            && Sector == "hub"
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
        public readonly DeathPresentation Death = new DeathPresentation();
        public readonly WeaponReadout Weapons = new WeaponReadout();
        // Bounded diagnostic only: no raw frames, credentials, or authority/state overrides.
        public string ProtocolFault { get; private set; }
        public double LastMessage;
        double serverTime,
            serverReceived;

        public double ServerMilliseconds(double now) =>
            serverTime > 0
                ? serverTime + (now - serverReceived) * 1000
                : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        readonly CombatClock combatClock = new CombatClock();
        // Original browser's smoothed server time minus130ms, rounded as JS Math.round.
        public double ShotMilliseconds(double now) =>
            combatClock.ShotMilliseconds(now, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

        public JObject Whale;
        // Teardown notification only: incoming match identity is not installed yet.
        public event Action WorldLoading;
        // Measurement notifications occur only AFTER the corresponding frame is accepted.
        public event Action MatchAccepted;
        public event Action WorldDownloadStarted;
        public event Action WorldDownloadCompleted;
        public event Action WorldChanged;
        // Renderer should update this single cell rather than rebuilding a 100-body sector.
        public event Action<int, int, bool> VoxelChanged;
        readonly List<Command> batch = new List<Command>();

        public Game(Session session, string expectedCatalogHash = null)
        {
            Session = session;
            serviceCatalogHash = expectedCatalogHash;
        }

        void ResetConnection(int generation)
        {
            Death.Reset();
            Weapons.Reset();
            Combat.Clear();
            Skills.Reset(null, false);
            fitted.Reset();
            SkillEdges.Clear();
            combatClock.Reset();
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
            SectorTravelSupported = false;
            CombatFireSupported = false;
            SkillRequestsSupported = false;
            Sector = "hub";
            ClearRimWarning();
            WorldLoading?.Invoke();
            initialMined = null;
            matchMid = -1;
            hasAuthoritativePosition = false;
            batch.Clear();
            Ships.Clear();
            Whale = null;
            Hp = Shield = 0;
            World = new World();
            Predictor.World = World;
            Predictor.Reset(0);
        }

        public void Pump(double now)
        {
            if (Fatal)
            {
                while (Session.Incoming.TryDequeue(out _)) { }
                return;
            }
            if (Generation != Session.Generation)
                ResetConnection(Session.Generation);
            if (!Session.Connected)
            {
                if (Playing || Welcomed || ConfirmedDock || Ships.Count != 0)
                {
                    ResetConnection(Session.Generation);
                    while (Session.Incoming.TryDequeue(out _)) { }
                    return;
                }
                // Fresh, disconnected test harnesses may inject malformed frames directly.
                // There is no authenticated live world to retain in this branch.
                if (Session.Incoming.IsEmpty) return;
            }
            Station.Tick(now);
            Death.Expire(now);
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
                    string detail = e.GetType().Name + ": " + e.Message;
                    JToken kind = frame.Message?["t"];
                    string messageKind = kind?.Type == JTokenType.String ? (string)kind : "?";
                    ProtocolFault = messageKind + " · "
                        + detail.Substring(0, Math.Min(384, detail.Length));
                    ResetConnection(Generation);
                    Fatal = true;
                    Note = "Malformed native protocol message";
                    Session.Dispose();
                    break;
                }
            }
        }

        static int WireInteger(JToken value)
        {
            if (value == null || value.Type != JTokenType.Integer)
                throw new InvalidOperationException("Noninteger native identity/index");
            return (int)value;
        }

        // Presentation envelope, not a gameplay rule. Missing limits stay unknown (zero).
        static double ShipMaximum(JToken value, bool hull)
        {
            if (value == null || (value.Type != JTokenType.Integer && value.Type != JTokenType.Float))
                throw new InvalidOperationException("Nonnumeric authoritative ship maximum");
            double n = (double)value;
            if (double.IsNaN(n) || double.IsInfinity(n) || n < 0 || (hull && n == 0) || n > int.MaxValue)
                throw new InvalidOperationException("Invalid authoritative ship maximum");
            return n;
        }

        static void ReadShipLimits(RemoteShip ship, JToken value, bool browserOverride = true)
        {
            if (!(value is JObject limits))
                throw new InvalidOperationException("Malformed authoritative ship limits");
            double hp = ShipMaximum(limits["hp"], true), sh = ShipMaximum(limits["sh"], false);
            double appearance = limits["visualHp"] != null
                ? ShipMaximum(limits["visualHp"], true)
                : browserOverride ? hp : ship.AppearanceHpMax;
            ship.AppearanceHpMax = appearance;
            ship.HpMax = hp;
            ship.ShieldMax = sh;
        }

        public void Accept(JObject m, double now)
        {
            if (Fatal) return;
            switch ((string)m["t"])
            {
                case "refused":
                    ResetConnection(Generation);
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
                        || p["major"]?.Type != JTokenType.Integer
                        || p["minor"]?.Type != JTokenType.Integer
                        || (int)p["major"] != 1
                        || (int)p["minor"] < 0
                        || (int)p["minor"] > 5
                        || (int)p["minor"] > Session.RequestedMinor
                    )
                    {
                        ResetConnection(Generation);
                        Fatal = true;
                        Note = "Unsupported server protocol";
                        Session.Dispose();
                        return;
                    }
                    string id = (string)m["pid"];
                    if (PilotId != null && PilotId != id)
                    {
                        ResetConnection(Generation);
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
                    SectorTravelSupported = (int)p["minor"] >= 3
                        && (p["features"] as JArray)?.ToObject<List<string>>().Contains("sector-travel") == true;
                    CombatFireSupported = Session.RequestedMinor >= 4
                        && (int)p["minor"] >= 4
                        && SectorTravelSupported
                        && (p["features"] as JArray)?.ToObject<List<string>>().Contains("combat-fire") == true;
                    SkillRequestsSupported = Session.RequestedMinor == 5
                        && (int)p["minor"] == 5 && SectorTravelSupported && CombatFireSupported
                        && (p["features"] as JArray)?.ToObject<List<string>>().Contains("skill-requests") == true;
                    if (Session.RequestedMinor == 5 && !SkillRequestsSupported)
                        throw new InvalidOperationException("Missing skill-requests capability");
                    if (Session.RequestedMinor >= 4 && !CombatFireSupported)
                        throw new InvalidOperationException("Missing combat-fire capability");
                    if ((int)p["minor"] >= 3 && !SectorTravelSupported)
                        throw new InvalidOperationException("Missing sector-travel capability");
                    // A welcome replaces even a same-pilot reconnect fit; never retain a prior snapshot.
                    fitted.Reset();
                    Station.Negotiate((JObject)p, serviceCatalogHash);
                    if (Station.Supported || m["prof"]?["cargo"] is JObject)
                        Station.Accept(m);
                    AcceptFullProfileFit(m["prof"], (JObject)p);
                    ConfirmedDock = false;
                    PilotId = id;
                    Callsign = (string)m["prof"]["callsign"];
                    Welcomed = true;
                    Session.Status = SectorTravelSupported ? "Resuming authoritative sector" : "Entering Hub";
                    Session.Send(SectorTravelSupported
                        ? new JObject { ["t"] = "sector" }
                        : new JObject { ["t"] = "sector", ["s"] = "hub" });
                    break;
                case "match":
                    string mode = (string)m["mode"];
                    if (mode != "hub" && !(SectorTravelSupported
                        && (mode == "haven" || mode == "drift" || mode == "rim")))
                    {
                        ResetConnection(Generation);
                        Fatal = true;
                        Note = "This slice supports Hub only";
                        Session.Dispose();
                        return;
                    }
                    if (SectorTravelSupported && (string)m["sector"] != mode)
                        throw new InvalidOperationException("Sector match identity mismatch");
                    Skills.Reset(null, false);
                    SkillEdges.Clear();
                    WorldLoading?.Invoke(); // Renderer clears prior sector before new chunks arrive.
                    Combat.Clear();
                    Weapons.Reset();
                    Sector = mode;
                    matchMid = SectorTravelSupported ? WireInteger(m["mid"]) : (int)m["mid"];
                    hasAuthoritativePosition = false;
                    initialMined = m["mined"] as JArray;
                    ClearRimWarning();
                    warningMid = -1;
                    batch.Clear();
                    Station.LeaveDock();
                    LocalAlive = false;
                    Hp = Shield = 0;
                    Playing = ConfirmedDock = ServerParked = ServerGearDown = false;
                    World = new World { StrictSector = SectorTravelSupported };
                    ++worldEpoch;
                    if (SectorTravelSupported) World.BeginSectorEpoch(worldEpoch, matchMid);
                    Predictor.World = World;
                    if (SectorTravelSupported && initialMined != null)
                    {
                        foreach (JArray row in initialMined)
                            foreach (JToken index in (JArray)row[1])
                                World.Mine(WireInteger(row[0]), WireInteger(index), true);
                        initialMined = null;
                    }
                    You = SectorTravelSupported ? WireInteger(m["you"]) : (int)m["you"];
                    Ships.Clear();
                    bool foundOwnShip = false;
                    foreach (JObject ship in (JArray)m["ships"])
                    {
                        AddShip(ship, now);
                        if ((int)ship["id"] == You)
                        {
                            if (foundOwnShip) throw new InvalidOperationException("Duplicate own ship");
                            foundOwnShip = true;
                            Predictor.Reset(SectorTravelSupported ? WireInteger(ship["sp"]) : (int)ship["sp"]);
                            Predictor.State = new FlightState
                            {
                                Position = FlightState.Vector(ship["p"]),
                                Velocity = FlightState.Vector(ship["v"]),
                                Rotation = FlightState.Quaternion(ship["q"]),
                                Throttle = (double)ship["thr"],
                                GearDown = (bool?)ship["gd"] ?? false,
                                Parked = ((int?)ship["park"] ?? 0) > 0,
                            };
                            if (SectorTravelSupported && m["nativeFlight"]?["free"] == null)
                                throw new InvalidOperationException("Missing authoritative flight effects");
                            Predictor.State.Metadata((JObject)m["nativeFlight"]);
                            Predictor.State.Skill.Hull = (string)ship["lo"]["hull"];
                        }
                    }
                    if (!foundOwnShip) throw new InvalidOperationException("Match is missing own ship");
                    Whale = m["whale"] as JObject;
                    Death.Match(Generation, worldEpoch, You, Predictor.Spawn, LocalAlive);
                    foreach (JObject ship in (JArray)m["ships"])
                        if ((int)ship["id"] != You)
                            Death.Other((int)ship["id"], (bool)ship["alive"]);
                    MatchAccepted?.Invoke();
                    break;
                case "nw":
                    if (matchMid < 0 || (int)m["mid"] != matchMid
                        || (bool?)m["begin"] == true && (string)m["mode"] != Sector)
                        throw new InvalidOperationException("Stale sector world epoch");
                    World.Read(m);
                    if ((bool?)m["begin"] == true) WorldDownloadStarted?.Invoke();
                    if ((bool?)m["end"] == true)
                    {
                        if (SectorTravelSupported && World.Sector != Sector)
                            throw new InvalidOperationException("World sector mismatch");
                        Predictor.World = World;
                        WorldDownloadCompleted?.Invoke();
                        WorldChanged?.Invoke();
                        Session.Status = Sector + " · waiting for authoritative state";
                    }
                    break;
                case "m":
                    if (World.Ready && SectorTravelSupported && m["nativeFlight"]?["free"] == null)
                        throw new InvalidOperationException("Missing authoritative flight effects");
                    int previousSkillSpawn = Predictor.Spawn;
                    if (World.Ready && Predictor.Reconcile(m))
                    {
                        if (LocalAlive)
                        {
                            Weapons.Accept(m["w"]);
                            if (Ships.TryGetValue(You, out var skillOwner))
                            {
                                if (previousSkillSpawn != Predictor.Spawn)
                                { Skills.Reset(skillOwner.Hull, true); SkillEdges.Clear();
                                  Predictor.State.Skill.Hull = skillOwner.Hull; }
                                // Original optional m.sk retains unknown/last accepted telemetry.
                                if (m["sk"] != null && m["sk"].Type != JTokenType.Null)
                                    Skills.AcceptSelfSkillState(ReadSelfSkills(m["sk"]));
                            }
                        }
                        lastAuthoritativePosition = FlightState.Vector(m["p"]);
                        hasAuthoritativePosition = true;
                        if (rimWarning != null && !NearRimGate(lastAuthoritativePosition))
                            ClearRimWarning();
                        bool wasDocked = ConfirmedDock;
                        ServerParked = ((int?)m["park"] ?? 0) > 0;
                        ServerGearDown = (bool?)m["gd"] == true;
                        ConfirmedDock = Sector == "hub" && DockingSupported && ServerParked && ServerGearDown;
                        if (wasDocked && !ConfirmedDock)
                            Station.LeaveDock();
                        Playing = true;
                        Session.Status = Sector + " · online";
                    }
                    break;
                case "s":
                    if (!World.Ready) break;
                    if (m["ts"] != null)
                    {
                        serverTime = (double)m["ts"];
                        serverReceived = now;
                        combatClock.Observe(serverTime, now);
                    }
                    Whale = m["whale"] as JObject;
                    foreach (JArray row in (JArray)m["s"])
                    {
                        int id2 = (int)row[0],
                            flags = (int)row[13];
                        if (Ships.TryGetValue(id2, out var stats))
                        {
                            // Optional native 1.3 row[22] is authoritative, not highest-observed HP.
                            if (row.Count > 22) ReadShipLimits(stats, row[22], false);
                            stats.Hp = (int)row[11];
                        }
                        if (id2 == You)
                        {
                            LocalAlive = (flags & 1) != 0;
                            Death.Snapshot(id2, LocalAlive, (double)row[15], (int)row[11], (int)row[12], now);
                            if (LocalAlive) Death.Spawned(You, Predictor.Spawn);
                            if (!LocalAlive) { batch.Clear(); Weapons.Reset(); SkillEdges.Clear(); }
                            Hp = (int)row[11];
                            Shield = (int)row[12];
                            Skills.AcceptSnapshot(LocalAlive, flags, ReadSkillNumber(row[15]), OwnedTurretSeconds(m["tu"]));
                            continue;
                        }
                        if (Ships.TryGetValue(id2, out RemoteShip ship))
                        {
                            Death.Other(id2, (flags & 1) != 0);
                            bool hidden = (flags & 128) != 0
                                && (!Ships.TryGetValue(You, out var viewer) || ship.Team != viewer.Team);
                            if (hidden)
                            {
                                ship.Hidden = true;
                                continue; // Browser does not buffer the zeroed enemy-cloak pose.
                            }
                            if (ship.Hidden) ship.Samples.Clear(); // Reappearing actor starts at real pose.
                            ship.Hidden = false;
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
                                    Alive = (flags & 1) != 0,
                                    GearDown = (flags & 8192) != 0,
                                }
                            );
                        }
                    }
                    break;
                case "e":
                    if (!World.Ready && !SectorTravelSupported) break;
                    foreach (JArray e in (JArray)m["e"])
                    {
                        if (!World.Ready && (string)e[0] != "vx" && (string)e[0] != "vr") continue;
                        if (Playing && World.Ready)
                            Combat.Accept(e, now, Ships, You, Predictor.State.Rotation);
                        // All respawns invalidate the old HP sample, without changing local death/input handling.
                        if ((string)e[0] == "sp" && Ships.TryGetValue((int)e[1], out var respawned))
                            respawned.Hp = -1;
                        if ((string)e[0] == "add")
                        {
                            AddShip((JObject)e[1], now);
                            Death.Other((int)e[1]["id"], (bool)e[1]["alive"]);
                        }
                        else if (
                            (string)e[0] == "lo"
                            && Ships.TryGetValue((int)e[1], out var updated)
                        )
                        {
                            string previousHull = updated.Hull;
                            updated.Loadout = (JObject)e[2];
                            updated.Hull = (string)e[2]["hull"];
                            updated.Hp = -1;
                            updated.HpMax = updated.ShieldMax = updated.AppearanceHpMax = 0;
                            if (e.Count > 5) ReadShipLimits(updated, e[5]);
                            if ((int)e[1] == You) { if (previousHull != updated.Hull) Skills.Reset(updated.Hull, LocalAlive);
                                SkillEdges.Clear(); Predictor.State.Skill.Hull = updated.Hull; }
                        }
                        else if (
                            (string)e[0] == "livery"
                            && Ships.TryGetValue((int)e[1], out var painted)
                        )
                        {
                            painted.Livery = (string)e[2];
                        }
                        else if ((string)e[0] == "vx" || (string)e[0] == "vr")
                        {
                            bool removed = (string)e[0] == "vx";
                            int fieldId = SectorTravelSupported ? WireInteger(e[1]) : (int)e[1];
                            int cellIndex = SectorTravelSupported ? WireInteger(e[2]) : (int)e[2];
                            if (World.Mine(fieldId, cellIndex, removed))
                                VoxelChanged?.Invoke(fieldId, cellIndex, removed);
                        }
                        else if ((string)e[0] == "rem")
                        {
                            if ((int)e[1] == You)
                            {
                                LocalAlive = false;
                                Weapons.Reset();
                                Skills.Destroyed();
                                SkillEdges.Clear();
                                batch.Clear();
                            }
                            Death.Removed((int)e[1]);
                            Ships.Remove((int)e[1]);
                        }
                        else if ((string)e[0] == "k")
                        {
                            int killer = (int)e[1], victim = (int)e[2];
                            if (Ships.TryGetValue(victim, out var defeated))
                            {
                                Ships.TryGetValue(killer, out var attacker);
                                Death.Kill(killer, victim, attacker?.Name, defeated.Name,
                                    e.Count > 10 && (string)e[10] == "whale", now);
                            }
                            if (victim == You)
                            {
                                LocalAlive = false;
                                Weapons.Reset();
                                Skills.Destroyed();
                                SkillEdges.Clear();
                                batch.Clear();
                            }
                        }
                        else if ((string)e[0] == "gh" && Ships.TryGetValue((int)e[1], out var ghost))
                            Death.Ghost(ghost.Id, ghost.Name, (int)e[2] != 0, now);
                        else if ((string)e[0] == "sp" && (int)e[1] == You)
                        {
                            if ((int)e[9] <= Predictor.Spawn) continue; // Reject stale/duplicate spawn.
                            Death.Spawned(You, (int)e[9]);
                            Combat.Clear(); // No beam/bolt from the previous local spawn.
                            Weapons.Reset();
                            LocalAlive = true;
                            Station.LeaveDock();
                            ConfirmedDock = false;
                            Predictor.Reset((int)e[9]);
                            Skills.Spawn();
                            Predictor.State.Skill = new FlightSkillState { Hull = Ships.TryGetValue(You, out var skillLifeOwner) ? skillLifeOwner.Hull : null };
                            SkillEdges.Clear();
                            batch.Clear();
                            Playing = false;
                        }
                    }
                    break;
                case "rimwarn":
                    if (SectorTravelSupported && World.Ready && (int?)m["mid"] == matchMid
                        && m["mid"]?.Type == JTokenType.Integer
                        && (string)m["to"] == "rim"
                        && Sector != "rim" && hasAuthoritativePosition
                        && NearRimGate(lastAuthoritativePosition) && m["cargo"] is JObject && m["v"] != null)
                    {
                        rimWarning = (JObject)m.DeepClone();
                        warningView = (JObject)rimWarning.DeepClone();
                        warningMid = matchMid;
                    }
                    break;
                case "cg":
                    if (m["st"] != null && Ships.TryGetValue(You, out var localStats))
                    {
                        ReadShipLimits(localStats, m["st"]);
                    }
                    if (m["receipt"] != null && !Predictor.State.GearDown)
                    {
                        var withoutOldReceipt = (JObject)m.DeepClone();
                        withoutOldReceipt.Remove("receipt");
                        Station.Accept(withoutOldReceipt);
                    }
                    else
                        Station.Accept(m);
                    if (Welcomed) AcceptFit(m["fit"], false, null);
                    break;
                case "prof":
                    Station.Accept(m);
                    if (Welcomed) AcceptFullProfileFit(m["prof"], null);
                    break;
                case "pname":
                case "tutdone":
                    if (Welcomed && (bool?)m["ok"] == true)
                        AcceptFullProfileFit(m["prof"], null);
                    break;
                case "orderBook":
                case "liveryEquipped":
                    Station.Accept(m);
                    break;
                case "note":
                    Station.Accept(m);
                    Note = (string)m["msg"];
                    break;
                case "left":
                    if (Welcomed) AcceptFullProfileFit(m["prof"], null);
                    Skills.Reset(null, false);
                    SkillEdges.Clear();
                    Death.Reset();
                    Weapons.Reset();
                    Combat.Clear();
                    LocalAlive = false;
                    Playing = false;
                    ClearRimWarning();
                    Note = "Left flight";
                    break;
            }
        }

        // Only server profile.fit is consumed. Missing keys remain unknown; null is explicitly empty.
        // cg is a partial station delta: when it omits fit, retain the last full profile fit.
        void AcceptFullProfileFit(JToken profile, JObject welcomeProtocol)
        {
            // Optional old recordings/left frames may omit prof; never retain prior fit as known.
            if (profile == null || profile.Type == JTokenType.Null) { fitted.Reset(); return; }
            if (!(profile is JObject data))
                throw new FormatException("Malformed full server profile");
            AcceptFit(data["fit"], true, welcomeProtocol);
        }

        void AcceptFit(JToken token, bool full, JObject welcomeProtocol)
        {
            if (token == null)
            {
                if (full) fitted.Reset(); // absent full profile fit is UNKNOWN, never prior-pilot fit
                return;
            }
            if (!(token is JObject fit))
                throw new FormatException("Malformed server profile fit");
            var slots = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string slot in FittedPresentation.Slots)
            {
                if (!fit.TryGetValue(slot, out JToken value)) continue;
                if (value.Type == JTokenType.Null) slots.Add(slot, null);
                else if (value.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)value))
                    slots.Add(slot, (string)value);
                else throw new FormatException("Malformed server fit slot: " + slot);
            }
            // Station's catalog negotiation also checks minor/features. Labels additionally require
            // the exact baked CRAFT fingerprint; neither field authorizes any gameplay operation.
            var labels = Station.Supported && serviceCatalogHash == VerifiedFitCatalog.Hash
                && (welcomeProtocol == null || (string)welcomeProtocol["catalogHash"] == VerifiedFitCatalog.Hash)
                    ? VerifiedFitCatalog.Labels : null;
            fitted.AcceptProfileFit(slots, labels);
        }

        void AddShip(JObject j, double now)
        {
            int team = WireInteger(j["team"]);
            if (team < 0) throw new InvalidOperationException("Negative authoritative team");
            if ((int)j["id"] == You)
                LocalAlive = (bool)j["alive"];
            var s = new RemoteShip
            {
                Id = SectorTravelSupported ? WireInteger(j["id"]) : (int)j["id"],
                Team = team,
                Name = (string)j["name"],
                Loadout = (JObject)j["lo"],
                Npc = (string)j["npc"],
                Livery = (string)j["livery"],
                Hull = (string)j["lo"]["hull"],
            };
            if (j["st"] != null && j["st"].Type != JTokenType.Null)
                ReadShipLimits(s, j["st"]);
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
            if (s.Id == You) { Skills.Reset(s.Hull, LocalAlive); SkillEdges.Clear(); }
        }

        // Strict consumed-field parsing; no coercion of strings/bools into seconds.
        static double ReadSkillNumber(JToken token)
        {
            if (token == null || (token.Type != JTokenType.Float && token.Type != JTokenType.Integer))
                throw new InvalidOperationException("Nonnumeric skill telemetry");
            double value = (double)token;
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0)
                throw new InvalidOperationException("Invalid skill telemetry");
            return value;
        }
        static double[] ReadSelfSkills(JToken token)
        {
            if (!(token is JArray row) || row.Count < 8 || row.Count > 16)
                throw new InvalidOperationException("Malformed self skill state");
            var result = new double[row.Count];
            for (int i = 0; i < row.Count; i++) result[i] = ReadSkillNumber(row[i]);
            if (row.Count == 16 && (row[15].Type != JTokenType.Integer || result[15] > 9007199254740991d))
                throw new InvalidOperationException("Invalid tether owner identity");
            return result;
        }
        double OwnedTurretSeconds(JToken token)
        {
            // Complete snapshot resets to zero; the LAST matching owner wins.
            if (token == null || token.Type == JTokenType.Null) return 0;
            if (!(token is JArray rows)) throw new InvalidOperationException("Malformed turret telemetry");
            double timer = 0;
            foreach (JToken entry in rows)
            {
                if (!(entry is JArray row) || row.Count < 8)
                    throw new InvalidOperationException("Malformed turret row");
                int owner = WireInteger(row[7]);
                if (owner < 0) throw new InvalidOperationException("Negative turret owner");
                double remaining = ReadSkillNumber(row[6]);
                if (owner == You) timer = remaining;
            }
            return timer;
        }


        public void Step(Command command)
        {
            if (!Playing || !Session.Connected || !LocalAlive)
                return;
            // The ONLY drain: after real Step admission, never before or during Flush.
            command.SkillMask = SkillRequestsSupported ? SkillEdges.Consume(SkillScope) << 2 : 0;
            command.GearDown &= DockingSupported;
            if (!CombatFireSupported)
                command.FirePrimary = command.FireSecondary = false;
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
            var input = new JObject
                {
                    ["t"] = "in",
                    ["sp"] = Predictor.Spawn,
                    // 1.3 only: stale queued commands cannot steer a new match on this socket.
                    ["mid"] = SectorTravelSupported ? JToken.FromObject(matchMid) : null,
                    ["c"] = commands,
                };
            if (!SectorTravelSupported) input.Remove("mid");
            // No native target picker/lead yet. Explicit 0 clears a prior lock on Node.
            // Never reuse a stale row-19 target or assume optional row-22 actor data.
            if (CombatFireSupported) input["tg"] = CombatAim.NoSelectedTarget;
            Session.Send(input);
            batch.Clear();
        }

        public bool Service(JObject request, double now)
        {
            if (!Station.TryRequest(request, Docked, Session.Connected, now, out var wire))
                return false;
            Session.Send(wire);
            return true;
        }

        bool NearRimGate(V3 position)
        {
            foreach (JObject gate in World.Gates)
                if ((string)gate["to"] == "rim"
                    && (position - FlightState.Vector(gate["p"])).Length <= 42)
                    return true;
            return false;
        }

        // UI may call only after showing the exact server cargo/value warning. No automatic acceptance.
        public bool ConfirmRim()
        {
            if (!SectorTravelSupported || !Playing || !World.Ready || !Session.Connected
                || rimWarning == null || warningMid != matchMid
                || !JToken.DeepEquals(warningView, rimWarning)
                || (string)rimWarning["to"] != "rim") return false;
            ClearRimWarning();
            Session.Send(new JObject { ["t"] = "rimok", ["mid"] = matchMid });
            return true;
        }

        public void Reconnect()
        {
            Playing = ConfirmedDock = false;
            ClearRimWarning();
            Station.Reset();
            batch.Clear();
            Session.Reconnect();
        }
    }
}
