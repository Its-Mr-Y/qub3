#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Opt-in disposable-loopback acceptance. Never teleports, mutates inventory, sends raw
    // wire messages or predicts a jump. Server sector identity is supplied explicitly by the host.
    public sealed class NativeSectorSmoke : MonoBehaviour
    {
        const double GateRadius = 42; // shared.js S.GATE_R, verified by output/source-check.cjs
        enum Phase { AwaitStart, SettleRecovery, Recovering, Travel, DenyHold, DenyExit, DenyOutside, AcceptHold, ProbeTravel, ProbeSettle, ProbeRecovering }
        NativeApp app;
        Phase phase;
        string sector, pilot, routeName = "full", recoverySector;
        string[] route;
        JObject warning, deniedWarning, beforeRecovery;
        Func<string, bool> activateRisk;
        readonly List<V3> waypoints = new List<V3>();
        readonly JArray events = new JArray(), samples = new JArray(), recoveries = new JArray(), havenProbes = new JArray();
        readonly Queue<string> errorMessages = new Queue<string>();
        int leg, waypoint, generation, recoveryGeneration, recoveryShip, recoveryMid;
        int observedGeneration = -1, observedMid = -1, warningEpoch, exitWarningEpoch, errors, exitCode;
        int arrivals, recovered;
        double started, phaseAt, legAt, settledAt = -1, recoveredAt = -1, lastSample;
        double timeout = 420, gateEnteredAt = -1, maxSpeed, flownMeters;
        bool complete, denied, accepted, seenPositiveHp, positionSampled, travelSupported, havenProbeStarted, havenProbeComplete;
        V3 gate, exitPoint, recoveryPosition, lastPosition;
        int positionMid = -1, positionGeneration = -1;
        Command driven;
        string Dir => Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR")
            ?? Path.Combine(Application.persistentDataPath, "sector-acceptance");
        double Now => Time.realtimeSinceStartupAsDouble;

        // Detached observations and pure admission checks; never assign to Game/Predictor.
        public readonly struct ObservationIdentity
        {
            public readonly int Generation, Mid, Ship, Spawn;
            public readonly long Epoch;
            public readonly string Pilot, Sector;
            public ObservationIdentity(int generation, long epoch, int mid, int ship, int spawn, string pilot, string sector)
            { Generation = generation; Epoch = epoch; Mid = mid; Ship = ship; Spawn = spawn; Pilot = pilot; Sector = sector; }
            public bool Same(ObservationIdentity other) => Generation == other.Generation && Epoch == other.Epoch
                && Mid == other.Mid && Ship == other.Ship && Spawn == other.Spawn
                && Pilot == other.Pilot && Sector == other.Sector;
        }

        public sealed class AcceptedObservation
        {
            public ObservationIdentity Identity { get; }
            readonly FlightState state;
            public FlightState State => state.Copy();
            public double Seconds { get; }
            public AcceptedObservation(ObservationIdentity identity, FlightState actualState, double seconds)
            {
                if (actualState == null) throw new InvalidOperationException("Missing accepted-match state");
                foreach (double value in new[] { actualState.Position.X, actualState.Position.Y, actualState.Position.Z,
                    actualState.Velocity.X, actualState.Velocity.Y, actualState.Velocity.Z,
                    actualState.Rotation.X, actualState.Rotation.Y, actualState.Rotation.Z, actualState.Rotation.W,
                    actualState.Speed, actualState.Turn, actualState.Radius, actualState.HandlingTurn, actualState.HandlingBrake })
                    if (double.IsNaN(value) || double.IsInfinity(value))
                        throw new InvalidOperationException("Nonfinite accepted-match state");
                if (actualState.Speed <= 0) throw new InvalidOperationException("Missing accepted-match flight metadata");
                Identity = identity; state = actualState.Copy(); Seconds = seconds;
            }
        }

        public static void ValidateObservationOrder(AcceptedObservation prior, AcceptedObservation next)
        {
            if (next == null || next.Identity.Generation < 0 || next.Identity.Epoch <= 0
                || next.Identity.Mid < 0 || next.Identity.Ship <= 0 || next.Identity.Spawn < 0
                || string.IsNullOrEmpty(next.Identity.Pilot))
                throw new InvalidOperationException("Missing/invalid accepted-match identity");
            if (prior != null && (next.Identity.Generation < prior.Identity.Generation
                || next.Identity.Epoch <= prior.Identity.Epoch || next.Identity.Pilot != prior.Identity.Pilot))
                throw new InvalidOperationException("Duplicate/stale accepted-match callback");
        }

        public static bool CheckDrain(ObservationIdentity requested, ObservationIdentity current,
            long requestedSequence, long sequence, long ack, int pending, double speed, double seconds)
        {
            if (!requested.Same(current)) throw new InvalidOperationException("ACK drain identity changed");
            if (seconds < 0 || seconds > 5 || double.IsNaN(seconds)) throw new InvalidOperationException("ACK drain timeout/clock");
            if (sequence <= 0 || requestedSequence != sequence || ack < 0 || ack > sequence || pending < 0)
                throw new InvalidOperationException("ACK drain sequence changed/invalid");
            if (double.IsNaN(speed) || double.IsInfinity(speed) || speed > .02 || speed < 0)
                throw new InvalidOperationException("ACK drain no longer at rest");
            return pending == 0 && ack == sequence;
        }

        public static double ValidateRecoveryObservation(ObservationIdentity before, V3 beforePosition,
            AcceptedObservation initial, ObservationIdentity current, string expectedSector)
        {
            if (initial == null) throw new InvalidOperationException("Missing immediate accepted-match observation");
            ValidateObservationOrder(null, initial);
            var id = initial.Identity;
            if (!id.Same(current) || id.Generation <= before.Generation || id.Epoch <= before.Epoch
                || id.Pilot != before.Pilot || id.Sector != expectedSector)
                throw new InvalidOperationException("Stale/wrong recovery accepted-match identity");
            if (expectedSector == before.Sector && id.Mid != before.Mid)
                throw new InvalidOperationException("Recovery changed original sector MID");
            if (expectedSector == "rim" && (id.Ship != before.Ship || id.Spawn != before.Spawn))
                throw new InvalidOperationException("Rim recovery changed original live ghost ship/spawn");
            double error = (initial.State.Position - beforePosition).Length;
            if (double.IsNaN(error) || double.IsInfinity(error) || expectedSector == "drift" && error > .06)
                throw new InvalidOperationException("Drift initial accepted-match position exceeds source jitter .06m");
            return error;
        }

        static ObservationIdentity Identity(Game game) => new ObservationIdentity(game.Session.Generation,
            game.WorldEpoch, game.MatchMid, game.You, game.Predictor.Spawn, game.PilotId, game.Sector);

        AcceptedObservation lastAccepted, recoveryAccepted;
        ObservationIdentity drainIdentity, beforeIdentity;
        long drainSequence;
        double drainStarted;
        public bool DrainInputAcknowledgements { get; private set; }

        // Called by NativeApp's pre-registered Game.MatchAccepted handler BEFORE chunks/steps.
        public void ObserveAcceptedMatch(Game acceptedGame)
        {
            if (complete) return;
            try
            {
                if (acceptedGame == null || !ReferenceEquals(app.CurrentGame, acceptedGame)
                    || acceptedGame.Generation != acceptedGame.Session.Generation)
                    throw new InvalidOperationException("Accepted-match callback bound to wrong/stale Game");
                var next = new AcceptedObservation(Identity(acceptedGame), acceptedGame.Predictor.State, Now - started);
                ValidateObservationOrder(lastAccepted, next);
                lastAccepted = next;
                if (phase == Phase.Recovering || phase == Phase.ProbeRecovering)
                {
                    if (recoveryAccepted != null) throw new InvalidOperationException("Duplicate recovery match callback");
                    ValidateRecoveryObservation(beforeIdentity, recoveryPosition, next, Identity(acceptedGame),
                        phase == Phase.ProbeRecovering ? "hub" : recoverySector);
                    recoveryAccepted = next;
                    Event("recovery-initial-accepted-match", ObservationEvidence(next));
                }
            }
            catch (Exception e) { Finish(false, e.GetType().Name + ": " + e.Message); }
        }

        static JObject ObservationEvidence(AcceptedObservation observation)
        {
            var id = observation.Identity; var state = observation.State;
            return new JObject
            {
                ["generation"] = id.Generation, ["worldEpoch"] = id.Epoch, ["mid"] = id.Mid,
                ["ship"] = id.Ship, ["spawn"] = id.Spawn, ["pilot"] = id.Pilot, ["sector"] = id.Sector,
                ["seconds"] = observation.Seconds,
                ["state"] = new JObject
                {
                    ["p"] = new JArray(state.Position.Array()), ["v"] = new JArray(state.Velocity.Array()),
                    ["q"] = new JArray(state.Rotation.Array()), ["av"] = new JArray(state.Angular.Array()),
                    ["thr"] = state.Throttle, ["be"] = state.Energy, ["bcd"] = state.Cooldown,
                    ["eo"] = state.EngineOff, ["gd"] = state.GearDown, ["park"] = state.Parked,
                    ["nativeFlight"] = new JObject
                    {
                        ["speed"] = state.Speed, ["turn"] = state.Turn, ["radius"] = state.Radius,
                        ["landingHeight"] = state.LandingHeight, ["hub"] = state.Hub,
                        ["boosting"] = state.Boosting, ["free"] = state.Free,
                        ["handling"] = new JObject { ["turn"] = state.HandlingTurn, ["brake"] = state.HandlingBrake },
                    },
                },
            };
        }

        bool AcknowledgedRest(Game game)
        {
            if (!DrainInputAcknowledgements)
            {
                // Tick runs before the host's first fixed step; leave normal input running until one exists.
                if (game.Predictor.Sequence <= 0) return false;
                drainIdentity = Identity(game); drainSequence = game.Predictor.Sequence; drainStarted = Now;
                DrainInputAcknowledgements = true;
                Event("ack-drain-request", new JObject { ["sequence"] = drainSequence });
                return false; // Host gets a frame to Flush any odd batch and stop new Steps.
            }
            if (!CheckDrain(drainIdentity, Identity(game), drainSequence, game.Predictor.Sequence,
                game.Predictor.LastAck, game.Predictor.Pending.Count, game.Predictor.State.Velocity.Length, Now - drainStarted))
                return false;
            beforeIdentity = Identity(game);
            recoveryAccepted = null;
            Event("ack-drain-authoritative-rest", new JObject
            {
                ["sequence"] = game.Predictor.Sequence, ["ack"] = game.Predictor.LastAck,
                ["pending"] = game.Predictor.Pending.Count, ["seconds"] = Now - started,
                ["observation"] = ObservationEvidence(new AcceptedObservation(beforeIdentity, game.Predictor.State, Now - started)),
            });
            DrainInputAcknowledgements = false;
            return true;
        }

        void Awake()
        {
            app = GetComponent<NativeApp>();
            started = phaseAt = Now;
            Directory.CreateDirectory(Dir);
            Application.logMessageReceived += Log;
            try
            {
                var args = Environment.GetCommandLineArgs();
                routeName = Argument(args, "--native-sector-route", "full");
                switch (routeName)
                {
                    case "full": route = new[] { "haven", "hub", "drift", "hub", "rim", "hub" }; break;
                    case "haven": route = new[] { "haven", "hub" }; break;
                    case "drift": route = new[] { "drift", "hub" }; break;
                    case "rim": route = new[] { "rim", "hub" }; break;
                    default: throw new ArgumentException("--native-sector-route must be full, haven, drift or rim");
                }
                string seconds = Argument(args, "--native-sector-timeout", "420");
                if (!double.TryParse(seconds, NumberStyles.Float, CultureInfo.InvariantCulture, out timeout)
                    || double.IsNaN(timeout) || double.IsInfinity(timeout) || timeout < 30 || timeout > 900)
                    throw new ArgumentException("--native-sector-timeout must be 30..900 seconds");
                Event("begin", new JObject { ["route"] = new JArray(route), ["timeoutSeconds"] = timeout });
            }
            catch (Exception e) { Finish(false, e.Message); }
        }

        static string Argument(string[] args, string name, string fallback)
        {
            int i = Array.IndexOf(args, name);
            if (i < 0) return fallback;
            if (i + 1 == args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("Missing value for " + name);
            return args[i + 1];
        }

        // Host calls immediately after Pump AND risk-panel Sync. No guessed Core members,
        // reflection, geometry-based sector inference, or raw Session.Send fallback.
        public void ObserveSector(string authoritativeSector, bool sectorTravelSupported, JObject pendingRimWarning,
            Func<string, bool> activateRiskAction)
        {
            if (complete) return;
            try
            {
                sector = authoritativeSector;
                travelSupported = sectorTravelSupported;
                if (!ReferenceEquals(warning, pendingRimWarning)) warningEpoch++;
                warning = pendingRimWarning;
                activateRisk = activateRiskAction;
                var game = app.CurrentGame;
                observedGeneration = game?.Session.Generation ?? -1;
                observedMid = game?.World.Mid ?? -1;
                Tick();
            }
            catch (Exception e) { Finish(false, e.GetType().Name + ": " + e.Message); }
        }

        void Update()
        {
            if (complete) return;
            if (DrainInputAcknowledgements)
            {
                try
                {
                    var current = app.CurrentGame;
                    if (current == null || !current.Session.Connected)
                        throw new InvalidOperationException("Disconnected during ACK drain");
                    CheckDrain(drainIdentity, Identity(current), drainSequence, current.Predictor.Sequence,
                        current.Predictor.LastAck, current.Predictor.Pending.Count,
                        current.Predictor.State.Velocity.Length, Now - drainStarted);
                }
                catch (Exception e) { Finish(false, e.Message); return; }
            }
            if (Now - started > timeout) Finish(false, "timeout in " + phase + " / leg " + leg);
            else if (app.CurrentGame?.Fatal == true) Finish(false, app.CurrentGame.Note + " [" + app.CurrentGame.ProtocolFault + "]");
            else if (seenPositiveHp && app.CurrentGame?.World.Ready == true && !app.CurrentGame.LocalAlive)
                Finish(false, "Authoritative ship death during traversal/recovery (including loading); not a loss-preservation pass");
            else if (errors != 0) Finish(false, "Unity error/exception/assert; see errors");
        }

        void Tick()
        {
            var game = app.CurrentGame;
            // The host blocks ordinary Game.Step until the renderer has completed the current
            // world. Do not treat server world-ready as an arrived/settled/capturable scene.
            // Risk-panel Sync/HandleInput still runs in NativeApp before this call.
            if (game == null || !game.Playing || !game.World.Ready || !game.Session.Connected
                || !app.FlightControlsReady || !app.View.VisualReady) return;
            if (sector != "hub" && sector != "haven" && sector != "drift" && sector != "rim")
                throw new InvalidOperationException("Missing/invalid authoritative sector seam (1.3 required)");
            if (!travelSupported) throw new InvalidOperationException("Negotiated native 1.3 sector-travel required");
            if (phase == Phase.AwaitStart)
            {
                if (sector != "hub") throw new InvalidOperationException("Fresh disposable pilot must start in Hub");
                if (string.IsNullOrEmpty(game.PilotId)) throw new InvalidOperationException("Missing pilot identity");
                pilot = game.PilotId;
                generation = game.Session.Generation;
                BeginRecovery();
            }
            if (game.PilotId != pilot) throw new InvalidOperationException("Pilot changed");
            if (phase != Phase.Recovering && phase != Phase.ProbeRecovering
                && game.Session.Generation != generation)
                throw new InvalidOperationException("Unexpected socket generation outside requested recovery");
            if (game.Hp > 0) seenPositiveHp = true;
            if (seenPositiveHp && game.Hp <= 0)
                throw new InvalidOperationException("Ship died during no-combat traversal; not a loss-preservation pass");
            Sample();
            var state = game.Predictor.State;
            switch (phase)
            {
                case Phase.SettleRecovery:
                    if (sector != recoverySector) throw new InvalidOperationException("Sector changed before recovery");
                    if (state.Velocity.Length > .02) settledAt = -1;
                    else if (settledAt < 0) settledAt = Now;
                    if (settledAt >= 0 && Now - settledAt > .75 && game.Station.Profile != null
                        && AcknowledgedRest(game))
                    {
                        beforeRecovery = Profile(game.Station.Profile);
                        recoveryGeneration = game.Session.Generation;
                        recoveryShip = game.You;
                        recoveryMid = game.World.Mid;
                        recoveryPosition = state.Position;
                        Event("reconnect-request", new JObject { ["profile"] = beforeRecovery.DeepClone() });
                        SetPhase(Phase.Recovering);
                        recoveredAt = -1;
                        game.Reconnect(); // existing ordinary same-account transport recovery path
                    }
                    break;
                case Phase.Recovering:
                    if (game.Session.Generation <= recoveryGeneration) return;
                    if (sector != recoverySector) throw new InvalidOperationException("Recovery changed sector");
                    if (recoveredAt < 0) recoveredAt = Now;
                    if (Now - recoveredAt < 1 || game.Station.Profile == null) return;
                    var after = Profile(game.Station.Profile);
                    bool equal = JToken.DeepEquals(beforeRecovery, after);
                    double offset = (state.Position - recoveryPosition).Length;
                    double initialError = ValidateRecoveryObservation(beforeIdentity, recoveryPosition,
                        recoveryAccepted, Identity(game), recoverySector);
                    // Drift original spawnAt resumes near the saved pose, then gives forward
                    // motion. Check immediate match pose, NOT later normal braking displacement.
                    // Original unattended ghosts can move; retain exact live-ship/spawn identity, not a stationary pose promise.
                    bool rimShip = sector != "rim" || (game.You == recoveryShip
                        && game.Predictor.Spawn == beforeIdentity.Spawn);
                    var result = new JObject
                    {
                        ["sector"] = sector, ["samePilot"] = game.PilotId == pilot,
                        ["generationBefore"] = recoveryGeneration, ["generationAfter"] = game.Session.Generation,
                        ["midBefore"] = recoveryMid, ["midAfter"] = game.World.Mid,
                        ["shipBefore"] = recoveryShip, ["shipAfter"] = game.You,
                        ["positionDeltaMeters"] = offset, ["positionRequired"] = false,
                        ["positionPolicy"] = "Original-source motion is recorded; no stationary ghost promise",
                        ["spawnBefore"] = beforeIdentity.Spawn, ["spawnAfter"] = game.Predictor.Spawn,
                        ["initialAcceptedMatch"] = ObservationEvidence(recoveryAccepted),
                        ["initialPositionErrorMeters"] = initialError,
                        ["initialPositionRequired"] = sector == "drift",
                        ["initialPositionBoundMeters"] = sector == "drift" ? (JToken)new JValue(.06) : JValue.CreateNull(),
                        ["laterSettledDisplacementMeters"] = offset,
                        ["sourceMotionEvidence"] = sector == "rim"
                            ? "Original server.js ghost movement/bot path; actual accepted pose/velocity, no stationary or shadow-motion promise"
                            : "coordination/drift-source-triage/PROOF-RECEIPT.json: original spawn/brake 25.080m; not a local shadow model",
                        ["profileEqual"] = equal, ["before"] = beforeRecovery.DeepClone(), ["after"] = after,
                        ["rimGhostSameShipRequired"] = sector == "rim",
                        ["rimGhostSameSpawnRequired"] = sector == "rim",
                        ["lossScenarioTested"] = false,
                    };
                    recoveries.Add(result);
                    Event("reconnected", (JObject)result.DeepClone());
                    Capture("recovered-" + sector);
                    if (!equal || !rimShip)
                        throw new InvalidOperationException("Recovery profile/original live ghost identity mismatch");
                    generation = game.Session.Generation;
                    recovered++;
                    if (leg == route.Length)
                    {
                        // The first Haven visit must complete its ORIGINAL ordinary return
                        // gate, without an intervening logout. Only after the full route and
                        // final Hub recovery do we make a separate disposable Haven probe.
                        if (Array.IndexOf(route, "haven") >= 0 && !havenProbeStarted)
                        {
                            if (!OrdinaryChecks())
                                throw new InvalidOperationException("Ordinary route incomplete before Haven recovery probe");
                            havenProbeStarted = true;
                            Event("haven-recovery-probe-start", new JObject
                            {
                                ["ordinaryRouteCompleted"] = arrivals,
                                ["ordinaryRecoveriesCompleted"] = recovered,
                            });
                            BeginTravelTo("haven", Phase.ProbeTravel);
                        }
                        else
                            Finish(OrdinaryChecks() && (Array.IndexOf(route, "haven") < 0 || havenProbeComplete),
                                "ordinary gate route and independent same-pilot recovery complete");
                        return;
                    }
                    BeginTravel();
                    break;
                case Phase.ProbeTravel:
                    if (sector != recoverySector)
                    {
                        if (sector != "haven" || game.World.Mid == recoveryMid)
                            throw new InvalidOperationException("Haven recovery probe failed to arrive at new world");
                        Event("haven-recovery-probe-arrived", new JObject { ["to"] = sector });
                        Capture("probe-haven-arrived");
                        settledAt = -1;
                        SetPhase(Phase.ProbeSettle);
                        return;
                    }
                    if (Now - legAt > 150) throw new TimeoutException("Haven recovery probe gate timed out");
                    break;
                case Phase.ProbeSettle:
                    if (sector != "haven") throw new InvalidOperationException("Haven probe left before reconnect");
                    if (state.Velocity.Length > .02) settledAt = -1;
                    else if (settledAt < 0) settledAt = Now;
                    if (settledAt >= 0 && Now - settledAt > .75 && game.Station.Profile != null
                        && AcknowledgedRest(game))
                    {
                        beforeRecovery = Profile(game.Station.Profile);
                        recoveryGeneration = game.Session.Generation;
                        recoveryMid = game.World.Mid;
                        recoveryShip = game.You;
                        recoveryPosition = state.Position;
                        Event("haven-recovery-probe-reconnect-request", new JObject
                        {
                            ["profile"] = beforeRecovery.DeepClone(),
                            ["expectedSector"] = "hub", // Original server does not persist Haven loc.
                        });
                        SetPhase(Phase.ProbeRecovering);
                        recoveredAt = -1;
                        game.Reconnect();
                    }
                    break;
                case Phase.ProbeRecovering:
                    if (game.Session.Generation <= recoveryGeneration) return;
                    if (sector != "hub") throw new InvalidOperationException("Haven probe did not recover to original Hub");
                    if (recoveredAt < 0) recoveredAt = Now;
                    if (Now - recoveredAt < 1 || game.Station.Profile == null) return;
                    ValidateRecoveryObservation(beforeIdentity, recoveryPosition, recoveryAccepted, Identity(game), "hub");
                    var probeAfter = Profile(game.Station.Profile);
                    bool probeEqual = JToken.DeepEquals(beforeRecovery, probeAfter);
                    havenProbes.Add(new JObject
                    {
                        ["departedFrom"] = "haven", ["returnedTo"] = sector,
                        ["initialAcceptedMatch"] = ObservationEvidence(recoveryAccepted),
                        ["samePilot"] = game.PilotId == pilot,
                        ["generationBefore"] = recoveryGeneration,
                        ["generationAfter"] = game.Session.Generation,
                        ["midBefore"] = recoveryMid, ["midAfter"] = game.World.Mid,
                        ["shipBefore"] = recoveryShip, ["shipAfter"] = game.You,
                        ["profileEqual"] = probeEqual,
                        ["before"] = beforeRecovery.DeepClone(), ["after"] = probeAfter,
                        ["lossScenarioTested"] = false,
                    });
                    Event("haven-recovery-probe-complete", (JObject)havenProbes[0].DeepClone());
                    Capture("probe-recovered-hub");
                    havenProbeComplete = probeEqual && game.PilotId == pilot
                        && game.Session.Generation > recoveryGeneration && sector == "hub"
                        && game.World.Mid != recoveryMid && havenProbes.Count == 1;
                    generation = game.Session.Generation;
                    Finish(OrdinaryChecks() && havenProbeComplete,
                        "ordinary roundtrip plus separately labeled Haven-to-Hub recovery probe");
                    break;
                default:
                    if (sector != recoverySector)
                    {
                        if (phase != Phase.Travel || sector != route[leg])
                            throw new InvalidOperationException("Unexpected transition in " + phase + " to " + sector);
                        if (game.World.Mid == recoveryMid)
                            throw new InvalidOperationException("Transition retained old world MID");
                        Event("arrived", new JObject
                        {
                            ["from"] = recoverySector, ["to"] = sector,
                            ["gateOccupancySecondsObserved"] = gateEnteredAt < 0 ? (JToken)JValue.CreateNull() : new JValue(Now - gateEnteredAt),
                            ["serverNote"] = game.Note,
                        });
                        Capture("arrived-" + sector);
                        arrivals++;
                        leg++;
                        if (sector == "haven")
                        {
                            // Hub/Haven disconnect is defined to return to Hub. Complete
                            // Haven's normal gate return first; probe recovery only later.
                            recoverySector = sector;
                            recoveryMid = game.World.Mid;
                            Event("haven-ordinary-return-before-recovery", null);
                            BeginTravel();
                        }
                        else
                            BeginRecovery();
                        return;
                    }
                    if (Now - legAt > 150) throw new TimeoutException("Gate leg timed out; server spool is never forced");
                    double d = (state.Position - gate).Length;
                    if (d <= GateRadius && gateEnteredAt < 0)
                    {
                        gateEnteredAt = Now;
                        Event("gate-entered", new JObject { ["to"] = route[leg], ["radius"] = GateRadius });
                    }
                    if (phase == Phase.Travel && route[leg] == "rim" && !accepted && ValidWarning(d))
                    {
                        deniedWarning = warning;
                        Event("rim-warning-deny-encounter", WarningEvidence());
                        SetPhase(Phase.DenyHold);
                        Capture("rim-deny-warning");
                    }
                    else if (phase == Phase.DenyHold && Now - phaseAt > 4.25)
                    {
                        if (!ValidWarning(d) || activateRisk == null || !activateRisk("rim.decline"))
                            throw new InvalidOperationException("Cannot explicitly decline current Rim warning UI");
                        denied = true;
                        exitPoint = gate + new V3(-gate.X, 0, -gate.Z).Unit * 180;
                        SetPhase(Phase.DenyExit);
                        Event("rim-declined", WarningEvidence());
                    }
                    else if (phase == Phase.DenyExit && d > 85)
                    {
                        exitWarningEpoch = warningEpoch;
                        SetPhase(Phase.DenyOutside);
                        Event("rim-deny-left-gate", new JObject { ["distanceMeters"] = d });
                    }
                    else if (phase == Phase.DenyOutside && Now - phaseAt > 4.25)
                    {
                        if (d <= GateRadius) throw new InvalidOperationException("Did not remain outside declined gate");
                        SetPhase(Phase.AcceptHold);
                        Event("rim-reapproach", null);
                    }
                    else if (phase == Phase.AcceptHold && ValidWarning(d)
                        && warningEpoch > exitWarningEpoch && !ReferenceEquals(warning, deniedWarning))
                    {
                        // Fresh encounter, explicit semantic accept. No acceptance on warning receipt/reconnect.
                        if (activateRisk == null || !activateRisk("rim.accept"))
                            throw new InvalidOperationException("Cannot explicitly accept fresh Rim warning UI");
                        accepted = true;
                        Event("rim-accepted", WarningEvidence());
                        SetPhase(Phase.Travel);
                    }
                    break;
            }
        }

        bool ValidWarning(double distance) => distance <= GateRadius && warning != null
            && (string)warning["to"] == "rim" && warning["cargo"] is JObject
            && warning["v"] != null && observedGeneration == generation
            && observedMid == app.CurrentGame.World.Mid;

        JObject WarningEvidence() => new JObject
        {
            ["to"] = warning?["to"]?.DeepClone(), ["cargo"] = warning?["cargo"]?.DeepClone(),
            ["valueCredits"] = warning?["v"]?.DeepClone(), ["warningEpoch"] = warningEpoch,
        };

        void BeginRecovery()
        {
            recoverySector = sector;
            recoveryMid = app.CurrentGame.World.Mid;
            settledAt = -1;
            SetPhase(Phase.SettleRecovery);
            Event("settle-before-recovery", null);
        }

        bool OrdinaryChecks() => arrivals == route.Length
            && recovered == route.Length + 1 - (Array.IndexOf(route, "haven") >= 0 ? 1 : 0)
            && (routeName != "rim" && routeName != "full" || denied && accepted);

        void BeginTravel() => BeginTravelTo(route[leg], Phase.Travel);

        void BeginTravelTo(string destination, Phase travelPhase)
        {
            var game = app.CurrentGame;
            JObject chosen = null;
            foreach (JObject candidate in game.World.Gates)
                if ((string)candidate["to"] == destination) { chosen = candidate; break; }
            if (chosen == null) throw new InvalidOperationException("Authoritative world lacks route gate " + destination);
            gate = FlightState.Vector(chosen["p"]);
            waypoints.Clear();
            waypoint = 0;
            waypoints.AddRange(PlanWaypoints(game.Predictor.State.Position, gate, sector == "hub"));
            legAt = Now;
            gateEnteredAt = -1;
            SetPhase(travelPhase);
            Event(travelPhase == Phase.ProbeTravel ? "haven-recovery-probe-depart" : "depart",
                new JObject { ["to"] = destination, ["gate"] = new JArray(gate.Array()), ["waypoints"] = waypoints.Count });
        }

        // Pure route geometry; gate positions still come only from authoritative World.Gates.
        public static List<V3> PlanWaypoints(V3 start, V3 destination, bool hub)
        {
            var result = new List<V3>();
            if (hub)
            {
                double radius = Math.Sqrt(destination.X * destination.X + destination.Z * destination.Z);
                double a = Math.Atan2(start.X, start.Z), b = Math.Atan2(destination.X, destination.Z);
                double delta = Math.Atan2(Math.Sin(b - a), Math.Cos(b - a));
                int count = Math.Max(1, (int)Math.Ceiling(Math.Abs(delta) / (Math.PI / 8)));
                result.Add(new V3(Math.Sin(a) * radius, destination.Y, Math.Cos(a) * radius));
                for (int i = 1; i < count; i++)
                {
                    double angle = a + delta * i / count;
                    result.Add(new V3(Math.Sin(angle) * radius, destination.Y, Math.Cos(angle) * radius));
                }
            }
            result.Add(destination);
            return result;
        }

        void SetPhase(Phase next) { phase = next; phaseAt = Now; }

        public Command Drive(Command input)
        {
            input.Throttle = input.Yaw = input.Pitch = input.Roll = input.Strafe = input.Lift = 0;
            input.Boost = input.EngineOff = input.GearDown = input.Stop = false;
            input.Brake = true;
            var game = app?.CurrentGame;
            if (complete || game == null || !game.Playing || !game.World.Ready
                || !app.FlightControlsReady || !app.View.VisualReady
                || observedGeneration != game.Session.Generation || observedMid != game.World.Mid)
                return driven = input;
            if (phase != Phase.Travel && phase != Phase.ProbeTravel && phase != Phase.DenyExit
                && phase != Phase.DenyOutside && phase != Phase.AcceptHold)
                return driven = input;
            V3 target;
            if (phase == Phase.DenyExit || phase == Phase.DenyOutside) target = exitPoint;
            else if (phase == Phase.AcceptHold) target = gate;
            else
            {
                if (waypoints.Count == 0) return driven = input;
                while (waypoint < waypoints.Count - 1
                    && (game.Predictor.State.Position - waypoints[waypoint]).Length < 85) waypoint++;
                target = waypoints[waypoint];
            }
            return driven = Steer(input, game.Predictor.State, target);
        }

        // Pure arguments allow focused tests to execute this exact controller with real Flight.Advance.
        public static Command Steer(Command input, FlightState state, V3 target)
        {
            V3 offset = target - state.Position;
            if (state.Speed <= 0 || offset.Length < 1.5)
            { input.Brake = true; return input; }
            input.Brake = false;
            V3 desired = offset * 1.1;
            double cap = state.Speed * 1.5;
            if (desired.Length > cap) desired *= cap / desired.Length;
            var q = state.Rotation;
            V3 local = new Q4(-q.X, -q.Y, -q.Z, q.W).Rotate(desired);
            double turn = Math.Max(.1, state.Turn * state.HandlingTurn);
            input.Yaw = Clamp(-Math.Atan2(local.X, -local.Z) * 2 / turn, -1, 1);
            input.Pitch = Clamp(Math.Atan2(local.Y, Math.Sqrt(local.X * local.X + local.Z * local.Z)) * 2 / turn, -1, 1);
            input.Strafe = Clamp(local.X / (state.Speed * .7), -1, 1);
            input.Lift = Clamp(local.Y / (state.Speed * .7), -1, 1);
            input.Throttle = Clamp(-local.Z / state.Speed, -.45, 1);
            input.Boost = offset.Length > 350 && -local.Z > state.Speed * 1.1
                && -local.Z / desired.Length > .95;
            return input;
        }
        static double Clamp(double x, double low, double high) => Math.Max(low, Math.Min(high, x));

        static JObject Profile(JObject source)
        {
            var result = new JObject();
            // Exact public authoritative fields, not cookies/tokens or an entire arbitrary network frame.
            foreach (string key in new[] { "cargo", "vault", "credits", "tradeSeq", "skills", "fit", "lo", "owned", "up", "mounts" })
            {
                if (source[key] == null) throw new InvalidOperationException("Recovery profile missing " + key);
                result[key] = source[key].DeepClone();
            }
            return result;
        }

        void Sample()
        {
            var game = app.CurrentGame;
            var s = game.Predictor.State;
            maxSpeed = Math.Max(maxSpeed, s.Velocity.Length);
            if (positionSampled && positionMid == game.World.Mid && positionGeneration == game.Session.Generation)
                flownMeters += (s.Position - lastPosition).Length;
            lastPosition = s.Position; positionMid = game.World.Mid;
            positionGeneration = game.Session.Generation; positionSampled = true;
            if (Now - lastSample < .25 || samples.Count >= 3600) return;
            lastSample = Now;
            samples.Add(new JObject
            {
                ["seconds"] = Now - started, ["phase"] = phase.ToString(), ["sector"] = sector,
                ["generation"] = game.Session.Generation, ["mid"] = game.World.Mid, ["ship"] = game.You,
                ["position"] = new JArray(s.Position.Array()), ["speed"] = s.Velocity.Length,
                ["hp"] = game.Hp, ["shield"] = game.Shield, ["sequence"] = game.Predictor.Sequence,
                ["ack"] = game.Predictor.LastAck, ["pending"] = game.Predictor.Pending.Count,
                ["correctionMeters"] = game.Predictor.Correction, ["requestedCommand"] = driven.Wire(), ["serverNote"] = game.Note,
            });
        }

        void Event(string name, JObject detail)
        {
            if (events.Count >= 256) throw new InvalidOperationException("Event bound exceeded");
            events.Add(new JObject
            {
                ["event"] = name, ["seconds"] = Now - started, ["phase"] = phase.ToString(),
                ["sector"] = sector, ["leg"] = leg, ["generation"] = app.CurrentGame?.Session.Generation,
                ["mid"] = app.CurrentGame?.World.Mid, ["detail"] = detail,
            });
            File.WriteAllText(Path.Combine(Dir, "native-sector-events.json"), events.ToString());
        }

        void Capture(string name) => ScreenCapture.CaptureScreenshot(
            Path.Combine(Dir, "sector-" + events.Count.ToString("D3", CultureInfo.InvariantCulture) + "-" + name + ".png"));

        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert) return;
            errors++;
            if (errorMessages.Count < 16) errorMessages.Enqueue(type + ": " + message);
        }

        void Finish(bool ok, string reason)
        {
            if (complete) return;
            complete = true;
            DrainInputAcknowledgements = false;
            ok &= errors == 0;
            var game = app?.CurrentGame;
            try
            {
                Capture(ok ? "final" : "failure");
                File.WriteAllText(Path.Combine(Dir, "native-sector-smoke.json"), new JObject
                {
                    ["passed"] = ok, ["reason"] = reason, ["route"] = routeName,
                    ["routeCompleted"] = arrivals, ["recoveriesCompleted"] = recovered,
                    ["havenRecoveryProbeRequired"] = Array.IndexOf(route ?? new string[0], "haven") >= 0,
                    ["havenRecoveryProbeStarted"] = havenProbeStarted,
                    ["havenRecoveryProbeComplete"] = havenProbeComplete,
                    ["havenRecoveryProbes"] = havenProbes,
                    ["phase"] = phase.ToString(), ["elapsedSeconds"] = Now - started,
                    ["pilot"] = pilot, ["samePilot"] = pilot != null && game?.PilotId == pilot,
                    ["finalGeneration"] = game?.Session.Generation, ["finalSector"] = sector,
                    ["lastAck"] = game?.Predictor.LastAck, ["sequence"] = game?.Predictor.Sequence,
                    ["distanceMeters"] = flownMeters, ["maxSpeed"] = maxSpeed,
                    ["rimDeclined"] = denied, ["rimAccepted"] = accepted,
                    ["renderingErrors"] = errors, ["errors"] = new JArray(errorMessages),
                    ["physicalInputTested"] = false, ["input"] = "ordinary native Command axes; semantic risk UI buttons",
                    ["commandSequenceScope"] = "sample sequence/ack are real Predictor counters; requestedCommand sequence is assigned later by Game.Step",
                    ["cargoLossScenarioTested"] = false,
                    ["cargoScope"] = "Exact stationary recovery comparisons only. Black Rim death/ghost expiry may lose cargo; no universal preservation claim.",
                    ["unity"] = Application.unityVersion, ["platform"] = Application.platform.ToString(),
                    ["graphics"] = SystemInfo.graphicsDeviceName,
                    ["events"] = events, ["recoveries"] = recoveries, ["samples"] = samples,
                }.ToString());
            }
            catch (Exception e) { ok = false; Debug.LogError("Could not save sector evidence: " + e.Message); }
            Debug.Log("QUB3 native sector smoke " + (ok ? "PASS" : "FAIL") + ": " + reason);
            exitCode = ok ? 0 : 1;
            Invoke(nameof(Quit), .75f);
        }
        void Quit()
        {
            // Include errors from deferred screenshot/render work before the final process exit.
            if (errors != 0)
            {
                exitCode = 1;
                try
                {
                    string path = Path.Combine(Dir, "native-sector-smoke.json");
                    var report = JObject.Parse(File.ReadAllText(path));
                    report["passed"] = false;
                    report["renderingErrors"] = errors;
                    report["errors"] = new JArray(errorMessages);
                    File.WriteAllText(path, report.ToString());
                }
                catch (Exception e) { Debug.LogError("Could not update final sector errors: " + e.Message); }
            }
            Application.Quit(exitCode);
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
    }
}
#endif
