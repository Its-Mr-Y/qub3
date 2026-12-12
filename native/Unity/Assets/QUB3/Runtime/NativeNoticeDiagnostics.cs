#if DEVELOPMENT_BUILD || UNITY_EDITOR
#nullable enable
using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;

namespace Qub3.UnityClient
{
    // Opt-in, development-only accepted-fact observer. No wire data, scene traversal,
    // timer advancement, notice admission, input, simulation, or gameplay mutation.
    public readonly struct NativeNoticeBridgeFacts
    {
        public readonly bool Bound, Retired, SessionConnected, NotFatal, GenerationEqual,
            SessionGenerationEqual, MidEqual, EpochEqual, WorldReferenceEqual, ActorIdEqual,
            ActorScopeEqual, ActorReferenceEqual, DeathWriterAdmitted, CenterNonempty, CenterDestroyed;
        public readonly int BoundGeneration, BoundMid, BoundSpawn, ActorScopeSpawn;
        public readonly long BoundEpoch;
        public NativeNoticeBridgeFacts(bool bound, bool retired, int generation, int mid, long epoch,
            int spawn, int actorSpawn, bool connected, bool notFatal, bool genEqual,
            bool sessionGenEqual, bool midEqual, bool epochEqual, bool worldEqual, bool idEqual,
            bool actorScopeEqual, bool actorRefEqual, bool writer, bool center, bool destroyed)
        {
            Bound = bound; Retired = retired; BoundGeneration = generation; BoundMid = mid;
            BoundEpoch = epoch; BoundSpawn = spawn; ActorScopeSpawn = actorSpawn;
            SessionConnected = connected; NotFatal = notFatal; GenerationEqual = genEqual;
            SessionGenerationEqual = sessionGenEqual; MidEqual = midEqual; EpochEqual = epochEqual;
            WorldReferenceEqual = worldEqual; ActorIdEqual = idEqual;
            ActorScopeEqual = actorScopeEqual; ActorReferenceEqual = actorRefEqual;
            DeathWriterAdmitted = writer; CenterNonempty = center; CenterDestroyed = destroyed;
        }
        public bool Current => Bound && !Retired && SessionConnected && NotFatal && GenerationEqual
            && SessionGenerationEqual && MidEqual && EpochEqual && WorldReferenceEqual
            && ActorIdEqual && ActorScopeEqual && ActorReferenceEqual;
    }

    public sealed class NativeNoticeDiagnostics
    {
        // Fixed upper bound even across repeated matches/respawns. This observer never drops
        // the first dead GUI Repaint in favor of later frames; truncation is explicit.
        const int Limit = 128;
        readonly JObject?[] entries = new JObject?[Limit];
        readonly Game game;
        readonly NativeSourceNoticeBridge bridge;
        readonly string? directory;
        int count, omitted, matchOrdinal, ownM, ownK, ownDeadS, postDeadFrames,
            guiDeadFrames, lastPostFrame = -1, lastGuiFrame = -1, lastGuiResultFrame = -1;
        bool written, menu, settings, flightReady, hostFailed, stationOpen, riskOpen;
        int frame;
        double seconds;
        Snapshot prePump;
        bool hasPrePump;

        public NativeNoticeDiagnostics(Game game, NativeSourceNoticeBridge bridge, string? directory)
        {
            this.game = game ?? throw new ArgumentNullException(nameof(game));
            this.bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
            this.directory = directory;
        }

        readonly struct Snapshot
        {
            public readonly int Generation, SessionGeneration, Mid, PredictorSpawn, You,
                OwnActorScopeGeneration, OwnActorScopeMid, OwnActorScopeSpawn;
            public readonly long Epoch, OwnActorScopeEpoch;
            public readonly bool Connected, Fatal, Playing, WorldReady, LocalAlive, HasOwnActor,
                DeathAlive, HasShip, HasCountdown, KillerFactKnown, KillerPresent, Show;
            public readonly double? Countdown;
            public readonly string Killer;
            public readonly NativeNoticeBridgeFacts Bridge;
            public Snapshot(Game g, NativeSourceNoticeBridge b)
            {
                Generation = g.Generation; SessionGeneration = g.Session.Generation;
                Mid = g.MatchMid; Epoch = g.WorldEpoch; You = g.You;
                PredictorSpawn = g.Predictor.Spawn;
                Connected = g.Session.Connected; Fatal = g.Fatal; Playing = g.Playing;
                WorldReady = g.World.Ready; LocalAlive = g.LocalAlive;
                HasOwnActor = g.Ships.TryGetValue(g.You, out var own);
                OwnActorScopeGeneration = own?.ScopeGeneration ?? -1;
                OwnActorScopeMid = own?.ScopeMid ?? -1;
                OwnActorScopeEpoch = own?.ScopeWorldEpoch ?? -1;
                OwnActorScopeSpawn = own?.ScopeSpawn ?? -1;
                DeathAlive = g.Death.Alive; HasShip = g.Death.HasShip;
                HasCountdown = g.Death.HasCountdown; KillerFactKnown = g.Death.KillerFactKnown;
                KillerPresent = g.Death.Killer != null;
                // Only the disposable fixture identity is emitted; arbitrary player names
                // are never copied to disk, even in development builds.
                Killer = g.Death.Killer == "Ashgrave" ? "Ashgrave" :
                    g.Death.Killer == "Offline identity fixture" ? "Offline identity fixture" :
                    g.Death.Killer == null ? "absent" : "present-redacted";
                Show = g.Death.Show;
                double d = g.Death.Seconds;
                Countdown = HasCountdown && !double.IsNaN(d) && !double.IsInfinity(d) ? d : (double?)null;
                Bridge = b.DiagnosticFacts();
            }
            public JObject Json() => new JObject {
                ["generation"] = Generation, ["sessionGeneration"] = SessionGeneration,
                ["connected"] = Connected, ["fatal"] = Fatal, ["mid"] = Mid,
                ["worldEpoch"] = Epoch, ["you"] = You, ["predictorSpawn"] = PredictorSpawn,
                ["ownActorPresent"] = HasOwnActor, ["ownActorScopeGeneration"] = OwnActorScopeGeneration,
                ["ownActorScopeMid"] = OwnActorScopeMid, ["ownActorScopeEpoch"] = OwnActorScopeEpoch,
                ["ownActorScopeSpawn"] = OwnActorScopeSpawn,
                ["playing"] = Playing, ["worldReady"] = WorldReady, ["localAlive"] = LocalAlive,
                ["deathAlive"] = DeathAlive, ["hasShip"] = HasShip, ["hasCountdown"] = HasCountdown,
                ["countdownSeconds"] = Countdown, ["killerFactKnown"] = KillerFactKnown,
                ["killerPresent"] = KillerPresent, ["killerFixtureName"] = Killer,
                ["deathShow"] = Show,
                ["bridgeBound"] = Bridge.Bound, ["bridgeRetired"] = Bridge.Retired,
                ["bridgeCurrentFacts"] = Bridge.Current,
                ["boundGeneration"] = Bridge.BoundGeneration, ["boundMid"] = Bridge.BoundMid,
                ["boundEpoch"] = Bridge.BoundEpoch, ["boundSpawn"] = Bridge.BoundSpawn,
                ["boundActorScopeSpawn"] = Bridge.ActorScopeSpawn,
                ["bridgeConnected"] = Bridge.SessionConnected,
                ["bridgeNotFatal"] = Bridge.NotFatal, ["generationEqual"] = Bridge.GenerationEqual,
                ["sessionGenerationEqual"] = Bridge.SessionGenerationEqual,
                ["midEqual"] = Bridge.MidEqual, ["epochEqual"] = Bridge.EpochEqual,
                ["worldReferenceEqual"] = Bridge.WorldReferenceEqual,
                ["actorIdEqual"] = Bridge.ActorIdEqual,
                ["actorScopeEqual"] = Bridge.ActorScopeEqual,
                ["actorReferenceEqual"] = Bridge.ActorReferenceEqual,
                ["sourceDeathWriterAdmitted"] = Bridge.DeathWriterAdmitted,
                ["sourceCenterNonempty"] = Bridge.CenterNonempty,
                ["sourceCenterDestroyed"] = Bridge.CenterDestroyed,
            };
        }

        // Host calls this before Pump, not after: it preserves the prior rendered frame
        // even when k and dead s arrive in the SAME Pump. Value structs allocate no JSON.
        public void BeforePump(int unityFrame, double frameSeconds, bool menuOpen,
            bool settingsOpen, bool flightControlsReady, bool failed, bool station, bool risk = false)
        {
            frame = unityFrame; seconds = frameSeconds; menu = menuOpen; settings = settingsOpen;
            flightReady = flightControlsReady; hostFailed = failed; stationOpen = station;
            riskOpen = risk;
            prePump = new Snapshot(game, bridge); hasPrePump = true;
        }
        public void WorldLoading() => Add("world-loading-before-retire", new Snapshot(game, bridge));
        public void MatchAccepted()
        {
            matchOrdinal++;
            ownM = ownK = ownDeadS = postDeadFrames = guiDeadFrames = 0;
            lastPostFrame = lastGuiFrame = lastGuiResultFrame = -1;
            Add("match-accepted-after-bridge-match", new Snapshot(game, bridge));
        }
        public void WorldReady() => Add("nw-world-download-completed", new Snapshot(game, bridge));
        public void Ingress(NoticeIngress kind)
        {
            if (kind == NoticeIngress.OwnReconciled)
            {
                if (ownM++ == 0) Add("first-accepted-own-m", new Snapshot(game, bridge));
            }
            else if (kind == NoticeIngress.OwnKill)
            {
                if (ownK++ == 0) Add("first-own-k", new Snapshot(game, bridge));
            }
            else if (kind == NoticeIngress.DeadSnapshot && ownDeadS++ == 0)
            {
                if (hasPrePump) Add("before-dead-s-pump", prePump);
                Add("first-own-dead-s", new Snapshot(game, bridge));
            }
        }
        public void AfterPump()
        {
            if (ownDeadS == 1) Add("after-first-dead-s-pump-before-frame", new Snapshot(game, bridge));
            // Suppress subsequent per-frame writes; allow another first s on a new match.
            if (ownDeadS == 1) ownDeadS = 2;
        }
        public void AfterFrame()
        {
            if (game.Death.HasCountdown && !game.Death.Alive && postDeadFrames < 3 && frame != lastPostFrame)
            {
                lastPostFrame = frame; postDeadFrames++;
                Add("after-bridge-frame-dead", new Snapshot(game, bridge));
            }
        }
        // Host calls before early returns on Repaint so a first dead frame suppressed by
        // a menu, loading or station remains visible as an entered frame with no result.
        public void GuiEnter(int unityFrame, double frameSeconds, bool menuOpen,
            bool settingsOpen, bool flightControlsReady, bool failed, bool station, bool risk = false)
        {
            if (!game.Death.HasCountdown || game.Death.Alive || guiDeadFrames >= 3
                || unityFrame == lastGuiFrame || unityFrame == lastGuiResultFrame) return;
            frame = unityFrame; seconds = frameSeconds; lastGuiFrame = unityFrame; guiDeadFrames++;
            // These are the actual Repaint gates, not stale pre-Pump menu/UI facts.
            menu = menuOpen; settings = settingsOpen; flightReady = flightControlsReady;
            hostFailed = failed; stationOpen = station; riskOpen = risk;
            Add("dead-gui-repaint-enter", new Snapshot(game, bridge));
        }
        public void GuiResult(int unityFrame, double frameSeconds, bool sourceDrawAllowed,
            bool sourceCenterDrawn, bool fallbackSelected, bool sourceDrawInvoked)
        {
            if (unityFrame != lastGuiFrame || unityFrame == lastGuiResultFrame
                || guiDeadFrames > 3 || !game.Death.HasCountdown)
                return;
            frame = unityFrame; seconds = frameSeconds;
            Add("dead-gui-repaint-result", new Snapshot(game, bridge),
                sourceDrawAllowed, sourceCenterDrawn, fallbackSelected, sourceDrawInvoked,
                sourceDrawInvoked && bridge.DiagnosticFacts().Current
                    && bridge.DiagnosticCenterLabelSubmitted);
            lastGuiResultFrame = unityFrame; // one result per entered frame, including frame zero
        }
        void Add(string stage, Snapshot snapshot, bool? sourceDrawAllowed = null,
            bool? sourceCenterDrawn = null, bool? fallbackSelected = null,
            bool? sourceDrawInvoked = null, bool? centerLabelSubmitted = null)
        {
            if (count >= Limit) { omitted++; return; }
            var record = snapshot.Json();
            record["stage"] = stage; record["matchOrdinal"] = matchOrdinal;
            record["unityFrame"] = frame;
            record["frameSeconds"] = double.IsNaN(seconds) || double.IsInfinity(seconds) ? null : seconds;
            record["menu"] = menu; record["settingsOpen"] = settings;
            record["flightControlsReady"] = flightReady; record["hostFailed"] = hostFailed;
            record["stationOpen"] = stationOpen; record["riskOpen"] = riskOpen;
            if (sourceDrawAllowed.HasValue)
            {
                record["sourceDrawAllowed"] = sourceDrawAllowed.Value;
                record["sourceCenterDrawnArgument"] = sourceCenterDrawn!.Value;
                record["fallbackSelected"] = fallbackSelected!.Value;
                record["sourceDrawInvoked"] = sourceDrawInvoked!.Value;
                record["sourceCenterLabelSubmitted"] = centerLabelSubmitted!.Value;
            }
            entries[count++] = record;
        }
        public JObject Report()
        {
            var events = new JArray();
            for (int i = 0; i < count; ++i) events.Add(entries[i]!.DeepClone());
            return new JObject { ["schema"] = "native-notice-diagnostics-v1",
                ["boundedEvents"] = Limit, ["omitted"] = omitted, ["events"] = events,
                ["noRawPacketsOrProfiles"] = true,
                ["sourceLabelSubmittedIsNotPixelProof"] = true };
        }
        public void Finish()
        {
            if (written || string.IsNullOrWhiteSpace(directory)) return;
            written = true;
            try
            {
                Directory.CreateDirectory(directory!);
                File.WriteAllText(Path.Combine(directory!, "native-notice-diagnostics.json"),
                    Report().ToString());
            }
            catch (IOException) { /* Observation must not alter smoke outcome or gameplay. */ }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
        }
    }
}
#endif
