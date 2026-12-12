using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
#if DEVELOPMENT_BUILD || UNITY_EDITOR
    public enum NoticeIngress { OwnReconciled, OwnKill, DeadSnapshot }
#endif
    public sealed class RemoteSample
    {
        public double Received;
        // Real wire metadata only; never derive from receipt time or a prior sample.
        public double? ServerMilliseconds;
        public V3? Velocity;
        public int ScopeSpawn; // Scope at ingestion, NOT a per-snapshot wire field.
        public V3 P;
        public Q4 Q;
        public bool Alive,
            GearDown;
    }

    public sealed class RemoteShip
    {
        public int Id, Team; // Exact nonnegative authoritative info.team; never a float/bool cast.
        // Scoped accepted-data observability only; no wire or actor authority.
        public long AdmissionOrder { get; internal set; }
        public long MotionRevision { get; internal set; }
        public bool Hidden; // Enemy cloak: never interpolate blanked wire coordinates.
        public int? SnapshotFlags; // Latest typed row, never delayed pose flags.
        // Bound to the exact admitted actor instance/world and its latest spawn lifecycle.
        public int ScopeGeneration, ScopeMid, ScopeSpawn;
        public long ScopeWorldEpoch;
        public JObject Loadout, Mount;
        public string Npc,
            Livery;
        public int Hp = -1; // Unknown until an authoritative snapshot; no invented initial damage.
        // Drawing-only typed latest-row facts; never derive shield or max from HP/damage history.
        public int? HudHp, HudShield;
        public int? HudCarryValue; // Original row[21], typed current snapshot only; never infer cargo inventory.
        public bool HudLimitsKnown;
        public bool? Human; // Exact info.human boolean, not a name/NPC guess.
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
        // Synchronous main-thread receive-only notification, only AFTER visual admission.
        public event Action<JArray> CombatSoundAccepted;
        // A separate scoped, typed sound fact. Never publish unvalidated raw k/b arrays.
        public readonly CombatImpactSound ImpactSounds = new CombatImpactSound();
        public event Action<CombatImpactSoundEvent> CombatImpactAccepted;
        public readonly SkillPresentation Skills = new SkillPresentation();
        public readonly NativeFishingState Fishing = new NativeFishingState();
        public readonly NativeSalvage Salvage = new NativeSalvage();
        public readonly SourceRace Race = new SourceRace();
        double raceRoundTripMilliseconds;
        public bool RaceSupported { get; private set; }
        public event Action<SourceRace.Message> RaceMessageAccepted;
        public readonly NativeSocial Social = new NativeSocial();
        public readonly CompetitiveMatchState Matches = new CompetitiveMatchState();
        public bool CompetitiveSupported { get; private set; }
        public bool FishingSupported { get; private set; }
        readonly FittedPresentation fitted = new FittedPresentation();
        public IFittedFitView Fitted => fitted;
        public readonly SkillRequestEdges SkillEdges = new SkillRequestEdges();
        public readonly Station Station = new Station();
        // Full prof and partial cg are merged by Station. No locally predicted XP or level.
        // Missing/malformed accepted skills remain unknown, including before the first cg.
        public bool TryMiningXP(out double xp)
        {
            xp = 0;
            JToken token = Station.Profile?["skills"] is JObject skills ? skills["mining"] : null;
            if (token == null || (token.Type != JTokenType.Integer && token.Type != JTokenType.Float))
                return false;
            double value = (double)token;
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0
                || value > 9007199254740991d)
                return false;
            xp = value;
            return true;
        }
        // Purely server-authored inventory feedback. The original Node snapshot always
        // normalizes these nine material keys; any missing/invalid value is unknown.
        public bool TryMiningCargoText(out string text)
        {
            text = null;
            if (!MiningSupported || !Station.Supported || !(Station.Profile?["cargo"] is JObject cargo))
                return false;
            var contents = new List<string>();
            foreach (string key in new[] { "ferrite", "lumen", "pyrene", "qubite",
                "scrap", "circuitry", "core", "prism", "hcore" })
            {
                if (cargo[key]?.Type != JTokenType.Integer) return false;
                long amount = (long)cargo[key];
                if (amount < 0 || amount > 9007199254740991L) return false;
                if (amount > 0) contents.Add(key + " ×" + amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            if (contents.Count == 0) return true; // Known empty: keep the original cargo state.
            text = string.Join(" · ", contents.GetRange(0, Math.Min(2, contents.Count)));
            if (contents.Count > 2) text += " · …";
            return true;
        }
        readonly string serviceCatalogHash;
        public World World = new World();
        public readonly Dictionary<int, RemoteShip> Ships = new Dictionary<int, RemoteShip>();
        // Retain the admitted own registration, not an arbitrary public dictionary replacement.
        RemoteShip ownScopeActor;
        World ownScopeWorld;
        public bool Playing,
            Welcomed,
            Fatal;
        public bool SectorTravelSupported;
        public bool CombatFireSupported { get; private set; }
        public bool SkillRequestsSupported { get; private set; }
        public bool MiningSupported { get; private set; }
        public bool SalvageSupported { get; private set; }
        public SkillRequestEdges.Scope SkillScope => new SkillRequestEdges.Scope(
            Generation, WorldEpoch, MatchMid, You, Predictor.Spawn);
        public string Sector = "hub";
        // Accepted loss receipt, retained across same-pilot sectors, not across reconnects.
        RimLossReceipt lastRimLoss;
        string lossPilotId;
        int lossGeneration;
        public RimLossReceipt CurrentRimLoss => Welcomed && Session.Connected && !Fatal
            && Sector == "hub" && Generation == Session.Generation
            && PilotId != null && PilotId == lossPilotId && Generation == lossGeneration
                ? lastRimLoss : null;
        void AcceptProfileLoss(JToken profile)
        {
            if (!(profile is JObject obj) || !obj.TryGetValue("lastRimLoss", out JToken token)) return;
            lastRimLoss = RimLossReceipt.TryRead(token);
            lossPilotId = PilotId;
            lossGeneration = Generation;
        }
        JObject rimWarning, warningView;
        // Stable presentation identity across frames; detached from private server-authored payload.
        public JObject PendingRimWarning => warningView;
        void ClearRimWarning() { rimWarning = warningView = null; }
        int warningMid;
        JArray initialMined;
        int matchMid = -1;
        bool sourceNoticeMatch;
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
        // Fired once for each accepted server note, even when the text repeats.
        // Not a replacement for diagnostic Note or an inventory/loss receipt.
        public event Action<string, bool, bool, double> NoticeAccepted;
        public event Action LeftAccepted; // Existing server leave: native menu only, no respawn authority.
        // Teardown notification only: incoming match identity is not installed yet.
        public event Action WorldLoading;
        // Measurement notifications occur only AFTER the corresponding frame is accepted.
        public event Action MatchAccepted;
        // Published only for a typed, accepted SAME-LIFE own e:add replacing the
        // exact previously admitted own actor. No match/spawn/notice clock reset.
        public event Action<RemoteShip, RemoteShip> OwnRegistrationAccepted;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // Accepted parser milestones only. Null unless an explicitly enabled observer subscribes.
        public event Action<NoticeIngress> NoticeIngressAccepted;
        void PublishNoticeIngress(NoticeIngress ingress)
        {
            // A diagnostic subscriber must never fault accepted gameplay parsing.
            try { NoticeIngressAccepted?.Invoke(ingress); }
            catch (Exception) { }
        }
#endif
        public event Action WorldDownloadStarted;
        public event Action WorldDownloadCompleted;
        public event Action WorldChanged;
        // Renderer should update this single cell rather than rebuilding a 100-body sector.
        public event Action<int, int, bool> VoxelChanged;
        readonly List<Command> batch = new List<Command>();
        long nextAdmissionOrder;
        // Opt-in targeting executes AFTER the unchanged Step admission gate.
        public Func<Command, Command> TargetStep;
        public Func<int> TargetForWire;
        // Original browser invalidation observation, before a later snapshot can erase it.
        public event Action<RemoteShip> AdvisoryRemoteEngineOff;
        // A browser frame interpolates remote actors once, BEFORE local fixed steps.
        // Reconciliation inside Pump sees the LAST frame's interpolated actor pose.
        // Capture is explicit: caller invokes it after Pump and before any Step this frame.
        sealed class TetherFramePose
        {
            public RemoteShip Actor;
            public RemoteSample Anchor; // Detect buffer clearing / motion invalidation.
            public int Spawn;
            public V3 Position; // V3 is a value, never a mutable actor/sample alias.
        }
        readonly Dictionary<int, TetherFramePose> tetherFrame = new Dictionary<int, TetherFramePose>();
        int tetherGeneration, tetherMid, tetherSpawn;
        long tetherWorldEpoch;
        RemoteShip tetherSelf;
        double tetherFrameSeconds;
        bool tetherFrameValid;

        public void CaptureTetherOwnerFrame(double localSeconds)
        {
            tetherFrameValid = false;
            tetherFrame.Clear();
            if (!Playing || !Session.Connected || !World.Ready || Generation != Session.Generation
                || !LocalAlive || !Ships.TryGetValue(You, out tetherSelf)) return;
            tetherGeneration = Generation;
            tetherMid = MatchMid;
            tetherWorldEpoch = WorldEpoch;
            tetherSpawn = Predictor.Spawn;
            tetherFrameSeconds = localSeconds;
            foreach (var pair in Ships)
                if (pair.Key != You && TryRemotePose(pair.Key, localSeconds, out var pose))
                    tetherFrame.Add(pair.Key, new TetherFramePose { Actor = pair.Value, Anchor = pair.Value.Samples[pair.Value.Samples.Count - 1], Spawn = pair.Value.ScopeSpawn, Position = pose.P });
            tetherFrameValid = true;
        }

        V3? TetherOwnerPose(FlightSkillState skill)
        {
            // Browser byId lookup for self resolves to P; its own position minus itself
            // is always zero. No foreign pose, origin fallback or self-history estimate.
            if (skill == null || skill.Tethered <= 0 || !skill.OwnerKnown
                || skill.TetherOwnerId <= 0 || skill.TetherOwnerId == You
                || skill.TetherOwnerId > int.MaxValue || !tetherFrameValid
                || !Playing || !LocalAlive || !Session.Connected || !World.Ready
                || Generation != Session.Generation || tetherGeneration != Generation
                || tetherMid != MatchMid || tetherWorldEpoch != WorldEpoch
                || tetherSpawn != Predictor.Spawn
                || !Ships.TryGetValue(You, out var self) || !ReferenceEquals(self, tetherSelf)) return null;
            int id = (int)skill.TetherOwnerId;
            if (!tetherFrame.TryGetValue(id, out var frame) || !Ships.TryGetValue(id, out var actor)
                || !ReferenceEquals(actor, frame.Actor) || actor.ScopeSpawn != frame.Spawn
                || !frame.Anchor.ServerMilliseconds.HasValue || !actor.Samples.Contains(frame.Anchor)
                // Revalidate CURRENT life/hidden/metadata/scope after a Pump, but keep
                // the position sampled at frame capture (never resample a new s row).
                || !TryRemotePose(id, tetherFrameSeconds, out _)) return null;
            return frame.Position;
        }


        public Game(Session session, string expectedCatalogHash = null)
        {
            Session = session;
            serviceCatalogHash = expectedCatalogHash;
            Predictor.TetherOwnerPose = TetherOwnerPose;
        }

        void ResetConnection(int generation)
        {
            Death.Reset();
            Weapons.Reset();
            Combat.Clear();
            ImpactSounds.Clear();
            Skills.Reset(null, false);
            fitted.Reset();
            SkillEdges.Clear();
            Fishing.Reset();
            Salvage.Reset();
            SalvageSupported = false;
            Race.Begin(null);
            raceRoundTripMilliseconds = 0;
            RaceSupported = false;
            Social.Reset();
            FishingSupported = false;
            CompetitiveSupported = false;
            Matches.Reset(generation);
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
            lastRimLoss = null;
            lossPilotId = null;
            SectorTravelSupported = false;
            CombatFireSupported = false;
            SkillRequestsSupported = false;
            MiningSupported = false;
            Sector = "hub";
            ClearRimWarning();
            WorldLoading?.Invoke();
            initialMined = null;
            matchMid = -1;
            sourceNoticeMatch = false;
            hasAuthoritativePosition = false;
            batch.Clear();
            InvalidateRemoteMotion();
            Ships.Clear();
            ownScopeActor = null;
            ownScopeWorld = null;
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

        // Optional metadata is never an admission rule and never changes legacy Pose().
        static double? MotionNumber(JToken token)
        {
            if (token == null || (token.Type != JTokenType.Integer && token.Type != JTokenType.Float)) return null;
            double value = (double)token;
            return double.IsNaN(value) || double.IsInfinity(value) ? (double?)null : value;
        }

        static V3? MotionVector(JToken token, int offset = 0)
        {
            if (!(token is JArray values) || values.Count < offset + 3) return null;
            double? x = MotionNumber(values[offset]), y = MotionNumber(values[offset + 1]),
                z = MotionNumber(values[offset + 2]);
            return x.HasValue && y.HasValue && z.HasValue
                ? new V3(x.Value, y.Value, z.Value) : (V3?)null;
        }

        static void InvalidateRemoteMotion(RemoteShip ship)
        {
            ++ship.MotionRevision;
            ship.SnapshotFlags = null;
            foreach (var sample in ship.Samples)
            {
                sample.ServerMilliseconds = null;
                sample.Velocity = null;
            }
        }

        void InvalidateRemoteMotion()
        {
            foreach (var ship in Ships.Values) InvalidateRemoteMotion(ship);
        }

        // Presentation only: no local state mutation, target selection, or server authority.
        // Call once after Pump with the monotonic local timestamp used by this frame.
        public bool TryRemotePose(int id, double localSeconds, out RemoteSample pose)
        {
            pose = null;
            if (!Playing || !Session.Connected || !World.Ready || Generation != Session.Generation
                || MatchMid < 0 || id == You || !Ships.TryGetValue(id, out var ship)
                || ship.Id != id || ship.ScopeGeneration != Generation
                || ship.ScopeWorldEpoch != WorldEpoch || ship.ScopeMid != MatchMid
                || ship.ScopeSpawn < 0 || ship.Samples.Count == 0
                || ship.Samples[ship.Samples.Count - 1].ScopeSpawn != ship.ScopeSpawn
                || ship.Hidden || !ship.SnapshotFlags.HasValue || (ship.SnapshotFlags.Value & 1) == 0
                || !combatClock.TryRenderMilliseconds(localSeconds, out double rt)) return false;
            return RemoteMotionSampler.TrySample(ship, rt, out pose);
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
            ship.HudLimitsKnown = true;
        }

        static int? TypedHudHealth(JToken value)
        {
            if (!(value is JValue j) || j.Type != JTokenType.Integer) return null;
            // Newtonsoft's JSON integer is a long; test-built JArrays may contain an int.
            long raw;
            if (j.Value is long l) raw = l;
            else if (j.Value is int i) raw = i;
            else return null;
            return raw >= int.MinValue && raw <= int.MaxValue ? (int?)raw : null;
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
                        || (int)p["minor"] > 11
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
                    SkillRequestsSupported = Session.RequestedMinor >= 5
                        && (int)p["minor"] == Session.RequestedMinor && SectorTravelSupported && CombatFireSupported
                        && (p["features"] as JArray)?.ToObject<List<string>>().Contains("skill-requests") == true;
                    FishingSupported = Session.RequestedMinor >= 6
                        && (int)p["minor"] == Session.RequestedMinor && SkillRequestsSupported
                        && (p["features"] as JArray)?.ToObject<List<string>>().Contains("fishing-intent") == true;
                    if (Session.RequestedMinor >= 6 && !FishingSupported)
                        throw new InvalidOperationException("Missing fishing-intent capability");
                    MiningSupported = Session.RequestedMinor >= 7 && FishingSupported
                        && (Session.RequestedMinor == 7 ? Session.MiningWelcome(m) : Session.RequestedMinor == 8 ? Session.SocialWelcome(m)
                            : Session.RequestedMinor == 9 ? Session.CompetitiveWelcome(m) : Session.SalvageWelcome(m))
                        && SectorTravelSupported && CombatFireSupported;
                    if (Session.RequestedMinor >= 7 && !MiningSupported)
                        throw new InvalidOperationException("Missing mining-intent capability");
                    if (Session.RequestedMinor >= 5 && !SkillRequestsSupported)
                        throw new InvalidOperationException("Missing skill-requests capability");
                    if (Session.RequestedMinor >= 4 && !CombatFireSupported)
                        throw new InvalidOperationException("Missing combat-fire capability");
                    if ((int)p["minor"] >= 3 && !SectorTravelSupported)
                        throw new InvalidOperationException("Missing sector-travel capability");
                    Social.Negotiate(Session.RequestedMinor >= 8 && (int)p["minor"] == Session.RequestedMinor
                        && MiningSupported && (Session.RequestedMinor == 8 ? Session.SocialWelcome(m)
                            : Session.RequestedMinor == 9 ? Session.CompetitiveWelcome(m) : Session.SalvageWelcome(m)), m["chatDisabled"], id);
                    if (Session.RequestedMinor == 8 && !Social.Supported)
                        throw new InvalidOperationException("Missing sector-social capability");
                    CompetitiveSupported = Session.RequestedMinor >= 9 && (int)p["minor"] == Session.RequestedMinor
                        && Social.Supported && MiningSupported && SkillRequestsSupported && SectorTravelSupported && CombatFireSupported
                        && Session.CompetitiveWelcome(m);
                    if (Session.RequestedMinor == 9 && !CompetitiveSupported)
                        throw new InvalidOperationException("Missing competitive-match capability");
                    SalvageSupported = Session.RequestedMinor >= 10 && CompetitiveSupported
                        && Session.SalvageWelcome(m);
                    if (Session.RequestedMinor >= 10 && !SalvageSupported)
                        throw new InvalidOperationException("Missing salvage-intent capability");
                    RaceSupported = Session.RequestedMinor == 11 && SalvageSupported
                        && (p["features"] as JArray)?.ToObject<List<string>>().Contains("race-intent") == true;
                    if (Session.RequestedMinor == 11 && !RaceSupported)
                        throw new InvalidOperationException("Missing race-intent capability");
                    // A welcome replaces even a same-pilot reconnect fit; never retain a prior snapshot.
                    fitted.Reset();
                    Station.Negotiate((JObject)p, serviceCatalogHash);
                    if (Station.Supported || m["prof"]?["cargo"] is JObject)
                        Station.Accept(m);
                    AcceptFullProfileFit(m["prof"], (JObject)p);
                    ConfirmedDock = false;
                    PilotId = id;
                    lastRimLoss = null; // new welcome replaces even a same-pilot cached profile
                    AcceptProfileLoss(m["prof"]);
                    Callsign = (string)m["prof"]["callsign"];
                    Welcomed = true;
                    Session.Status = SectorTravelSupported ? "Resuming authoritative sector" : "Entering Hub";
                    Session.Send(SectorTravelSupported
                        ? new JObject { ["t"] = "sector" }
                        : new JObject { ["t"] = "sector", ["s"] = "hub" });
                    break;
                case "chat":
                case "pinv":
                case "hubpilots":
                    if (Social.Supported && Welcomed && Playing && Session.Connected
                        && Generation == Session.Generation && ((string)m["t"] != "hubpilots" || Sector == "hub"))
                        Social.Accept(m, now);
                    break;
                case "party":
                    if (Social.Supported && Welcomed && Session.Connected && Generation == Session.Generation)
                        Social.Accept(m, now);
                    break;
                case "match":
                    string mode = (string)m["mode"];
                    if (mode != "hub" && !(SectorTravelSupported
                        && (mode == "haven" || mode == "drift" || mode == "rim"))
                        && !(CompetitiveSupported && CompetitiveMatchState.Arena(mode)))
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
                    Fishing.Reset();
                    Salvage.Reset();
                    Race.Begin(null);
                    WorldLoading?.Invoke(); // Renderer clears prior sector before new chunks arrive.
                    Combat.Clear();
                    ImpactSounds.Clear();
                    Weapons.Reset();
                    Social.ChangeSector();
                    Sector = mode;
                    Matches.Abandon();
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
                    World = new World { StrictSector = SectorTravelSupported,
                        CompetitiveArena = CompetitiveSupported && CompetitiveMatchState.Arena(mode),
                        RaceExpected = RaceSupported && !CompetitiveMatchState.Arena(mode) };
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
                    if (SalvageSupported && !CompetitiveMatchState.Arena(mode) && mode != "hub")
                        Salvage.Begin(Generation, WorldEpoch, MatchMid, PilotId, m["wrecks"] as JArray);
                    InvalidateRemoteMotion();
                    Ships.Clear();
                    ownScopeActor = null;
                    ownScopeWorld = null;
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
                    if (FishingSupported) Fishing.Begin(m, Ships);
                    Whale = m["whale"] as JObject;
                    Death.Match(Generation, worldEpoch, You, Predictor.Spawn, LocalAlive);
                    foreach (JObject ship in (JArray)m["ships"])
                        if ((int)ship["id"] != You)
                            Death.Other((int)ship["id"], (bool)ship["alive"]);
                    if (CompetitiveSupported && CompetitiveMatchState.Arena(mode))
                        Matches.Begin(m, Generation, worldEpoch, matchMid, You);
                    sourceNoticeMatch = !CompetitiveMatchState.Arena(mode); // Arena results never enter sector-only death notices.
                    MatchAccepted?.Invoke();
                    break;
                case "nw":
                    if (matchMid < 0 || (int)m["mid"] != matchMid
                        || (bool?)m["begin"] == true && (string)m["mode"] != Sector)
                        throw new InvalidOperationException("Stale sector world epoch");
                    World.Read(m);
                    if ((bool?)m["begin"] == true && RaceSupported) Race.Begin(World.RaceCourse);
                    if ((bool?)m["begin"] == true) WorldDownloadStarted?.Invoke();
                    if ((bool?)m["end"] == true)
                    {
                        if (SectorTravelSupported && World.Sector != Sector)
                            throw new InvalidOperationException("World sector mismatch");
                        Predictor.World = World;
                        if (SalvageSupported && World.Edits.Ready
                            && World.Edits.WorldEpoch == WorldEpoch && World.Edits.MatchId == MatchMid
                            && World.DeclaredBodyCount == World.Bodies.Count && World.Edits.FieldCount > 0)
                            Salvage.PublishLoadingEvents(Generation, WorldEpoch, MatchMid);
                        WorldDownloadCompleted?.Invoke();
                        WorldChanged?.Invoke();
                        Session.Status = Sector + " · waiting for authoritative state";
                    }
                    break;
                case "m":
                    if (Matches.Leaving || CompetitiveSupported && CompetitiveMatchState.Arena(Sector) && !Matches.InMatch) break;
                    if (World.Ready && SectorTravelSupported && m["nativeFlight"]?["free"] == null)
                        throw new InvalidOperationException("Missing authoritative flight effects");
                    int previousSkillSpawn = Predictor.Spawn;
                    if (World.Ready && Predictor.Reconcile(m))
                    {
                        // A successful NEW lifecycle only; same-spawn ACKs cannot repair scope.
                        if (previousSkillSpawn != Predictor.Spawn
                            && m["sp"]?.Type == JTokenType.Integer)
                            BindAcceptedOwnSpawn(previousSkillSpawn, Predictor.Spawn);
                        if (FishingSupported && previousSkillSpawn != Predictor.Spawn) Fishing.Reset();
                        if (previousSkillSpawn != Predictor.Spawn) { Salvage.Abort(); Race.Respawn(); }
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
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                        PublishNoticeIngress(NoticeIngress.OwnReconciled);
#endif
                    }
                    break;
                case "s":
                    if (Matches.Leaving) break;
                    if (CompetitiveSupported && CompetitiveMatchState.Arena(Sector))
                    {
                        if (!Matches.InMatch || !Matches.Current(Generation, WorldEpoch, WireInteger(m["mid"]))) break;
                        Matches.Snapshot(m, Generation, WorldEpoch);
                    }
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
                            // Only the exact latest typed snapshot can drive target bars.
                            stats.HudHp = TypedHudHealth(row[11]);
                            stats.HudShield = TypedHudHealth(row[12]);
                            // Node snap() row[21] is rounded carryValue or explicit zero.
                            // Missing/malformed and negative values are unknown, not zero.
                            int? carry = row.Count > 21 ? TypedHudHealth(row[21]) : null;
                            stats.HudCarryValue = carry >= 0 ? carry : null;
                        }
                        if (id2 == You)
                        {
                            LocalAlive = (flags & 1) != 0;
                            Death.Snapshot(id2, LocalAlive, (double)row[15], (int)row[11], (int)row[12], now);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                            if (!LocalAlive && Death.HasCountdown)
                                PublishNoticeIngress(NoticeIngress.DeadSnapshot);
#endif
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
                                ship.SnapshotFlags = row[13].Type == JTokenType.Integer ? flags : (int?)null;
                                ship.Hidden = true;
                                continue; // Browser does not buffer the zeroed enemy-cloak pose.
                            }
                            // Browser engine-off clears target/lock immediately for a visible row,
                            // even when another engine-on snapshot arrives in this same Pump.
                            if (row[13].Type == JTokenType.Integer && (flags & 4096) != 0)
                                AdvisoryRemoteEngineOff?.Invoke(ship);
                            if (ship.Hidden) { ++ship.MotionRevision; ship.Samples.Clear(); } // Reappearing actor starts at real pose.
                            ship.Hidden = false;
                            ship.Add(
                                new RemoteSample
                                {
                                    Received = now,
                                    ServerMilliseconds = MotionNumber(m["ts"]),
                                    Velocity = MotionVector(row, 8),
                                    ScopeSpawn = ship.ScopeSpawn,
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
                            ship.SnapshotFlags = row[13].Type == JTokenType.Integer ? flags : (int?)null;
                        }
                    }
                    break;
                case "e":
                    if (Matches.Leaving) break;
                    if (CompetitiveSupported && CompetitiveMatchState.Arena(Sector)
                        && (!Matches.InMatch || !Matches.Current(Generation, WorldEpoch, WireInteger(m["mid"])))) break;
                    if (!World.Ready && !SectorTravelSupported) break;
                    foreach (JArray e in (JArray)m["e"])
                    {
                        if (!World.Ready && SalvageSupported && m["mid"]?.Type == JTokenType.Integer
                            && WireInteger(m["mid"]) == MatchMid && World.Edits.WorldEpoch == WorldEpoch
                            && World.Edits.MatchId == MatchMid && Generation == Session.Generation
                            && Salvage.QueueLoadingEvent(e, Generation, WorldEpoch, MatchMid)) continue;
                        if (!World.Ready && (string)e[0] != "vx" && (string)e[0] != "vr") continue;
                        if (SalvageWorldCurrent() && m["mid"]?.Type == JTokenType.Integer
                            && WireInteger(m["mid"]) == MatchMid)
                            Salvage.Event(e, Generation, WorldEpoch, MatchMid);
                        if (Playing && World.Ready)
                        {
                            long beforeSound = Combat.AcceptedSoundEvents;
                            Combat.Accept(e, now, Ships, You, Predictor.State.Rotation);
                            if (Combat.AcceptedSoundEvents != beforeSound) CombatSoundAccepted?.Invoke(e);
                            if (CombatFireSupported && MatchMid >= 0 && Generation == Session.Generation
                                && ImpactSounds.TryAccept(e, Ships, You, LocalAlive,
                                    Generation, WorldEpoch, MatchMid, out var impact))
                                CombatImpactAccepted?.Invoke(impact);
                        }
                        // All respawns invalidate the old HP sample, without changing local death/input handling.
                        if ((string)e[0] == "sp" && Ships.TryGetValue((int)e[1], out var respawned))
                        {
                            respawned.Hp = -1;
                            respawned.HudHp = respawned.HudShield = respawned.HudCarryValue = null;
                            respawned.HudLimitsKnown = false; // Wait for this spawn's own row22.
                            InvalidateRemoteMotion(respawned);
                            // This event is the only remote spawn identity supplied by the wire.
                            if ((int)e[1] != You && e.Count > 9 && e[9].Type == JTokenType.Integer)
                            {
                                int nextSpawn = (int)e[9];
                                int previousSpawn = respawned.ScopeSpawn;
                                respawned.ScopeSpawn = Math.Max(-1, nextSpawn); // existing remote scope behavior
                                if (nextSpawn > previousSpawn)
                                    ImpactSounds.Spawned(respawned.Id, nextSpawn);
                            }
                        }
                        if ((string)e[0] == "k" && Ships.TryGetValue((int)e[2], out var killed))
                            InvalidateRemoteMotion(killed);
                        if ((string)e[0] == "add")
                        {
                            int addedId = (int)e[1]["id"];
                            int priorSpawn = Ships.TryGetValue(addedId, out var priorActor)
                                ? priorActor.ScopeSpawn : -1;
                            bool priorAlive = LocalAlive;
                            bool priorAdmitted = addedId == You && IsAdmittedOwnActor(priorActor);
                            AddShip((JObject)e[1], now);
                            if (addedId == You && priorActor != null && priorAlive == LocalAlive
                                && e[1]["id"]?.Type == JTokenType.Integer
                                && e[1]["sp"]?.Type == JTokenType.Integer
                                && priorActor.ScopeSpawn == Predictor.Spawn
                                && priorAdmitted
                                && Ships.TryGetValue(You, out var newlyAdded)
                                && IsAdmittedOwnActor(newlyAdded))
                                OwnRegistrationAccepted?.Invoke(priorActor, newlyAdded);
                            // A repeated same-spawn add cannot re-arm a death sound.
                            if (priorSpawn < 0 || Ships[addedId].ScopeSpawn > priorSpawn)
                                ImpactSounds.Added(addedId, Ships[addedId].ScopeSpawn);
                            if (FishingSupported) Fishing.AddShip((int)e[1]["id"]);
                            Death.Other((int)e[1]["id"], (bool)e[1]["alive"]);
                        }
                        else if (
                            (string)e[0] == "lo"
                            && Ships.TryGetValue((int)e[1], out var updated)
                        )
                        {
                            string previousHull = updated.Hull;
                            updated.Loadout = (JObject)e[2];
                            updated.Mount = e.Count > 4 ? e[4] as JObject : null;
                            updated.Hull = (string)e[2]["hull"];
                            updated.Hp = -1;
                            updated.HudHp = updated.HudShield = updated.HudCarryValue = null;
                            updated.HudLimitsKnown = false;
                            updated.HpMax = updated.ShieldMax = updated.AppearanceHpMax = 0;
                            if (e.Count > 5) ReadShipLimits(updated, e[5]);
                            InvalidateRemoteMotion(updated); // Native conservative unknown-data boundary.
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
                                ownScopeActor = null;
                                ownScopeWorld = null;
                                LocalAlive = false;
                                Weapons.Reset();
                                Skills.Destroyed();
                                SkillEdges.Clear();
                                batch.Clear();
                            }
                            Death.Removed((int)e[1]);
                            ImpactSounds.Removed((int)e[1]);
                            if (Ships.TryGetValue((int)e[1], out var removed)) InvalidateRemoteMotion(removed);
                            Ships.Remove((int)e[1]);
                            if (FishingSupported) Fishing.RemoveShip((int)e[1]);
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
                                Fishing.Reset();
                                LocalAlive = false;
                                Weapons.Reset();
                                Skills.Destroyed();
                                SkillEdges.Clear();
                                batch.Clear();
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                                PublishNoticeIngress(NoticeIngress.OwnKill);
#endif
                            }
                        }
                        else if ((string)e[0] == "gh" && Ships.TryGetValue((int)e[1], out var ghost))
                            Death.Ghost(ghost.Id, ghost.Name, (int)e[2] != 0, now);
                        else if ((string)e[0] == "sp" && (int)e[1] == You)
                        {
                            if ((int)e[9] <= Predictor.Spawn) continue; // Reject stale/duplicate spawn.
                            Death.Spawned(You, (int)e[9]);
                            Fishing.Reset();
                            Combat.Clear(); // No beam/bolt from the previous local spawn.
                            Weapons.Reset();
                            LocalAlive = true;
                            Station.LeaveDock();
                            ConfirmedDock = false;
                            int previousOwnSpawn = Predictor.Spawn;
                            Predictor.Reset((int)e[9]);
                            if (e[1].Type == JTokenType.Integer && e[9].Type == JTokenType.Integer)
                            {
                                BindAcceptedOwnSpawn(previousOwnSpawn, Predictor.Spawn);
                                ImpactSounds.Spawned(You, Predictor.Spawn);
                            }
                            Skills.Spawn();
                            Predictor.State.Skill = new FlightSkillState { Hull = Ships.TryGetValue(You, out var skillLifeOwner) ? skillLifeOwner.Hull : null };
                            SkillEdges.Clear();
                            batch.Clear();
                            Salvage.Abort();
                            Playing = false;
                        }
                        if (FishingSupported && FishingScopeCurrent())
                        {
                            string fishingEvent = (string)e[0];
                            if (fishingEvent == "fl" || fishingEvent == "fb" || fishingEvent == "fc")
                                Fishing.Event(e, Ships);
                        }
                    }
                    break;
                case "fs":
                    if (FishingSupported && FishingScopeCurrent() && Playing
                        && Ships.TryGetValue(You, out var fishOwner))
                        Fishing.State(m, now * 1000, You, fishOwner);
                    break;
                case "fcatch":
                    if (FishingSupported && FishingScopeCurrent() && Playing)
                        Fishing.Catch(m, You);
                    break;
                case "peachTrail":
                    if (FishingSupported && FishingScopeCurrent() && Playing && Sector == "haven") Fishing.TrailReceived(m);
                    break;
                case "peachPocket":
                    if (FishingSupported && FishingScopeCurrent() && Playing && Sector == "haven") Fishing.PocketReceived(m);
                    break;
                case "peachMark":
                    if (FishingSupported && FishingScopeCurrent() && Playing && Sector == "haven") Fishing.Mark(m);
                    break;
                case "hk":
                    if (SalvageScopeCurrent() && Salvage.RequestedId >= 0
                        && m["mid"]?.Type == JTokenType.Integer && WireInteger(m["mid"]) == MatchMid
                        && m["sp"]?.Type == JTokenType.Integer && WireInteger(m["sp"]) == Predictor.Spawn)
                        Salvage.Start(m, Generation, WorldEpoch, MatchMid, Predictor.Spawn, Salvage.RequestedId, now);
                    break;
                case "hkr":
                    if (SalvageWorldCurrent() && m["mid"]?.Type == JTokenType.Integer
                        && WireInteger(m["mid"]) == MatchMid && m["sp"]?.Type == JTokenType.Integer
                        && WireInteger(m["sp"]) == Predictor.Spawn)
                        Salvage.Result(m, Generation, WorldEpoch, MatchMid, Predictor.Spawn);
                    break;
                case "pong":
                    if (RaceSupported && m["c"]?.Type == JTokenType.Integer)
                    {
                        long elapsed = Clock.Milliseconds - (long)m["c"];
                        if (elapsed >= 0 && elapsed <= 30000) raceRoundTripMilliseconds = elapsed;
                    }
                    break;
                case "race":
                case "rboard":
                    if (RaceSupported && World.RaceCourse != null && Generation == Session.Generation
                        && (string)m["sector"] == Sector && m["mid"]?.Type == JTokenType.Integer
                        && WireInteger(m["mid"]) == MatchMid && m["sp"]?.Type == JTokenType.Integer
                        && WireInteger(m["sp"]) == Predictor.Spawn)
                    {
                        if ((string)m["t"] == "rboard") Race.AcceptBoard(m);
                        else if (Playing && World.Ready)
                        {
                            var result = Race.AcceptRace(m, now, raceRoundTripMilliseconds);
                            if (result != null) RaceMessageAccepted?.Invoke(result);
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
                    if (Welcomed) { AcceptFullProfileFit(m["prof"], null); AcceptProfileLoss(m["prof"]); }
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
                    // Only the source string/null writer domain. Preserve unknown types rather
                    // than stringify arbitrary JSON; loss is an intent, never a client grant.
                    JToken loss = m["loss"];
                    bool hasLoss = loss != null && loss.Type != JTokenType.Null
                        && (loss.Type != JTokenType.Boolean || (bool)loss)
                        && (loss.Type != JTokenType.String || ((string)loss).Length != 0)
                        && (loss.Type != JTokenType.Integer && loss.Type != JTokenType.Float
                            || (double)loss != 0);
                    if (hasLoss)
                    {
                        // The original note writer replaces me.lastRimLoss, even for a repeated
                        // message. An unsafe/non-object loss cannot retain an old receipt.
                        lastRimLoss = RimLossReceipt.TryRead(loss);
                        lossPilotId = PilotId;
                        lossGeneration = Generation;
                    }
                    if (!(CompetitiveSupported && CompetitiveMatchState.Arena(Sector))
                        && (hasLoss || m["msg"] != null && (m["msg"].Type == JTokenType.Null
                        || m["msg"].Type == JTokenType.String)))
                        NoticeAccepted?.Invoke(Note, hasLoss,
                            sourceNoticeMatch, now);
                    break;
                case "lobby":
                    // Original lobby/offer frames carry no MID. Never import them from a prior
                    // Hub or after leave/end before the next accepted Hub match and self ACK.
                    if (CompetitiveSupported && Welcomed && Playing && LocalAlive && Sector == "hub"
                        && World.Ready && Session.Connected && Generation == Session.Generation)
                        Matches.Lobby(m);
                    break;
                case "dueloffer":
                    if (CompetitiveSupported && Welcomed && Playing && LocalAlive && Sector == "hub"
                        && World.Ready && Session.Connected && Generation == Session.Generation)
                        Matches.Duel(m);
                    break;
                case "end":
                    if (!CompetitiveSupported || !Matches.End(m, Generation, WorldEpoch)) break;
                    sourceNoticeMatch = false;
                    Playing = false;
                    LocalAlive = false;
                    Death.Reset(); Skills.Reset(null, false); SkillEdges.Clear();
                    Combat.Clear(); ImpactSounds.Clear(); Fishing.Reset();
                    batch.Clear();
                    Station.LeaveDock();
                    if (Welcomed) { Station.Accept(new JObject { ["t"] = "prof", ["prof"] = m["prof"] });
                        AcceptFullProfileFit(m["prof"], null); AcceptProfileLoss(m["prof"]); }
                    break;
                case "left":
                    Matches.Abandon();                    sourceNoticeMatch = false;
                    InvalidateRemoteMotion();
                    if (Welcomed) { AcceptFullProfileFit(m["prof"], null); AcceptProfileLoss(m["prof"]); }
                    Skills.Reset(null, false);
                    SkillEdges.Clear();
                    Death.Reset();
                    Weapons.Reset();
                    Combat.Clear();
                    LocalAlive = false;
                    Playing = false;
                    Social.ChangeSector();
                    Fishing.Reset();
                    ClearRimWarning();
                    Note = "Left flight";
                    LeftAccepted?.Invoke();
                    break;
            }
        }

        // Authenticated original Session.Send, guarded by current accepted social capability.
        public bool SendSocial(string operation, string text = null, int pilotId = 0)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation
                || !Social.Supported || !Social.Command(operation, text, pilotId, Playing, Sector, out JObject wire))
                return false;
            Session.Send(wire);
            return true;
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

        // Metadata only, AFTER existing reconciliation/spawn admission. No actor is created,
        // no missing identity is inferred, and no life/pose/input state is changed here.
        void BindAcceptedOwnSpawn(int previousSpawn, int spawn)
        {
            if (spawn < 0 || !Session.Connected || !World.Ready
                || Generation != Session.Generation || MatchMid < 0
                || !ReferenceEquals(World, ownScopeWorld)
                || !Ships.TryGetValue(You, out var actor) || !ReferenceEquals(actor, ownScopeActor)
                || actor.Id != You || actor.ScopeGeneration != Generation
                || actor.ScopeWorldEpoch != WorldEpoch || actor.ScopeMid != MatchMid
                || actor.ScopeSpawn < 0
                || (actor.ScopeSpawn != previousSpawn && actor.ScopeSpawn != spawn)) return;
            actor.ScopeSpawn = spawn;
        }

        // Read-only private-scope witness; the public ship dictionary alone cannot
        // authenticate a re-registration (including a manual same-id replacement).
        public bool IsAdmittedOwnActor(RemoteShip actor)
        {
            return actor != null && Session.Connected && !Fatal
                && Generation == Session.Generation && MatchMid >= 0
                && ReferenceEquals(ownScopeWorld, World) && ReferenceEquals(ownScopeActor, actor)
                && Ships.TryGetValue(You, out var current) && ReferenceEquals(current, actor)
                && actor.Id == You && actor.ScopeGeneration == Generation
                && actor.ScopeMid == MatchMid && actor.ScopeWorldEpoch == WorldEpoch
                && actor.ScopeSpawn >= 0 && actor.ScopeSpawn == Predictor.Spawn;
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
                AdmissionOrder = ++nextAdmissionOrder,
                Team = team,
                Name = (string)j["name"],
                Human = j["human"]?.Type == JTokenType.Boolean ? (bool?)j["human"] : null,
                ScopeGeneration = Generation,
                ScopeWorldEpoch = WorldEpoch,
                ScopeMid = MatchMid,
                ScopeSpawn = (int?)j["sp"] ?? -1,
                Loadout = (JObject)j["lo"],
                Mount = j["mount"] as JObject,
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
                    Velocity = MotionVector(j["v"]), // info has no server timestamp.
                    ScopeSpawn = s.ScopeSpawn,
                    P = FlightState.Vector(j["p"]),
                    Q = FlightState.Quaternion(j["q"]),
                    Alive = (bool)j["alive"],
                    GearDown = (bool?)j["gd"] ?? false,
                }
            );
            if (Ships.TryGetValue(s.Id, out var replaced)) InvalidateRemoteMotion(replaced);
            Ships[s.Id] = s;
            if (s.Id == You)
            {
                // Preserve legacy parsing/lifecycle, but bind only a known typed registration.
                ownScopeActor = j["id"]?.Type == JTokenType.Integer
                    && j["sp"]?.Type == JTokenType.Integer && s.ScopeSpawn >= 0 ? s : null;
                ownScopeWorld = ownScopeActor != null ? World : null;
            }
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


        // Fitted server profile and current admitted world only. A missing slot is unknown,
        // while a known null slot means the source standard mining laser. Never use a
        // candidate ray, streamed Body.Radius or server-visible ship text as permission.
        public bool MiningInputAllowed
        {
            get
            {
                if (!MiningSupported || !Playing || !Session.Connected || !LocalAlive
                    || Generation != Session.Generation || !World.Ready || !World.StrictSector
                    || !ReferenceEquals(Predictor.World, World) || !ReferenceEquals(World, ownScopeWorld)
                    || (Sector != "hub" && Sector != "haven" && Sector != "drift" && Sector != "rim")
                    || World.Edits.WorldEpoch != WorldEpoch || World.Edits.MatchId != MatchMid
                    || World.DeclaredBodyCount != World.Bodies.Count
                    || (Sector != "hub" && World.Edits.FieldCount == 0)
                    || !Ships.TryGetValue(You, out var self) || self.Hidden
                    || !ReferenceEquals(self, ownScopeActor) || self.ScopeGeneration != Generation || self.ScopeMid != MatchMid
                    || self.ScopeWorldEpoch != WorldEpoch || self.ScopeSpawn != Predictor.Spawn)
                    return false;
                var tool = fitted.Get("tool");
                return fitted.HasAcceptedProfile && tool != null && tool.VerifiedCatalog
                    && Qub3.Native.Proposed.MiningAdapter.SourceMiningCatalog.IsMiningTool(tool.Id);
            }
        }

        // Only actual admitted local owner and server fit authorize tool32. A received
        // line/bite/receipt is never an input permission or an authoritative outcome.
        // Wreck visuals survive local death; hacking input additionally needs the admitted
        // own living actor. Neither an old MID nor a detached same-number spawn can act.
        public bool SalvageWorldCurrent() => SalvageSupported && Playing && Session.Connected
            && Sector != "hub" && Generation == Session.Generation && World.Ready
            && World.StrictSector && World.Edits.Ready && World.Edits.WorldEpoch == WorldEpoch
            && World.Edits.MatchId == MatchMid && MatchMid >= 0
            && ReferenceEquals(Predictor.World, World)
            && World.DeclaredBodyCount == World.Bodies.Count && World.Edits.FieldCount > 0
            && Salvage.HasCurrentScope(Generation, WorldEpoch, MatchMid);
        public bool SalvageScopeCurrent() => SalvageWorldCurrent() && LocalAlive
            && Predictor.Spawn >= 0 && ReferenceEquals(World, ownScopeWorld)
            && Ships.TryGetValue(You, out var own) && !own.Hidden
            && ReferenceEquals(own, ownScopeActor) && own.ScopeGeneration == Generation
            && own.ScopeWorldEpoch == WorldEpoch && own.ScopeMid == MatchMid
            && own.ScopeSpawn == Predictor.Spawn;

        public NativeWreck SalvageTarget()
        {
            return SalvageScopeCurrent()
                ? Salvage.Target(Predictor.State.Position, Generation, WorldEpoch, MatchMid) : null;
        }
        public bool TryHackWreck()
        {
            var target = SalvageTarget();
            if (target == null || Salvage.Active != null) return false;
            double distance = (target.Position - Predictor.State.Position).Length;
            if (target.Own) { Salvage.Hint("Fly through your wreck to recover your cargo"); return false; }
            if (distance > 45) { Salvage.Hint("Get within 45 m to hack it"); return false; }
            Salvage.RequestedHack(target.Id);
            Session.Send(new JObject { ["t"] = "hack", ["id"] = target.Id,
                ["mid"] = MatchMid, ["sp"] = Predictor.Spawn });
            return true;
        }
        public bool SubmitHack()
        {
            var h = Salvage.Active;
            if (!SalvageScopeCurrent() || h == null || h.Sent || h.Generation != Generation
                || h.WorldEpoch != WorldEpoch || h.Mid != MatchMid || h.Spawn != Predictor.Spawn) return false;
            h.Sent = true;
            Session.Send(new JObject { ["t"] = "hackdone", ["mid"] = MatchMid,
                ["sp"] = Predictor.Spawn, ["clicks"] = new JArray(h.Clicks) });
            return true;
        }
        public bool AbortHack()
        {
            var h = Salvage.Active;
            if (h == null) return false;
            bool send = SalvageScopeCurrent() && h.Generation == Generation
                && h.WorldEpoch == WorldEpoch && h.Mid == MatchMid && h.Spawn == Predictor.Spawn;
            if (send) Session.Send(new JObject { ["t"] = "hackx", ["mid"] = MatchMid, ["sp"] = Predictor.Spawn });
            Salvage.Abort(); // source closes locally; Node alone owns any consequence.
            return send;
        }

        public bool FishingScopeCurrent() => FishingSupported && Playing && Session.Connected
            && (Sector == "haven" || Sector == "drift" || Sector == "rim")
            && LocalAlive && World.Ready && World.StrictSector && World.Edits.Ready
            && Generation == Session.Generation && MatchMid >= 0 && Predictor.Spawn >= 0
            && ReferenceEquals(World, ownScopeWorld) && Ships.TryGetValue(You, out var own)
            && ReferenceEquals(own, ownScopeActor) && own.ScopeGeneration == Generation
            && own.ScopeWorldEpoch == WorldEpoch && own.ScopeMid == MatchMid
            && own.ScopeSpawn == Predictor.Spawn;

        public bool FishingRigFitted
        {
            get
            {
                var tool = fitted.Get("tool");
                return fitted.HasAcceptedProfile && tool != null && tool.VerifiedCatalog
                    && tool.Id != null && FishingPolicy.FishingCatalog.RigByCraftId.TryGetValue(tool.Id, out bool rig) && rig;
            }
        }

        public bool FishingInputAllowed => FishingScopeCurrent() && FishingRigFitted;

        // fishx/tag/keep/mark remain requests to Node with current MID/SP, never local rewards.
        public bool FishingRequest(string type, int? tag = null)
        {
            if (!FishingScopeCurrent()) return false;
            if (type == "fishx")
            {
                if (!FishingRigFitted || Fishing.Phase.Snapshot == null) return false;
            }
            else if (type == "fishTag" || type == "fishKeep")
            {
                if (Sector != "haven" || !tag.HasValue || Fishing.OfferedTag != tag.Value) return false;
            }
            else if (type == "fishMark")
            {
                if (Sector != "haven" || !tag.HasValue || Fishing.PocketTag != tag.Value) return false;
            }
            else return false;
            var request = new JObject { ["t"] = type, ["mid"] = MatchMid, ["sp"] = Predictor.Spawn };
            if (tag.HasValue) request["tag"] = tag.Value;
            Session.Send(request);
            return true;
        }

        public void Step(Command command)
        {
            if (!Playing || !Session.Connected || !LocalAlive
                || (CompetitiveSupported && Matches.InMatch && Matches.Countdown > 0))
                return;
            if (TargetStep != null) command = TargetStep(command); // admitted, source-ordered picker/lead before prediction
            // The ONLY drain: after real Step admission, never before or during Flush.
            command.SkillMask = SkillRequestsSupported ? SkillEdges.Consume(SkillScope) << 2 : 0;
            command.GearDown &= DockingSupported;
            if (!CombatFireSupported)
                command.FirePrimary = command.FireSecondary = false;
            // Preserve corrected 1.6 fishing admission and the separate 1.7 mining
            // discriminator. A denied tool must never silently become a weapon.
            if (command.FishingTool && command.MiningTool)
            {
                command.FirePrimary = command.FireSecondary = false;
                command.FishingTool = command.MiningTool = false;
            }
            else
                command = NativeFishingState.AdmitRequestedTool(command, FishingInputAllowed);
            if (command.MiningTool && !MiningInputAllowed)
            {
                command.FirePrimary = command.FireSecondary = false;
                command.MiningTool = false;
            }
            command.MiningTool &= MiningInputAllowed && (command.FirePrimary || command.FireSecondary);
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
            // Opt-in same-scope picker only. No row-19 or row-22 target inference.
            if (CombatFireSupported) input["tg"] = TargetForWire?.Invoke() ?? CombatAim.NoSelectedTarget;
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

        // Only the original match verbs reach Node; it still decides readiness, bots, hits and outcomes.
        public bool MatchControl(string action, string mode = null, int pilot = 0)
        {
            if (!CompetitiveSupported || !Welcomed || Fatal || !Session.Connected || !Playing
                || !World.Ready || !LocalAlive || Generation != Session.Generation
                || string.IsNullOrEmpty(Callsign) || matchMid < 0) return false;
            if (action == "leave")
            {
                if (!Matches.Current(Generation, WorldEpoch, matchMid)) return false;
                Session.Send(new JObject { ["t"] = "leave", ["mid"] = matchMid });
                Matches.RequestLeave();
                batch.Clear(); Playing = false; LocalAlive = false;
                return true;
            }
            if (Matches.InMatch || Matches.Finished != null || Sector != "hub") return false;
            if (action == "queue" && (mode == "tdm" || mode == "dom" || mode == "any" || mode == "solo")
                || action == "practice" && (mode == "tdm" || mode == "dom"))
                Session.Send(new JObject { ["t"] = action, ["mode"] = mode });
            else if (action == "cancel" && Matches.Queued)
                Session.Send(new JObject { ["t"] = "cancel" });
            else if (action == "duelchallenge" && pilot > 0 && !Matches.Queued && Matches.Challenge == null
                && Ships.TryGetValue(pilot, out var target) && target.Id != You && target.Human == true && (target.SnapshotFlags.GetValueOrDefault() & 1) != 0)
                Session.Send(new JObject { ["t"] = action, ["id"] = pilot });
            else if ((action == "duelaccept" && Matches.Challenge?.Incoming == true
                || action == "duelcancel" && Matches.Challenge != null) && !Matches.Queued)
                Session.Send(new JObject { ["t"] = action, ["id"] = Matches.Challenge.Id });
            else return false;
            return true;
        }

        public void Reconnect()
        {
            lastRimLoss = null;
            lossPilotId = null;
            sourceNoticeMatch = false;
            Matches.Reset(Generation);
            InvalidateRemoteMotion();
            Playing = ConfirmedDock = false;
            ClearRimWarning();
            Station.Reset();
            batch.Clear();
            Session.Reconnect();
        }
    }
}
