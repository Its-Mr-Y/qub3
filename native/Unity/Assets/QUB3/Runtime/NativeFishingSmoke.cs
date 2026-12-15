#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.FishingPolicy;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Qub3.UnityClient
{
    // Explicit fresh disposable 1.6 fixture ONLY. Drives ordinary host Input/Command;
    // never invokes Step, Flush, Receive, Send, fishCast, or grants an outcome.
    [DefaultExecutionOrder(1000)]
    public sealed class NativeFishingSmoke : MonoBehaviour
    {
        enum Stage { Ready, NoRigArm, NoRigDenied, Travel, Arm, Cast, Wait, Release,
            Retrieve, ReelRelease, End, OptionalCast, OptionalWait, OptionalHook,
            OptionalReel, OptionalCatchProfile, OptionalAbort, Reconnect, Complete }
        const double LimitSeconds = 240, TravelLimitSeconds = 155;
        static double ReadinessLimit(Stage current) => current == Stage.Ready ? 75
            : current == Stage.Travel ? TravelLimitSeconds : 40;
        readonly JArray observations = new JArray(), captures = new JArray(), checks = new JArray();
        readonly List<V3> route = new List<V3>();
        NativeApp app;
        NativeFishingView view;
        NativeFishingHUD hud;
        Keyboard keyboard, oldKeyboard;
        Mouse mouse, oldMouse;
        Gamepad pad, oldPad;
        InputSettings.BackgroundBehavior oldBackground;
        bool backgroundChanged, complete, passed, noRig, sawBite, sawReel, caught;
        int generation, mid, spawn, ship, waypoint, capturedFrame = -1, errors;
        long epoch, castSequence, deniedSequence;
        string pilot;
        double started, entered, lastObservation;
        Stage stage;
        JObject beforeProfile, acceptedCatch, acceptedCatchProfile;
        string optionalOutcome = "not-attempted";
        string captureDir;
        double Now => Time.realtimeSinceStartupAsDouble;
        sealed class Refusal : Exception
        {
            public readonly string Code;
            public Refusal(string code) { Code = code; }
        }
        static void Require(bool ok, string code)
        {
            if (!ok) throw new Refusal(code); // Code is a constant observer check, never a server message.
        }
        JObject ScopeFacts(Game g)
        {
            if (g == null) return new JObject { ["gamePresent"] = false };
            g.Ships.TryGetValue(g.You, out var own);
            object admittedActor = null, admittedWorld = null;
            bool privateFacts = false;
            try
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var actorField = typeof(Game).GetField("ownScopeActor", flags);
                var worldField = typeof(Game).GetField("ownScopeWorld", flags);
                if (actorField != null && worldField != null)
                {
                    admittedActor = actorField.GetValue(g);
                    admittedWorld = worldField.GetValue(g);
                    privateFacts = true;
                }
            }
            catch (Exception) { } // Observation must not change a smoke outcome.
            return new JObject {
                ["gamePresent"] = true, ["flightControlsReady"] = app.FlightControlsReady,
                ["visualReady"] = app.View.VisualReady,
                ["geometryCompleted"] = app.View.InitialGeometryCompleted,
                ["geometryTotal"] = app.View.InitialGeometryTotal,
                ["loadingPhase"] = app.Loading.Snapshot.Phase.ToString(),
                ["loadingReady"] = app.Loading.Snapshot.IsReady,
                ["generation"] = g.Generation,
                ["sessionGeneration"] = g.Session.Generation, ["connected"] = g.Session.Connected,
                ["fatal"] = g.Fatal, ["playing"] = g.Playing, ["localAlive"] = g.LocalAlive,
                ["sector"] = g.Sector, ["mid"] = g.MatchMid, ["worldEpoch"] = g.WorldEpoch,
                ["predictorSpawn"] = g.Predictor.Spawn, ["you"] = g.You,
                ["samePilotAsStart"] = pilot != null && pilot == g.PilotId,
                ["worldReady"] = g.World.Ready, ["strictSector"] = g.World.StrictSector,
                ["editsReady"] = g.World.Edits.Ready,
                ["declaredBodyCount"] = g.World.DeclaredBodyCount,
                ["bodyCount"] = g.World.Bodies.Count, ["fieldCount"] = g.World.Edits.FieldCount,
                ["fishingSupported"] = g.FishingSupported, ["scopeCurrent"] = g.FishingScopeCurrent(),
                ["rigFitted"] = g.FishingRigFitted, ["fitProfileKnown"] = g.Fitted.HasAcceptedProfile,
                ["ownPresent"] = own != null, ["ownHidden"] = own?.Hidden,
                ["ownGeneration"] = own?.ScopeGeneration, ["ownMid"] = own?.ScopeMid,
                ["ownEpoch"] = own?.ScopeWorldEpoch, ["ownSpawn"] = own?.ScopeSpawn,
                ["privateFactsAvailable"] = privateFacts,
                ["privateActorReferenceEqual"] = privateFacts && own != null && ReferenceEquals(admittedActor, own),
                ["privateWorldReferenceEqual"] = privateFacts && ReferenceEquals(admittedWorld, g.World),
                ["phaseKnown"] = g.Fishing.Phase.Known, ["noRawPacketsOrProfiles"] = true
            };
        }
        void Awake()
        {
            app = GetComponent<NativeApp>();
            view = GetComponent<NativeFishingView>();
            hud = GetComponent<NativeFishingHUD>();
            started = entered = Now;
            captureDir = Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR");
            noRig = Array.IndexOf(Environment.GetCommandLineArgs(), "--native-fishing-smoke-no-rig") >= 0;
            Application.logMessageReceived += OnLog;
            try
            {
                Require(app != null && view != null && hud != null && app.SmokeMode,
                    "missing-development-smoke-components");
                Require(!string.IsNullOrEmpty(captureDir), "missing-capture-directory");
                oldBackground = InputSystem.settings.backgroundBehavior;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                backgroundChanged = true;
                oldKeyboard = Keyboard.current; oldMouse = Mouse.current; oldPad = Gamepad.current;
                keyboard = InputSystem.AddDevice<Keyboard>("QUB3FishingSmokeKeyboard");
                mouse = InputSystem.AddDevice<Mouse>("QUB3FishingSmokeMouse");
                pad = InputSystem.AddDevice<Gamepad>("QUB3FishingSmokeGamepad");
                Queue(false);
            }
            catch (Exception ex) { Finish(false, "setup-" + ex.GetType().Name); }
        }
        void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Assert || type == LogType.Exception) errors++;
        }
        void Current()
        {
            if (keyboard != null && keyboard.added) keyboard.MakeCurrent();
            if (mouse != null && mouse.added) mouse.MakeCurrent();
            if (pad != null && pad.added) pad.MakeCurrent();
        }
        // Queued InputSystem events apply next input update, before the ordinary NativeApp sampler.
        void Queue(bool fire, Key key = Key.None)
        {
            Current();
            InputSystem.QueueStateEvent(keyboard, key == Key.None ? new KeyboardState() : new KeyboardState(key));
            var pointer = new MouseState { position = new Vector2(Screen.width / 2f, Screen.height / 2f) };
            if (fire) pointer = pointer.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(mouse, pointer);
            InputSystem.QueueStateEvent(pad, new GamepadState());
        }
        void StageTo(Stage next)
        {
            stage = next; entered = Now;
            observations.Add(new JObject { ["stage"] = next.ToString(), ["seconds"] = Now - started,
                ["sector"] = app?.CurrentGame?.Sector, ["generation"] = app?.CurrentGame?.Generation,
                ["mid"] = app?.CurrentGame?.MatchMid });
        }
        // Navigation only; FIRE is always sampled from actual virtual InputSystem devices.
        public Command Drive(Command command)
        {
            command.Throttle = command.Yaw = command.Pitch = command.Roll = command.Strafe = command.Lift = 0;
            command.Boost = command.EngineOff = command.GearDown = command.Stop = false;
            command.Brake = true;
            Game g = app?.CurrentGame;
            if (stage != Stage.Travel || g == null || g.Sector != "hub" || g.MatchMid != mid
                || g.Generation != generation || !app.FlightControlsReady || app.IsOverlayOpen || route.Count == 0)
                return command;
            while (waypoint < route.Count - 1 && (g.Predictor.State.Position - route[waypoint]).Length < 85)
                waypoint++;
            return NativeSectorSmoke.Steer(command, g.Predictor.State, route[waypoint]);
        }
        void Capture(string label)
        {
            Require(Time.frameCount > capturedFrame, "screenshot-requests-not-distinct-frames");
            capturedFrame = Time.frameCount;
            var name = "native-fishing-" + label + ".png";
            ScreenCapture.CaptureScreenshot(Path.Combine(captureDir, name));
            captures.Add(new JObject { ["file"] = name, ["frame"] = capturedFrame,
                ["phase"] = app.CurrentGame?.Fishing.Phase.Snapshot?.Phase.ToString() });
        }
        void Observe(Game g)
        {
            if (Now - lastObservation < .35 || observations.Count > 250) return;
            lastObservation = Now;
            var phase = g.Fishing.Phase.Snapshot;
            if (phase?.Phase == FishingPhase.Bite) sawBite = true;
            if (phase?.Phase == FishingPhase.Reel) sawReel = true;
            if (g.Fishing.LastCatch != null && acceptedCatch == null)
            {
                acceptedCatch = (JObject)g.Fishing.LastCatch.DeepClone(); // accepted private fcatch only
                caught = true;
            }
            if (acceptedCatch != null && g.Station.Profile != null)
                acceptedCatchProfile = (JObject)g.Station.Profile.DeepClone(); // may arrive after fcatch
            var draw = view.OwnRopeReceiptForSmoke(g);
            observations.Add(new JObject { ["stage"] = stage.ToString(), ["seconds"] = Now - started,
                ["sector"] = g.Sector, ["generation"] = g.Generation, ["mid"] = g.MatchMid,
                ["spawn"] = g.Predictor.Spawn, ["worldEpoch"] = g.WorldEpoch,
                ["scope"] = g.FishingScopeCurrent(), ["localAlive"] = g.LocalAlive,
                ["rig"] = g.FishingRigFitted, ["mode"] = app.FishingToolMode,
                ["phaseKnown"] = g.Fishing.Phase.Known, ["phase"] = phase?.Phase.ToString(),
                ["ownLine"] = g.Fishing.LocalLine(g.You) != null,
                ["ownDrawFrame"] = draw.Frame,
                ["ownNearSubmittedLinks"] = draw.NearSubmittedLinks,
                ["ownFarEnabledVertices"] = draw.FarEnabledVertices,
                ["ownDrawSubmissionCurrent"] = draw.HasCurrentSubmission,
                // Passive reads AFTER the existing strict receipt. None is not success.
                ["ownDrawRefusal"] = view.OwnRopeRefusalForSmoke(g).ToString(),
                ["ownSceneRefusal"] = view.OwnSceneRefusalForSmoke(g).ToString(),
                ["ownWorldRefusal"] = view.OwnWorldRefusalForSmoke(g).ToString(),
                ["ownShipRefusal"] = view.OwnShipRefusalForSmoke(g).ToString(),
                ["ownFailedShipId"] = view.OwnFailedShipIdForSmoke(g),
                ["catchCard"] = hud.CatchCardVisibleForSmoke,
                ["seq"] = g.Predictor.Sequence, ["ack"] = g.Predictor.LastAck });
        }
        void BeginTravel(Game g)
        {
            JObject gate = null;
            foreach (JObject candidate in g.World.Gates)
                if ((string)candidate["to"] == "drift") { gate = candidate; break; }
            Require(gate != null, "missing-authoritative-drift-gate");
            route.AddRange(NativeSectorSmoke.PlanWaypoints(g.Predictor.State.Position,
                FlightState.Vector(gate["p"]), true));
            Require(route.Count > 0, "empty-source-gate-route");
            StageTo(Stage.Travel);
        }
        bool CurrentIdentity(Game g) => g.Generation == generation && g.MatchMid == mid
            && g.Predictor.Spawn == spawn && g.WorldEpoch == epoch && g.You == ship
            && g.PilotId == pilot && g.FishingScopeCurrent() && g.LocalAlive;
        void LateUpdate()
        {
            if (complete) return;
            try
            {
                Require(Now - started < LimitSeconds, "overall-timeout");
                Require(errors == 0, "unity-error");
                Game g = app.CurrentGame;
                if (g == null || !g.Session.Connected || !app.FlightControlsReady || !g.World.Ready || app.IsOverlayOpen)
                {
                    Require(Now - entered < ReadinessLimit(stage),
                        "sign-in-or-world-readiness-timeout");
                    return;
                }
                Require(!g.Fatal && g.FishingSupported && g.Session.RequestedMinor == 6,
                    "not-actual-negotiated-fishing-6");
                Observe(g);
                if (stage == Stage.Ready)
                {
                    // Hub has ordinary flight/sector readiness but NO fishing input scope.
                    // Travel first; neither no-rig nor rig may arm T in Hub.
                    Require(g.Sector == "hub" && !g.FishingScopeCurrent() && g.LocalAlive
                        && g.Generation == g.Session.Generation && g.MatchMid >= 0
                        && g.Predictor.Spawn >= 0 && !app.IsOverlayOpen
                        && !string.IsNullOrEmpty(g.PilotId), "fresh-hub-refusal");
                    pilot = g.PilotId; generation = g.Generation; mid = g.MatchMid;
                    spawn = g.Predictor.Spawn; epoch = g.WorldEpoch; ship = g.You;
                    Require(noRig ? !g.FishingRigFitted : g.FishingRigFitted,
                        noRig ? "no-rig-fixture-has-rig" : "source-legal-fixture-rig-missing");
                    beforeProfile = g.Station.Profile == null ? null : (JObject)g.Station.Profile.DeepClone();
                    checks.Add("fresh-hub-normal-flight-not-fishing-scope");
                    BeginTravel(g);
                    return;
                }
                if (stage == Stage.Reconnect)
                {
                    if (g.Generation <= generation) return;
                    Require(g.PilotId == pilot && g.FishingScopeCurrent() && g.LocalAlive
                        && g.WorldEpoch != epoch && g.Fishing.LocalLine(g.You) == null
                        && g.Fishing.Phase.Snapshot == null, "same-pilot-reconnect-scope-or-lines");
                    Capture("reconnect"); checks.Add("ordinary-same-pilot-reconnect-cleared-lines");
                    Finish(true, noRig ? "denied-mode-no-guns-and-reconnect" : "cast-retrieve-clear-and-reconnect");
                    return;
                }
                if (stage == Stage.Travel)
                {
                    Require(Now - entered < TravelLimitSeconds, "hub-to-drift-normal-gate-timeout");
                    if (g.Sector == "hub") { Require(g.MatchMid == mid, "hub-identity-changed"); return; }
                    Require(g.Sector == "drift" && g.MatchMid != mid && g.PilotId == pilot
                        && g.FishingScopeCurrent() && g.LocalAlive
                        && (noRig ? !g.FishingRigFitted : g.FishingRigFitted),
                        "drift-gate-scope-or-fixture-rig-refusal");
                    generation = g.Generation; mid = g.MatchMid; spawn = g.Predictor.Spawn;
                    epoch = g.WorldEpoch; ship = g.You;
                    checks.Add(noRig ? "ordinary-hub-to-drift-gate-without-rig"
                        : "ordinary-hub-to-drift-gate-with-original-rig");
                    Queue(false, Key.T); StageTo(noRig ? Stage.NoRigArm : Stage.Arm);
                    return;
                }
                Require(CurrentIdentity(g), "fishing-match-scope-changed");
                if (stage == Stage.NoRigArm || stage == Stage.Arm)
                {
                    if (Now - entered < .2) return;
                    Require(app.FishingToolMode, "host-tool-mode-not-toggled-by-key-t");
                    Queue(false); // release T before sampling held fire
                    Queue(true); StageTo(stage == Stage.Arm ? Stage.Cast : Stage.NoRigDenied);
                    return;
                }
                if (stage == Stage.NoRigDenied)
                {
                    if (Now - entered < .2) return;
                    Require(app.FishingToolMode && !g.FishingRigFitted, "denied-mode-context-lost");
                    Require(!app.LastCommand.FirePrimary && !app.LastCommand.FireSecondary
                        && !app.LastCommand.FishingTool && (app.LastCommand.Flags & 35) == 0
                        && g.Fishing.Phase.Snapshot == null,
                        "denied-fishing-mode-fired-gun-or-created-line");
                    if (deniedSequence == 0) deniedSequence = g.Predictor.Sequence;
                    Require(Now - entered < 6, "denied-command-ack-timeout");
                    if (g.Predictor.LastAck < deniedSequence) return;
                    Require(g.Combat.OwnBeamEvents == 0 && g.Combat.OwnBoltEvents == 0,
                        "denied-tool-attempt-emitted-own-gun-event");
                    checks.Add("actual-host-no-rig-mode-no-gun-and-normal-server-ack");
                    Queue(false); StageTo(Stage.Reconnect); app.ReconnectForFishingSmoke();
                    return;
                }
                if (stage == Stage.Cast)
                {
                    Require(Now - entered < 10, "no-accepted-private-fs-wait");
                    if (Now - entered < .15) return;
                    Require(app.LastCommand.FirePrimary && app.LastCommand.FishingTool
                        && !app.LastCommand.FireSecondary && (app.LastCommand.Flags & 35) == 33,
                        "fishing-mode-host-command-not-admitted");
                    if (castSequence == 0) castSequence = g.Predictor.Sequence; // first actual held-input sequence, not moving tail
                    var phase = g.Fishing.Phase.Snapshot;
                    if (phase?.Phase != FishingPhase.Wait) return; // sent cast alone proves nothing
                    Require(g.Fishing.LocalLine(g.You) != null, "accepted-wait-missing-own-line");
                    Capture("accepted-wait"); checks.Add("actual-node-private-fs-wait-and-own-line");
                    Queue(false); StageTo(Stage.Wait);
                    return;
                }
                if (stage == Stage.Wait)
                {
                    Require(Now - entered < 4, "cast-ack-or-render-refusal");
                    var phase = g.Fishing.Phase.Snapshot;
                    if (phase?.Phase == FishingPhase.Bite) sawBite = true;
                    // The source switches to near chain for a chase camera <500; distant line is then disabled.
                    // Require a CURRENT accepted own line and actual near draw submission OR live far renderer.
                    var draw = view.OwnRopeReceiptForSmoke(g);
                    if (g.Predictor.LastAck < castSequence || !draw.HasCurrentSubmission) return;
                    Require(g.Fishing.LocalLine(g.You) != null, "line-lost-before-reel-input");
                    if (Now - entered < .6) return; // source fishIn: wait press only after t0 + .4
                    checks.Add("cast-ack-and-current-own-near-submission-or-far-renderer");
                    Capture("own-rope-draw-submission");
                    Queue(true); StageTo(Stage.Release);
                    return;
                }
                if (stage == Stage.Release)
                {
                    Require(Now - entered < 9, "no-accepted-retrieve-or-bite");
                    var phase = g.Fishing.Phase.Snapshot;
                    if (phase?.Phase == FishingPhase.Bite || phase?.Phase == FishingPhase.Reel) sawBite = true;
                    if (phase?.Phase != FishingPhase.Retrieve && phase?.Phase != FishingPhase.Reel) return;
                    if (phase.Phase == FishingPhase.Reel) sawReel = true;
                    checks.Add("original-second-press-server-retrieve-or-reel");
                    Capture("server-reel-phase"); Queue(false); StageTo(Stage.Retrieve);
                    return;
                }
                if (stage == Stage.Retrieve)
                {
                    Require(Now - entered < 6, "release-input-timeout");
                    if (Now - entered < .25) return;
                    // Context stays fitted; Flight.Flags must omit bit32 when primary is released.
                    Require(!app.LastCommand.FirePrimary && !app.LastCommand.FireSecondary
                        && app.LastCommand.FishingTool && (app.LastCommand.Flags & 35) == 0,
                        "release-sent-tool-or-weapon-bit");
                    checks.Add("mouse-release-sends-no-fishing-flag");
                    // A third press ends retrieval through source fishIn(s,c,rig,held).
                    Queue(true); StageTo(Stage.ReelRelease);
                    return;
                }
                if (stage == Stage.ReelRelease)
                {
                    Require(Now - entered < 10, "no-accepted-private-fs-end");
                    if (g.Fishing.Phase.Snapshot != null) return;
                    Require(g.Fishing.Phase.Known && g.Fishing.LocalLine(g.You) == null,
                        "server-end-did-not-clear-own-line");
                    checks.Add("third-press-accepted-private-fs-end-and-line-retired");
                    Capture("ended"); Queue(false); StageTo(Stage.End);
                    return;
                }
                if (stage == Stage.End)
                {
                    if (Now - entered < .45) return;
                    var retiredDraw = view.OwnRopeReceiptForSmoke(g);
                    Require(retiredDraw.NearSubmittedLinks == 0 && retiredDraw.FarEnabledVertices == 0,
                        "ended-rope-draw-retained-own-line");
                    checks.Add("own-near-and-far-rope-receipts-retired-after-node-end");
                    // Optional ordinary second cast: source gas exposure and RNG may not bite.
                    // Record refusal honestly, never weaken required cast/retrieve gates.
                    Queue(true); StageTo(Stage.OptionalCast);
                    return;
                }
                if (stage == Stage.OptionalCast)
                {
                    if (g.Fishing.Phase.Snapshot?.Phase == FishingPhase.Wait)
                    {
                        Queue(false); optionalOutcome = "accepted-second-cast-waiting-for-natural-bite";
                        StageTo(Stage.OptionalWait); return;
                    }
                    if (Now - entered > 8)
                    {
                        optionalOutcome = "second-cast-not-accepted";
                        Queue(false); StageTo(Stage.Reconnect); app.ReconnectForFishingSmoke();
                    }
                    return;
                }
                if (stage == Stage.OptionalWait)
                {
                    var phase = g.Fishing.Phase.Snapshot;
                    if (phase?.Phase == FishingPhase.Bite)
                    {
                        sawBite = true; optionalOutcome = "private-bite-received";
                        Capture("natural-bite"); Queue(true); StageTo(Stage.OptionalHook); return;
                    }
                    if (phase == null && g.Fishing.Phase.Known)
                    {
                        optionalOutcome = "line-ended-before-natural-bite";
                        StageTo(Stage.Reconnect); app.ReconnectForFishingSmoke(); return;
                    }
                    if (Now - entered > 15)
                    {
                        optionalOutcome = "no-bite-in-15s-source-exposure-unknown";
                        Queue(false, Key.T); StageTo(Stage.OptionalAbort);
                    }
                    return;
                }
                if (stage == Stage.OptionalHook)
                {
                    var phase = g.Fishing.Phase.Snapshot;
                    if (phase?.Phase == FishingPhase.Reel)
                    {
                        sawReel = true; optionalOutcome = "accepted-private-reel";
                        Capture("natural-hooked-creature"); StageTo(Stage.OptionalReel); return;
                    }
                    if (phase == null && g.Fishing.Phase.Known || Now - entered > 5)
                    {
                        optionalOutcome = "hook-window-missed-or-line-ended";
                        Queue(false, Key.T); StageTo(Stage.OptionalAbort);
                    }
                    return;
                }
                if (stage == Stage.OptionalReel)
                {
                    if (acceptedCatch != null)
                    {
                        optionalOutcome = "authoritative-private-fcatch-observed";
                        Capture("private-catch"); Queue(false);
                        StageTo(Stage.OptionalCatchProfile); return;
                    }
                    if (g.Fishing.Phase.Snapshot == null && g.Fishing.Phase.Known
                        && Now - entered > 1)
                    {
                        optionalOutcome = "reel-ended-without-catch";
                        Queue(false); StageTo(Stage.Reconnect); app.ReconnectForFishingSmoke(); return;
                    }
                    if (Now - entered > 15)
                    {
                        optionalOutcome = "reel-bounded-without-outcome";
                        Queue(false, Key.T); StageTo(Stage.OptionalAbort);
                    }
                    return;
                }
                if (stage == Stage.OptionalCatchProfile)
                {
                    // fcatch and cg are separate accepted messages; allow the ordinary
                    // profile update before reconnect, without manufacturing inventory.
                    string id = (string)acceptedCatch?["id"];
                    JToken prior = id == null ? null : beforeProfile?["cargo"]?[id];
                    JToken updated = id == null ? null : acceptedCatchProfile?["cargo"]?[id];
                    if ((bool?)acceptedCatch?["kept"] != true
                        || TryCount(prior, out long before) && TryCount(updated, out long after) && after == before + 1
                        || Now - entered > 3)
                    {
                        Queue(false); StageTo(Stage.Reconnect); app.ReconnectForFishingSmoke();
                    }
                    return;
                }
                if (stage == Stage.OptionalAbort)
                {
                    if (g.Fishing.Phase.Known && g.Fishing.Phase.Snapshot == null)
                    {
                        Queue(false); StageTo(Stage.Reconnect); app.ReconnectForFishingSmoke();
                    }
                    else Require(Now - entered < 6, "ordinary-key-t-fishx-end-timeout");
                }
            }
            catch (Exception ex) { Finish(false, stage + "-" +
                (ex is Refusal refusal ? refusal.Code : ex.GetType().Name)); }
        }
        static bool TryCount(JToken token, out long n)
        {
            n = 0;
            return token?.Type == JTokenType.Integer
                && long.TryParse(token.ToString(), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out n)
                && n >= 0 && n <= 9007199254740991L;
        }
        void Finish(bool success, string reason)
        {
            if (complete) return;
            complete = true;
            passed = success && errors == 0;
            Game g = app?.CurrentGame;
            JObject lastCatch = acceptedCatch;
            // A private fcatch is necessary, but station profile inventory is independently observed.
            string catchId = (string)lastCatch?["id"];
            JToken before = catchId == null ? null : beforeProfile?["cargo"]?[catchId];
            JToken after = catchId == null ? null : acceptedCatchProfile?["cargo"]?[catchId];
            try
            {
                if (!string.IsNullOrEmpty(captureDir))
                {
                    Directory.CreateDirectory(captureDir);
                    File.WriteAllText(Path.Combine(captureDir, "native-fishing-smoke.json"),
                        new JObject { ["passed"] = passed, ["scope"] = noRig ? "no-rig-denial" : "cast-retrieve-clear",
                            ["reasonCode"] = reason, ["seconds"] = Now - started,
                            ["scopeFacts"] = ScopeFacts(g), ["diagnosticVersion"] = 2,
                            ["checks"] = checks, ["observations"] = observations, ["screenshots"] = captures,
                            ["unityErrorCount"] = errors, ["samePilotReconnect"] = success,
                            ["observedPrivateBite"] = sawBite, ["observedPrivateReel"] = sawReel,
                            ["observedPrivateCatch"] = caught, ["catchId"] = catchId,
                            ["optionalOutcome"] = optionalOutcome,
                            ["acceptedCargoBefore"] = before?.Type == JTokenType.Integer ? before.DeepClone() : null,
                            ["acceptedCargoAfter"] = after?.Type == JTokenType.Integer ? after.DeepClone() : null,
                            ["inventoryReceiptVerified"] = (bool?)lastCatch?["kept"] == true
                                && TryCount(before, out long beforeCount) && TryCount(after, out long afterCount)
                                && afterCount == beforeCount + 1,
                            ["catchAcceptance"] = caught ? "private-catch-observed-profile-may-be-pending"
                                : "not-observed-RNG-cloud-exposure-unverified",
                            ["physicalControllerTested"] = false, ["actualScreenshotVisualApproval"] = false,
                            ["unity"] = Application.unityVersion }.ToString());
                }
            }
            catch (Exception) { passed = false; Debug.LogError("fishing smoke evidence write refused"); }
            Cleanup();
            Debug.Log("QUB3 native fishing smoke " + (passed ? "PASS scoped" : "REFUSED") + " " + reason);
            Invoke(nameof(Quit), .8f);
        }
        void Quit()
        {
            Application.logMessageReceived -= OnLog;
            if (!Application.isEditor) Application.Quit(passed && errors == 0 ? 0 : 1);
            else if (!passed || errors != 0) Debug.LogError("Fishing smoke refused");
        }
        void Cleanup()
        {
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
            if (pad != null && pad.added) InputSystem.RemoveDevice(pad);
            if (oldKeyboard != null && oldKeyboard.added) oldKeyboard.MakeCurrent();
            if (oldMouse != null && oldMouse.added) oldMouse.MakeCurrent();
            if (oldPad != null && oldPad.added) oldPad.MakeCurrent();
            if (backgroundChanged) InputSystem.settings.backgroundBehavior = oldBackground;
        }
        void OnDestroy() { Application.logMessageReceived -= OnLog; if (!complete) Cleanup(); }
    }
}
#endif
