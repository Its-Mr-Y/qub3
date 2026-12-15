#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Qub3.UnityClient
{
    // Opt-in disposable Node 1.3 player observer. Drives only real InputSystem devices;
    // the host alone owns prediction, packets, camera selection, rendering and recovery.
    [DefaultExecutionOrder(1000)]
    public sealed class NativeFreecamSmoke : MonoBehaviour
    {
        enum Phase { Hub, Enter, Move, Toggle, Flight, Reenter, Menu, Reconnect, Recover, FreshFlight, Done }
        const double Limit = 115;
        readonly JArray checks = new JArray(), captures = new JArray(), commandTrace = new JArray();
        NativeApp app;
        World firstWorld;
        RemoteShip firstActor;
        Keyboard keyboard, oldKeyboard;
        Mouse mouse, oldMouse;
        Gamepad pad, oldPad;
        InputSettings.BackgroundBehavior oldBackground;
        bool backgroundChanged, done, passed, menuSent, reconnectSent;
        int errors, frameCaptured = -1, generation, mid, spawn, ship, lastDrawFrame = -1;
        int recoveryGeneration, movingFrames;
        long epoch, startSeq, startAck, lastSeq;
        string pilot, dir;
        V3 initialShip, recoveredShip, cameraAtExit, oldCamera;
        double began, entered, lastCameraDrawSeconds;
        Phase phase;
        double Now => Time.realtimeSinceStartupAsDouble;
        static void Need(bool ok, string code) { if (!ok) throw new InvalidOperationException(code); }
        static bool Flag(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Flag("--native-freecam-smoke")) return;
            var host = FindFirstObjectByType<NativeApp>();
            if (host != null) host.gameObject.AddComponent<NativeFreecamSmoke>();
            else Debug.LogError("freecam-smoke: missing native host");
        }
        void Awake()
        {
            app = GetComponent<NativeApp>();
            began = entered = Now;
            dir = Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR");
            Application.logMessageReceived += Log;
            try
            {
                Need(app != null && !app.SmokeMode, "exclusive-host-required");
                var args = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(args, "--native-server");
                string requested = index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
                Need(NativeFreecamSmokeGuard.Admit(args, requested, true, true, false),
                    "exclusive-explicit-loopback-sector-flags-required");
                Need(!string.IsNullOrEmpty(dir), "capture-directory-required");
                Directory.CreateDirectory(dir);
                oldBackground = InputSystem.settings.backgroundBehavior;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                backgroundChanged = true;
                oldKeyboard = Keyboard.current; oldMouse = Mouse.current; oldPad = Gamepad.current;
                keyboard = InputSystem.AddDevice<Keyboard>("QUB3FreecamSmokeKeyboard");
                mouse = InputSystem.AddDevice<Mouse>("QUB3FreecamSmokeMouse");
                pad = InputSystem.AddDevice<Gamepad>("QUB3FreecamSmokePad");
                Queue();
                checks.Add("awake-no-authentication");
            }
            catch (Exception e)
            {
                if (app != null) app.enabled = false; // BEFORE NativeApp.Start: no default-host auth
                Finish(false, e is InvalidOperationException ? e.Message : "setup-" + e.GetType().Name);
            }
        }
        // Unity resumes this coroutine after NativeApp.Start (execution order -100) has
        // parsed the server and requested capability. Awake must never authenticate.
        IEnumerator Start()
        {
            yield return null;
            if (done) yield break;
            try
            {
                const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
                var endpoint = typeof(NativeApp).GetField("endpoint", f);
                var sectors = typeof(NativeApp).GetField("nativeSectorsRequested", f);
                var combat = typeof(NativeApp).GetField("nativeCombatRequested", f);
                var social = typeof(NativeApp).GetField("nativeSocialRequested", f);
                var session = typeof(NativeApp).GetField("session", f);
                var signIn = typeof(NativeApp).GetMethod("SignIn", f);
                Need(endpoint != null && sectors != null && combat != null && social != null
                    && session != null && signIn != null, "host-configuration-unavailable");
                Need(NativeFreecamSmokeGuard.Admit(Environment.GetCommandLineArgs(),
                    endpoint.GetValue(app) as string, (bool)sectors.GetValue(app), true,
                    app.CurrentGame != null || session.GetValue(app) != null || app.AccountBusyForSmoke
                    || app.SmokeMode) && !(bool)combat.GetValue(app) && !(bool)social.GetValue(app),
                    "post-start-exact-minor-3-refused");
                app.SmokeMode = true;
                app.AccountFormsForSmoke.User = "nativefixture";
                app.AccountFormsForSmoke.Password = "fixture-native-password";
                signIn.Invoke(app, null); // ordinary fixture sign-in, never a fabricated session
                checks.Add("post-start-exact-loopback-minor-3-ordinary-sign-in");
            }
            catch (Exception e) { Finish(false, e is InvalidOperationException ? e.Message : "startup-" + e.GetType().Name); }
        }
        void Log(string msg, string stack, LogType type)
        { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++; }
        void Queue(Key key = Key.None, bool move = false, bool look = false, bool boost = false)
        {
            if (keyboard == null || !keyboard.added) return;
            keyboard.MakeCurrent(); mouse.MakeCurrent(); pad.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, move
                ? (boost ? new KeyboardState(Key.W, Key.D, Key.LeftShift) : new KeyboardState(Key.W))
                : key == Key.None ? new KeyboardState() : new KeyboardState(key));
            InputSystem.QueueStateEvent(mouse, new MouseState { position = new Vector2(Screen.width / 2f, Screen.height / 2f) });
            InputSystem.QueueStateEvent(pad, new GamepadState { rightStick = look ? new Vector2(.55f, -.35f) : Vector2.zero });
        }
        void To(Phase next) { phase = next; entered = Now; checks.Add(next.ToString()); Queue(); }
        void Capture(string label)
        {
            Need(Time.frameCount > frameCaptured, "capture-needs-distinct-render-frame");
            frameCaptured = Time.frameCount;
            string name = "native-freecam-" + label + ".png";
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name));
            captures.Add(new JObject { ["file"] = name, ["frame"] = frameCaptured,
                ["cameraSourcePinned"] = app.View.Freecam.Active });
        }
        bool Scoped(Game g)
        {
            if (g == null || !g.Session.Connected || !g.Playing || !g.LocalAlive || g.Fatal
                || !g.Welcomed || !g.SectorTravelSupported || g.Session.RequestedMinor != 3
                || g.Sector != "hub" || !app.FlightControlsReady || !app.View.VisualReady
                || app.View.InitialGeometryCompleted != app.View.InitialGeometryTotal
                || !g.World.StrictSector || g.World.DeclaredBodyCount != g.World.Bodies.Count
                || !g.Ships.TryGetValue(g.You, out var own)) return false;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
            var actor = typeof(Game).GetField("ownScopeActor", f);
            var world = typeof(Game).GetField("ownScopeWorld", f);
            return actor != null && world != null && ReferenceEquals(actor.GetValue(g), own)
                && ReferenceEquals(world.GetValue(g), g.World) && ReferenceEquals(g.Predictor.World, g.World)
                && NativeFreecamSmokeGuard.Scope(g.Generation, g.Session.Generation,
                    g.MatchMid, g.World.Edits.MatchId, g.WorldEpoch, g.World.Edits.WorldEpoch,
                    g.Predictor.Spawn, own.ScopeGeneration, own.ScopeMid, own.ScopeWorldEpoch,
                    own.ScopeSpawn, g.World.Ready, g.World.Edits.Ready, own.Hidden,
                    g.Predictor.Sequence, g.Predictor.LastAck);
        }
        void Same(Game g)
        {
            Need(Scoped(g) && g.Generation == generation && g.MatchMid == mid && g.WorldEpoch == epoch
                && g.Predictor.Spawn == spawn && g.You == ship && g.PilotId == pilot,
                "original-private-own-world-spawn-ack-scope-lost");
        }
        void CameraDraw(Game g)
        {
            Need(app.View.Freecam.SameScope(g.Generation, g.WorldEpoch, g.MatchMid,
                g.Predictor.Spawn, g.Sector), "freecam-source-scope-inactive");
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
            var clock = typeof(WorldView).GetField("remoteFrameSeconds", f);
            Need(clock != null, "draw-clock-unavailable");
            double drawnAt = (double)clock.GetValue(app.View);
            Need(drawnAt > lastCameraDrawSeconds && drawnAt <= Now && Now - drawnAt < .25,
                "camera-not-drawn-this-observation-frame");
            lastCameraDrawSeconds = drawnAt;
            var cam = app.View.FlightCamera;
            Need(cam != null && cam.isActiveAndEnabled, "actual-camera-unavailable");
            var expected = app.View.Relative(app.View.Freecam.Position);
            var actual = cam.transform.position;
            // Float conversion in WorldView.Relative (wire double -> float, sign Z).
            // Eight float ULPs at the relative magnitude, with a small zero floor.
            float scale = Mathf.Max(1, Mathf.Abs(expected.x), Mathf.Abs(expected.y), Mathf.Abs(expected.z));
            float epsilon = scale * (8f / 8388608f);
            Need(Vector3.Distance(expected, actual) <= epsilon, "camera-after-draw-not-source-relative");
            Need(Quaternion.Angle(cam.transform.rotation, WorldView.Rotation(app.View.Freecam.Rotation)) < .06f,
                "camera-after-draw-not-source-rotation");
        }
        // The first Escape edge is still owned by freecam and must pass the exact
        // SourceFreecam.Neutral predicate. On later menu frames the host stamps a
        // fire timestamp even with fire denied; Core Command.Wire omits that
        // metadata unless a fire bit exists. Never discard an actionable input,
        // invalid timestamp, retained toggle, brake, or any hidden command flag.
        static bool MenuCommandNeutral(Command sampled, bool engineOff, bool gearDown)
        {
            if (sampled.FirePrimary || sampled.FireSecondary || sampled.FireTimeMs < 0
                || double.IsNaN(sampled.FireTimeMs) || double.IsInfinity(sampled.FireTimeMs))
                return false;
            sampled.Brake = true; // freecam-exit frame sends Brake=true; ordinary menu frames send Brake=false (browser parity)
            sampled.FireTimeMs = 0; // value-type COPY only; the host's command is untouched
            return NativeFreecamSmokeGuard.Neutral(sampled, engineOff, gearDown);
        }
        // Passive bounded evidence. A menu is not an active freecam: record the raw
        // command AND the independently predicted/host toggle flags before refusing.
        // No command, pilot, camera, ACK, or host state is modified here.
        void ObserveCommand(Game g, long previousSeq)
        {
            if (g == null || phase == Phase.Hub || phase == Phase.Recover || phase == Phase.Done) return;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var engineField = typeof(NativeApp).GetField("engineOff", flags);
            var gearField = typeof(NativeApp).GetField("gearDown", flags);
            var drawField = typeof(WorldView).GetField("remoteFrameSeconds", flags);
            bool hostFlagsAvailable = engineField != null && gearField != null;
            bool hostEngine = hostFlagsAvailable && (bool)engineField.GetValue(app);
            bool hostGear = hostFlagsAvailable && (bool)gearField.GetValue(app);
            double drawSeconds = drawField == null ? -1 : (double)drawField.GetValue(app.View);
            var c = app.LastCommand;
            commandTrace.Add(new JObject {
                ["phase"] = phase.ToString(), ["frame"] = Time.frameCount,
                ["secondsIntoPhase"] = Now - entered,
                ["menu"] = app.MenuOpenForSocial, ["overlay"] = app.IsOverlayOpen,
                ["sourceFreecamActive"] = app.View.Freecam.Active,
                ["hostEnabled"] = app.enabled, ["lastObservedFrame"] = lastDrawFrame,
                ["lastVerifiedFreecamDrawSeconds"] = lastCameraDrawSeconds,
                ["hostDrawSeconds"] = drawSeconds,
                ["hostDrawAgeMs"] = drawSeconds < 0 ? -1 : (Now - drawSeconds) * 1000,
                ["sampledCommandSeq"] = c.Seq, ["sequenceBeforeHostFrame"] = previousSeq,
                ["sequenceAfterHostFrame"] = g.Predictor.Sequence,
                ["positiveAck"] = g.Predictor.LastAck > 0 && g.Predictor.LastAck <= g.Predictor.Sequence,
                ["sampledNeutralForPredictedFlags"] = NativeFreecamSmokeGuard.Neutral(c,
                    g.Predictor.State.EngineOff, g.Predictor.State.GearDown),
                ["sampledNeutralForHostFlags"] = hostFlagsAvailable && NativeFreecamSmokeGuard.Neutral(c,
                    hostEngine, hostGear),
                ["menuNeutralForPredictedFlags"] = MenuCommandNeutral(c,
                    g.Predictor.State.EngineOff, g.Predictor.State.GearDown),
                ["predictedEngineOff"] = g.Predictor.State.EngineOff,
                ["predictedGearDown"] = g.Predictor.State.GearDown,
                ["hostFlagsAvailable"] = hostFlagsAvailable,
                ["hostEngineOff"] = hostFlagsAvailable ? (bool?)hostEngine : null,
                ["hostGearDown"] = hostFlagsAvailable ? (bool?)hostGear : null,
                ["commandFlags"] = c.Flags, ["commandBrake"] = c.Brake,
                ["commandEngineOff"] = c.EngineOff, ["commandGearDown"] = c.GearDown,
                ["commandStop"] = c.Stop, ["commandBoost"] = c.Boost,
                ["commandFirePrimary"] = c.FirePrimary, ["commandFireSecondary"] = c.FireSecondary,
                ["commandFishingTool"] = c.FishingTool, ["commandMiningTool"] = c.MiningTool,
                ["commandSkillMask"] = c.SkillMask,
                ["commandYaw"] = c.Yaw, ["commandPitch"] = c.Pitch, ["commandRoll"] = c.Roll,
                ["commandStrafe"] = c.Strafe, ["commandLift"] = c.Lift,
                ["commandThrottle"] = c.Throttle, ["commandFireTimeMs"] = c.FireTimeMs,
                ["fireMetadataSerialized"] = c.FirePrimary || c.FireSecondary
            });
            if (commandTrace.Count > 24) commandTrace.RemoveAt(0);
        }
        void LateUpdate()
        {
            if (done) return;
            try
            {
                Need(Now - began < Limit && errors == 0, "timeout-or-unity-error");
                var g = app.CurrentGame;
                if (g != null)
                {
                    Need(g.Session.RequestedMinor == 3, "wrong-protocol-minor");
                    if (g.Welcomed) Need(g.SectorTravelSupported && !g.CombatFireSupported,
                        "welcome-missing-exact-sector-capability");
                }
                double age = Now - entered;
                if (phase != Phase.Hub && phase != Phase.Recover) Same(g);
                long previousSeq = lastSeq;
                if (phase != Phase.Hub && phase != Phase.Recover)
                {
                    Need(lastDrawFrame != Time.frameCount, "duplicate-observation-frame");
                    lastDrawFrame = Time.frameCount;
                    Need(g.Predictor.Sequence >= lastSeq && g.Predictor.LastAck > 0
                        && g.Predictor.LastAck <= g.Predictor.Sequence, "sequence-or-positive-ack-regressed");
                    lastSeq = g.Predictor.Sequence;
                }
                ObserveCommand(g, previousSeq);
                switch (phase)
                {
                    case Phase.Hub:
                        if (!Scoped(g)) { Need(age < 36, "fresh-hub-private-own-ack-timeout"); break; }
                        Need(g.PilotId != null && g.You >= 0 && !app.View.Freecam.Active,
                            "not-original-flight");
                        firstWorld = g.World; firstActor = g.Ships[g.You];
                        pilot = g.PilotId; ship = g.You; generation = g.Generation; epoch = g.WorldEpoch;
                        mid = g.MatchMid; spawn = g.Predictor.Spawn;
                        initialShip = g.Predictor.State.Position;
                        startSeq = lastSeq = g.Predictor.Sequence; startAck = g.Predictor.LastAck;
                        Capture("source-hub"); To(Phase.Enter); Queue(Key.B); break;
                    case Phase.Enter:
                        if (!app.View.Freecam.Active) { Need(age < 4, "mapped-b-did-not-enter"); break; }
                        CameraDraw(g);
                        Need(NativeFreecamSmokeGuard.Neutral(app.LastCommand, g.Predictor.State.EngineOff,
                            g.Predictor.State.GearDown), "enter-command-not-braked-neutral");
                        oldCamera = app.View.Freecam.Position;
                        To(Phase.Move); Queue(move: true, look: true, boost: true); break;
                    case Phase.Move:
                        CameraDraw(g);
                        Need(NativeFreecamSmokeGuard.Neutral(app.LastCommand, g.Predictor.State.EngineOff,
                            g.Predictor.State.GearDown), "moving-camera-leaked-flight-fire-skill-tool");
                        Need((g.Predictor.State.Position - app.View.Freecam.Position).Length > 2,
                            "camera-is-actor-position");
                        if (g.Predictor.Sequence > previousSeq)
                            Need(NativeFreecamSmokeGuard.DispatchedAfterStep(Time.frameCount,
                                lastDrawFrame, Time.frameCount, previousSeq, g.Predictor.Sequence),
                                "command-observed-before-step-or-draw");
                        movingFrames++;
                        if (age < 1.4) { Queue(move: true, look: true, boost: true); break; }
                        Need(movingFrames > 8 && (app.View.Freecam.Position - oldCamera).Length > 10
                            && g.Predictor.Sequence > startSeq + 8 && g.Predictor.LastAck > startAck,
                            "camera-motion-or-continuing-ack-missing");
                        Need((g.Predictor.State.Position - initialShip).Length < 12,
                            "pilot-teleported-to-freecam");
                        checks.Add("actual-after-draw-source-relative-camera-neutral-real-ack");
                        Capture("moving-source-camera"); cameraAtExit = app.View.Freecam.Position;
                        To(Phase.Toggle); Queue(Key.B); break;
                    case Phase.Toggle:
                        if (app.View.Freecam.Active) { Need(age < 4, "mapped-b-did-not-exit"); break; }
                        Need(!app.MenuOpenForSocial && g.You == ship && !app.IsOverlayOpen,
                            "mapped-b-must-return-same-ship-flight");
                        Need(Vector3.Distance(app.View.FlightCamera.transform.position,
                            app.View.Relative(cameraAtExit)) > 1,
                            "old-freecam-pose-retained-on-flight");
                        checks.Add("mapped-B-returned-same-pilot-flight-not-menu");
                        To(Phase.Flight); break;
                    case Phase.Flight:
                        Need(!app.View.Freecam.Active && !app.MenuOpenForSocial, "flight-after-toggle-lost");
                        if (age < .3) break;
                        To(Phase.Reenter); Queue(Key.B); break;
                    case Phase.Reenter:
                        if (!app.View.Freecam.Active) { Need(age < 4, "second-mapped-b-did-not-enter"); break; }
                        CameraDraw(g);
                        Need(NativeFreecamSmokeGuard.Neutral(app.LastCommand, g.Predictor.State.EngineOff,
                            g.Predictor.State.GearDown), "reentered-camera-leaked-flight-fire-skill-tool");
                        cameraAtExit = app.View.Freecam.Position;
                        Capture("reentered"); To(Phase.Menu); Queue(Key.Escape); break;
                    case Phase.Menu:
                        if (!app.MenuOpenForSocial || app.View.Freecam.Active)
                        { Need(age < 4, "escape-must-exit-to-flight-deck"); break; }
                        Need(MenuCommandNeutral(app.LastCommand, g.Predictor.State.EngineOff,
                            g.Predictor.State.GearDown), "menu-exit-not-neutral");
                        if (age < .3) break;
                        checks.Add("Escape-returned-flight-deck-not-flight");
                        Capture("flight-deck");
                        Need(MenuSelection() == 0, "reconnect-menu-did-not-start-at-resume");
                        To(Phase.Reconnect); Queue(Key.UpArrow); break; // wraps to the last row
                    case Phase.Reconnect:
                        Need(app.MenuOpenForSocial && !app.View.Freecam.Active,
                            "reconnect-menu-closed-before-selection");
                        if (!menuSent)
                        {
                            if (age < .2) break;
                            Need(app.SelectedMenuRow == "reconnect", "up-did-not-select-ordinary-reconnect");
                            menuSent = true; Queue(); break;
                        }
                        if (!reconnectSent)
                        {
                            if (age < .45) break;
                            recoveryGeneration = generation;
                            reconnectSent = true;
                            To(Phase.Recover); Queue(Key.Enter);
                        }
                        break;
                    case Phase.Recover:
                        if (!Scoped(g) || g.Generation <= recoveryGeneration || g.PilotId != pilot
                            || g.Predictor.LastAck <= 0)
                        { Need(age < 28, "ordinary-same-pilot-1.3-reconnect-timeout"); break; }
                        Need(!app.View.Freecam.Active && g.Sector == "hub" && !app.MenuOpenForSocial
                            && g.You >= 0 && g.Predictor.Spawn >= 0 && app.View.FlightCamera != null,
                            "recovery-retained-freecam-or-old-world");
                        // New private world and own actor references are required by Scoped.
                        Need(g.WorldEpoch != epoch || g.Generation != generation,
                            "recovery-reused-old-generation");
                        Need(!ReferenceEquals(g.World, firstWorld)
                            && !ReferenceEquals(g.Ships[g.You], firstActor)
                            && Vector3.Distance(app.View.FlightCamera.transform.position,
                                app.View.Relative(cameraAtExit)) > 1,
                            "recovery-retained-old-world-actor-or-freecam-pose");
                        checks.Add("ordinary-menu-reconnect-same-pilot-new-private-world-own-actor-ack");
                        generation = g.Generation; mid = g.MatchMid; epoch = g.WorldEpoch;
                        spawn = g.Predictor.Spawn; ship = g.You;
                        startSeq = lastSeq = g.Predictor.Sequence; startAck = g.Predictor.LastAck;
                        recoveredShip = g.Predictor.State.Position;
                        Capture("same-pilot-recovered"); To(Phase.FreshFlight); Queue(); break;
                    case Phase.FreshFlight:
                        Need(!app.View.Freecam.Active && !app.MenuOpenForSocial && !app.IsOverlayOpen,
                            "recovered-flight-not-ordinary");
                        if (age < .3) { Queue(); break; }
                        if (age < 1.2) { Queue(move: true); break; }
                        Need(g.Predictor.Sequence > startSeq + 6 && g.Predictor.LastAck > startAck
                            && app.LastCommand.Throttle > .03 && !app.LastCommand.Brake
                            && !app.LastCommand.FirePrimary && !app.LastCommand.FireSecondary
                            && (g.Predictor.State.Position - recoveredShip).Length > .3
                            && (g.Predictor.State.Position - recoveredShip).Length < 80,
                            "fresh-w-flight-command-or-ack-missing");
                        checks.Add("released-menu-fresh-W-real-ship-motion-and-ack");
                        Capture("fresh-w-flight"); To(Phase.Done);
                        Finish(true, "source-camera-draw-neutral-ack-menu-reconnect-fresh-flight"); break;
                }
            }
            catch (Exception e) { Finish(false, e is InvalidOperationException ? e.Message : "observer-" + e.GetType().Name); }
        }
        int MenuSelection()
        {
            var field = typeof(NativeApp).GetField("selected", BindingFlags.Instance | BindingFlags.NonPublic);
            Need(field != null, "ordinary-menu-selection-unavailable");
            return (int)field.GetValue(app); // observation only; never write the menu or bypass its callback
        }
        void Finish(bool success, string reason)
        {
            if (done) return;
            done = true;
            passed = success && errors == 0;
            try
            {
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(Path.Combine(dir, "native-freecam-smoke.json"),
                        new JObject { ["passed"] = passed, ["reason"] = reason,
                            ["developmentOnly"] = true, ["virtualInputOnly"] = true,
                            ["physicalInputAccepted"] = false, ["pixelsApproved"] = false,
                            ["samePilot"] = pilot != null && app?.CurrentGame?.PilotId == pilot,
                            ["requestedMinor"] = app?.CurrentGame?.Session.RequestedMinor ?? -1,
                            ["checks"] = checks, ["captures"] = captures,
                            ["commandTrace"] = commandTrace,
                            ["failureCommand"] = commandTrace.Count > 0
                                ? commandTrace[commandTrace.Count - 1].DeepClone() : JValue.CreateNull(),
                            ["unityErrors"] = errors, ["unity"] = Application.unityVersion }.ToString());
                }
            }
            catch (Exception e) { passed = false; Debug.LogError("freecam evidence write failed: " + e.GetType().Name); }
            Cleanup();
            Debug.Log("QUB3 freecam smoke " + (passed ? "PASS" : "FAIL") + ": " + reason);
            Invoke(nameof(Quit), .8f); // allow Unity capture to complete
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
        void Quit()
        {
            if (errors != 0 && !string.IsNullOrEmpty(dir))
            {
                passed = false;
                try
                {
                    string path = Path.Combine(dir, "native-freecam-smoke.json");
                    var report = JObject.Parse(File.ReadAllText(path));
                    report["passed"] = false; report["unityErrors"] = errors;
                    File.WriteAllText(path, report.ToString());
                }
                catch (Exception e) { Debug.LogError("freecam final evidence failed: " + e.GetType().Name); }
            }
            Application.logMessageReceived -= Log;
            if (!Application.isEditor) Application.Quit(passed && errors == 0 ? 0 : 1);
        }
        void OnDestroy() { if (!done) { Cleanup(); Application.logMessageReceived -= Log; } }
    }
}
#endif
