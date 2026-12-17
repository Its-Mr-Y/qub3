using System;
using System.Collections.Generic;
using System.Linq;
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
        public double? Throttle; // Latest finite row14 engine throttle 0..1; null when missing/malformed.
        // Bound to the exact admitted actor instance/world and its latest spawn lifecycle.
        public int ScopeGeneration, ScopeMid, ScopeSpawn;
        public long ScopeWorldEpoch;
        public JObject Loadout, Mount;
        public int Kills, Assists, Deaths, Captures; // Sector snapshot row 16/17/18/20; tolerant zero.
        public string Npc,
            Livery;
        public string PilotLook = PilotStyle.DefaultLook;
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

    public sealed class LootToast
    {
        public JObject Item;
        public bool IsRelic;
        public string Owner;
        public int LeveledUpTo;
        public double ExpiresAt;
    }

    public sealed class Game
    {
        public readonly Session Session;
        public readonly Predictor Predictor = new Predictor();
        // SOURCE41-OWN-SKILL-CORE-BEGIN
        public sealed class OwnSkillVisualWitness
        {
            public readonly Game Game;
            public readonly World World;
            public readonly RemoteShip Actor;
            public readonly object Owner;
            public readonly int Generation, Mid, Spawn;
            public readonly long Epoch, Order, Revision, Ordinal;
            public readonly V3 Position;
            readonly JObject loadout;
            readonly string shape;
            internal OwnSkillVisualWitness(Game g,RemoteShip own,object owner,V3 position,long ordinal)
            {
                Game=g; World=g.World; Actor=own; Owner=owner; Position=position; Ordinal=ordinal;
                Generation=g.Generation; Mid=g.MatchMid; Epoch=g.WorldEpoch; Spawn=g.Predictor.Spawn;
                Order=own.AdmissionOrder; Revision=g.ownSkillRevision;
                loadout=own.Loadout; shape=loadout?.ToString(Newtonsoft.Json.Formatting.None);
            }
            public bool Current(Game g) => ReferenceEquals(g,Game) && g!=null
                && g.Playing && g.LocalAlive && !g.Fatal && g.Welcomed && g.World!=null && g.World.Ready
                && g.SkillRequestsSupported && g.Session.Connected && g.Generation==g.Session.Generation
                && g.Predictor.State.Skill.Hull==Actor.Hull && (string)Actor.Loadout?["hull"]==Actor.Hull
                && g.Generation==Generation && g.MatchMid==Mid && g.WorldEpoch==Epoch
                && ReferenceEquals(g.World,World) && g.Predictor.Spawn==Spawn
                && g.ownSkillRevision==Revision && g.IsAdmittedOwnActor(Actor)
                && Actor.AdmissionOrder==Order && ReferenceEquals(Actor.Loadout,loadout)
                && shape!=null && shape==Actor.Loadout?.ToString(Newtonsoft.Json.Formatting.None);
            public bool SameScope(OwnSkillVisualWitness other) => other!=null
                && ReferenceEquals(Game,other.Game) && ReferenceEquals(Owner,other.Owner)
                && ReferenceEquals(World,other.World) && ReferenceEquals(Actor,other.Actor)
                && Generation==other.Generation && Mid==other.Mid && Epoch==other.Epoch
                && Spawn==other.Spawn && Order==other.Order && Revision==other.Revision
                && ReferenceEquals(loadout,other.loadout) && shape==other.shape;
        }
        public sealed class OwnSkillActivation
        {
            public readonly OwnSkillVisualWitness Visual;
            public readonly SkillUseFeedback Use;
            public readonly long Ordinal;
            internal OwnSkillActivation(OwnSkillVisualWitness visual,SkillUseFeedback use,long ordinal)
            { Visual=visual; Use=use; Ordinal=ordinal; }
            public bool Current(Game game) => game!=null
                && ReferenceEquals(game.ownSkillPublished,this) && ReferenceEquals(game.ownSkillFrame,Visual)
                && Visual.Current(game) && game.Predictor.Sequence==Use.Sequence;
        }
        // Optimistic successful nonreplay OWN cue only; no ACK/outcome/debit authority.
        public event Action<OwnSkillActivation> OwnSkillActivationFeedback;
        OwnSkillVisualWitness ownSkillFrame;
        OwnSkillActivation ownSkillPublished;
        long ownSkillRevision,ownSkillOrdinal,ownSkillSequence;
        int ownSkillSlots;
        static bool SkillFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v) && Math.Abs(v)<=1e9;
        static bool SkillFinite(V3 p) => SkillFinite(p.X)&&SkillFinite(p.Y)&&SkillFinite(p.Z);
        public OwnSkillVisualWitness CaptureOwnSkillVisual(object owner,V3 position,long ordinal)
        {
            if (owner==null || ordinal<=0 || !SkillFinite(position)
                || !Ships.TryGetValue(You,out var own) || !IsAdmittedOwnActor(own)) return null;
            var witness=new OwnSkillVisualWitness(this,own,owner,position,ordinal);
            return witness.Current(this)?witness:null;
        }
        public void BeginOwnSkillFeedbackFrame(OwnSkillVisualWitness visual)
        { ownSkillFrame=visual!=null && visual.Current(this)?visual:null; }
        public void EndOwnSkillFeedbackFrame() { ownSkillFrame=null; ownSkillPublished=null; }
        void RetireOwnSkillFeedback()
        { ++ownSkillRevision; EndOwnSkillFeedbackFrame(); ownSkillSequence=0; ownSkillSlots=0; }
        void ObserveOwnSkill(SkillUseFeedback use,bool replay)
        {
            var visual=ownSkillFrame;
            if (replay || !Predictor.SkillObservationCurrent(use,replay) || visual==null || !visual.Current(this) || use.Sequence<=0
                || use.Sequence!=Predictor.Sequence || use.Slot<0 || use.Slot>2
                || !SkillPresentation.Catalog.ContainsKey(use.Key??"")
                || !SkillFinite(use.Velocity) || !SkillFinite(use.Radius) || use.Radius<=0 || use.Radius>10000
                || !DeathSpectatorCameraPolicy.Finite(use.Rotation)
                || Math.Abs(use.Rotation.X*use.Rotation.X+use.Rotation.Y*use.Rotation.Y
                    +use.Rotation.Z*use.Rotation.Z+use.Rotation.W*use.Rotation.W-1)>.01
                || use.Sequence<ownSkillSequence) return;
            if (use.Sequence!=ownSkillSequence) { ownSkillSequence=use.Sequence; ownSkillSlots=0; }
            int bit=1<<use.Slot;
            if ((ownSkillSlots&bit)!=0) return;
            ownSkillSlots|=bit; // before optional callbacks, including failure
            var fact=new OwnSkillActivation(visual,use,++ownSkillOrdinal);
            ownSkillPublished=fact;
            try
            {
                var handlers=OwnSkillActivationFeedback;
                if (handlers!=null)
                    foreach (Action<OwnSkillActivation> handler in handlers.GetInvocationList())
                        try { handler(fact); } catch (Exception) { /* feedback never vetoes command/flight */ }
            }
            finally { ownSkillPublished=null; }
        }
        // SOURCE41-OWN-SKILL-CORE-END

        // This is a receive-only CORE command seam; it does not draw, suppress server
        // echoes, authorize combat, or change m.w/WeaponReadout authority.
        public readonly OwnGunVisualState OwnGun = new OwnGunVisualState();
        public sealed class OwnGunCommandVisual
        {
            public readonly int Generation, MatchId, ActorId, Spawn;
            public readonly long WorldEpoch, Sequence, AckAtCommand, Revision;
            public readonly RemoteShip Actor;
            public readonly World World;
            public readonly OwnGunVisualState.Visual Primary, Secondary;
            internal OwnGunCommandVisual(Game g, RemoteShip actor, long sequence, OwnGunVisualState.Result result)
            { Generation=g.Generation; MatchId=g.MatchMid; ActorId=g.You; Spawn=g.Predictor.Spawn;
              WorldEpoch=g.WorldEpoch; Sequence=sequence; AckAtCommand=g.Predictor.LastAck;
              Revision=g.ownGunRevision; Actor=actor; World=g.World;
              Primary=result.Primary; Secondary=result.Secondary; }
            // Consumers MUST check this immediately before drawing (and beam refresh
            // requires an already active, unexpired matching renderer beam).
            public bool Current(Game game) => game != null && game.Playing && game.LocalAlive
                && game.Session.Connected && game.World.Ready && !game.Fatal
                && game.Generation==Generation && game.Session.Generation==Generation
                && game.WorldEpoch==WorldEpoch && game.MatchMid==MatchId
                && game.You==ActorId && game.Predictor.Spawn==Spawn
                && game.Predictor.LastAck==AckAtCommand && game.Predictor.Sequence>=Sequence
                && game.OwnGun.Known && game.ownGunRevision==Revision
                && ReferenceEquals(game.World,World) && game.IsAdmittedOwnActor(Actor);
        }
        // Synchronous, never buffered beyond the current admitted command. Replay
        // never publishes; caller must not cache past a scope/ACK/actor change.
        public event Action<OwnGunCommandVisual> OwnGunCommandAccepted;
        long ownGunRevision;
        RemoteShip ownGunActor;
        string ownGunHull, ownGunPrimary, ownGunSecondary;
        double? ownGunHeatFactor;
        bool ownGunFitVerified;
        void ClearOwnGun(bool facts = true)
        {
            OwnGun.Clear();
            ++ownGunRevision;
            if (!facts) return;
            ownGunActor=null; ownGunHull=ownGunPrimary=ownGunSecondary=null;
            ownGunHeatFactor=null; ownGunFitVerified=false;
        }
        // info.lo is the ship's EFFECTIVE setLoadout/fitLo result (server.info),
        // lo event [2] is the newly effective ship lo; [3] is that ship's up.
        // Station.Profile is never the heat authority (ranked/practice up={}).
        void AcceptOwnGunShip(RemoteShip actor, JToken lo, JToken up)
        {
            ClearOwnGun();
            if (actor==null || !(lo is JObject loadout) || !(up is JObject upgrades)
                || loadout["hull"]?.Type!=JTokenType.String
                || loadout["wep"]?.Type!=JTokenType.String
                || loadout["wep2"]?.Type!=JTokenType.String) return;
            string hull=(string)loadout["hull"], first=(string)loadout["wep"], second=(string)loadout["wep2"];
            if (!OwnGunSourceCatalog.Hulls.ContainsKey(hull)
                || !OwnGunSourceCatalog.Weapons.ContainsKey(first)
                || !OwnGunSourceCatalog.Weapons.ContainsKey(second)) return;
            // cleanUp({}) explicitly gives cool=0; a missing up object is UNKNOWN.
            int cool=0;
            if (upgrades.TryGetValue("cool", out var raw))
            {
                if (raw.Type!=JTokenType.Integer && raw.Type!=JTokenType.Float) return;
                double value;
                try { value=(double)raw; }
                catch (Exception) { return; } // malformed facts never mint a prediction
                if (double.IsNaN(value)||double.IsInfinity(value)) return;
                // Original cleanUp: clamp(Math.floor(+up.cool)||0,0,UP_MAX).
                cool=(int)Math.Max(0,Math.Min(3,Math.Floor(value)));
            }
            ownGunActor=actor; ownGunHull=hull; ownGunPrimary=first; ownGunSecondary=second;
            ownGunHeatFactor=1-.08*cool; ownGunFitVerified=true;
        }
        static OwnGunVisualState.Telemetry GunTelemetry(JToken raw)
        {
            try { return ParseGunTelemetry(raw); }
            catch (Exception) { return null; } // bad optional data cannot retain a prior anchor
        }
        static OwnGunVisualState.Telemetry ParseGunTelemetry(JToken raw)
        {
            if (!(raw is JArray a) || a.Count!=7) return null;
            for(int i=0;i<7;i++) if (a[i]?.Type!=JTokenType.Integer && a[i]?.Type!=JTokenType.Float) return null;
            for(int i=2;i<7;i++) if ((i==2||i==5||i==6) && a[i].Type!=JTokenType.Integer) return null;
            double heat1=(double)a[0], heat2=(double)a[1], fire1=(double)a[3], fire2=(double)a[4];
            if (double.IsNaN(heat1)||double.IsInfinity(heat1)||heat1<0||heat1>1
                || double.IsNaN(heat2)||double.IsInfinity(heat2)||heat2<0||heat2>1
                || double.IsNaN(fire1)||double.IsInfinity(fire1)||Math.Abs(fire1)>1e9
                || double.IsNaN(fire2)||double.IsInfinity(fire2)||Math.Abs(fire2)>1e9) return null;
            long flags=(long)a[2], side1=(long)a[5],side2=(long)a[6];
            if (flags<0||flags>3||Math.Abs(side1)!=1||Math.Abs(side2)!=1) return null;
            return new OwnGunVisualState.Telemetry {HeatPrimary=heat1,HeatSecondary=heat2,
                FirePrimary=fire1,FireSecondary=fire2,OverheatedPrimary=(flags&1)!=0,
                OverheatedSecondary=(flags&2)!=0,SidePrimary=(int)side1,SideSecondary=(int)side2};
        }
        OwnGunVisualState.Scope GunScope() => new OwnGunVisualState.Scope {
            Generation=Generation,WorldEpoch=WorldEpoch,MatchId=MatchMid,Spawn=Predictor.Spawn};
        // Original legacy m/e need not carry a MID. An explicit contradictory MID
        // refuses this sidecar; missing MID inherits only the admitted world/actor.
        bool GunMidCurrent(JObject message)
        {
            if (message["mid"]==null) return true;
            try { return message["mid"].Type==JTokenType.Integer
                && WireInteger(message["mid"])==MatchMid; }
            catch (Exception) { return false; }
        }
        bool GunCurrent() => Welcomed && !Fatal && LocalAlive && World.Ready && Session.Connected
            && Generation==Session.Generation && MatchMid>=0 && ownGunFitVerified
            && ownGunHeatFactor.HasValue && ReferenceEquals(ownGunActor,ownScopeActor)
            && IsAdmittedOwnActor(ownGunActor);
        void GunAcceptedBeforeReplay(JObject message, long ack, bool pending)
        {
            if (!GunCurrent() || !GunMidCurrent(message))
            { ClearOwnGun(false); return; }
            var scope=GunScope();
            if (!OwnGun.BeginScope(scope) || !OwnGun.AcceptTelemetry(scope,
                GunTelemetry(message["w"]),ack,pending)) ClearOwnGun(false);
            else ++ownGunRevision; // each fresh accepted m.w retires older visual witnesses
        }
        void GunAfterCommand(Command command, FlightState state, bool replay)
        {
            if (!GunCurrent() || !OwnGun.Known || (!replay && !Playing)) return;
            var scope=GunScope();
            var result=OwnGun.Advance(new OwnGunVisualState.CommandFacts {
                Scope=scope,Sequence=command.Seq,Replay=replay,Live=LocalAlive,
                FirePermission=CombatFireSupported,FishingTool=command.FishingTool,
                MiningTool=command.MiningTool,FirePrimary=command.FirePrimary,
                FireSecondary=command.FireSecondary,LoadoutVerified=true,
                FitVerified=ownGunFitVerified,PostFlightPoseKnown=true,
                Hull=ownGunHull,WeaponPrimary=ownGunPrimary,WeaponSecondary=ownGunSecondary,
                AcceptedHeatFactor=ownGunHeatFactor,OverchargeAfterSkillTick=state.Skill.Overcharge,
                SiegeAfterSkillTick=state.Skill.Siege,Position=state.Position,Velocity=state.Velocity,
                Rotation=state.Rotation,PrimaryAim=command.FireAimPrimary,
                SecondaryAim=command.FireAimSecondary });
            if (replay || !OwnGun.Known || result.Primary.Result!=OwnGunVisualState.Decision.Fired
                && result.Secondary.Result!=OwnGunVisualState.Decision.Fired
                && result.Primary.Result!=OwnGunVisualState.Decision.BeamHold
                && result.Secondary.Result!=OwnGunVisualState.Decision.BeamHold) return;
            try { OwnGunCommandAccepted?.Invoke(new OwnGunCommandVisual(this,ownGunActor,command.Seq,result)); }
            catch (Exception) { /* optional renderer cannot invalidate a committed command */ }
        }

        // Receive-only; commands and authoritative combat remain server-owned.
        public readonly CombatPresentation Combat = new CombatPresentation();
        public readonly ThreatHud Threat = new ThreatHud(); // lock/missile warnings, own hit marker, pending camera shake
        public readonly DamageNumberPresentation DamageNumbers = new DamageNumberPresentation();
        // Synchronous main-thread receive-only notification, only AFTER visual admission.
        public event Action<JArray> CombatSoundAccepted;
        public event Action<JArray> RemoteEventAccepted; // every admitted 'e' event once the world is ready
        // Engineer turrets outside arenas: browser onTur/turAdd/turRem run in every sector.
        IReadOnlyList<ArenaTurretPresentation.Turret> sectorTurrets;
        long sectorTurretEpoch = -1;
        public IReadOnlyList<ArenaTurretPresentation.Turret> Turrets => CompetitiveMatchState.Arena(Sector)
            ? Matches.Turrets : sectorTurretEpoch == WorldEpoch ? sectorTurrets : null;
        public int TurretViewerTeam => CompetitiveMatchState.Arena(Sector)
            ? Matches.Team : Ships.TryGetValue(You, out var own) ? own.Team : -1;
        // A separate scoped, typed sound fact. Never publish unvalidated raw k/b arrays.
        public readonly CombatImpactSound ImpactSounds = new CombatImpactSound();
        public event Action<CombatImpactSoundEvent> CombatImpactAccepted;
        // Receive-only b point/radius; no hit, actor or invented beam endpoint.
        public readonly struct AcceptedProjectileBlast
        {
            public readonly V3 Point;
            public readonly double Radius;
            public readonly int Generation, Mid;
            public readonly long Epoch;
            public readonly object WorldIdentity;
            internal AcceptedProjectileBlast(V3 point, double radius, int generation,
                long epoch, int mid, object world)
            { Point = point; Radius = radius; Generation = generation; Epoch = epoch;
                Mid = mid; WorldIdentity = world; }
        }
        public event Action<AcceptedProjectileBlast> ProjectileBlastAccepted;
        public readonly SkillPresentation Skills = new SkillPresentation();
        public readonly NativeFishingState Fishing = new NativeFishingState();
        public readonly NativeSalvage Salvage = new NativeSalvage();
        public readonly SourceRace Race = new SourceRace();
        double raceRoundTripMilliseconds;
        public bool RaceSupported { get; private set; }
        public event Action<SourceRace.Message> RaceMessageAccepted;
        // Immutable post-accepted transition, not a center message. In particular
        // an accepted gate has no center message, and an incoming race packet is
        // never proof of success. Optional presentation only; no new authority.
        public sealed class AcceptedRaceCue
        {
            public readonly SourceRace.AcceptedTransition Transition;
            public readonly World World;
            public readonly RemoteShip Actor;
            public readonly int Generation, Mid, Spawn;
            public readonly long Epoch;
            internal AcceptedRaceCue(Game game, RemoteShip actor, World world,
                SourceRace.AcceptedTransition transition)
            { Transition = transition; Actor = actor; World = world;
                Generation = game.Generation; Epoch = game.WorldEpoch;
                Mid = game.MatchMid; Spawn = game.Predictor.Spawn; }
            public bool Current(Game game) => game != null && game.RaceSupported
                && game.Playing && game.Session.Connected && !game.Fatal
                && game.Generation == Generation && game.Session.Generation == Generation
                && game.WorldEpoch == Epoch && game.MatchMid == Mid
                && game.Predictor.Spawn == Spawn && Mid >= 0 && Spawn >= 0
                && ReferenceEquals(game.World, World) && World.Ready && World.StrictSector
                && World.Mid == Mid && Transition.Ordinal > 0
                && ReferenceEquals(game.World.RaceCourse, Transition.Course)
                && ReferenceEquals(game.Race.Track, Transition.Course)
                && Transition.Course != null && game.Sector == Transition.Course.Sector
                && game.Race.AcceptedOrdinal >= Transition.Ordinal
                && game.IsAdmittedOwnActor(Actor);
        }
        public event Action<AcceptedRaceCue> RaceTransitionAccepted;
        public readonly NativeSocial Social = new NativeSocial();
        public readonly CompetitiveMatchState Matches = new CompetitiveMatchState();
        public bool CompetitiveSupported { get; private set; }
        public bool FishingSupported { get; private set; }
        readonly FittedPresentation fitted = new FittedPresentation();
        public IFittedFitView Fitted => fitted;
        public readonly SkillRequestEdges SkillEdges = new SkillRequestEdges();
        public readonly Station Station = new Station();
        // Receive-only source22 presentation state. Never a protocol or gameplay authority.
        public readonly UtilityObjectPresentation UtilityObjects = new UtilityObjectPresentation();
        public readonly SpawnProtectionPresentation SpawnShimmer = new SpawnProtectionPresentation();
        RemoteShip presentationAckActor, ownStatusActor;
        World presentationAckWorld;
        int presentationAckGeneration = -1, presentationAckMid = -1, presentationAckSpawn = -1;
        long presentationAckEpoch = -1, presentationAck = -1, ownStatusAck = -1;
        V3? ownStatusPosition, ownStatusVelocity;
        double presentationSnapshotTimestamp;
        double? statusSiege, statusRepair, statusBulwark;

        public bool WorldPresentationCurrent => Playing && Welcomed && !Fatal && World.Ready
            && Session.Connected && Generation == Session.Generation && MatchMid >= 0
            && IsAdmittedOwnActor(presentationAckActor) && ReferenceEquals(presentationAckWorld, World)
            && presentationAckGeneration == Generation && presentationAckEpoch == WorldEpoch
            && presentationAckMid == MatchMid && presentationAckSpawn == Predictor.Spawn
            && presentationAck >= 0 && Predictor.LastAck >= presentationAck;

        public SpawnProtectionPresentation.Scope ShimmerScope(RemoteShip actor) =>
            new SpawnProtectionPresentation.Scope(actor.Id, actor, actor.ScopeGeneration,
                actor.ScopeMid, actor.ScopeWorldEpoch, actor.ScopeSpawn);

        void ClearWorldPresentation()
        {
            RetireOwnSkillFeedback();
            UtilityObjects.Clear(); SpawnShimmer.Clear();
            presentationAckActor = ownStatusActor = null; presentationAckWorld = null;
            presentationAckGeneration = presentationAckMid = presentationAckSpawn = -1;
            presentationAckEpoch = presentationAck = ownStatusAck = -1;
            ownStatusPosition = ownStatusVelocity = null;
            statusSiege = statusRepair = statusBulwark = null;
            presentationSnapshotTimestamp = 0;
        }
        void ForgetActorPresentation(RemoteShip actor)
        {
            if (actor!=null && actor.Id==You) RetireOwnSkillFeedback();
            if (actor == null) return;
            SpawnShimmer.Remove(actor.Id, actor);
            if (ReferenceEquals(actor, presentationAckActor))
            {
                presentationAckActor = ownStatusActor = null;
                ownStatusPosition = ownStatusVelocity = null;
                statusSiege = statusRepair = statusBulwark = null;
                presentationSnapshotTimestamp = 0;
                UtilityObjects.Clear();
            }
        }
        // An accepted m ACK is a prerequisite lease, NOT an assertion that legacy s carries ACK/sp.
        void AcceptPresentationAck(JObject message)
        {
            if (!Welcomed || Fatal || !Playing || !Session.Connected || !World.Ready
                || Generation != Session.Generation || MatchMid < 0
                || message["ack"]?.Type != JTokenType.Integer || message["sp"]?.Type != JTokenType.Integer
                || (long)message["ack"] != Predictor.LastAck || (int)message["sp"] != Predictor.Spawn
                || !HapticEventScoped(message)
                || !Ships.TryGetValue(You, out var actor) || !IsAdmittedOwnActor(actor)) return;
            presentationAckActor = actor; presentationAckWorld = World;
            presentationAckGeneration = Generation; presentationAckEpoch = WorldEpoch;
            presentationAckMid = MatchMid; presentationAckSpawn = Predictor.Spawn;
            presentationAck = Predictor.LastAck;
            if (message["sk"] is JArray skills)
            {
                // Same source indexes as ReadSelfSkills. Unknown optional fields stay unknown.
                statusRepair = MotionNumber(skills.Count > 4 ? skills[4] : null);
                statusBulwark = MotionNumber(skills.Count > 7 ? skills[7] : null);
                if (skills.Count >= 11) statusSiege = MotionNumber(skills[9]);
            }
        }
        public bool TryOwnStatusPose(out V3 position, out V3 velocity)
        {
            position = velocity = default;
            if (!WorldPresentationCurrent || !LocalAlive || ownStatusAck < 0
                || ownStatusAck > Predictor.LastAck || !ReferenceEquals(ownStatusActor, presentationAckActor)
                || !ownStatusPosition.HasValue || !ownStatusVelocity.HasValue) return false;
            position = ownStatusPosition.Value; velocity = ownStatusVelocity.Value; return true;
        }
        public void AdvanceWorldPresentation(double sourceDt)
        {
            if (!WorldPresentationCurrent || double.IsNaN(sourceDt) || double.IsInfinity(sourceDt)
                || sourceDt < 0 || sourceDt > .05) return;
            SpawnShimmer.Advance(sourceDt);
            // Original RAF decrements admitted local timers; never tick predicted gameplay state.
            if (statusSiege.HasValue) statusSiege = Math.Max(0, statusSiege.Value - sourceDt);
            if (statusRepair.HasValue) statusRepair = Math.Max(0, statusRepair.Value - sourceDt);
            if (statusBulwark.HasValue) statusBulwark = Math.Max(0, statusBulwark.Value - sourceDt);
        }
        public void OwnStatusTimers(out double? siege, out double? repair, out double? bulwark)
        {
            bool current = WorldPresentationCurrent && LocalAlive;
            siege = current ? statusSiege : null; repair = current ? statusRepair : null;
            bulwark = current ? statusBulwark : null;
        }
        void AcceptPresentationSnapshot(JObject message)
        {
            if (!WorldPresentationCurrent || !HapticEventScoped(message)
                || !(message["s"] is JArray rows) || !Ships.TryGetValue(You, out var own)) return;
            ownStatusPosition = ownStatusVelocity = null;
            ownStatusActor = null; ownStatusAck = -1;
            double? timestamp = MotionNumber(message["ts"]);
            if (!timestamp.HasValue || timestamp <= 0 || timestamp < presentationSnapshotTimestamp) return;
            // These are legacy current actor/world snapshot facts. No in-row spawn or ACK exists.
            JArray ownRow = null;
            var seen = new HashSet<int>();
            foreach (var token in rows)
            {
                if (!(token is JArray row) || row.Count < 16 || row[0]?.Type != JTokenType.Integer
                    || row[13]?.Type != JTokenType.Integer) return;
                long id = (long)row[0], flags = (long)row[13];
                if (id < 0 || id > int.MaxValue || flags < 0 || flags > int.MaxValue || !seen.Add((int)id)) return;
                if (id == You) ownRow = row;
            }
            if (ownRow == null) return; // a complete own row, never a partial inferred viewer/team
            V3? p = MotionVector(ownRow, 1), v = MotionVector(ownRow, 8);
            if (!p.HasValue || !v.HasValue || !PresentationPoint(p.Value) || !PresentationPoint(v.Value)) return;
            presentationSnapshotTimestamp = timestamp.Value;
            ownStatusActor = own; ownStatusAck = presentationAck;
            ownStatusPosition = LocalAlive ? p : null; ownStatusVelocity = LocalAlive ? v : null;
            var scope = new UtilityObjectPresentation.Scope(Generation, WorldEpoch, MatchMid);
            UtilityObjects.Bind(scope);
            if (!UtilityObjects.Replace(message, scope, true, own.Team)) UtilityObjects.Clear();
            foreach (JArray row in rows)
                if (Ships.TryGetValue((int)row[0], out var actor)
                    && actor.ScopeGeneration == Generation && actor.ScopeWorldEpoch == WorldEpoch
                    && actor.ScopeMid == MatchMid && actor.ScopeSpawn >= 0)
                    SpawnShimmer.CaptureSnapshot(ShimmerScope(actor), row[13], actor.Hidden);
            if (!LocalAlive) statusSiege = statusRepair = statusBulwark = null;
        }
        static bool PresentationPoint(V3 p) =>
            !double.IsNaN(p.X) && !double.IsInfinity(p.X) && Math.Abs(p.X) <= 1e12
            && !double.IsNaN(p.Y) && !double.IsInfinity(p.Y) && Math.Abs(p.Y) <= 1e12
            && !double.IsNaN(p.Z) && !double.IsInfinity(p.Z) && Math.Abs(p.Z) <= 1e12;
        // Account livery notices are receive-only current-generation facts. Keep these away from
        // Station request/pending/cargo policy; a grant changes presentation only after acceptance.
        JArray acceptedTesterLiveries;
        string acceptedAccountEquippedLivery;
        public JArray AcceptedTesterLiveries => Welcomed && Station.Supported && Session.Connected
            && Generation == Session.Generation && acceptedTesterLiveries != null
                ? (JArray)acceptedTesterLiveries.DeepClone() : null;
        public string AcceptedAccountEquippedLivery => Welcomed && Station.Supported && Session.Connected
            && Generation == Session.Generation ? acceptedAccountEquippedLivery : null;

        JArray ValidateAccountLiveries(JToken value)
        {
            if (!(value is JArray owned) || Station.Liveries == null)
                return null; // Missing facts cannot supply an invented entitlement.
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var token in owned)
            {
                if (!(token is JObject entry) || entry["id"]?.Type != JTokenType.String)
                    throw new FormatException("Invalid accepted account livery");
                string id = (string)entry["id"];
                bool tester = false;
                foreach (var catalogEntry in Station.Liveries)
                    if ((string)catalogEntry["id"] == id && catalogEntry["skill"] == null)
                        tester = true;
                if (!tester || !seen.Add(id))
                    throw new FormatException("Unknown or duplicate accepted account livery");
            }
            return (JArray)owned.DeepClone();
        }
        public readonly NativeTutorialLesson Tutorial = new NativeTutorialLesson();
        // MMO Systems: Guilds, Daily/Weekly Quests + Nova Shop/Boons, Dynamic Sector World Events.
        public readonly NativeGuildState Guild = new NativeGuildState();
        public NativeQuestState Quests { get; private set; }
        public JObject ActiveWorldEvent { get; private set; }
        public JObject ContractsBoard { get; private set; }
        public JObject StarMapData { get; private set; }
        public JObject RolesCatalog { get; private set; }
        public JObject DirectTradeState { get; private set; }
        public JObject InspectedPilot { get; private set; }
        public readonly List<JObject> MmoChatLog = new List<JObject>();
        // MMO Phase 1: Pilot Level 1-60 Progression, Tiered/God-Roll Gear & Loot Toasts.
        public JObject PilotProgression { get; private set; }
        public JObject GearState { get; private set; }
        public JObject HealingState { get; private set; }
        public JObject BioState { get; private set; }
        public string BioNotice { get; private set; }
        public double BioNoticeUntil { get; private set; }
        public double LastSkimmedAt { get; private set; }
        public string LastSkimmedText { get; private set; }
        public string LastSkimmedGas { get; private set; }
        public string LastSkimmedSeed { get; private set; }
        public string ScoopHoldText { get; private set; }
        public bool ScoopHoldFull { get; private set; }
        public double BioStateReceivedAt { get; private set; }
        public string GearNotice { get; private set; }
        public double GearNoticeUntil { get; private set; }
        public readonly List<LootToast> RecentLootToasts = new List<LootToast>();
        // MMO Phases 2–5: Meta-Events, WvW Warfront (The Crucible), Strikes/Raid Instances,
        // Rolled Gear Exchange, Guild Hall Upgrades & Seasonal Leaderboards.
        public JObject MetaEventState { get; private set; }
        public JObject GlobalMetaEvents { get; private set; }
        public JObject WvwState { get; private set; }
        public JObject InstancesState { get; private set; }
        public JArray GearExchangeListings { get; private set; }
        public JObject GuildHallState { get; private set; }
        public JObject MmoLeaderboardState { get; private set; }
        public bool TutorialSupported { get; private set; }
        // 1.13 ship-trial admitted for this session (false on a 1.12 server).
        public bool TrialSupported { get; private set; }
        public static bool TrialHull(string hull) =>
            hull == "fighter" || hull == "interceptor" || hull == "frigate";
        // Sends only the original verb; the server alone admits, refuses and scores the match.
        public bool StartShipTrial(string hull)
        {
            if (!TrialSupported || !TrialHull(hull) || !CompetitiveSupported || !Welcomed || Fatal
                || !Session.Connected || !Playing || Sector != "hub" || Matches.InMatch
                || Matches.Finished != null || Matches.Queued || Matches.PendingAction != null
                || Generation != Session.Generation) return false;
            Session.Send(new JObject { ["t"] = "trial", ["hull"] = hull });
            return true;
        }
        bool tutorialReturnHub;
        bool tutorialCountdownOver;
        public bool StartTutorial()
        {
            var guide = Station.GuideProfile;
            if (!TutorialSupported || !Welcomed || Fatal || !Session.Connected || !Playing
                || guide?["picked"]?.Type != JTokenType.Boolean || (bool)guide["picked"] != true
                || guide["named"]?.Type != JTokenType.Boolean || (bool)guide["named"] != true
                || Sector == "tut" || Generation != Session.Generation) return false;
            if (guide["tutOffer"]?.Type == JTokenType.Boolean && (bool)guide["tutOffer"])
                Session.Send(new JObject { ["t"] = "tutoffer" });
            Session.Send(new JObject { ["t"] = "tutorial" });
            return true;
        }
        public bool SkipTutorial()
        {
            if (!TutorialSupported || Sector != "tut" || !Tutorial.Active || !Session.Connected
                || Generation != Session.Generation) return false;
            Tutorial.Reset();
            tutorialReturnHub = true;
            Session.Send(new JObject { ["t"] = "leave", ["mid"] = MatchMid });
            return true;
        }
        public bool FinishTutorial()
        {
            if (!TutorialSupported || Sector != "tut" || !Playing || !World.Ready || !LocalAlive
                || !Session.Connected || Generation != Session.Generation || !Tutorial.RequestFinish()) return false;
            Session.Send(new JObject { ["t"] = "tutdone", ["mid"] = MatchMid, ["sp"] = Predictor.Spawn });
            return true;
        }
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
        static readonly string[] RequiredRawCargoKeys = {
            "ferrite", "lumen", "pyrene", "qubite", "aetherium", "solarium", "voidstone", "scrap", "circuitry", "core", "fluxCore", "plasmaCell", "voidHeart", "prism", "hcore"
        };

        // Exact S.VAULT_KEYS order and display names (shared.js NAMES2 / CRAFT).
        static readonly (string Key, string Name)[] CargoCatalog = {
            ("ferrite", "Ferrite"), ("lumen", "Lumen"), ("pyrene", "Pyrene"), ("qubite", "Qubite"),
            ("aetherium", "Aetherium"), ("solarium", "Solarium"), ("voidstone", "Voidstone"),
            ("scrap", "Scrap"), ("circuitry", "Circuitry"), ("core", "Pirate core"),
            ("fluxCore", "Flux Coil"), ("plasmaCell", "Solar Capacitor"), ("voidHeart", "Void Singularity Core"),
            ("prism", "Prismatic Qubite"), ("hcore", "Hunter command core"),
            ("plate", "Ferrite plate"), ("lens", "Focusing lens"), ("charge", "Shaped charge"),
            ("aetherIngot", "Aetherium Alloy"), ("solarBar", "Solarium Matrix"), ("voidPrism", "Voidstone Core"),
            ("liquidNitrogen", "Liquid Nitrogen"),
            ("mlaser2", "Mining Laser Mk II"), ("cargo1", "Cargo Pod I"),
            ("armor1", "Armor Plating I"), ("wtune1", "Weapon Tuning Kit I"),
            ("sboost1", "Shield Booster I"), ("mlaser3", "Mining Laser Mk III"),
            ("mlaser4", "Mining Laser Mk IV"), ("mlaser5", "Mining Laser Mk V"),
            ("mlaser6", "Mining Laser Mk VI"), ("cargo2", "Cargo Pod II"),
            ("cargo3", "Cargo Pod III"), ("cargo4", "Cargo Pod IV"), ("cargo5", "Cargo Pod V"),
            ("armor2", "Armor Plating II"), ("armor3", "Armor Plating III"),
            ("armor4", "Armor Plating IV"), ("armor5", "Armor Plating V"),
            ("wtune2", "Weapon Tuning Kit II"), ("wtune3", "Weapon Tuning Kit III"),
            ("wtune4", "Weapon Tuning Kit IV"), ("wtune5", "Weapon Tuning Kit V"),
            ("sboost2", "Shield Booster II"), ("sboost3", "Shield Booster III"),
            ("sboost4", "Shield Booster IV"), ("sboost5", "Shield Booster V"),
            ("plaser1", "Pulse Laser Mk I"), ("plaser2", "Pulse Laser Mk II"),
            ("plaser3", "Pulse Laser Mk III"), ("plaser4", "Pulse Laser Mk IV"),
            ("plaser5", "Pulse Laser Mk V"), ("acan1", "Autocannon Mk I"),
            ("acan2", "Autocannon Mk II"), ("acan3", "Autocannon Mk III"),
            ("acan4", "Autocannon Mk IV"), ("acan5", "Autocannon Mk V"),
            ("rpod1", "Rocket Pods Mk I"), ("rpod2", "Rocket Pods Mk II"),
            ("rpod3", "Rocket Pods Mk III"), ("rpod4", "Rocket Pods Mk IV"),
            ("rpod5", "Rocket Pods Mk V"), ("mdrv1", "Mag Driver Mk I"),
            ("mdrv2", "Mag Driver Mk II"), ("mdrv3", "Mag Driver Mk III"),
            ("mdrv4", "Mag Driver Mk IV"), ("mdrv5", "Mag Driver Mk V"),
            ("rig1", "Fishing Rig Mk I"), ("rig2", "Fishing Rig Mk II"),
            ("rig3", "Fishing Rig Mk III"), ("rig4", "Fishing Rig Mk IV"),
            ("rig5", "Fishing Rig Mk V"),
            ("scoop1", "Fuel Scoop Mk I"), ("scoop2", "Fuel Scoop Mk II"),
            ("scoop3", "Fuel Scoop Mk III"), ("scoop4", "Fuel Scoop Mk IV"),
            ("scoop5", "Fuel Scoop Mk V"), ("lattice", "Qubite lattice"),
            ("prismBait", "Prism lure"), ("softBait", "Soft-grip bait"),
            ("peachBait", "Peachskip lure"), ("flashBait", "Flash bait"),
            ("pearlCase3", "Haven Pearl"),
            ("haven_crumbpod", "Crumbpod"), ("haven_pillowfin", "Pillowfin"),
            ("haven_buttonwhorl", "Buttonwhorl"), ("haven_peachskip", "Peachskip"),
            ("haven_lintbell", "Lintbell"), ("haven_teacrest", "Teacrest"),
            ("haven_mittenray", "Mittenray"), ("haven_nubbock", "Nubbock"),
            ("haven_lanternloaf", "Lanternloaf"), ("haven_apronwing", "Apronwing"),
            ("haven_velvetknuckle", "Velvetknuckle"), ("haven_porchback", "Porchback"),
            ("drift_rivetgill", "Rivetgill"), ("drift_crookmantle", "Crookmantle"),
            ("drift_sootspindle", "Sootspindle"), ("drift_latchling", "Latchling"),
            ("drift_tarnishsail", "Tarnishsail"), ("drift_shimgrazer", "Shimgrazer"),
            ("drift_gasketcoil", "Gasketcoil"), ("drift_offsetdrum", "Offsetdrum"),
            ("drift_chimneyfrond", "Chimneyfrond"), ("drift_mottlefork", "Mottlefork"),
            ("drift_pleatstalker", "Pleatstalker"), ("drift_keelwander", "Keelwander"),
            ("rim_hushkite", "Hushkite"), ("rim_rednotch", "Rednotch"),
            ("rim_veilcomb", "Veilcomb"), ("rim_siltprism", "Siltprism"),
            ("rim_palesocket", "Palesocket"), ("rim_foldmorrow", "Foldmorrow"),
            ("rim_needlechoir", "Needlechoir"), ("rim_umberscreen", "Umberscreen"),
            ("rim_hollowbead", "Hollowbead"), ("rim_stillcairn", "Stillcairn"),
            ("rim_vesperglass", "Vesperglass"), ("rim_farwake", "Farwake"),
            ("mineralCase", "Unidentified paint · Mineral"),
            ("pearlCase", "Unidentified paint · Pearl"),
            ("salvageCase", "Unidentified paint · Salvage"),
            ("mineralCase1", "Dock Primer"), ("mineralCase2", "Copper Oxide"),
            ("mineralCase3", "Pyrene Glass"), ("mineralCase4", "Black Rim Opal"),
            ("mineralCase5", "Solar Flare"), ("pearlCase1", "Shell Chalk"),
            ("pearlCase2", "Reed Enamel"), ("pearlCase4", "Moon Abalone"),
            ("pearlCase5", "Leviathan Pearl"), ("salvageCase1", "Hull Undercoat"),
            ("salvageCase2", "Salvager Olive"), ("salvageCase3", "Cobalt Squadron"),
            ("salvageCase4", "Hunter Dazzle"), ("salvageCase5", "Crownfire"),
            ("squadStencil", "Hunter chevron stencil"), ("saltFog", "Salt Fog"),
            ("claySlip", "Clay Slip"), ("spruceDust", "Spruce Dust"), ("fadedIris", "Faded Iris"),
            ("tinBlue", "Tin Blue"), ("pennyRed", "Penny Red"), ("brassShaving", "Brass Shaving"),
            ("seaGlass", "Sea Glass"), ("saffronDust", "Saffron Dust"),
            ("orchardPlum", "Orchard Plum"), ("dryLichen", "Dry Lichen"),
            ("stormSlate", "Storm Slate"), ("riverNickel", "River Nickel"),
            ("malachiteWire", "Malachite Wire"), ("roseCopper", "Rose Copper"),
            ("weldBlue", "Weld Blue"), ("kilnVermilion", "Kiln Vermilion"),
            ("tidalInk", "Tidal Ink"), ("violetAsh", "Violet Ash"),
            ("celadonShell", "Celadon Shell"), ("blueTitanium", "Blue Titanium"),
            ("sulfurGold", "Sulfur Gold"), ("abaloneRose", "Abalone Rose"),
            ("oxidizedTurquoise", "Oxidized Turquoise"), ("basaltNight", "Basalt Night"),
            ("anemonePink", "Anemone Pink"), ("signalOchre", "Signal Ochre"),
            ("glacierMilk", "Glacier Milk"), ("amethystFoil", "Amethyst Foil"),
            ("petrolSteel", "Petrol Steel"), ("coralSilver", "Coral Silver"),
            ("moltenTopaz", "Molten Topaz"), ("eclipseCarbon", "Eclipse Carbon"),
            ("ultramarinePorcelain", "Ultramarine Porcelain"), ("redTide", "Red Tide"),
            ("lunarKaolin", "Lunar Kaolin"), ("coronaGold", "Corona Gold"),
            ("deepwaterChrome", "Deepwater Chrome"), ("heliotropeChrome", "Heliotrope Chrome"),
            ("palladiumIce", "Palladium Ice"), ("mineralPigment", "Mineral pigment"),
            ("pearlPigment", "Pearl concentrate"), ("hunterGlow", "Hunter Amber engine kit"),
            ("wreckLead", "Drift wreck coordinates"),
            ("gas_h2o", "H2O"), ("gas_nitrogen", "Nitrogen"), ("gas_ion", "Ion Vapor"),
            ("gas_velvet", "Velvet Mist"), ("gas_amber", "Amber Plasma"), ("gas_slag", "Solar Gas"),
            ("gas_aether", "Aether Fume"), ("gas_void", "Void Condensate"), ("bio_compost", "Bio-Compost"),
        };
        static readonly Dictionary<string, string> CargoCatalogNames = BuildCargoCatalogNames();
        static Dictionary<string, string> BuildCargoCatalogNames()
        {
            var map = new Dictionary<string, string>(CargoCatalog.Length, StringComparer.Ordinal);
            foreach (var entry in CargoCatalog) map[entry.Key] = entry.Name;
            return map;
        }

        // Purely server-authored inventory feedback. The original Node snapshot always
        // normalizes the core material keys; any missing/invalid value is unknown.
        public bool TryMiningCargoText(out string text)
        {
            text = null;
            if (!MiningSupported || !Station.Supported || !(Station.Profile?["cargo"] is JObject cargo))
                return false;
            foreach (string key in RequiredRawCargoKeys)
            {
                if (cargo[key]?.Type != JTokenType.Integer) return false;
                long amount = (long)cargo[key];
                if (amount < 0 || amount > 9007199254740991L) return false;
            }
            var contents = new List<string>();
            foreach (var entry in CargoCatalog)
            {
                JToken token = cargo[entry.Key];
                if (token == null || token.Type == JTokenType.Null) continue;
                if (token.Type != JTokenType.Integer) return false;
                long amount = (long)token;
                if (amount < 0 || amount > 9007199254740991L) return false;
                if (amount > 0) contents.Add(entry.Name + " " + amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            foreach (var prop in cargo.Properties())
            {
                if (CargoCatalogNames.ContainsKey(prop.Name)) continue;
                if (prop.Value == null || prop.Value.Type == JTokenType.Null) continue;
                if (prop.Value.Type != JTokenType.Integer) return false;
                long amount = (long)prop.Value;
                if (amount < 0 || amount > 9007199254740991L) return false;
                if (amount > 0) contents.Add(CargoItemName(prop.Name) + " " + amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            if (contents.Count == 0) return true; // Known empty: keep the original cargo state.
            // Browser cargoore line: every held item with its display name (shared.js NAMES2 / CRAFT).
            text = string.Join(" · ", contents);
            return true;
        }
        string CargoItemName(string key)
        {
            if (CargoCatalogNames.TryGetValue(key, out string name)) return name;
            if (BioState?["species"] is JArray entries)
                foreach (JObject plant in entries)
                {
                    if ((string)plant["id"] == key) return (string)plant["name"] ?? key;
                    if ((string)plant["crop"] == key) return (string)plant["cropName"] ?? key;
                }
            return key;
        }
        static double WinchArmOf(JObject mount)
        {
            string winch = mount?["winch"]?.Type == JTokenType.String ? (string)mount["winch"] : null;
            return winch == "port" ? -.58 : winch == "starboard" ? .58 : 0;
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
        bool gardenAdmitted, gateOrbitAdmitted;
        public bool GardenDocked => Playing && Sector == "greenhouse" && (bool?)BioState?["greenhouseDocked"] == true;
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
        bool resultActionSent;
        bool outsideSoloQueueActive;
        bool sourceNoticeMatch;
        long worldEpoch;
        double hackRequestedAt = double.NegativeInfinity;
        static bool IsFreeFlightSector(string sector) =>
            sector == "hub" || sector == "quarry" || sector == "haven" || sector == "abyss" || sector == "drift" || sector == "foundry" || sector == "reach" || sector == "rim" || sector == "crucible" || sector == "strike" || sector == "gravlab";
        public int MatchMid => matchMid;
        public long WorldEpoch => worldEpoch;
        // _client.js G.ghIds: ids the server revealed as Mirage decoys ('dc') in this world, any mode.
        // Presentation only; the arena scoreboard keeps its own stricter set.
        readonly HashSet<int> revealedDecoys = new HashSet<int>();
        long decoyEpoch;
        int decoyMid;
        public bool RevealedDecoy(int id) =>
            decoyEpoch == WorldEpoch && decoyMid == MatchMid && revealedDecoys.Contains(id);
        void NoteRevealedDecoys(JArray e)
        {
            if (e.Count != 2 || !(e[1] is JArray ids)) return;
            if (decoyEpoch != WorldEpoch || decoyMid != MatchMid) revealedDecoys.Clear();
            decoyEpoch = WorldEpoch; decoyMid = MatchMid;
            foreach (var id in ids)
                if (id.Type == JTokenType.Integer && WireInteger(id) != You) revealedDecoys.Add(WireInteger(id));
        }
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
        string unstuckFeedback;
        long unstuckFeedbackUntil;
        public string UnstuckFeedback => Clock.Milliseconds <= unstuckFeedbackUntil ? unstuckFeedback : null;
        void SetUnstuckFeedback(string message)
        {
            unstuckFeedback = message;
            unstuckFeedbackUntil = message == null ? 0 : Clock.Milliseconds + 10000;
        }
        public int You,
            Generation = -1;
        public int Hp,
            Shield;

        // Authoritative presentation signal only; not the browser's speculative kill animation.
        bool localAlive;
        public bool LocalAlive
        {
            get => localAlive;
            private set
            {
                if (localAlive && !value && ConfirmedDock) Station.LeaveDock();
                localAlive = value;
            }
        }
        public readonly DeathPresentation Death = new DeathPresentation();
        // Optional typed presentation fact from an accepted own death, never a command.
        public event Action<SpectatorDeathFact> OwnDeathSpectatorAccepted;
        public readonly SourceHaptics Haptics = new SourceHaptics();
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

        // Fired once for each accepted server note, even when the text repeats.
        // Not a replacement for diagnostic Note or an inventory/loss receipt.
        public event Action<string, bool, bool, double> NoticeAccepted;
        public event Action LeftAccepted; // Existing server leave: native menu only, no respawn authority.
        // Named only by a matching, accepted account+pilot receipt for this generation.
        public event Action<AccountNameOutcome> PilotNameAccepted;
        public event Action<string> PilotRenameRefused;
        public event Action<bool> MatchResultActionAccepted;
        public event Action<AccountServerProblem> AccountRefusalAccepted;
        readonly string expectedAccountUser;
        string pendingPilotName;
        bool initialSectorDeferred, pilotSetup, reclaimLiveShip;
        // Only the interactive host owns the pre-flight creator. Non-UI clients
        // (and clients on an older server) must keep the original automatic join.
        public bool OfferPilotSetup { get; set; }
        public bool PilotSetupRequired => pilotSetup && Welcomed && NameConfirmed && !Fatal && !Playing
            && Session.Connected && Generation == Session.Generation && Station.PilotSupported;

        public bool ContinueAfterPilotSetup()
        {
            // Both an explicit Later and a confirmed save take this path. Never
            // synthesize a profile change or replay a write on reconnection.
            if (!PilotSetupRequired) return false;
            pilotSetup = false;
            RequestInitialSector();
            return true;
        }

        public AccountServerProblem RefusalProblem { get; private set; }
        public bool NameSupported { get; private set; }
        public bool NameRequired { get; private set; }
        public bool NameConfirmed { get; private set; }
        public bool NamePending => pendingPilotName != null;

        public bool TryNamePilot(string raw)
        {
            if (!NameSupported || !NameRequired || !Welcomed || Fatal || !Session.Connected
                || Generation != Session.Generation || PilotId == null || pendingPilotName != null
                || string.IsNullOrEmpty(raw)) return false;
            Session.Send(new JObject { ["t"] = "pname", ["callsign"] = raw });
            pendingPilotName = raw; // No local name/authority change until pname + acct + prof.
            return true;
        }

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
        public event Action<MiningHarvestCut> MiningHarvestAccepted;
        // A typed, current event k and previously alive scoped actor only; renderer may
        // refuse missing exact pose/voxel source. Does not add a death or combat command.
        public event Action<RemoteShip, RemoteSample> DeathBurstAccepted;
        void PublishOwnDeath(SpectatorDeathFact fact)
        {
            try { OwnDeathSpectatorAccepted?.Invoke(fact); }
            catch (Exception) { /* An optional camera cannot reject accepted gameplay. */ }
        }

        bool OwnDeathScope(JObject frame, out RemoteShip actor)
        {
            actor = null;
            // Unlike the older haptic envelope, a spectator death requires an ACTUAL MID.
            // Legacy unMID s/e may still affect gameplay, but cannot establish a death pose.
            return TypedHudHealth(frame["mid"]) == MatchMid
                && Playing && World.Ready && Session.Connected && !Fatal
                && Generation == Session.Generation && Death.HasShip && Death.Alive
                && Death.Generation == Generation && Death.Epoch == WorldEpoch
                && Death.Ship == You && Death.Spawn == Predictor.Spawn
                && Ships.TryGetValue(You, out actor) && IsAdmittedOwnActor(actor)
                && actor.Team >= 0 && LocalAlive;
        }

        SpectatorScope DeathScope(RemoteShip actor) =>
            new SpectatorScope(Generation, WorldEpoch, MatchMid, You, Predictor.Spawn, actor.Team);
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


        public Game(Session session, string expectedCatalogHash = null, string accountUser = null)
        {
            Session = session;
            serviceCatalogHash = expectedCatalogHash;
            expectedAccountUser = accountUser;
            // Browser nameSpan: x.team === G.myTeam ? ALLYC : ENEMYC, resolved when the line is added.
            Death.AllyOf = id => Ships.TryGetValue(id, out var named) && Ships.TryGetValue(You, out var self)
                ? named.Team == self.Team : (bool?)null;
            Predictor.TetherOwnerPose = TetherOwnerPose;
            Predictor.AcceptedBeforeReplay = GunAcceptedBeforeReplay;
            Predictor.AfterCommandTick = GunAfterCommand;
            Predictor.SkillSucceeded = ObserveOwnSkill;
            Fishing.PhaseAccepted += f => { if (f.After == Qub3.Native.FishingPolicy.FishingPhase.Bite && f.Before != Qub3.Native.FishingPolicy.FishingPhase.Bite) Threat.RequestShake(ThreatHud.FishingBiteShake); };
        }

        // Presentation admission only; does not reject or reinterpret an authoritative frame.
        bool HapticEventScoped(JObject frame) =>
            !Fatal && World.Ready && Generation == Session.Generation && MatchMid >= 0
            && (frame["mid"] == null || (frame["mid"].Type == JTokenType.Integer
                && (long)frame["mid"] == MatchMid));

        // Server connection count from welcome and lobby frames (menu status line only).
        public int? OnlinePilots { get; private set; }
        // Account bound to this sign-in; the welcome is rejected unless it matches.
        public string SignedInUser => expectedAccountUser;
        void AcceptOnlineCount(JToken count)
        {
            // Browser: a lobby frame without a positive count keeps the previous one.
            if (count?.Type == JTokenType.Integer && (long)count > 0 && (long)count <= int.MaxValue)
                OnlinePilots = (int)count;
        }

        void ResetConnection(int generation)
        {
            OnlinePilots = null;
            ClearWorldPresentation();
            ClearOwnGun();
            Death.Reset();
            Haptics.Clear();
            Weapons.Reset();
            Combat.Clear(); Threat.Reset();
            DamageNumbers.Clear();
            revealedDecoys.Clear();
            decoyEpoch = 0;
            decoyMid = 0;
            Predictor.WinchLoad = null;
            Predictor.WinchArm = 0;
            ImpactSounds.Clear();
            Skills.Reset(null, false);
            fitted.Reset();
            SkillEdges.Clear();
            Fishing.Reset();
            Tutorial.Reset();
            TutorialSupported = tutorialReturnHub = tutorialCountdownOver = false;
            TrialSupported = false;
            Salvage.Reset();
            hackRequestedAt = double.NegativeInfinity;
            SalvageSupported = false;
            Race.Begin(null);
            raceRoundTripMilliseconds = 0;
            RaceSupported = false;
            Social.Reset();
            Guild.Clear();
            Quests = null;
            ActiveWorldEvent = null;
            ContractsBoard = null;
            StarMapData = null;
            RolesCatalog = null;
            DirectTradeState = null;
            InspectedPilot = null;
            MmoChatLog.Clear();
            PilotProgression = null;
            GearState = null;
            HealingState = null;
            BioState = null;
            BioNotice = LastSkimmedText = LastSkimmedGas = LastSkimmedSeed = ScoopHoldText = null;
            BioNoticeUntil = BioStateReceivedAt = LastSkimmedAt = 0;
            ScoopHoldFull = false;
            GearNotice = null;
            GearNoticeUntil = 0;
            RecentLootToasts.Clear();
            MetaEventState = null;
            GlobalMetaEvents = null;
            WvwState = null;
            InstancesState = null;
            GearExchangeListings = null;
            GuildHallState = null;
            MmoLeaderboardState = null;
            FishingSupported = false;
            CompetitiveSupported = false;
            Matches.Reset(generation);
            resultActionSent = false;
            SetUnstuckFeedback(null);
            outsideSoloQueueActive = false;
            combatClock.Reset();
            Generation = generation;
            NameSupported = NameRequired = NameConfirmed = false;
            RefusalProblem = AccountServerProblem.None;
            pendingPilotName = null;
            initialSectorDeferred = pilotSetup = reclaimLiveShip = false;
            LocalAlive = false;
            Playing =
                Welcomed =
                ConfirmedDock =
                DockingSupported =
                ServerParked =
                ServerGearDown =
                    false;
            Station.Reset();
            acceptedTesterLiveries = null;
            acceptedAccountEquippedLivery = null;
            lastRimLoss = null;
            lossPilotId = null;
            SectorTravelSupported = gardenAdmitted = gateOrbitAdmitted = false;
            BioState = null;
            BioNotice = null;
            BioNoticeUntil = BioStateReceivedAt = 0;
            CombatFireSupported = false;
            SkillRequestsSupported = false;
            MiningSupported = false;
            TutorialSupported = false;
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
                    // Browser ws.onclose: a drop mid-match counts as a loss.
                    bool droppedInMatch = Matches.InMatch, droppedInPractice = Matches.Practice == true || Matches.Trial != null;
                    ResetConnection(Session.Generation);
                    if (droppedInMatch)
                    {
                        Note = droppedInPractice ? "Connection to the server dropped." : "Connection to the server dropped, so that match counts as a loss.";
                        try { NoticeAccepted?.Invoke(Note, false, true, now); } catch (Exception) { }
                    }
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
                    bool wasHubPlaying = Playing && Welcomed && !Fatal && Session.Connected
                        && Generation == Session.Generation && Sector == "hub"
                        && World.Ready && matchMid >= 0;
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
                    Note = "Malformed native protocol message (" + ProtocolFault + ")";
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

        // Original event batches omit MID. A present contradictory or malformed
        // MID cannot progress tutorial readouts; it does not alter combat events.
        static bool TutorialEventMid(JToken value, int current)
        {
            if (value == null) return true;
            if (!(value is JValue j) || j.Type != JTokenType.Integer) return false;
            return j.Value is long l && l == current || j.Value is int i && i == current;
        }

        void BeginInitialSector()
        {
            pilotSetup = OfferPilotSetup && NameConfirmed && !reclaimLiveShip
                && Station.PilotSupported && !Station.PilotConfirmed;
            if (!pilotSetup) RequestInitialSector();
        }

        void RequestInitialSector()
        {
            Session.Send(SectorTravelSupported
                ? new JObject { ["t"] = "sector" }
                : new JObject { ["t"] = "sector", ["s"] = "hub" });

        }

        public void Accept(JObject m, double now)
        {
            if (Fatal) return;
            string messageType = (string)m["t"];
            if (messageType == "bio_state" && !AdmitBioSnapshot(m, now)) return;
            switch (messageType)
            {
                case "refused":
                    // Only an accepted current-generation envelope can identify sign-out
                    // or pilot ban. Raw server text may contain the private ban reason.
                    var accountRefusal = Generation == Session.Generation && Session.Connected
                        ? AccountServerRefusal.FromAcceptedFrame(m) : AccountServerProblem.None;
                    ResetConnection(Generation);
                    RefusalProblem = accountRefusal;
                    Fatal = true;
                    Note = accountRefusal == AccountServerProblem.PilotBanned
                        ? "This pilot is banned. Contact the server administrator for details."
                        : accountRefusal == AccountServerProblem.SignInRequired
                            ? "The server ended this sign-in. Sign in again to continue."
                            : "The server refused this connection.";
                    if (accountRefusal != AccountServerProblem.None)
                        AccountRefusalAccepted?.Invoke(accountRefusal);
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
                        || (int)p["minor"] > 13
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
                    gardenAdmitted = (bool?)m["gardenAdmitted"] == true;
                    gateOrbitAdmitted = gardenAdmitted && (bool?)m["gateOrbitAdmitted"] == true;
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
                            : Session.RequestedMinor == 9 ? Session.CompetitiveWelcome(m) : Session.RequestedMinor == 12 ? Session.TutorialWelcome(m) : Session.SalvageWelcome(m))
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
                            : Session.RequestedMinor == 9 ? Session.CompetitiveWelcome(m) : Session.RequestedMinor == 12 ? Session.TutorialWelcome(m) : Session.SalvageWelcome(m)), m["chatDisabled"], id);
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
                    RaceSupported = Session.RequestedMinor >= 11 && SalvageSupported
                        && (p["features"] as JArray)?.ToObject<List<string>>().Contains("race-intent") == true;
                    if (Session.RequestedMinor >= 11 && !RaceSupported)
                        throw new InvalidOperationException("Missing race-intent capability");
                    TutorialSupported = Session.RequestedMinor == 12 && RaceSupported
                        && Session.TutorialWelcome(m);
                    if (Session.RequestedMinor == 12 && !TutorialSupported)
                        throw new InvalidOperationException("Missing tutorial-intent capability");
                    TrialSupported = TutorialSupported && Session.OfferTrial
                        && m["trialAdmitted"]?.Type == JTokenType.Boolean && (bool)m["trialAdmitted"];
                    // The HTTP login result is verified against /me by Session; bind the
                    // socket's current account and own profile before allowing pname.
                    if (expectedAccountUser != null)
                    {
                        var acct = m["acct"] as JObject;
                        if (acct?["user"]?.Type != JTokenType.String
                            || (string)acct["user"] != expectedAccountUser
                            || acct["named"]?.Type != JTokenType.Boolean
                            || m["prof"]?["named"]?.Type != JTokenType.Boolean)
                            throw new InvalidOperationException("Account welcome identity mismatch");
                        var nameFeatures = (p["features"] as JArray)?.ToObject<List<string>>();
                        NameSupported = (int)p["minor"] >= 2 && nameFeatures != null
                            && nameFeatures.Contains("account-cookie")
                            && nameFeatures.Contains("account-naming");
                        NameConfirmed = (bool)acct["named"] && (bool)m["prof"]["named"];
                        NameRequired = !NameConfirmed;
                    }

                    // A welcome replaces even a same-pilot reconnect fit; never retain a prior snapshot.
                    fitted.Reset();
                    Station.Negotiate((JObject)p, serviceCatalogHash);
                    Station.NegotiateCorrelation(Session.OfferCorrelation
                        && m["correlationAdmitted"]?.Type == JTokenType.Boolean && (bool)m["correlationAdmitted"],
                        TutorialSupported && m["marketAdmitted"]?.Type == JTokenType.Boolean && (bool)m["marketAdmitted"],
                        TutorialSupported && NameSupported && expectedAccountUser != null
                            && m["pilotAdmitted"]?.Type == JTokenType.Boolean && (bool)m["pilotAdmitted"]);
                    if (Station.Supported || m["prof"]?["cargo"] is JObject)
                        Station.Accept(m);
                    // Browser me.equippedLivery ?? acct.equippedLivery: the latter must be
                    // explicitly sourced from THIS accepted, identity-bound welcome.
                    acceptedTesterLiveries = null;
                    acceptedAccountEquippedLivery = null;
                    if (Station.Supported && expectedAccountUser != null && m["acct"] is JObject liveryAccount)
                    {
                        acceptedTesterLiveries = ValidateAccountLiveries(liveryAccount["testerLiveries"]);
                        if (acceptedTesterLiveries != null
                            && liveryAccount["equippedLivery"]?.Type == JTokenType.String)
                        {
                            string equipped = (string)liveryAccount["equippedLivery"];
                            if (equipped.Length == 0 || acceptedTesterLiveries.Any(v => (string)v["id"] == equipped))
                                acceptedAccountEquippedLivery = equipped;
                        }
                    }
                    AcceptFullProfileFit(m["prof"], (JObject)p);
                    ConfirmedDock = false;
                    PilotId = id;
                    lastRimLoss = null; // new welcome replaces even a same-pilot cached profile
                    AcceptProfileLoss(m["prof"]);
                    Callsign = (string)m["prof"]["callsign"];
                    Welcomed = true;
                    AcceptOnlineCount(m["online"]);
                    MenuDevNotesStore.Accept(m["todo"]);
                    if (m["progression"] is JObject welcomeProg)
                        PilotProgression = (JObject)welcomeProg.DeepClone();
                    if (m["gear"] is JObject welcomeGear)
                        GearState = (JObject)welcomeGear.DeepClone();
                    if (m["healing"] is JObject welcomeHealing)
                        HealingState = (JObject)welcomeHealing.DeepClone();
                    Session.Status = SectorTravelSupported ? "Resuming authoritative sector" : "Entering Hub";
                    // Original server flightBlock refuses sector until BOTH acct and prof
                    // are named. Browser explicitly routes after its accepted pname.
                    reclaimLiveShip = m["pilotResume"]?.Type == JTokenType.Boolean && (bool)m["pilotResume"];
                    initialSectorDeferred = NameRequired;
                    if (!initialSectorDeferred) BeginInitialSector();
                    break;
                case "todo": if (Welcomed) MenuDevNotesStore.Accept(m["todo"]); break;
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
                case "guild":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                    {
                        if (m["message"] is JObject guildChatMsg && m["guild"] == null && m["id"] == null)
                            Guild.ApplyChatMessage(guildChatMsg);
                        else if (m["vault"] is JObject guildVaultObj && m["guild"] == null && m["id"] == null)
                            Guild.ApplyVaultUpdate(guildVaultObj);
                        else
                            Guild.ApplySnapshot(m);
                    }
                    break;
                case "guildChat":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                    {
                        var liveMsg = m["msg"] as JObject ?? m["message"] as JObject;
                        if (liveMsg != null) Guild.ApplyChatMessage(liveMsg);
                    }
                    break;
                case "quests":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                        Quests = NativeQuestState.FromJObject(m);
                    break;
                case "worldEvent":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                    {
                        if (m["event"] is JObject worldEv)
                            ActiveWorldEvent = worldEv;
                        else if (m["events"] is JArray worldEvs && worldEvs.Count > 0 && worldEvs[0] is JObject firstEv)
                            ActiveWorldEvent = firstEv;
                        else
                            ActiveWorldEvent = null;
                    }
                    break;
                case "contracts":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                        ContractsBoard = (JObject)m.DeepClone();
                    break;
                case "starmap":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                        StarMapData = (JObject)m.DeepClone();
                    break;
                case "roles":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                        RolesCatalog = (JObject)m.DeepClone();
                    break;
                case "directTrade":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                        DirectTradeState = (JObject)m.DeepClone();
                    break;
                case "inspect":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                        InspectedPilot = (JObject)m.DeepClone();
                    break;
                case "mmoChat":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                        AcceptMmoChat(m);
                    break;
                case "progression":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                    {
                        if (m["progression"] is JObject progObj)
                            PilotProgression = (JObject)progObj.DeepClone();
                        else if (m["level"] != null)
                            PilotProgression = (JObject)m.DeepClone();
                    }
                    break;
                case "pilotXp":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                    {
                        if (m["progression"] is JObject xpProg)
                            PilotProgression = (JObject)xpProg.DeepClone();
                        if (m["leveledUp"]?.Type == JTokenType.Boolean && (bool)m["leveledUp"])
                        {
                            int newLv = m["newLevel"]?.Type == JTokenType.Integer
                                ? (int)(long)m["newLevel"]
                                : (PilotProgression?["level"]?.Type == JTokenType.Integer
                                    ? (int)(long)PilotProgression["level"] : 0);
                            if (newLv > 0)
                                AddLootToast(new LootToast { LeveledUpTo = newLv, ExpiresAt = now + 6.5 }, now);
                        }
                    }
                    break;
                case "gear":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                    {
                        if (m["gear"] is JObject gearObj)
                            GearState = (JObject)gearObj.DeepClone();
                        else if (m["equipped"] is JObject || m["inventory"] is JArray)
                            GearState = (JObject)m.DeepClone();
                        AcceptGearNotice(m, now);
                    }
                    break;
                case "bio_state":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                    {
                        // Cooldown and error notices aren't snapshots. Preserve the current console,
                        // and keep the field guide across compact in-flight and timer updates.
                        if (m["plots"] is JArray)
                        {
                            if (!(m["species"] is JArray) && BioState?["species"] is JArray guide)
                                m["species"] = guide.DeepClone(); // The prior snapshot still owns this array.
                            if (!(m["galley"] is JArray) && BioState?["galley"] is JArray book)
                            {
                                m["galley"] = book;
                                m["ingredients"] = BioState["ingredients"];
                            }
                            BioState = m;
                            BioStateReceivedAt = now;
                        }
                        string bNote = (string)m["note"];
                        if (!string.IsNullOrEmpty(bNote))
                        {
                            BioNotice = bNote;
                            BioNoticeUntil = now + 4.5;
                            GearNotice = bNote;
                            GearNoticeUntil = now + 4.5;
                        }
                        if (m["skimmed"] is JObject skm)
                        {
                            LastSkimmedAt = now;
                            string sName = (string)skm["scoopName"];
                            string sRar = (string)skm["scoopRarity"];
                            string tag = !string.IsNullOrEmpty(sName)
                                ? " [" + sName + (!string.IsNullOrEmpty(sRar) && !string.Equals(sRar, "common", StringComparison.OrdinalIgnoreCase) ? " · " + sRar.ToUpperInvariant() : "") + "]"
                                : "";
                            LastSkimmedText = "+" + ((int?)skm["qty"] ?? 1) + " " + ((string)skm["gasName"] ?? "Nebula Gas") + tag
                                + (skm["seedId"]?.Type == JTokenType.String ? "  +  " + CargoItemName((string)skm["seedId"]) : "");
                        }
                    }
                    break;
                case "healing":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                    {
                        if (m["healing"] is JObject healingObj)
                            HealingState = (JObject)healingObj.DeepClone();
                        else if (m["level"] != null || m["talents"] != null || m["unlocked"] != null)
                            HealingState = (JObject)m.DeepClone();
                        AcceptGearNotice(m, now);
                    }
                    break;
                case "metaEvent":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                    {
                        if (m["meta"] is JObject metaObj)
                            MetaEventState = (JObject)metaObj.DeepClone();
                        else if (m["meta"] != null && m["meta"].Type == JTokenType.Null)
                            MetaEventState = null;
                        if (m["global"] is JObject globalObj)
                            GlobalMetaEvents = (JObject)globalObj.DeepClone();
                    }
                    break;
                case "wvw":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                    {
                        if (m["state"] is JObject wvwObj)
                            WvwState = (JObject)wvwObj.DeepClone();
                        else if (m["factions"] != null || m["scores"] != null || m["objectives"] != null)
                            WvwState = (JObject)m.DeepClone();
                        AcceptGearNotice(m, now);
                    }
                    break;
                case "instances":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                    {
                        if (m["data"] is JObject instObj)
                            InstancesState = (JObject)instObj.DeepClone();
                        else if (m["catalog"] != null || m["listings"] != null || m["activeInstance"] != null)
                            InstancesState = (JObject)m.DeepClone();
                        AcceptGearNotice(m, now);
                    }
                    break;
                case "gearExchange":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                    {
                        if (m["listings"] is JArray exListings)
                            GearExchangeListings = (JArray)exListings.DeepClone();
                        AcceptGearNotice(m, now);
                    }
                    break;
                case "guildHall":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                    {
                        GuildHallState = (JObject)m.DeepClone();
                        AcceptGearNotice(m, now);
                    }
                    break;
                case "mmoLeaderboard":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                    {
                        if (m["data"] is JObject lbObj)
                            MmoLeaderboardState = (JObject)lbObj.DeepClone();
                        else if (m["categories"] != null || m["seasonKey"] != null)
                            MmoLeaderboardState = (JObject)m.DeepClone();
                    }
                    break;
                case "lootDrop":
                    if (Welcomed && Session.Connected && Generation == Session.Generation
                        && m["item"] is JObject lootItem)
                    {
                        bool isRelic = (m["isRelic"]?.Type == JTokenType.Boolean && (bool)m["isRelic"])
                            || (lootItem["oneOfOne"]?.Type == JTokenType.Boolean && (bool)lootItem["oneOfOne"]);
                        string owner = m["owner"]?.Type == JTokenType.String ? (string)m["owner"] : null;
                        AddLootToast(new LootToast
                        {
                            Item = (JObject)lootItem.DeepClone(),
                            IsRelic = isRelic,
                            Owner = owner,
                            LeveledUpTo = 0,
                            ExpiresAt = now + (isRelic ? 7.5 : 6.0),
                        }, now);
                    }
                    break;
                case "match":
                    pilotSetup = initialSectorDeferred = false;
                    string mode = (string)m["mode"];
                    if (Sector != "greenhouse" || mode != "hub") SetUnstuckFeedback(null);
                    if (mode != "hub" && !(TutorialSupported && mode == "tut"
                        && m["tutorial"]?.Type == JTokenType.Boolean && (bool)m["tutorial"]
                        && m["practice"]?.Type == JTokenType.Boolean && (bool)m["practice"]
                        && m["sector"] == null) && !(SectorTravelSupported
                        && (mode == "quarry" || mode == "haven" || mode == "abyss" || mode == "drift" || mode == "foundry" || mode == "reach" || mode == "rim" || mode == "crucible" || mode == "strike" || mode == "gravlab"
                            || (mode == "greenhouse" && gardenAdmitted)))
                        && !(CompetitiveSupported && CompetitiveMatchState.Arena(mode)))
                    {
                        ResetConnection(Generation);
                        Fatal = true;
                        Note = "This slice supports Hub only";
                        Session.Dispose();
                        return;
                    }
                    if (SectorTravelSupported && mode != "tut" && (string)m["sector"] != mode)
                        throw new InvalidOperationException("Sector match identity mismatch");
                    Skills.Reset(null, false);
                    SkillEdges.Clear();
                    Fishing.Reset();
                    Tutorial.Reset();
                    tutorialReturnHub = tutorialCountdownOver = false;
                    Salvage.Reset();
                    hackRequestedAt = double.NegativeInfinity;
                    Race.Begin(null);
                    ClearWorldPresentation();
                    ClearOwnGun();
                    WorldLoading?.Invoke(); // Renderer clears prior sector before new chunks arrive.
                    Combat.Clear();
                    Threat.Reset();
                    DamageNumbers.Clear();
                    revealedDecoys.Clear();
                    decoyEpoch = 0;
                    decoyMid = 0;
                    ImpactSounds.Clear();
                    Haptics.Clear();
                    Weapons.Reset();
                    Social.ChangeSector();
                    ActiveWorldEvent = null;
                    MetaEventState = null;
                    Sector = mode;
                    LastSkimmedText = LastSkimmedGas = LastSkimmedSeed = null;
                    bool keepQueue = CompetitiveSupported && !CompetitiveMatchState.Arena(mode) && mode != "tut" && Matches.Queued;
                    string savedQueueMode = keepQueue ? Matches.QueueMode : null;
                    int savedQueueCount = keepQueue ? Matches.QueueCount : 0;
                    int? savedQueueSeconds = keepQueue ? Matches.QueueSeconds : null;
                    Matches.Abandon();
                    if (keepQueue && savedQueueCount > 0)
                        Matches.Lobby(new JObject
                        {
                            ["n"] = savedQueueCount,
                            ["mode"] = savedQueueMode,
                            ["in"] = savedQueueSeconds.HasValue ? (JToken)savedQueueSeconds.Value : JValue.CreateNull()
                        });
                    resultActionSent = false;
                    outsideSoloQueueActive = false;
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
                        AllowTutorial = TutorialSupported && mode == "tut",
                        RaceExpected = RaceSupported && !CompetitiveMatchState.Arena(mode) && mode != "tut" };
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
                    if (SalvageSupported && !CompetitiveMatchState.Arena(mode) && mode != "hub" && mode != "greenhouse" && mode != "tut")
                        Salvage.Begin(Generation, WorldEpoch, MatchMid, PilotId, m["wrecks"] as JArray);
                    InvalidateRemoteMotion();
                    Ships.Clear();
                    ownScopeActor = null;
                    ownScopeWorld = null;
                    bool foundOwnShip = false;
                    foreach (JObject ship in (JArray)m["ships"])
                    {
                        AddShip(ship, now);
                        var registered = Ships[(int)ship["id"]];
                        SpawnShimmer.CaptureInfo(ShimmerScope(registered), registered.Id == You,
                            (bool)ship["alive"], ship["prot"]);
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
                            Predictor.WinchArm = WinchArmOf(registered.Mount);
                        }
                    }
                    if (!foundOwnShip) throw new InvalidOperationException("Match is missing own ship");
                    if (FishingSupported) Fishing.Begin(m, Ships);
                    if (mode == "tut") Tutorial.Begin(Predictor.State.Position, Predictor.State.Rotation);
                    Death.Match(Generation, worldEpoch, You, Predictor.Spawn, LocalAlive);
                    Haptics.Begin(Generation, WorldEpoch, MatchMid, You, Predictor.Spawn, LocalAlive, now);
                    foreach (JObject ship in (JArray)m["ships"])
                        if ((int)ship["id"] != You)
                            Death.Other((int)ship["id"], (bool)ship["alive"]);
                    if (CompetitiveSupported && CompetitiveMatchState.Arena(mode))
                        Matches.Begin(m, Generation, worldEpoch, matchMid, You);
                    sourceNoticeMatch = true;
                    MatchAccepted?.Invoke();
                    break;
                case "nw":
                    if (matchMid < 0 || (int)m["mid"] != matchMid
                        || (bool?)m["begin"] == true && (string)m["mode"] != Sector)
                        throw new InvalidOperationException("Stale sector world epoch");
                    World.Read(m);
                    if ((bool?)m["begin"] == true && RaceSupported) Race.Begin(World.RaceCourse);
                    if ((bool?)m["begin"] == true)
                    {
                        if (gateOrbitAdmitted && m["gateOrbit"] is JObject gateOrbit) World.ObserveGateOrbit(gateOrbit, now);
                        WorldDownloadStarted?.Invoke();
                    }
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
                case "gateOrbit":
                    if (gateOrbitAdmitted && World.Ready && Session.Connected && Generation == Session.Generation)
                        World.ObserveGateOrbit(m, now);
                    break;
                case "m":
                    if (Matches.Leaving || CompetitiveSupported && CompetitiveMatchState.Arena(Sector) && !Matches.InMatch) break;
                    if (World.Ready && SectorTravelSupported && m["nativeFlight"]?["free"] == null)
                        throw new InvalidOperationException("Missing authoritative flight effects");
                    int previousSkillSpawn = Predictor.Spawn;
                    if (World.Ready && Predictor.Reconcile(m))
                    {
                        // A successful NEW lifecycle only; same-spawn ACKs cannot repair scope.
                        // Predictor.Reset retires pending prediction on a new own spawn;
                        // retire its unsent odd wire batch at the same accepted boundary.
                        // Otherwise Flush can label an old-spawn command with the new sp.
                        if (previousSkillSpawn != Predictor.Spawn)
                        {
                            ClearOwnGun(false);
                            batch.Clear();
                            if (m["sp"]?.Type == JTokenType.Integer)
                                BindAcceptedOwnSpawn(previousSkillSpawn, Predictor.Spawn);
                        }
                        if (FishingSupported && previousSkillSpawn != Predictor.Spawn) Fishing.Reset();
                        if (previousSkillSpawn != Predictor.Spawn) { Salvage.Abort(); hackRequestedAt = double.NegativeInfinity; Race.Respawn(); }
                        if (LocalAlive)
                        {
                            Weapons.Accept(m["w"]);
                            Threat.AcceptSelf(m["lk"], m["my"]);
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
                        AcceptPresentationAck(m);
                        if (Sector == "tut" && Tutorial.Active)
                        {
                            Tutorial.Motion(lastAuthoritativePosition, FlightState.Vector(m["v"]), LocalAlive,
                                tutorialCountdownOver);
                            Tutorial.Cooldown(Skills.Get(2)?.Remaining);
                        }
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
                        Matches.Snapshot(m, Generation, WorldEpoch, Ships);
                    }
                    if (!World.Ready) break;
                    if (!CompetitiveMatchState.Arena(Sector))
                    {
                        sectorTurrets = ArenaTurretPresentation.Snapshot(m["tu"], Ships, Generation, WorldEpoch, MatchMid);
                        sectorTurretEpoch = WorldEpoch;
                    }
                    if (Sector == "tut" && m["cd"] != null
                        && (m["cd"].Type == JTokenType.Integer || m["cd"].Type == JTokenType.Float))
                        tutorialCountdownOver = (double)m["cd"] <= 0;
                    if (m["ts"] != null)
                    {
                        serverTime = (double)m["ts"];
                        serverReceived = now;
                        combatClock.Observe(serverTime, now);
                    }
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
                            var tally = SectorScoreTally.Read(row);
                            stats.Kills = tally.Kills; stats.Assists = tally.Assists;
                            stats.Deaths = tally.Deaths; stats.Captures = tally.Captures;
                        }
                        if (id2 == You)
                        {
                            RemoteShip ownDeathActor = null;
                            bool scopedDeathTransition = (flags & 1) == 0 && OwnDeathScope(m, out ownDeathActor);
                            // Snapshot positions are already validated by the normal packet parser.
                            // The optional fact still requires typed finite fields; never use the predictor.
                            V3? snapshotDeathPosition = scopedDeathTransition && row.Count > 3
                                ? MotionVector(row, 1) : null;
                            LocalAlive = (flags & 1) != 0;
                            if (!LocalAlive) { ClearOwnGun(false); RetireOwnSkillFeedback(); }
                            Death.Snapshot(id2, LocalAlive, (double)row[15], (int)row[11], (int)row[12], now);
                            if (scopedDeathTransition && snapshotDeathPosition.HasValue
                                && Death.Show && IsAdmittedOwnActor(ownDeathActor)
                                && DeathSpectatorCameraPolicy.Finite(Predictor.State.Rotation))
                                PublishOwnDeath(new SpectatorDeathFact(DeathScope(ownDeathActor),
                                    snapshotDeathPosition.Value, Predictor.State.Rotation,
                                    0, -1, 0, -1, null, null, null, null));
                            if (HapticEventScoped(m))
                                Haptics.Snapshot(Generation, WorldEpoch, MatchMid, You,
                                    LocalAlive, (int)row[11], (int)row[12], now);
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
                                ship.Throttle = null;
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
                            ship.Throttle = ReadRemoteThrottle(row);
                        }
                    }
                    AcceptPresentationSnapshot(m);
                    break;
                case "e":
                    if (Matches.Leaving) break;
                    if (CompetitiveSupported && CompetitiveMatchState.Arena(Sector)
                        && (!Matches.InMatch || !Matches.Current(Generation, WorldEpoch, WireInteger(m["mid"])))) break;
                    if (!World.Ready && !SectorTravelSupported) break;
                    // Original dc is a team-scoped decoy reveal, not a gh logoff.
                    // Match rows inherit only this accepted world/generation/MID.
                    bool matchScoreCurrent = CompetitiveSupported && Welcomed && Session.Connected
                        && Generation == Session.Generation && World.Ready && matchMid >= 0
                        && CompetitiveMatchState.Arena(Sector) && Matches.Mode == Sector
                        && Matches.Current(Generation, WorldEpoch, matchMid);
                    foreach (JArray e in (JArray)m["e"])
                    {
                        RemoteSample deathVisualPose = null;
                        if (!World.Ready && SalvageSupported && m["mid"]?.Type == JTokenType.Integer
                            && WireInteger(m["mid"]) == MatchMid && World.Edits.WorldEpoch == WorldEpoch
                            && World.Edits.MatchId == MatchMid && Generation == Session.Generation
                            && Salvage.QueueLoadingEvent(e, Generation, WorldEpoch, MatchMid)) continue;
                        if (!World.Ready && (string)e[0] != "vx" && (string)e[0] != "vr") continue;
                        RemoteEventAccepted?.Invoke(e);
                        if ((string)e[0] == "dc" && World.Ready
                            && (m["mid"]?.Type != JTokenType.Integer || WireInteger(m["mid"]) == MatchMid))
                            NoteRevealedDecoys(e);
                        if (SalvageWorldCurrent() && m["mid"]?.Type == JTokenType.Integer
                            && WireInteger(m["mid"]) == MatchMid)
                            Salvage.Event(e, Generation, WorldEpoch, MatchMid);
                        if (Playing && World.Ready)
                        {
                            long beforeSound = Combat.AcceptedSoundEvents;
                            Combat.Accept(e, now, Ships, You, Predictor.State.Rotation);
                            // Original Node e.dm credits damage; this is receive-only UI state.
                            // Legacy pre-1.10 e carries no MID, so the model requires the
                            // current admitted own/target actor and exact session/world scope.
                            DamageNumbers.Accept(this, m, e, now);
                            Threat.AcceptDamageEvent(e, DamageNumbers, You, now);
                            if (Combat.AcceptedSoundEvents != beforeSound) CombatSoundAccepted?.Invoke(e);
                            if (CombatFireSupported && MatchMid >= 0 && Generation == Session.Generation
                                && ImpactSounds.TryAccept(e, Ships, You, LocalAlive,
                                    Generation, WorldEpoch, MatchMid, out var impact))
                            {
                                CombatImpactAccepted?.Invoke(impact);
                                // b has no actor; require the actually transmitted native MID.
                                // Legacy unMID e cannot prove this blast's receive lease.
                                if (impact.Kind == CombatImpactKind.Pop && Playing && Welcomed
                                    && Session.Connected && !Fatal && World.StrictSector && World.Ready
                                    && World.Edits.Ready && World.Edits.WorldEpoch == WorldEpoch
                                    && World.Edits.MatchId == MatchMid && m["mid"]?.Type == JTokenType.Integer
                                    && WireInteger(m["mid"]) == MatchMid)
                                {
                                    var blast = new AcceptedProjectileBlast(impact.Position, (double)e[5],
                                        Generation, WorldEpoch, MatchMid, World);
                                    try { ProjectileBlastAccepted?.Invoke(blast); }
                                    catch (Exception) { /* Optional visual must not reject admitted combat. */ }
                                }
                            }
                        }
                        // All respawns invalidate the old HP sample, without changing local death/input handling.
                        if ((string)e[0] == "sp" && Ships.TryGetValue((int)e[1], out var respawned))
                        {
                            // Never bind raw legacy e.sp duration to a guessed current match.
                            ForgetActorPresentation(respawned);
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
                        {
                            // Copy a typed SAME-LIFE sample before InvalidateRemoteMotion removes its
                            // velocity. An event k is not an interpolated impact location.
                            bool current = Playing && HapticEventScoped(m) && Session.Connected
                                && Generation == Session.Generation && MatchMid >= 0
                                && killed.ScopeGeneration == Generation
                                && killed.ScopeWorldEpoch == WorldEpoch && killed.ScopeMid == MatchMid
                                && killed.ScopeSpawn >= 0 && !killed.Hidden;
                            if (current && killed.Id == You && LocalAlive && Death.Alive
                                && killed.ScopeSpawn == Predictor.Spawn)
                                deathVisualPose = new RemoteSample {
                                    P = Predictor.State.Position, Q = Predictor.State.Rotation,
                                    Velocity = Predictor.State.Velocity, ScopeSpawn = Predictor.Spawn,
                                    Alive = true
                                };
                            else if (current && killed.Id != You && killed.SnapshotFlags.HasValue
                                && (killed.SnapshotFlags.Value & 1) != 0 && killed.Samples.Count > 0)
                            {
                                var sample = killed.Samples[killed.Samples.Count - 1];
                                if (sample.Alive && sample.ScopeSpawn == killed.ScopeSpawn
                                    && sample.Velocity.HasValue)
                                    deathVisualPose = new RemoteSample {
                                        P = sample.P, Q = sample.Q, Velocity = sample.Velocity,
                                        ScopeSpawn = sample.ScopeSpawn, Alive = true
                                    };
                            }
                            ForgetActorPresentation(killed);
                            InvalidateRemoteMotion(killed);
                        }
                        if ((string)e[0] == "add")
                        {
                            int addedId = (int)e[1]["id"];
                            int priorSpawn = Ships.TryGetValue(addedId, out var priorActor)
                                ? priorActor.ScopeSpawn : -1;
                            bool priorAlive = LocalAlive;
                            bool priorAdmitted = addedId == You && IsAdmittedOwnActor(priorActor);
                            AddShip((JObject)e[1], now);
                            // Unlike match.info, an uncorrelated legacy own add cannot
                            // establish new gun facts on a replaced private actor.
                            if (addedId==You && (m["mid"]?.Type!=JTokenType.Integer || !GunMidCurrent(m)))
                                ClearOwnGun();
                            // Full actor info from an EXPLICIT current-MID accepted event only.
                            // No MID on legacy add => no new duration; never substitute 2.5 here.
                            if (WorldPresentationCurrent && m["mid"]?.Type == JTokenType.Integer
                                && WireInteger(m["mid"]) == MatchMid)
                                SpawnShimmer.CaptureInfo(ShimmerScope(Ships[addedId]), addedId == You,
                                    (bool)e[1]["alive"], e[1]["prot"]);
                            if (matchScoreCurrent && priorActor == null && addedId != You)
                                Matches.AddActor(e[1] as JObject, Generation, WorldEpoch, matchMid);
                            if (priorActor == null && addedId != You && Ships[addedId].Human == true)
                            {
                                var arrival = Ships[addedId];
                                bool knownName = false;
                                foreach (var other in Ships.Values)
                                    if (!ReferenceEquals(other, arrival) && other.Name == arrival.Name)
                                    { knownName = true; break; }
                                if (!knownName)
                                    Death.Arrived(addedId, arrival.Name, CompetitiveMatchState.Arena(Sector) ? null
                                        : Sector == "hub" ? "The Hub"
                                        : Sector == "quarry" ? "Haven"
                                        : Sector == "haven" ? "Solara Belt"
                                : Sector == "abyss" ? "Velvet Abyss" : Sector == "drift" ? "The Drift"
                                        : Sector == "foundry" ? "The Foundry" : Sector == "reach" ? "Shattered Reach"
                                        : Sector == "greenhouse" ? "Greenhouse" : Sector == "gravlab" ? "Gravity Test Range" : Sector == "rim" ? "Black Rim"
                                        : Sector == "crucible" ? "The Crucible"
                                        : Sector == "strike" ? "Strike Arena" : null, now);
                            }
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
                            ForgetActorPresentation(updated);
                            string previousHull = updated.Hull;
                            updated.Loadout = (JObject)e[2];
                            if ((int)e[1] == You)
                            {
                                // Original e.lo may omit MID: bind only the currently
                                // admitted private actor in the current world. An
                                // explicit contradictory MID refuses this sidecar.
                                if (GunMidCurrent(m) && IsAdmittedOwnActor(updated))
                                    AcceptOwnGunShip(updated,e[2],e.Count>3?e[3]:null);
                                else ClearOwnGun();
                            }
                            updated.Mount = e.Count > 4 ? e[4] as JObject : null;
                            if ((int)e[1] == You) Predictor.WinchArm = WinchArmOf(updated.Mount);
                            updated.Hull = (string)e[2]["hull"];
                            updated.Hp = -1;
                            updated.HudHp = updated.HudShield = updated.HudCarryValue = null;
                            updated.HudLimitsKnown = false;
                            updated.HpMax = updated.ShieldMax = updated.AppearanceHpMax = 0;
                            if (e.Count > 5) ReadShipLimits(updated, e[5]);
                            InvalidateRemoteMotion(updated); // Native conservative unknown-data boundary.
                            DamageNumbers.Clear(); // old target/own weapon/shield color no longer current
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
                        else if ((string)e[0] == "pilotLook" && e.Count == 3
                            && e[1].Type == JTokenType.Integer && int.TryParse(e[1].ToString(), out int pilotId)
                            && e[2].Type == JTokenType.String && PilotStyle.Valid((string)e[2])
                            && Ships.TryGetValue(pilotId, out var styled))
                        {
                            styled.PilotLook = (string)e[2];
                        }
                        else if ((string)e[0] == "vx" || (string)e[0] == "vr")
                        {
                            bool removed = (string)e[0] == "vx";
                            int fieldId = SectorTravelSupported ? WireInteger(e[1]) : (int)e[1];
                            int cellIndex = SectorTravelSupported ? WireInteger(e[2]) : (int)e[2];
                            MiningHarvestBefore pre = default;
                            bool havePre = false;
                            // The server supplies miner id as vx[3]. A snapshot replay,
                            // restore, malformed/unscoped edit or already removed cell
                            // cannot create a cut, even when World.Mine is called below.
                            if (removed && e.Count == 4 && e[3]?.Type == JTokenType.Integer
                                && int.TryParse(e[3].ToString(), out int minerId) && minerId >= 0
                                && Playing && Welcomed && Session.Connected && !Fatal
                                && Generation == Session.Generation && MatchMid >= 0
                                && m["mid"]?.Type == JTokenType.Integer && WireInteger(m["mid"]) == MatchMid
                                && World.StrictSector && World.Ready && World.Edits.Ready
                                && World.Edits.WorldEpoch == WorldEpoch && World.Edits.MatchId == MatchMid
                                && World.Edits.TryGetField(fieldId, out var sourceField)
                                && sourceField.IsCurrent && cellIndex >= 0 && cellIndex < sourceField.CellCount
                                && !sourceField.IsRemoved(cellIndex))
                            {
                                foreach (var body in World.Bodies)
                                {
                                    if (body == null || body.SourceId != fieldId
                                        || !ReferenceEquals(body.Field, sourceField)
                                        || body.SourceKind != "asteroid" && body.SourceKind != "hulk") continue;
                                    havePre = MiningHarvestFeedback.TryBefore(
                                        new MiningHarvestScope(Generation, WorldEpoch, MatchMid, Predictor.Spawn),
                                        fieldId, cellIndex, minerId, You, body.Position,
                                        sourceField.Packed, sourceField.IsCurrent, false,
                                        World, sourceField, World.WriterWitness, out pre);
                                    break;
                                }
                            }
                            if (World.Mine(fieldId, cellIndex, removed))
                            {
                                VoxelChanged?.Invoke(fieldId, cellIndex, removed);
                                if (removed && havePre && World.Edits.TryGetField(fieldId, out var currentField)
                                    && currentField.IsCurrent && currentField.IsRemoved(cellIndex)
                                    && MiningHarvestFeedback.TryAfter(pre,
                                        new MiningHarvestScope(Generation, WorldEpoch, MatchMid, Predictor.Spawn),
                                        World, currentField, World.WriterWitness, true, true, out var cut))
                                {
                                    try { MiningHarvestAccepted?.Invoke(cut); }
                                    catch (Exception) { /* Optional feedback must not fail world admission. */ }
                                }
                            }
                        }
                        else if ((string)e[0] == "rem")
                        {
                            if ((int)e[1] == You)
                            {
                                ownScopeActor = null;
                                ownScopeWorld = null;
                                LocalAlive = false;
                                ClearOwnGun();
                                Weapons.Reset();
                                Skills.Destroyed();
                                SkillEdges.Clear();
                                batch.Clear();
                            }
                            Death.Removed((int)e[1]);
                            ImpactSounds.Removed((int)e[1]);
                            if (Ships.TryGetValue((int)e[1], out var removed))
                            { ForgetActorPresentation(removed); InvalidateRemoteMotion(removed); }
                            Ships.Remove((int)e[1]);
                            revealedDecoys.Remove((int)e[1]);
                            if (matchScoreCurrent)
                                Matches.RemoveActor(e[1], Generation, WorldEpoch, matchMid);
                            if (FishingSupported) Fishing.RemoveShip((int)e[1]);
                        }
                        else if ((string)e[0] == "k")
                        {
                            int killer = (int)e[1], victim = (int)e[2];
                            RemoteShip ownDeathActor = null;
                            bool ownDeathAcceptedScope = victim == You && OwnDeathScope(m, out ownDeathActor);
                            // Capture before the accepted kill changes Death.Alive and the k prepass
                            // invalidates the victim's motion; coordinates come from k, not that pose.
                            V3? ownKillPosition = ownDeathAcceptedScope && e.Count > 5
                                ? MotionVector(e, 3) : null;
                            int ownKillSlot = ownDeathAcceptedScope && e.Count > 9
                                ? TypedHudHealth(e[9]) ?? -1 : -1;
                            if (Sector == "tut" && Tutorial.Active && TutorialEventMid(m["mid"], MatchMid)
                                && Ships.TryGetValue(victim, out var training) && training.Name != null)
                                Tutorial.Kill(killer == You, training.Name.StartsWith("Training drone ", StringComparison.Ordinal));
                            bool acceptedKill = false;
                            RemoteShip attacker = null;
                            if (Ships.TryGetValue(victim, out var defeated))
                            {
                                Ships.TryGetValue(killer, out attacker);
                                acceptedKill = Death.Kill(killer, victim, attacker?.Name, defeated.Name,
                                    e.Count > 10 ? (string)e[10] : null, now);
                                if (HapticEventScoped(m))
                                    Haptics.Kill(Generation, WorldEpoch, MatchMid, You,
                                        killer, victim, acceptedKill, now);
                                if (acceptedKill && deathVisualPose != null
                                    && ReferenceEquals(Ships[victim], defeated))
                                    try { DeathBurstAccepted?.Invoke(defeated, deathVisualPose); }
                                    catch (Exception) { /* Optional renderer cannot invalidate accepted gameplay. */ }
                            }
                            if (victim == You)
                            {
                                Fishing.Reset();
                                LocalAlive = false;
                                ClearOwnGun();
                                Weapons.Reset();
                                Skills.Destroyed();
                                SkillEdges.Clear();
                                batch.Clear();
                                if (acceptedKill && ownDeathAcceptedScope && ownKillPosition.HasValue
                                    && Death.Show && IsAdmittedOwnActor(ownDeathActor)
                                    && DeathSpectatorCameraPolicy.Finite(Predictor.State.Rotation))
                                {
                                    bool knownKiller = killer > 0 && killer != You && attacker != null
                                        && Ships.TryGetValue(killer, out var currentKiller)
                                        && ReferenceEquals(attacker, currentKiller)
                                        && attacker.Id == killer && attacker.AdmissionOrder > 0
                                        && attacker.ScopeGeneration == Generation
                                        && attacker.ScopeWorldEpoch == WorldEpoch
                                        && attacker.ScopeMid == MatchMid && attacker.ScopeSpawn >= 0;
                                    // Slot 0/1 maps exactly to original wepOf(lo,slot); all other
                                    // values are UNKNOWN, not a guessed secondary weapon.
                                    string weaponKey = knownKiller && (ownKillSlot == 0 || ownKillSlot == 1)
                                        && attacker.Loadout?[ownKillSlot == 0 ? "wep" : "wep2"]?.Type == JTokenType.String
                                        ? (string)attacker.Loadout[ownKillSlot == 0 ? "wep" : "wep2"] : null;
                                    Q4? killerRotation = knownKiller && TryRemotePose(killer, now, out var killerPose)
                                        && DeathSpectatorCameraPolicy.Finite(killerPose.Q)
                                        ? (Q4?)killerPose.Q : null;
                                    PublishOwnDeath(new SpectatorDeathFact(DeathScope(ownDeathActor),
                                        ownKillPosition.Value, Predictor.State.Rotation,
                                        knownKiller ? killer : 0, ownKillSlot,
                                        knownKiller ? attacker.AdmissionOrder : 0,
                                        knownKiller ? attacker.ScopeSpawn : -1,
                                        knownKiller ? attacker.Name : null,
                                        knownKiller ? attacker.Hull : null, weaponKey, killerRotation));
                                }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                                PublishNoticeIngress(NoticeIngress.OwnKill);
#endif
                            }
                        }
                        else if (((string)e[0] == "cap" || (string)e[0] == "neu") && matchScoreCurrent)
                        {
                            if (e.Count < 2 || e[1]?.Type != JTokenType.Integer) { }
                            else if ((string)e[0] == "neu") Death.BeaconNeutralized(WireInteger(e[1]));
                            else if (e.Count > 2 && e[2]?.Type == JTokenType.Integer)
                                Death.BeaconCaptured(WireInteger(e[1]), WireInteger(e[2]) == Matches.Team);
                        }
                        else if ((string)e[0] == "dc" && matchScoreCurrent)
                            Matches.RevealDecoys(e.Count == 2 ? e[1] : null, Generation, WorldEpoch, matchMid);
                        else if ((string)e[0] == "bot" && matchScoreCurrent)
                        {
                            if (e.Count != 3 || e[1]?.Type != JTokenType.Integer)
                                throw new FormatException("Match bot event");
                            if (Ships.TryGetValue(WireInteger(e[1]), out var botShip)
                                && Matches.BotActor(e[1], e[2], Generation, WorldEpoch, matchMid))
                            {
                                Death.BotTookOver(botShip.Id, botShip.Name, now);
                                botShip.Human = false; botShip.Name = (string)e[2];
                            }
                        }
                        else if ((string)e[0] == "gh" && Ships.TryGetValue((int)e[1], out var ghost))
                            Death.Ghost(ghost.Id, ghost.Name, (int)e[2] != 0, now);
                        else if ((string)e[0] == "sp" && (int)e[1] == You)
                        {
                            if ((int)e[9] <= Predictor.Spawn) continue; // Reject stale/duplicate spawn.
                            Death.Spawned(You, (int)e[9]);
                            if (HapticEventScoped(m))
                                Haptics.Spawn(Generation, WorldEpoch, MatchMid, You, (int)e[9], now);
                            Fishing.Reset();
                            Combat.Clear(); // No beam/bolt from the previous local spawn.
                            Threat.Reset();
                            DamageNumbers.Clear();
                            Weapons.Reset();
                            ClearOwnGun(false);
                            LocalAlive = true;
                            Station.LeaveDock();
                            ConfirmedDock = false;
                            ServerParked = false;
                            ServerGearDown = false;
                            int previousOwnSpawn = Predictor.Spawn;
                            Predictor.Reset((int)e[9]);
                            if (e[1].Type == JTokenType.Integer && e[9].Type == JTokenType.Integer)
                            {
                                BindAcceptedOwnSpawn(previousOwnSpawn, Predictor.Spawn);
                                ImpactSounds.Spawned(You, Predictor.Spawn);
                            }
                            Skills.Spawn();
                            Predictor.State.Skill = new FlightSkillState { Hull = Ships.TryGetValue(You, out var skillLifeOwner) ? skillLifeOwner.Hull : null };
                            V3? spPos = e.Count >= 5 ? MotionVector(e, 2) : null;
                            if (spPos.HasValue)
                            {
                                Predictor.State.Position = spPos.Value;
                                lastAuthoritativePosition = spPos.Value;
                                hasAuthoritativePosition = true;
                            }
                            if (e.Count >= 9)
                            {
                                double? qx = MotionNumber(e[5]), qy = MotionNumber(e[6]),
                                    qz = MotionNumber(e[7]), qw = MotionNumber(e[8]);
                                if (qx.HasValue && qy.HasValue && qz.HasValue && qw.HasValue)
                                    Predictor.State.Rotation = new Q4(qx.Value, qy.Value, qz.Value, qw.Value).Normalized;
                            }
                            if (e.Count > 11)
                            {
                                double? spThr = MotionNumber(e[11]);
                                Predictor.State.Throttle = spThr ?? 0.8;
                            }
                            V3? spVel = e.Count >= 15 ? MotionVector(e, 12) : null;
                            Predictor.State.Velocity = spVel ?? Predictor.State.Rotation.Rotate(new V3(0, 0, -1)) * (Predictor.State.Speed * 0.6);
                            Predictor.State.Angular = new V3();
                            Predictor.State.EngineOff = false;
                            Predictor.State.GearDown = false;
                            Predictor.State.Parked = false;
                            Predictor.State.Boosting = false;
                            Predictor.State.Energy = 1;
                            Predictor.State.Cooldown = 0;
                            Predictor.State.Free = 0;
                            SkillEdges.Clear();
                            batch.Clear();
                            Salvage.Abort();
                            hackRequestedAt = double.NegativeInfinity;
                        }
                        // Original event ordering: actor add/spawn first, then the
                        // accepted current arena turret/over presentation fact.
                        if (CompetitiveSupported && CompetitiveMatchState.Arena(Sector)
                            && Matches.Current(Generation, WorldEpoch, MatchMid))
                            Matches.Event(e, Generation, WorldEpoch, MatchMid, Ships);
                        else if (!CompetitiveMatchState.Arena(Sector)
                            && e[0].Type == JTokenType.String && ((string)e[0] == "tu" || (string)e[0] == "tx"))
                        {
                            sectorTurrets = ArenaTurretPresentation.Event(e,
                                Turrets ?? Array.Empty<ArenaTurretPresentation.Turret>(),
                                Ships, Generation, WorldEpoch, MatchMid);
                            sectorTurretEpoch = WorldEpoch;
                        }
                        // A k/sp/rem/add in this same accepted e frame can retire the
                        // actor: never draw a detached or previous-life damage popup.
                        DamageNumbers.Prune(this, now);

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
                        && m["sp"]?.Type == JTokenType.Integer && WireInteger(m["sp"]) == Predictor.Spawn
                        && Salvage.Start(m, Generation, WorldEpoch, MatchMid, Predictor.Spawn, Salvage.RequestedId, now))
                        hackRequestedAt = double.NegativeInfinity;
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
                            // The current private actor/course is captured BEFORE the
                            // accepted transition; never infer success from a null gate
                            // center message or a reused LastMessage.
                            RemoteShip raceActor = Ships.TryGetValue(You, out var ownRace)
                                && IsAdmittedOwnActor(ownRace)
                                && ReferenceEquals(Race.Track, World.RaceCourse) ? ownRace : null;
                            var result = Race.AcceptRace(m, now, raceRoundTripMilliseconds,
                                out var transition);
                            if (result != null) RaceMessageAccepted?.Invoke(result);
                            if (transition.HasValue && raceActor != null)
                            {
                                var cue = new AcceptedRaceCue(this, raceActor, World, transition.Value);
                                if (cue.Current(this))
                                    try { RaceTransitionAccepted?.Invoke(cue); }
                                    catch (Exception e) when (!(e is OutOfMemoryException))
                                    { /* optional audio cannot reject gameplay */ }
                            }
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
                    // A partial/error reply is not an inventory update. Ignore stale fits and
                    // capacities on exactly the same sequence boundary as Station.Accept.
                    if ((m["ok"] != null && !IsTrue(m["ok"])) || !(m["cargo"] is JObject)
                        || !(m["vault"] is JObject) || m["credits"]?.Type != JTokenType.Integer
                        || m["tradeSeq"]?.Type != JTokenType.Integer || (long)m["tradeSeq"] < Station.TradeSequence)
                        break;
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
                    ReadScoopHold(m);
                    break;
                case "prof":
                    Station.Accept(m);
                    if (Welcomed) { AcceptFullProfileFit(m["prof"], null); AcceptProfileLoss(m["prof"]); }
                    // Keep the shown callsign current after an in-game rename (server-authoritative prof).
                    if (Welcomed && m["prof"]?["callsign"]?.Type == JTokenType.String
                        && ((string)m["prof"]["callsign"]).Length > 0)
                        Callsign = (string)m["prof"]["callsign"];
                    break;
                case "pname":
                    if (NameSupported && NameRequired && Welcomed && Session.Connected
                        && Generation == Session.Generation && pendingPilotName != null)
                    {
                        string accepted;
                        var outcome = AccountNaming.FromAcceptedFrame(m, expectedAccountUser,
                            pendingPilotName, out accepted);
                        if (outcome != AccountNameOutcome.None)
                        {
                            pendingPilotName = null;
                            if (outcome == AccountNameOutcome.Named)
                            {
                                NameConfirmed = true;
                                NameRequired = false;
                                Callsign = accepted;
                                AcceptFullProfileFit(m["prof"], null);
                                if (initialSectorDeferred)
                                {
                                    initialSectorDeferred = false;
                                    BeginInitialSector();
                                }
                            }
                            PilotNameAccepted?.Invoke(outcome);
                        }
                    }
                    else if (NameSupported && !NameRequired && Welcomed && Session.Connected
                        && Generation == Session.Generation && m["ok"]?.Type == JTokenType.Boolean)
                    {
                        if ((bool)m["ok"])
                        {
                            bool acctOk = expectedAccountUser == null
                                || m["acct"]?["user"]?.Type == JTokenType.String
                                && (string)m["acct"]["user"] == expectedAccountUser;
                            if (acctOk && m["prof"] is JObject acceptedProf)
                            {
                                AcceptFullProfileFit(acceptedProf, null);
                                if (acceptedProf["callsign"]?.Type == JTokenType.String
                                    && ((string)acceptedProf["callsign"]).Length > 0)
                                    Callsign = (string)acceptedProf["callsign"];
                            }
                        }
                        else
                        {
                            string err = m["err"]?.Type == JTokenType.String
                                ? MenuParity.Plain((string)m["err"], 160) : "";
                            if (string.IsNullOrEmpty(err)) err = "Could not change pilot name.";
                            Note = err;
                            NoticeAccepted?.Invoke(err, false, sourceNoticeMatch, now);
                            PilotRenameRefused?.Invoke(err);
                        }
                    }
                    break;

                case "tutdone":
                    if (TutorialSupported && Sector == "tut" && Tutorial.Finishing
                        && Session.Connected && Generation == Session.Generation
                        && m["ok"]?.Type == JTokenType.Boolean)
                    {
                        bool ok = (bool)m["ok"];
                        if (ok && m["prof"] is JObject accepted
                            && accepted["tutDone"]?.Type == JTokenType.Boolean && (bool)accepted["tutDone"]
                            && accepted["tutOffer"]?.Type == JTokenType.Boolean && !(bool)accepted["tutOffer"])
                        {
                            Station.Accept(new JObject { ["t"] = "prof", ["prof"] = accepted.DeepClone() });
                            AcceptFullProfileFit(accepted, null);
                            Tutorial.Response(true);
                            tutorialReturnHub = true;
                            Session.Send(new JObject { ["t"] = "leave", ["mid"] = MatchMid });
                        }
                        else Tutorial.Response(false);
                    }
                    break;
                case "dockMarket":
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                        Station.Accept(m);
                    break;
                case "orderBook":
                case "cdone":
                    Station.Accept(m);
                    break;
                case "liveryEquipped":
                    Station.Accept(m);
                    if (Welcomed && Session.Connected && Generation == Session.Generation
                        && Station.Supported && m["error"] == null)
                        acceptedAccountEquippedLivery = Station.EquippedLivery;
                    break;
                case "testerLiveries":
                    // Source server.js reconcileTesterLiveries sends owned after welcome. The
                    // added names are advisory and NEVER a substitute for accepted owned IDs.
                    if (Welcomed && Session.Connected && Generation == Session.Generation
                        && Station.Supported && expectedAccountUser != null)
                        acceptedTesterLiveries = ValidateAccountLiveries(m["owned"]);
                    // Advisory notice only: the added names never change ownership.
                    if (Welcomed && Session.Connected && Generation == Session.Generation
                        && m["added"] is JArray addedLiveries && addedLiveries.Count > 0
                        && !(CompetitiveSupported && CompetitiveMatchState.Arena(Sector)))
                    {
                        var addedNames = new System.Collections.Generic.List<string>();
                        foreach (var name in addedLiveries)
                            if (name.Type == JTokenType.String) addedNames.Add((string)name);
                        if (addedNames.Count > 0)
                            NoticeAccepted?.Invoke("Tester livery earned: " + string.Join(", ", addedNames),
                                false, sourceNoticeMatch, now);
                    }
                    break;
                case "note":
                    Station.Accept(m);
                    Note = (string)m["msg"];
                    if (m["unstuck"]?.Type == JTokenType.Boolean && (bool)m["unstuck"]
                        && m["mid"]?.Type == JTokenType.Integer && WireInteger(m["mid"]) == matchMid
                        && m["msg"]?.Type == JTokenType.String)
                        SetUnstuckFeedback((string)m["msg"]);
                    if (CompetitiveSupported && Welcomed && Playing && IsFreeFlightSector(Sector)
                        && World.Ready && Session.Connected && Generation == Session.Generation)
                        Matches.RefusePending(Note, Generation, WorldEpoch, matchMid);
                    else if (CompetitiveSupported && Welcomed && !Playing && !LocalAlive
                        && Matches.Finished != null
                        && (Matches.Finished.Mode == "solo" || Matches.Finished.Trial != null)
                        && Matches.FinishedMid == matchMid
                        && resultActionSent && World.Ready && Session.Connected
                        && Generation == Session.Generation && Note != null
                        && (Note == "Choose a pilot name first."
                            || Matches.Finished.Mode == "solo"
                                && (Note == "Leave your party to search for ranked 1v1."
                                    || Note == "Your party leader starts matches."
                                    || Note == "Everyone in the party has to be out of matches first."
                                    || Note == "Ranked takes parties of up to 5.")
                            || Matches.Finished.Trial != null
                                && (Note == "Choose a catalog ship to start a trial."
                                    || Note == "Return to the Hub to try a ship."
                                    || Note == "Leave your party to start a private ship trial.")))
                        resultActionSent = false;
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
                    if (hasLoss || m["msg"] != null && (m["msg"].Type == JTokenType.Null
                        || m["msg"].Type == JTokenType.String))
                        NoticeAccepted?.Invoke(Note, hasLoss,
                            sourceNoticeMatch, now);
                    break;
                case "lobby":
                    // Original lobby/offer frames carry no MID. Never import them from a prior
                    // Hub or after leave/end before the next accepted Hub match and self ACK.
                    // The pilot count is connection-wide, so it is read before that gate.
                    if (Welcomed && Session.Connected && Generation == Session.Generation)
                        AcceptOnlineCount(m["online"]);
                    if (CompetitiveSupported && Welcomed && Playing && IsFreeFlightSector(Sector)
                        && !Matches.InMatch && Matches.Finished == null
                        && World.Ready && Session.Connected && Generation == Session.Generation)
                    {
                        Matches.Lobby(m);
                        Matches.AcknowledgeLobby(m, Generation, WorldEpoch, matchMid);
                    }
                    else if (CompetitiveSupported && Welcomed && !Playing && !LocalAlive
                        && Matches.Finished?.Mode == "solo" && Matches.FinishedMid == matchMid
                        && resultActionSent && (string)m["mode"] == "solo"
                        && World.Ready && Session.Connected && Generation == Session.Generation
                        && Matches.LobbyFromSoloResult(m))
                    {
                        resultActionSent = false;
                        outsideSoloQueueActive = true;
                        Matches.AcknowledgeLobby(m, Generation, WorldEpoch, matchMid);
                    }
                    else if (CompetitiveSupported && Welcomed && !Playing && !LocalAlive
                        && outsideSoloQueueActive && !Matches.InMatch && Matches.Finished == null
                        && World.Ready && Session.Connected && Generation == Session.Generation)
                    {
                        Matches.Lobby(m);
                        Matches.AcknowledgeLobby(m, Generation, WorldEpoch, matchMid);
                        if (!Matches.Queued) outsideSoloQueueActive = false;
                    }
                    break;
                case "dueloffer":
                    if (CompetitiveSupported && Welcomed && Playing && LocalAlive && Sector == "hub"
                        && World.Ready && Session.Connected && Generation == Session.Generation)
                    {
                        var previousChallenge = Matches.Challenge;
                        Matches.Duel(m);
                        Matches.AcknowledgeDuel(m, previousChallenge, Generation, WorldEpoch, matchMid);
                    }
                    break;
                case "end":
                    if (!CompetitiveSupported || !Matches.End(m, Generation, WorldEpoch)) break;
                    outsideSoloQueueActive = false;
                    sourceNoticeMatch = false;
                    ClearWorldPresentation();
                    ClearOwnGun();
                    Playing = false;
                    LocalAlive = false;
                    Death.Reset(); Haptics.Clear(); Skills.Reset(null, false); SkillEdges.Clear();
                    Combat.Clear(); DamageNumbers.Clear(); ImpactSounds.Clear(); Fishing.Reset();
                    Threat.Reset();
                    batch.Clear();
                    Station.LeaveDock();
                    if (Welcomed) { Station.Accept(new JObject { ["t"] = "prof", ["prof"] = m["prof"] });
                        AcceptFullProfileFit(m["prof"], null); AcceptProfileLoss(m["prof"]); }
                    break;
                case "left":
                    ClearWorldPresentation();
                    ClearOwnGun();
                    // The original tutorial's 900-second expiry sends only left (no over or
                    // Hub join). Remember the accepted lesson before clearing its local state;
                    // an explicit Finish/Skip already set tutorialReturnHub instead.
                    bool returnFromTutorial = TutorialSupported && Welcomed && !Fatal
                        && Sector == "tut" && World != null && World.AllowTutorial
                        && matchMid >= 0 && (Tutorial.Active || tutorialReturnHub)
                        && Session.Connected && Generation == Session.Generation;
                    // Accepted Hub sounds are sealed after this full left frame; no speculative playback.
                    JToken leftError = m["error"];
                    bool leftErrored = leftError != null && leftError.Type != JTokenType.Null
                        && (leftError.Type != JTokenType.Boolean || (bool)leftError)
                        && (leftError.Type != JTokenType.String || ((string)leftError).Length != 0)
                        && (leftError.Type != JTokenType.Integer && leftError.Type != JTokenType.Float
                            || (double)leftError != 0);
                    if (leftErrored)
                        NoticeAccepted?.Invoke("The match hit a server error and was closed.", false, sourceNoticeMatch, now);
                    Matches.Abandon();                    sourceNoticeMatch = false; outsideSoloQueueActive = false;
                    hackRequestedAt = double.NegativeInfinity;
                    InvalidateRemoteMotion();
                    if (Welcomed && m["prof"] is JObject leftProf && leftProf.Count > 0)
                        Station.Accept(new JObject { ["t"] = "prof", ["prof"] = leftProf });
                    if (Welcomed) { AcceptFullProfileFit(m["prof"], null); AcceptProfileLoss(m["prof"]); }
                    Skills.Reset(null, false);
                    SkillEdges.Clear();
                    Death.Reset();
                    Haptics.Clear();
                    Weapons.Reset();
                    Combat.Clear();
                    Threat.Reset();
                    DamageNumbers.Clear();
                    revealedDecoys.Clear();
                    decoyEpoch = 0;
                    decoyMid = 0;
                    Predictor.WinchLoad = null;
                    Predictor.WinchArm = 0;
                    LocalAlive = false;
                    Playing = false;
                    Social.ChangeSector();
                    ActiveWorldEvent = null;
                    MetaEventState = null;
                    Fishing.Reset();
                    Tutorial.Reset();
                    tutorialCountdownOver = false;
                    ClearRimWarning();
                    tutorialReturnHub = false;
                    if (returnFromTutorial)
                        Session.Send(new JObject { ["t"] = "sector", ["s"] = "hub" });
                    Note = leftErrored ? "The match hit a server error and was closed." : "Left flight";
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

        public bool SendGuild(string op, JObject extra = null)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation
                || string.IsNullOrWhiteSpace(op))
                return false;
            var wire = extra != null ? (JObject)extra.DeepClone() : new JObject();
            wire["t"] = "guild";
            wire["op"] = op.Trim();
            Session.Send(wire);
            return true;
        }

        public bool SendQuest(string op, string id = null)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation
                || string.IsNullOrWhiteSpace(op))
                return false;
            var wire = new JObject { ["t"] = "quest", ["op"] = op.Trim() };
            if (!string.IsNullOrWhiteSpace(id))
                wire["id"] = id.Trim();
            Session.Send(wire);
            return true;
        }

        public bool SendWorldEventClaim(string eventId)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation
                || string.IsNullOrWhiteSpace(eventId))
                return false;
            Session.Send(new JObject { ["t"] = "worldEvent", ["op"] = "claim", ["eventId"] = eventId.Trim() });
            return true;
        }

        void AcceptMmoChat(JObject m)
        {
            if (m == null) return;
            var batch = m["history"] as JArray ?? m["messages"] as JArray;
            if (batch != null)
            {
                foreach (var item in batch)
                {
                    if (item is JObject entry)
                        AppendMmoChatEntry(entry);
                }
                return;
            }
            if (m["message"] is JObject single)
            {
                AppendMmoChatEntry(single);
                return;
            }
            if (m["text"] != null)
                AppendMmoChatEntry(m);
        }

        void AppendMmoChatEntry(JObject entry)
        {
            if (entry == null) return;
            string id = entry["id"]?.Type == JTokenType.String ? (string)entry["id"] : null;
            if (!string.IsNullOrEmpty(id))
            {
                for (int i = 0; i < MmoChatLog.Count; i++)
                {
                    if (string.Equals((string)MmoChatLog[i]["id"], id, StringComparison.Ordinal))
                        return;
                }
            }
            MmoChatLog.Add((JObject)entry.DeepClone());
            while (MmoChatLog.Count > 60)
                MmoChatLog.RemoveAt(0);
        }

        public bool SendContract(string op, JObject extra = null)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation
                || string.IsNullOrWhiteSpace(op))
                return false;
            var wire = extra != null ? (JObject)extra.DeepClone() : new JObject();
            wire["t"] = "contract";
            wire["op"] = op.Trim();
            Session.Send(wire);
            return true;
        }

        public bool SendStarMapRequest()
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation)
                return false;
            Session.Send(new JObject { ["t"] = "starmap", ["op"] = "snapshot" });
            return true;
        }

        public bool SendRolesRequest()
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation)
                return false;
            Session.Send(new JObject { ["t"] = "roles", ["op"] = "snapshot" });
            return true;
        }

        void AddLootToast(LootToast toast, double now)
        {
            if (toast == null) return;
            for (int i = RecentLootToasts.Count - 1; i >= 0; i--)
            {
                if (RecentLootToasts[i].ExpiresAt <= now)
                    RecentLootToasts.RemoveAt(i);
            }
            RecentLootToasts.Add(toast);
            while (RecentLootToasts.Count > 8)
                RecentLootToasts.RemoveAt(0);
        }

        public bool SendGear(string op, JObject extra = null)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation
                || string.IsNullOrWhiteSpace(op))
                return false;
            var wire = extra != null ? (JObject)extra.DeepClone() : new JObject();
            wire["t"] = "gear";
            wire["op"] = op.Trim();
            Session.Send(wire);
            return true;
        }

        public void SendBio(string action, JObject extra = null)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation
                || string.IsNullOrWhiteSpace(action))
                return;
            var wire = extra != null ? (JObject)extra.DeepClone() : new JObject();
            wire["t"] = "bio";
            wire["action"] = action.Trim();
            wire["mid"] = MatchMid;
            wire["revision"] = (long?)BioState?["revision"] ?? -1;
            if (action == "cook" || action == "compostFish") wire["stockId"] = (string)BioState?["stockId"];
            Session.Send(wire);
        }

        public void UseTacticalConsumable(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return;
            SendBio("useConsumable", new JObject { ["itemId"] = itemId });
        }

        static bool IsTrue(JToken value) => value?.Type == JTokenType.Boolean && (bool)value;

        // Only accept a complete pair; never sum combined Bio stock or predict a bonus.
        void ReadScoopHold(JObject source)
        {
            int? used = TypedHudHealth(source["used"]), cap = TypedHudHealth(source["cap"]);
            if (!(used >= 0 && cap > 0)) return;
            ScoopHoldFull = used >= cap;
            ScoopHoldText = "Hold " + used + "/" + cap
                + (ScoopHoldFull ? " · Full · Dock at Hub" : " · " + (cap - used) + " free");
        }

        // Keep the retained ration receiver's replace-not-merge contract. Rate-limit and
        // error notices can arrive without a snapshot and must not erase stock or reset timers.
        bool AdmitBioSnapshot(JObject m, double now)
        {
            if (!Welcomed || !Session.Connected || Generation != Session.Generation) return false;
            if (m["note"] != null && m["note"].Type != JTokenType.String && m["note"].Type != JTokenType.Null)
                return false;
            if (!(m["stock"] is JObject) || !(m["cds"] is JObject) || !(m["plots"] is JArray))
            {
                if (m["note"]?.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)m["note"]))
                {
                    BioNotice = GearNotice = (string)m["note"];
                    BioNoticeUntil = GearNoticeUntil = now + 4.5;
                }
                return false;
            }
            if (!(m["skimmed"] is JObject skim)) return true;
            if (!IsTrue(m["ok"]) || !(TypedHudHealth(skim["qty"]) > 0)
                || skim["gasName"]?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)skim["gasName"])
                || (skim["scoopName"] != null && skim["scoopName"].Type != JTokenType.String)
                || (skim["scoopRarity"] != null && skim["scoopRarity"].Type != JTokenType.String))
                return false;
            LastSkimmedGas = (string)skim["gasName"];
            string seedId = skim["seedId"]?.Type == JTokenType.String ? (string)skim["seedId"] : null;
            LastSkimmedSeed = seedId != null && seedId.StartsWith("seed_", StringComparison.Ordinal)
                && CargoCatalogNames.TryGetValue(seedId, out string seed) ? "+1 " + seed : null;
            ReadScoopHold(skim);
            return true;
        }

        public bool ScoopFlight => Playing && LocalAlive && !ServerParked && World != null && World.Ready
            && (Sector == "haven" || Sector == "quarry" || Sector == "abyss" || Sector == "drift"
                || Sector == "foundry" || Sector == "reach" || Sector == "rim" || Sector == "crucible");

        // Both the approach marker and the in-cloud prompt use the same streamed name.
        // Legacy worlds only carried geometry; they awarded a single gas per sector.
        public bool TryScoopCloud(JToken token, out V3 center, out double radius, out string gasName)
        {
            center = default; radius = 0; gasName = null;
            if (!(token is JObject cloud) || !(cloud["p"] is JArray p) || p.Count != 3
                || !(MotionVector(p) is V3 position) || !(MotionNumber(cloud["r"]) is double r) || r <= 0)
                return false;
            center = position;
            radius = r;
            if (cloud["gasName"]?.Type == JTokenType.String) gasName = (string)cloud["gasName"];
            if (string.IsNullOrWhiteSpace(gasName))
                gasName = Sector == "abyss" ? "Velvet Mist"
                    : Sector == "drift" ? "Amber Plasma"
                    : Sector == "foundry" ? "Solar Gas"
                    : Sector == "reach" ? "Aether Fume"
                    : (Sector == "rim" || Sector == "crucible") ? "Void Condensate"
                    : "Ion Vapor";
            return true;
        }

        public bool IsInsideGasCloud(out string gasName)
        {
            gasName = null;
            if (!ScoopFlight || World.Clouds == null) return false;
            // Match gasAt: first containing cloud in server order, strictly inside its radius.
            var pos = Predictor.State.Position;
            for (int i = 0; i < World.Clouds.Count; i++)
            {
                if (!TryScoopCloud(World.Clouds[i], out var center, out double r, out string name)) continue;
                var delta = pos - center;
                if (delta.Dot(delta) < r * r)
                {
                    gasName = name;
                    return true;
                }
            }
            return false;
        }

        public void SendHealing(string op, JObject extra = null)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation
                || string.IsNullOrWhiteSpace(op))
                return;
            var wire = extra != null ? (JObject)extra.DeepClone() : new JObject();
            wire["t"] = "healing";
            wire["op"] = op.Trim();
            Session.Send(wire);
        }

        public bool SendProgressionRequest()
        {
            return SendProgressionOp("snapshot");
        }

        public bool SendProgressionOp(string op, JObject extra = null)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation)
                return false;
            var msg = extra != null ? (JObject)extra.DeepClone() : new JObject();
            msg["t"] = "progression";
            msg["op"] = string.IsNullOrEmpty(op) ? "snapshot" : op;
            Session.Send(msg);
            return true;
        }

        void AcceptGearNotice(JObject m, double now)
        {
            if (m == null) return;
            if (m["error"]?.Type == JTokenType.String && !string.IsNullOrEmpty((string)m["error"]))
            {
                GearNotice = (string)m["error"];
                GearNoticeUntil = now + 4.5;
            }
            else if (m["notice"]?.Type == JTokenType.String && !string.IsNullOrEmpty((string)m["notice"]))
            {
                GearNotice = (string)m["notice"];
                GearNoticeUntil = now + 4.5;
            }
        }

        public bool SendMetaEventRequest()
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation)
                return false;
            Session.Send(new JObject { ["t"] = "metaEvent", ["op"] = "snapshot" });
            return true;
        }

        public bool SendWvw(string op, JObject extra = null)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation
                || string.IsNullOrWhiteSpace(op))
                return false;
            var wire = extra != null ? (JObject)extra.DeepClone() : new JObject();
            wire["t"] = "wvw";
            wire["op"] = op.Trim();
            Session.Send(wire);
            return true;
        }

        public bool SendInstances(string op, JObject extra = null)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation
                || string.IsNullOrWhiteSpace(op))
                return false;
            var wire = extra != null ? (JObject)extra.DeepClone() : new JObject();
            wire["t"] = "instances";
            wire["op"] = op.Trim();
            Session.Send(wire);
            return true;
        }

        public bool SendGearExchange(string op, JObject extra = null)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation
                || string.IsNullOrWhiteSpace(op))
                return false;
            var wire = extra != null ? (JObject)extra.DeepClone() : new JObject();
            wire["t"] = "gearExchange";
            wire["op"] = op.Trim();
            Session.Send(wire);
            return true;
        }

        public bool SendGuildHall(string op, JObject extra = null)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation
                || string.IsNullOrWhiteSpace(op))
                return false;
            var wire = extra != null ? (JObject)extra.DeepClone() : new JObject();
            wire["t"] = "guildHall";
            wire["op"] = op.Trim();
            Session.Send(wire);
            return true;
        }

        public bool SendMmoLeaderboardRequest()
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation)
                return false;
            Session.Send(new JObject { ["t"] = "mmoLeaderboard", ["op"] = "snapshot" });
            return true;
        }

        public bool SendDirectTrade(string op, JObject extra = null)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation
                || string.IsNullOrWhiteSpace(op))
                return false;
            var wire = extra != null ? (JObject)extra.DeepClone() : new JObject();
            wire["t"] = "directTrade";
            wire["op"] = op.Trim();
            Session.Send(wire);
            return true;
        }

        public bool SendInspect(string pid)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation
                || string.IsNullOrWhiteSpace(pid))
                return false;
            string clean = pid.Trim();
            Session.Send(new JObject
            {
                ["t"] = "inspect",
                ["pid"] = clean,
                ["targetPilotId"] = clean,
                ["callsign"] = clean,
            });
            return true;
        }

        public bool SendMmoChat(string channel, string text)
        {
            if (!Welcomed || Fatal || !Session.Connected || Generation != Session.Generation
                || string.IsNullOrWhiteSpace(channel) || string.IsNullOrWhiteSpace(text))
                return false;
            Session.Send(new JObject
            {
                ["t"] = "mmoChat",
                ["op"] = "send",
                ["channel"] = channel.Trim().ToLowerInvariant(),
                ["text"] = text.Trim(),
            });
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
            // Provide VerifiedFitCatalog labels whenever Station is supported so new catalog additions
            // never silently disable fitted fishing rigs or mining lasers.
            var labels = Station.Supported ? VerifiedFitCatalog.Labels : null;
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
            if (actor.ScopeSpawn != spawn) ForgetActorPresentation(actor);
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
                PilotLook = PilotStyle.Look(j),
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
            if (Ships.TryGetValue(s.Id, out var replaced))
            { ForgetActorPresentation(replaced); InvalidateRemoteMotion(replaced); }
            Ships[s.Id] = s;
            if (s.Id == You)
            {
                // Preserve legacy parsing/lifecycle, but bind only a known typed registration.
                ownScopeActor = j["id"]?.Type == JTokenType.Integer
                    && j["sp"]?.Type == JTokenType.Integer && s.ScopeSpawn >= 0 ? s : null;
                ownScopeWorld = ownScopeActor != null ? World : null;
            }
            if (s.Id == You)
            {
                AcceptOwnGunShip(s, j["lo"], j["up"]);
                Skills.Reset(s.Hull, LocalAlive);
                SkillEdges.Clear();
                Predictor.WinchArm = WinchArmOf(s.Mount);
            }
        }

        // Strict consumed-field parsing; no coercion of strings/bools into seconds.
        // Presentation only: current selected target id when it is a visible, living, engine-on remote ship (else 0).
        public int HomingTargetAtFire()
        {
            int id = 0;
            // Browser rockets home on the server lock (s.lk); fall back to the picker target.
            try { id = Threat.OwnLock > 0 && HomingVisible(Threat.OwnLock) ? Threat.OwnLock : TargetForWire?.Invoke() ?? 0; } catch (Exception) { return 0; }
            return id > 0 && id != You && HomingVisible(id) ? id : 0;
        }
        bool HomingVisible(int id) => Ships.TryGetValue(id, out var s) && !s.Hidden && s.SnapshotFlags.HasValue
            && (s.SnapshotFlags.Value & 1) != 0 && (s.SnapshotFlags.Value & 4096) == 0;
        public V3? HomingTargetPose(int id, double localSeconds) =>
            HomingVisible(id) && TryRemotePose(id, localSeconds, out var pose) ? pose.P : (V3?)null;

        public static double? ReadRemoteThrottle(JArray row)
        {
            if (row == null || row.Count <= 14) return null;
            var t = row[14];
            if (t == null || (t.Type != JTokenType.Float && t.Type != JTokenType.Integer)) return null;
            double v = (double)t;
            return double.IsNaN(v) || double.IsInfinity(v) || v < 0 || v > 1 ? (double?)null : v;
        }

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
                    || !IsFreeFlightSector(Sector)
                    || World.Edits.WorldEpoch != WorldEpoch || World.Edits.MatchId != MatchMid
                    || World.DeclaredBodyCount != World.Bodies.Count
                    || (Sector != "hub" && World.Edits.FieldCount == 0)
                    || !Ships.TryGetValue(You, out var self) || self.Hidden
                    || !ReferenceEquals(self, ownScopeActor) || self.ScopeGeneration != Generation || self.ScopeMid != MatchMid
                    || self.ScopeWorldEpoch != WorldEpoch || self.ScopeSpawn != Predictor.Spawn)
                    return false;
                var tool = fitted.Get("tool");
                return fitted.HasAcceptedProfile && tool != null
                    && Qub3.Native.Proposed.MiningAdapter.SourceMiningCatalog.IsMiningTool(tool.Id);
            }
        }

        // Only actual admitted local owner and server fit authorize tool32. A received
        // line/bite/receipt is never an input permission or an authoritative outcome.
        // Wreck visuals survive local death; hacking input additionally needs the admitted
        // own living actor. Neither an old MID nor a detached same-number spawn can act.
        bool SalvageBodiesIntact()
        {
            var bodies = World.Bodies;
            if (World.DeclaredBodyCount != bodies.Count) return false;
            for (int i = 0; i < bodies.Count; i++)
            {
                var body = bodies[i];
                if (body == null || body.Id != i || !body.OwnedBy(World)) return false;
            }
            return true;
        }
        public bool SalvageWorldCurrent() => SalvageSupported && Playing && Session.Connected
            && Sector != "hub" && Generation == Session.Generation && World.Ready
            && World.StrictSector && World.Edits.Ready && World.Edits.WorldEpoch == WorldEpoch
            && World.Edits.MatchId == MatchMid && MatchMid >= 0
            && ReferenceEquals(Predictor.World, World)
            && SalvageBodiesIntact() && World.Edits.FieldCount > 0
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
            double now = Clock.Milliseconds / 1000.0;
            if (Salvage.RequestedId >= 0)
            {
                if (now - hackRequestedAt < 5.0) return false;
                Salvage.Abort();
                hackRequestedAt = double.NegativeInfinity;
            }
            double distance = (target.Position - Predictor.State.Position).Length;
            if (target.Own) { Salvage.Hint("That is your own wreck: fly through it to recover your cargo."); return false; }
            if (distance > 45) { Salvage.Hint("Get within 45 m to hack it"); return false; }
            Salvage.RequestedHack(target.Id);
            hackRequestedAt = now;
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
            hackRequestedAt = double.NegativeInfinity;
            return send;
        }

        public bool FishingScopeCurrent() => FishingSupported && Playing && Session.Connected
            && (Sector == "quarry" || Sector == "haven" || Sector == "abyss" || Sector == "drift" || Sector == "foundry" || Sector == "reach" || Sector == "rim")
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
                return fitted.HasAcceptedProfile && tool != null
                    && tool.Id != null && FishingPolicy.FishingCatalog.RigByCraftId.TryGetValue(tool.Id, out bool rig) && rig;
            }
        }

        public bool FishingInputAllowed => FishingScopeCurrent() && FishingRigFitted;

        public string FittedFuelScoopId
        {
            get
            {
                var tool = fitted.Get("tool");
                if (fitted.HasAcceptedProfile && tool != null
                    && Qub3.Native.Proposed.MiningAdapter.SourceMiningCatalog.IsFuelScoop(tool.Id))
                    return tool.Id;
                return null;
            }
        }

        public bool FuelScoopFitted => FittedFuelScoopId != null;

        public int FittedFuelScoopTier
        {
            get
            {
                string id = FittedFuelScoopId;
                if (string.IsNullOrEmpty(id)) return 0;
                if (id == "scoop5") return 5;
                if (id == "scoop4") return 4;
                if (id == "scoop3") return 3;
                if (id == "scoop2") return 2;
                return 1;
            }
        }

        // A previous tool's Bio summary can outlive a refit; JSON null means no scoop.
        JObject FittedScoopSummary => BioState?["scoop"] is JObject scoop
            && scoop["id"]?.Type == JTokenType.String && (string)scoop["id"] == FittedFuelScoopId ? scoop : null;

        public string FittedFuelScoopRarity
        {
            get
            {
                string id = FittedFuelScoopId;
                if (string.IsNullOrEmpty(id)) return null;
                JToken rarity = FittedScoopSummary?["rarity"];
                if (rarity?.Type == JTokenType.String && !string.IsNullOrEmpty((string)rarity)) return (string)rarity;
                var rarities = Station.Profile?["toolRarities"] as JObject;
                string profRar = rarities?[id]?.Type == JTokenType.String ? (string)rarities[id] : null;
                return !string.IsNullOrEmpty(profRar) ? profRar : "common";
            }
        }

        public double FuelScoopIntervalSec
        {
            get
            {
                int? bioCd = TypedHudHealth(FittedScoopSummary?["cdMs"]);
                if (bioCd.HasValue && bioCd.Value >= 380)
                    return (bioCd.Value + 20) / 1000.0;
                int t = FittedFuelScoopTier;
                double baseMs = t == 5 ? 560 : t == 4 ? 680 : t == 3 ? 800 : t == 2 ? 920 : 1050;
                string r = (FittedFuelScoopRarity ?? "common").ToLowerInvariant();
                double cdMult = r == "unique" ? 0.75 : (r == "legendary" || r == "ascended") ? 0.78 : r == "exotic" ? 0.85 : r == "rare" ? 0.91 : r == "uncommon" ? 0.96 : 1.0;
                return Math.Max(0.40, (baseMs * cdMult + 20.0) / 1000.0);
            }
        }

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
            if (type == "fishKeep") Fishing.ClearOfferedTag();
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
            if (Sector == "tut" && Tutorial.Active) Tutorial.ObserveBrake(command.Brake);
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
            bool inSectorAndAlive = Welcomed && Playing && !Fatal && LocalAlive
                && !string.IsNullOrEmpty(Sector) && !CompetitiveMatchState.Arena(Sector)
                && Generation == Session.Generation;
            if (!inSectorAndAlive && Station.IsMarketRequest(request)) return false;
            string op = request?["t"]?.Type == JTokenType.String ? (string)request["t"] : null;
            if ((op == "setPilot" || op == "equipDashboard")
                && (!NameConfirmed || !Station.PilotSupported || (!PilotSetupRequired && !(inSectorAndAlive && Docked))))
                return false;
            if (!Station.TryRequest(request, Docked, Session.Connected, now, out var wire, inSectorAndAlive, PilotSetupRequired))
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

        // Only the original match verbs reach Node; pending is local, scoped UI state.
        // An unanswered request can be retried ONCE by explicit action after 8 seconds;
        // no automatic resend, never a locally asserted queue, duel or rating.
        public bool MatchPendingCanRetry
        {
            get
            {
                bool inFreeSector = Playing && LocalAlive && IsFreeFlightSector(Sector)
                    && !Matches.InMatch && Matches.Finished == null;
                bool inHub = inFreeSector && Sector == "hub";
                bool outsideSoloCancel = outsideSoloQueueActive && !Playing && !LocalAlive && !Matches.InMatch
                    && !Matches.Leaving && Matches.Finished == null && Matches.Queued && Matches.QueueMode == "solo"
                    && Matches.PendingAction == "cancel";
                if (!CompetitiveSupported || !Welcomed || Fatal || !Session.Connected
                    || !World.Ready || Generation != Session.Generation
                    || !(inFreeSector || outsideSoloCancel)
                    || !Matches.CanRetryPending(Generation, WorldEpoch, matchMid, Clock.Milliseconds / 1000.0))
                    return false;
                switch (Matches.PendingAction)
                {
                    case "queue": return inFreeSector && !Matches.Queued;
                    case "practice": return inHub && !Matches.Queued;
                    case "cancel": return (inFreeSector || outsideSoloCancel) && Matches.Queued;
                    case "duelchallenge": return inHub && !Matches.Queued && Matches.Challenge == null
                        && Ships.TryGetValue(Matches.PendingPilot, out var target)
                        && target.Id != You && target.Human == true && target.Name == Matches.PendingTargetName
                        && (target.SnapshotFlags.GetValueOrDefault() & 1) != 0;
                    case "duelaccept": case "duelcancel": return inHub && !Matches.Queued
                        && Matches.Challenge?.Id == Matches.PendingOfferId;
                    default: return false;
                }
            }
        }
        public bool CanRequestUnstuck => SectorTravelSupported && Welcomed && Playing && LocalAlive
            && !Fatal && Session.Connected && World.Ready && Generation == Session.Generation
            && matchMid >= 0 && !Matches.InMatch && Matches.Finished == null
            && !Matches.Queued && Matches.PendingAction == null
            && (Sector == "greenhouse" || IsFreeFlightSector(Sector)
                && Sector != "rim" && Sector != "crucible" && Sector != "strike");

        public bool RequestUnstuck()
        {
            if (!CanRequestUnstuck) return false;
            SetUnstuckFeedback("Recovery requested…");
            Session.Send(new JObject { ["t"] = "unstuck", ["mid"] = matchMid });
            return true;
        }

        public bool MatchControl(string action, string mode = null, int pilot = 0, double? requestNow = null)
        {
            if (!CompetitiveSupported || !Welcomed || Fatal || !Session.Connected
                || !World.Ready || Generation != Session.Generation
                || string.IsNullOrEmpty(Callsign) || matchMid < 0) return false;
            if (action == "leave")
            {
                if (!Playing || Matches.Leaving || !Matches.Current(Generation, WorldEpoch, matchMid)) return false;
                Session.Send(new JObject { ["t"] = "leave", ["mid"] = matchMid });
                Matches.RequestLeave();
                batch.Clear(); Playing = false; LocalAlive = false;
                return true;
            }
            bool outsideSoloCancel = outsideSoloQueueActive && !Playing && !LocalAlive && !Matches.InMatch
                && !Matches.Leaving && Matches.Finished == null && Matches.Queued && Matches.QueueMode == "solo"
                && (action == "cancel" || action == "retry" && Matches.PendingAction == "cancel");
            if (!outsideSoloCancel && (!Playing || !LocalAlive)) return false;
            if (!outsideSoloCancel && (Matches.InMatch || Matches.Finished != null || !IsFreeFlightSector(Sector))) return false;
            double now = requestNow ?? Clock.Milliseconds / 1000.0;
            bool retry = action == "retry";
            if (retry)
            {
                if (!Matches.CanRetryPending(Generation, WorldEpoch, matchMid, now)) return false;
                action = Matches.PendingAction; mode = Matches.PendingMode; pilot = Matches.PendingPilot;
            }
            else if (Matches.PendingAction != null) return false;
            if (!outsideSoloCancel && Sector != "hub" && action != "queue" && action != "cancel") return false;
            JObject request;
            string offerId = null, targetName = null;
            if (action == "queue" && !Matches.Queued
                && (mode == "tdm" || mode == "dom" || mode == "any" || mode == "solo")
                || action == "practice" && !Matches.Queued
                && (mode == "tdm" || mode == "dom"))
                request = new JObject { ["t"] = action, ["mode"] = mode };
            else if (action == "cancel" && Matches.Queued)
                request = new JObject { ["t"] = "cancel" };
            else if (action == "duelchallenge" && pilot > 0 && !Matches.Queued && Matches.Challenge == null
                && Ships.TryGetValue(pilot, out var target) && target.Id != You
                && target.Human == true && !string.IsNullOrEmpty(target.Name)
                && (target.SnapshotFlags.GetValueOrDefault() & 1) != 0)
            {
                targetName = target.Name;
                request = new JObject { ["t"] = action, ["id"] = pilot };
            }
            else if ((action == "duelaccept" && Matches.Challenge?.Incoming == true
                || action == "duelcancel" && Matches.Challenge != null) && !Matches.Queued)
            {
                offerId = Matches.Challenge.Id;
                request = new JObject { ["t"] = action, ["id"] = offerId };
            }
            else return false;
            if (!Matches.MarkPending(action, mode, pilot, offerId, targetName, Callsign,
                Generation, WorldEpoch, matchMid, now, retry)) return false;
            Session.Send(request);
            return true;
        }

        // Local display state only; never a queued/admitted server fact.
        public bool MatchResultPending => resultActionSent && Matches.Finished != null;

        // Narrow post-result UI callback. The accepted end clears Playing and active
        // Matches.Mid; MatchControl must continue rejecting all finished results.
        // Node alone decides whether any replay/queue/sector request is admitted.
        public bool MatchResultAction(bool again, string selectedMode = null)
        {
            var state = Matches;
            if (!CompetitiveSupported || !Welcomed || Fatal || !Session.Connected
                || Generation != Session.Generation || string.IsNullOrEmpty(Callsign)
                || Playing || LocalAlive || !World.Ready || matchMid < 0
                || state.Finished == null || state.InMatch || state.Leaving
                || state.Generation != Generation || state.Epoch != WorldEpoch
                || state.FinishedMid != matchMid || Sector != state.Finished.Mode
                || resultActionSent) return false;
            var requests = MatchResultActions.Requests(state.Finished, again, selectedMode);
            if (!MatchResultActions.NativePermitted(requests, TrialSupported)) return false;
            resultActionSent = true; // IMGUI may draw/click again before an authoritative response.
            foreach (var request in requests) Session.Send(request);
            MatchResultActionAccepted?.Invoke(again);
            return true;
        }

        public void Reconnect()
        {
            SetUnstuckFeedback(null);
            outsideSoloQueueActive = false;
            hackRequestedAt = double.NegativeInfinity;
            lastRimLoss = null;
            lossPilotId = null;
            sourceNoticeMatch = false;
            Matches.Reset(Generation);
            InvalidateRemoteMotion();
            Playing = ConfirmedDock = false;
            ClearRimWarning();
            Station.Reset();
            acceptedTesterLiveries = null;
            acceptedAccountEquippedLivery = null;
            batch.Clear();
            Session.Reconnect();
        }
    }
}
