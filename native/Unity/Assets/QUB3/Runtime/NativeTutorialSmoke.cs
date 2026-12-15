#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Qub3.UnityClient
{
    // Only a disposable local Node fixture may run this observer. It observes the real
    // host, moves virtual InputSystem devices, and refuses rather than inventing lesson
    // progress, accepted packets, mouse GUI events, pixels or server completion.
    [DefaultExecutionOrder(1000)]
    public sealed class NativeTutorialSmoke : MonoBehaviour
    {
        enum Phase { Hub, Menu, Click, Tutorial, Marker, Brake, Drone, Skill, Complete, Finish, ReturnHub }
        const double TotalLimit = 170; // NOT the original Node's 900-second natural timeout.
        readonly JArray checks = new JArray(), observations = new JArray(), captures = new JArray();
        NativeApp app;
        Keyboard keyboard, previousKeyboard;
        Mouse mouse, previousMouse;
        Gamepad pad, previousPad;
        InputSettings.BackgroundBehavior previousBackground;
        bool backgroundChanged, captureAdmitted, done, passed, clicked, finishClicked, finishedRequested, acceptedProfile;
        int errors, lastCaptureFrame = -1, hubGeneration, hubMid, hubSpawn, tutMid = -1, tutSpawn = -1;
        int frameAtStep2, observedStep = -1;
        long hubEpoch, tutEpoch;
        string pilot, directory;
        double began, entered, sampled;
        float clickX = -1, clickY = -1, finishX = -1, finishY = -1;
        Phase phase;
        double Now => Time.realtimeSinceStartupAsDouble;
        static bool Flag(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;
        static void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Flag("--native-tutorial-smoke")) return;
            var host = FindFirstObjectByType<NativeApp>();
            if (host != null) host.gameObject.AddComponent<NativeTutorialSmoke>();
            else Debug.LogError("tutorial-smoke: missing native host; no authentication attempted");
        }
        void Awake()
        {
            app = GetComponent<NativeApp>();
            began = entered = Now;
            directory = Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR");
            Application.logMessageReceived += Log;
            try
            {
                Need(app != null && !app.SmokeMode && app.CurrentGame == null,
                    "exclusive-development-host-required");
                var args = Environment.GetCommandLineArgs();
                int server = Array.IndexOf(args, "--native-server");
                string explicitServer = server >= 0 && server + 1 < args.Length ? args[server + 1] : null;
                // Awake runs before NativeApp.Start. Refuse NOW, so the host cannot
                // create a default-endpoint session on a malformed observer launch.
                Need(NativeTutorialSmokeGuard.Admit(args, explicitServer, true, true, true, true, true, true, true, false),
                    "explicit-loopback-protocol12-fixture-opt-ins-required-before-host-start");
                Need(!string.IsNullOrEmpty(directory), "capture-directory-required");
                Directory.CreateDirectory(directory);
                Need(Directory.GetFileSystemEntries(directory).Length == 0, "fresh-empty-capture-directory-required");
                captureAdmitted = true;
                clickX = Coordinate(args, "--native-tutorial-smoke-start-x");
                clickY = Coordinate(args, "--native-tutorial-smoke-start-y");
                finishX = Coordinate(args, "--native-tutorial-smoke-finish-x");
                finishY = Coordinate(args, "--native-tutorial-smoke-finish-y");
                Need((clickX < 0) == (clickY < 0) && (finishX < 0) == (finishY < 0),
                    "both-button-coordinate-pairs-required");
                previousBackground = InputSystem.settings.backgroundBehavior;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                backgroundChanged = true;
                previousKeyboard = Keyboard.current; previousMouse = Mouse.current; previousPad = Gamepad.current;
                keyboard = InputSystem.AddDevice<Keyboard>("QUB3TutorialSmokeKeyboard");
                mouse = InputSystem.AddDevice<Mouse>("QUB3TutorialSmokeMouse");
                pad = InputSystem.AddDevice<Gamepad>("QUB3TutorialSmokePad");
                Queue();
                checks.Add("awake-admitted-without-session");
            }
            catch (Exception e)
            {
                if (app != null) app.enabled = false; // refuse BEFORE host Start/auth
                Finish(false, e is InvalidOperationException ? e.Message : "setup-" + e.GetType().Name);
            }
        }
        static float Coordinate(string[] args, string flag)
        {
            int index = Array.IndexOf(args, flag);
            return index < 0 ? -1 : float.Parse(args[index + 1], CultureInfo.InvariantCulture);
        }
        IEnumerator Start()
        {
            yield return null; // NativeApp.Start at order -100 has returned.
            if (done) yield break;
            try
            {
                const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
                string endpoint = Field<string>("endpoint");
                Need(GetComponent<NativeSocialPanel>() != null && Field<bool>("nativeTutorialRequested")
                    && NativeTutorialSmokeGuard.Admit(Environment.GetCommandLineArgs(), endpoint,
                        Field<bool>("nativeTutorialRequested"), Field<bool>("nativeRaceRequested"),
                        Field<bool>("nativeSalvageRequested"), Field<bool>("nativeMatchesRequested"),
                        Field<bool>("nativeSocialRequested"), Field<bool>("nativeMiningRequested"),
                        Field<bool>("nativeFishingRequested"),
                        app.CurrentGame != null || Field<Session>("session") != null
                        || app.SmokeMode || app.AccountBusyForSmoke),
                    "host-post-start-loopback-protocol12-or-inherited-capabilities-refused");
                var signIn = typeof(NativeApp).GetMethod("SignIn", f);
                Need(signIn != null, "ordinary-sign-in-unavailable");
                app.SmokeMode = true;
                app.AccountFormsForSmoke.User = "nativefixture";
                app.AccountFormsForSmoke.Password = "fixture-native-password"; // disposable local fixture only
                signIn.Invoke(app, null); // ordinary host account UI route, not a fabricated session
                checks.Add("post-start-exact-loopback-protocol12-ordinary-fixture-sign-in");
            }
            catch (Exception e) { Finish(false, e is InvalidOperationException ? e.Message : "startup-" + e.GetType().Name); }
        }
        T Field<T>(string name)
        {
            var field = typeof(NativeApp).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Need(field != null, "host-field-missing-" + name);
            return (T)field.GetValue(app);
        }
        void Log(string message, string stack, LogType kind)
        { if (kind == LogType.Error || kind == LogType.Exception || kind == LogType.Assert) errors++; }
        // IMGUI mouse screen space uses top-left; InputSystem MouseState uses bottom-left.
        // Optional coordinates must be supplied separately from menu captures.
        // Neither the coordinates nor a screenshot is pixel verification.
        void Queue(Key key = Key.None, bool forward = false, bool brake = false,
            bool fire = false, bool skill = false, bool mouseClick = false)
        {
            if (keyboard == null || !keyboard.added) return;
            keyboard.MakeCurrent(); mouse.MakeCurrent(); pad.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, forward ? new KeyboardState(Key.W)
                : brake ? new KeyboardState(Key.X) : skill ? new KeyboardState(Key.C)
                : key == Key.None ? new KeyboardState() : new KeyboardState(key));
            var position = phase == Phase.Finish && finishX >= 0
                ? new Vector2(Screen.width * finishX, Screen.height * (1 - finishY))
                : clickX >= 0 ? new Vector2(Screen.width * clickX, Screen.height * (1 - clickY))
                : new Vector2(Screen.width / 2f, Screen.height / 2f);
            var state = new MouseState { position = position };
            InputSystem.QueueStateEvent(mouse, fire || mouseClick ? state.WithButton(MouseButton.Left) : state);
            InputSystem.QueueStateEvent(pad, new GamepadState());
        }
        void To(Phase next)
        {
            phase = next; entered = Now; checks.Add(next.ToString()); Queue();
        }
        void Capture(string label)
        {
            Need(Time.frameCount > lastCaptureFrame, "screenshots-need-distinct-render-frames");
            lastCaptureFrame = Time.frameCount;
            string file = "native-tutorial-" + label + ".png";
            ScreenCapture.CaptureScreenshot(Path.Combine(directory, file));
            captures.Add(new JObject { ["file"] = file, ["frame"] = lastCaptureFrame,
                ["sector"] = app.CurrentGame?.Sector, ["mid"] = app.CurrentGame?.MatchMid,
                ["pixelsInspected"] = false });
        }
        bool Own(Game g) => g != null && g.Ships.TryGetValue(g.You, out var own)
            && NativeTutorialSmokeGuard.ExactScope(g.Generation, g.Session.Generation, g.MatchMid, g.World.Edits.MatchId,
                g.WorldEpoch, g.World.Edits.WorldEpoch, g.Predictor.Spawn, own.ScopeGeneration,
                own.ScopeMid, own.ScopeWorldEpoch, own.ScopeSpawn, g.World.Edits.Ready, own.Hidden)
            && ReferenceEquals(g.Predictor.World, g.World)
            && ReferenceEquals(GameField<RemoteShip>(g, "ownScopeActor"), own)
            && ReferenceEquals(GameField<World>(g, "ownScopeWorld"), g.World);
        static T GameField<T>(Game game, string name)
        {
            var field = typeof(Game).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Need(field != null, "game-scope-field-missing-" + name);
            return (T)field.GetValue(game);
        }
        bool WorldReady(Game g) => g != null && g.Session.RequestedMinor == 12
            && g.TutorialSupported && g.RaceSupported && g.SalvageSupported
            && g.CompetitiveSupported && g.Social.Supported && g.MiningSupported
            && g.FishingSupported && g.Welcomed && !g.Fatal && g.Session.Connected
            && g.Playing && g.LocalAlive && app.FlightControlsReady && g.World.Ready
            && g.World.StrictSector && g.World.DeclaredBodyCount == g.World.Bodies.Count
            && app.View.VisualReady
            && app.View.InitialGeometryCompleted == app.View.InitialGeometryTotal && Own(g);
        // Passive diagnostics only; WorldReady/Own remain the admission oracle.
        // Original Hub has zero asteroid fields (n=0), with two voxel hulks and
        // 35 fixed shapes. Original lesson has zero bodies/fields. A nonempty
        // field is not evidence of a strict published Hub or tutorial world.
        string WorldReadinessIssue(Game g)
        {
            if (g == null) return "no-game";
            if (g.Session.RequestedMinor != 12) return "not-protocol12";
            if (!g.TutorialSupported || !g.RaceSupported || !g.SalvageSupported
                || !g.CompetitiveSupported || !g.Social.Supported || !g.MiningSupported
                || !g.FishingSupported) return "inherited-capabilities-missing";
            if (!g.Welcomed || g.Fatal || !g.Session.Connected) return "not-welcomed-connected";
            if (!g.Playing) return "not-playing";
            if (!g.LocalAlive) return "not-local-alive";
            if (!app.FlightControlsReady) return "flight-controls-not-ready";
            if (!g.World.Ready || !g.World.StrictSector) return "world-not-strict-published";
            if (g.World.DeclaredBodyCount != g.World.Bodies.Count) return "body-declaration-mismatch";
            if (!g.World.Edits.Ready || g.World.Edits.MatchId != g.MatchMid
                || g.World.Edits.WorldEpoch != g.WorldEpoch) return "world-edits-not-current";
            if (!app.View.VisualReady) return "view-not-ready";
            if (app.View.InitialGeometryCompleted != app.View.InitialGeometryTotal)
                return "initial-geometry-incomplete";
            if (!Own(g)) return "private-own-world-spawn-not-current";
            return "ready";
        }
        string HubReadinessIssue(Game g)
        {
            string issue = WorldReadinessIssue(g);
            if (issue != "ready") return issue;
            if (!WorldReady(g)) return "observer-predicate-disagreement";
            if (g.Sector != "hub") return "not-hub";
            if (g.World.AllowTutorial) return "hub-has-tutorial-flag";
            return "ready";
        }
        string TutorialReadinessIssue(Game g)
        {
            string issue = WorldReadinessIssue(g);
            if (issue != "ready") return issue;
            if (!WorldReady(g)) return "observer-predicate-disagreement";
            if (g.Sector != "tut") return "not-tutorial-sector";
            if (!g.World.AllowTutorial) return "tutorial-practice-world-not-admitted";
            if (g.World.Mid != g.MatchMid) return "tutorial-world-mid-mismatch";
            if (!g.Tutorial.Active || g.Tutorial.Step < 0) return "tutorial-lesson-not-active";
            return "ready";
        }
        bool Hub(Game g) => WorldReady(g) && g.Sector == "hub" && !g.World.AllowTutorial;
        bool Tut(Game g) => WorldReady(g) && g.Sector == "tut" && g.World.AllowTutorial
            && g.World.Mid == g.MatchMid && g.Tutorial.Active && g.Tutorial.Step >= 0;
        bool Neutral()
        {
            var c = app.LastCommand;
            return !c.FirePrimary && !c.FireSecondary && !c.FishingTool && !c.MiningTool
                && !c.Boost && c.Throttle == 0 && c.Strafe == 0 && c.Lift == 0
                && c.Yaw == 0 && c.Pitch == 0 && c.Roll == 0;
        }
        void Observe(Game g)
        {
            if (g == null || Now - sampled < .4 || observations.Count >= 220) return;
            sampled = Now;
            observations.Add(new JObject { ["seconds"] = Now - began, ["phase"] = phase.ToString(),
                ["generation"] = g.Generation, ["sessionGeneration"] = g.Session.Generation,
                ["requestedMinor"] = g.Session.RequestedMinor, ["welcomed"] = g.Welcomed,
                ["sector"] = g.Sector, ["mid"] = g.MatchMid, ["epoch"] = g.WorldEpoch,
                ["spawn"] = g.Predictor.Spawn, ["ack"] = g.Predictor.LastAck,
                ["sequence"] = g.Predictor.Sequence, ["strictWorld"] = g.World.StrictSector,
                ["worldReady"] = g.World.Ready, ["practiceTutorialWorld"] = g.World.AllowTutorial,
                ["playing"] = g.Playing, ["localAlive"] = g.LocalAlive,
                ["flightControlsReady"] = app.FlightControlsReady,
                ["declaredBodies"] = g.World.DeclaredBodyCount, ["actualBodies"] = g.World.Bodies.Count,
                ["editFields"] = g.World.Edits.FieldCount, ["editsReady"] = g.World.Edits.Ready,
                ["editsMid"] = g.World.Edits.MatchId, ["editsEpoch"] = g.World.Edits.WorldEpoch,
                ["worldMid"] = g.World.Mid, ["geometryCompleted"] = app.View.InitialGeometryCompleted,
                ["geometryTotal"] = app.View.InitialGeometryTotal,
                ["hubAdmission"] = Hub(g), ["hubReadinessIssue"] = HubReadinessIssue(g),
                ["tutorialAdmission"] = Tut(g), ["tutorialReadinessIssue"] = TutorialReadinessIssue(g),
                ["selfCurrent"] = Own(g), ["visualReady"] = app.View.VisualReady,
                ["countdownOver"] = GameField<bool>(g, "tutorialCountdownOver"),
                ["lessonStep"] = g.Tutorial.Step, ["lessonComplete"] = g.Tutorial.Complete,
                ["finishRequested"] = g.Tutorial.Finishing,
                ["finishAccepted"] = g.Tutorial.AcceptedDone,
                ["profileTutDone"] = g.Station.GuideProfile?["tutDone"]?.Type == JTokenType.Boolean
                    && (bool)g.Station.GuideProfile["tutDone"],
                ["inputNeutral"] = Neutral(), ["pointerLocked"] = Cursor.lockState == CursorLockMode.Locked });
        }
        void LateUpdate()
        {
            if (done) return;
            try
            {
                Need(errors == 0, "unity-error-during-observation");
                Need(Now - began < TotalLimit, "bounded-smoke-limit-not-natural-900s-timeout");
                var g = app.CurrentGame;
                if (g != null)
                {
                    Need(g.Session.RequestedMinor == 12, "not-exact-protocol12");
                    if (g.Welcomed) Need(g.TutorialSupported && g.RaceSupported && g.SalvageSupported
                        && g.CompetitiveSupported && g.Social.Supported && g.MiningSupported
                        && g.FishingSupported, "inherited-6-through-11-capabilities-unavailable");
                }
                Observe(g);
                double age = Now - entered;
                if (phase != Phase.Hub && phase != Phase.ReturnHub)
                    Need(g != null && g.Session.Connected && g.Generation == hubGeneration
                        && g.PilotId == pilot && !g.Fatal, "original-pilot-generation-scope-lost");
                switch (phase)
                {
                    case Phase.Hub:
                        if (!Hub(g))
                        { Need(age < 55, "original-hub-self-world-ack-unavailable:" + HubReadinessIssue(g)); break; }
                        if (g.Predictor.LastAck <= 0)
                        { Need(age < 55, "hub-own-ack-not-observed-within-readiness-window"); break; }
                        var guide = g.Station.GuideProfile;
                        Need(guide?["picked"]?.Type == JTokenType.Boolean && (bool)guide["picked"]
                            && guide["named"]?.Type == JTokenType.Boolean && (bool)guide["named"]
                            && guide["tutDone"]?.Type == JTokenType.Boolean && !(bool)guide["tutDone"],
                            "fixture-not-named-picked-or-fresh-uncompleted-guide-profile");
                        hubGeneration = g.Generation; hubMid = g.MatchMid; hubEpoch = g.WorldEpoch;
                        hubSpawn = g.Predictor.Spawn; pilot = g.PilotId;
                        Need(g.Predictor.LastAck > 0 && g.Predictor.LastAck <= g.Predictor.Sequence,
                            "hub-own-ack-not-observed");
                        Capture("hub"); To(Phase.Menu); Queue(Key.Escape); break;
                    case Phase.Menu:
                        if (!app.MenuOpenForSocial) { Need(age < 4, "ordinary-hub-menu-not-open"); break; }
                        Need(Hub(g) && app.IsOverlayOpen && g.MatchMid == hubMid && g.WorldEpoch == hubEpoch
                            && g.Predictor.Spawn == hubSpawn && Neutral(),
                            "hub-menu-not-current-or-neutral");
                        if (age < .35) break;
                        Capture("menu-start-button-uninspected");
                        // IMGUI's START TUTORIAL has no keyboard/pad selected entry.
                        // Manual coordinates come from the prior screenshot on a
                        // *separate* player run. No direct GUI callback is allowed.
                        Need(clickX > 0 && clickY > 0,
                            "start-button-pointer-coordinate-required-from-manual-menu-review");
                        To(Phase.Click); Queue(mouseClick: true); clicked = true; break;
                    case Phase.Click:
                        if (g.Sector == "tut") { To(Phase.Tutorial); break; }
                        Need(age < 5, "virtual-mouse-did-not-trigger-real-start-tutorial-menu-button");
                        if (age > .13) Queue(); // a normal physical release after click
                        break;
                    case Phase.Tutorial:
                        if (!Tut(g))
                        { Need(age < 35, "accepted-tut-practice-strict-world-self-spawn-timeout:"
                            + TutorialReadinessIssue(g)); break; }
                        if (g.Predictor.LastAck <= 0)
                        { Need(age < 35, "tutorial-own-ack-not-observed-within-readiness-window"); break; }
                        Need(clicked && g.WorldEpoch > hubEpoch && g.MatchMid != hubMid
                            && g.Predictor.Spawn >= 0 && g.Predictor.LastAck <= g.Predictor.Sequence,
                            "tutorial-entry-not-new-original-own-spawn-and-ack");
                        tutMid = g.MatchMid; tutEpoch = g.WorldEpoch; tutSpawn = g.Predictor.Spawn;
                        Capture("accepted-tutorial-spawn"); To(Phase.Marker); break;
                    case Phase.Marker:
                        SameTutorial(g);
                        if (!GameField<bool>(g, "tutorialCountdownOver"))
                        { Need(age < 14, "authoritative-tutorial-countdown-not-over"); break; }
                        if (g.Tutorial.Step > 0)
                        {
                            Need(g.Tutorial.Step == 1, "lesson-step-skipped-marker");
                            Capture("marker-reached"); To(Phase.Brake); Queue(brake: true); break;
                        }
                        Need(age < 28, "natural-flight-did-not-reach-160m-marker");
                        Queue(forward: true); break;
                    case Phase.Brake:
                        SameTutorial(g);
                        if (g.Tutorial.Step == 2)
                        {
                            Capture("brake-accepted"); frameAtStep2 = Time.frameCount;
                            To(Phase.Drone); break;
                        }
                        Need(g.Tutorial.Step == 1 && age < 18,
                            "natural-brake-did-not-reach-own-velocity-under-2");
                        Queue(brake: true); break;
                    case Phase.Drone:
                        SameTutorial(g);
                        if (g.Tutorial.Step == 3)
                        {
                            Need(Time.frameCount > frameAtStep2, "own-drone-kill-not-observed-after-brake");
                            Capture("own-training-drone-kill-received"); To(Phase.Skill); Queue(skill: true); break;
                        }
                        Need(g.Tutorial.Step == 2 && age < 42,
                            "natural-fire-did-not-receive-own-training-drone-kill-no-fabricated-progress");
                        // Fire in short bursts through the ordinary virtual mouse.
                        // The server, not the observer, determines aim, hits and kills.
                        Queue(fire: ((int)(age * 4) % 5) < 3); break;
                    case Phase.Skill:
                        SameTutorial(g);
                        if (g.Tutorial.Step == 4)
                        {
                            Capture("accepted-skill-cooldown-complete"); To(Phase.Complete); break;
                        }
                        Need(g.Tutorial.Step == 3 && age < 12,
                            "ordinary-ship-skill-not-accepted-on-current-own-cooldown");
                        if (age > .16) Queue(); // release skill and retry edge, no cooldown edit
                        if (age > 1 && ((int)(age * 2) % 4) == 0) Queue(skill: true);
                        break;
                    case Phase.Complete:
                        SameTutorial(g);
                        Need(g.Tutorial.Complete && Neutral() && !app.IsOverlayOpen
                            && Cursor.lockState != CursorLockMode.Locked
                            && g.SkillEdges.Pending == 0,
                            "completion-must-release-pointer-and-neutralize-flight-fire-skills");
                        if (age < .3) break;
                        Capture("completion-released-pointer");
                        Need(finishX > 0 && finishY > 0,
                            "finish-button-pointer-coordinate-required-from-manual-completion-review");
                        To(Phase.Finish); Queue(mouseClick: true); finishClicked = true; break;
                    case Phase.Finish:
                        if (g.Sector != "tut") { Need(acceptedProfile, "returned-without-typed-tutdone-profile"); To(Phase.ReturnHub); break; }
                        SameTutorial(g);
                        Need(age < 12, "ordinary-finish-button-or-typed-node-tutdone-timeout");
                        if (g.Tutorial.Finishing) finishedRequested = true;
                        if (!acceptedProfile && g.Tutorial.AcceptedDone)
                        {
                            var profile = g.Station.GuideProfile;
                            Need(g.Tutorial.Finishing && profile?["tutDone"]?.Type == JTokenType.Boolean
                                && (bool)profile["tutDone"] && profile["tutOffer"]?.Type == JTokenType.Boolean
                                && !(bool)profile["tutOffer"], "typed-tutdone-profile-not-accepted");
                            acceptedProfile = true;
                            Capture("typed-node-tutdone-accepted");
                        }
                        if (age > .14) Queue();
                        break;
                    case Phase.ReturnHub:
                        if (!Hub(g)) { Need(age < 32, "ordinary-hub-after-tutdone-left-timeout"); break; }
                        Need(finishedRequested && acceptedProfile && g.Generation == hubGeneration
                            && g.PilotId == pilot && g.WorldEpoch > tutEpoch && g.MatchMid != tutMid
                            && g.Predictor.Spawn >= 0 && g.Predictor.LastAck > 0
                            && g.Predictor.LastAck <= g.Predictor.Sequence
                            && g.Station.GuideProfile?["tutDone"]?.Type == JTokenType.Boolean
                            && (bool)g.Station.GuideProfile["tutDone"],
                            "post-tutdone-hub-current-gen-own-ack-profile-not-observed");
                        Capture("return-hub-own-ack"); Finish(true, "ordinary-lesson-five-local-steps-typed-node-done-and-hub-ack");
                        break;
                }
                if (g != null && g.Sector == "tut" && g.Tutorial.Step != observedStep)
                { observedStep = g.Tutorial.Step; checks.Add("observed-local-lesson-step-" + observedStep); }
            }
            catch (Exception e) { Finish(false, e is InvalidOperationException ? e.Message : "observe-" + e.GetType().Name); }
        }
        void SameTutorial(Game g)
        {
            Need(Tut(g) && g.Generation == hubGeneration && g.PilotId == pilot
                && g.MatchMid == tutMid && g.WorldEpoch == tutEpoch
                && g.Predictor.Spawn == tutSpawn,
                "strict-tut-scope-or-own-spawn-lost");
        }
        void Finish(bool success, string reason)
        {
            if (done) return;
            done = true; passed = success && errors == 0;
            try
            {
                if (captureAdmitted && !string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                    File.WriteAllText(Path.Combine(directory, "native-tutorial-smoke.json"),
                        new JObject { ["passed"] = passed, ["reason"] = reason,
                            ["developmentOnly"] = true, ["sourceOnlyWithoutPlayer"] = false,
                            ["virtualInputOnly"] = true, ["pixelsOrHardwareAccepted"] = false,
                            ["natural900SecondTimeoutTested"] = false, ["menuStartPointerAttempted"] = clicked,
                            ["startCoordinateSupplied"] = clickX > 0 && clickY > 0,
                            ["finishCoordinateSupplied"] = finishX > 0 && finishY > 0,
                            ["finishButtonPointerAttempted"] = finishClicked,
                            ["finishRequestObserved"] = finishedRequested,
                            ["acceptedTypedProfile"] = acceptedProfile,
                            ["requestedMinor"] = app?.CurrentGame?.Session.RequestedMinor ?? -1,
                            ["hubGeneration"] = hubGeneration, ["hubMid"] = hubMid,
                            ["hubEpoch"] = hubEpoch, ["hubSpawn"] = hubSpawn,
                            ["tutorialMid"] = tutMid, ["tutorialEpoch"] = tutEpoch,
                            ["tutorialSpawn"] = tutSpawn, ["lastObservedLocalStep"] = observedStep,
                            ["checks"] = checks, ["observations"] = observations,
                            ["screenshotsRequested"] = captures, ["unityErrors"] = errors,
                            ["unity"] = Application.unityVersion }.ToString());
                }
            }
            catch (Exception e) { passed = false; Debug.LogError("tutorial-smoke evidence write failed: " + e.GetType().Name); }
            Cleanup();
            Debug.Log("QUB3 tutorial smoke " + (passed ? "PASS" : "FAIL") + ": " + reason);
            Invoke(nameof(Quit), .8f);
        }
        void Cleanup()
        {
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
            if (pad != null && pad.added) InputSystem.RemoveDevice(pad);
            if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
            if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
            if (previousPad != null && previousPad.added) previousPad.MakeCurrent();
            if (backgroundChanged) InputSystem.settings.backgroundBehavior = previousBackground;
        }
        void Quit()
        {
            if (errors > 0 && captureAdmitted && !string.IsNullOrEmpty(directory))
            {
                passed = false;
                try
                {
                    string file = Path.Combine(directory, "native-tutorial-smoke.json");
                    var report = JObject.Parse(File.ReadAllText(file));
                    report["passed"] = false; report["unityErrors"] = errors;
                    File.WriteAllText(file, report.ToString());
                }
                catch (Exception e) { Debug.LogError("tutorial-smoke final evidence write failed: " + e.GetType().Name); }
            }
            Application.logMessageReceived -= Log;
            if (!Application.isEditor) Application.Quit(passed && errors == 0 ? 0 : 1);
        }
        void OnDestroy() { if (!done) { Cleanup(); Application.logMessageReceived -= Log; } }
    }
}
#endif
