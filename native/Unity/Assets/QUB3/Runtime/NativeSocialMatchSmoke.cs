#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Qub3.UnityClient
{
    // Disposable ORIGINAL Node only. This observer never steps the game, fabricates a
    // packet/result, changes world state, or claims pixels/hardware from a screenshot.
    [DefaultExecutionOrder(1000)]
    public sealed class NativeSocialMatchSmoke : MonoBehaviour
    {
        enum Phase { Hub, Panel, PanelClose, ChatOpen, Type, Submit, Echo, Menu,
            Practice, Arena, RecoveryMenu, Recover, Done }
        const double TotalLimit = 210;
        const string Message = "native social match smoke"; // valid original Node chat text
        readonly JArray checks = new JArray(), samples = new JArray(), captures = new JArray();
        NativeApp app;
        Keyboard keyboard, oldKeyboard;
        Mouse mouse, oldMouse;
        Gamepad pad, oldPad;
        InputSettings.BackgroundBehavior previousBackground;
        bool backgroundChanged, done, passed, echo, practiceSent, scrollRequested;
        int errors, frameCaptured = -1, initialGeneration, hubMid, hubSpawn, ownShip;
        int arenaMid = -1, arenaSpawn = -1, recoveryGeneration = -1;
        long hubEpoch, arenaEpoch;
        string pilot, dir, failure;
        double start, entered, sampleAt;
        Phase phase;
        double Now => Time.realtimeSinceStartupAsDouble;
        static bool Flag(string flag) => Array.IndexOf(Environment.GetCommandLineArgs(), flag) >= 0;
        static void Need(bool condition, string code) { if (!condition) throw new InvalidOperationException(code); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Flag("--native-social-match-smoke")) return;
            var host = FindFirstObjectByType<NativeApp>();
            if (host != null) host.gameObject.AddComponent<NativeSocialMatchSmoke>();
            else Debug.LogError("social-match-smoke: missing native host");
        }
        void Awake()
        {
            app = GetComponent<NativeApp>();
            dir = Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR");
            start = entered = Now;
            Application.logMessageReceived += Log;
            try
            {
                Need(Flag("--native-social-match-smoke") && Flag("--native-matches")
                    && !Flag("--native-smoke") && !Flag("--native-pad-smoke")
                    && !Flag("--native-combat-smoke") && !Flag("--native-mining-smoke")
                    && !Flag("--native-fishing-smoke") && !Flag("--native-sector-smoke")
                    && app != null && !app.SmokeMode, "exclusive-explicit-1.9-smoke-flags-required");
                Need(!string.IsNullOrEmpty(dir), "capture-directory-required");
                Directory.CreateDirectory(dir);
                previousBackground = InputSystem.settings.backgroundBehavior;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                backgroundChanged = true;
                oldKeyboard = Keyboard.current; oldMouse = Mouse.current; oldPad = Gamepad.current;
                keyboard = InputSystem.AddDevice<Keyboard>("QUB3SocialMatchSmokeKeyboard");
                mouse = InputSystem.AddDevice<Mouse>("QUB3SocialMatchSmokeMouse");
                pad = InputSystem.AddDevice<Gamepad>("QUB3SocialMatchSmokePad");
                Queue();
                // Existing ordinary fixture sign-in, not direct Session or server state.
                // NativeApp has no public fixture login method; keep this reflection
                // restricted to the explicit dev-only flag, fail closed if renamed.
                app.SmokeMode = true;
                app.AccountFormsForSmoke.User = "nativefixture";
                app.AccountFormsForSmoke.Password = "fixture-native-password";
                var signIn = typeof(NativeApp).GetMethod("SignIn", BindingFlags.NonPublic | BindingFlags.Instance);
                Need(signIn != null, "ordinary-sign-in-unavailable");
                signIn.Invoke(app, null);
                checks.Add("ordinary-disposable-sign-in-requested");
            }
            catch (Exception ex) { Finish(false, "setup-" + ex.GetType().Name); }
        }
        void Log(string message, string stack, LogType type)
        { if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) errors++; }
        void Queue(Key key = Key.None, float scroll = 0)
        {
            if (keyboard == null || !keyboard.added) return;
            keyboard.MakeCurrent(); mouse.MakeCurrent(); pad.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, key == Key.None ? new KeyboardState() : new KeyboardState(key));
            InputSystem.QueueStateEvent(mouse, new MouseState { position = new Vector2(Screen.width / 2f, Screen.height / 2f), scroll = new Vector2(0, scroll) });
            InputSystem.QueueStateEvent(pad, new GamepadState());
        }
        void To(Phase next)
        {
            phase = next; entered = Now;
            checks.Add(next.ToString());
            Queue(); // release every prior edge before a new UI action
        }
        void Capture(string label)
        {
            Need(Time.frameCount > frameCaptured, "captures-must-use-distinct-frames");
            frameCaptured = Time.frameCount;
            string file = "native-social-match-" + label + ".png";
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, file));
            captures.Add(new JObject { ["file"] = file, ["frame"] = frameCaptured,
                ["sector"] = app.CurrentGame?.Sector, ["mid"] = app.CurrentGame?.MatchMid });
        }
        // Pure exact-scope predicate: this is exercised from current source by the
        // offline C#9 tests; snapshots alone cannot prove current self/ACK scope.
        internal static bool ExactScope(int generation, int sessionGeneration, int mid,
            int editsMid, long epoch, long editsEpoch, int spawn, int selfGeneration,
            int selfMid, long selfEpoch, int selfSpawn, bool editsReady, bool selfHidden)
            => generation == sessionGeneration && mid >= 0 && spawn >= 0
                && editsReady && editsMid == mid && editsEpoch == epoch
                && selfGeneration == generation && selfMid == mid
                && selfEpoch == epoch && selfSpawn == spawn && !selfHidden;
        bool PrivateOwn(Game g)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var actor = typeof(Game).GetField("ownScopeActor", flags);
            var world = typeof(Game).GetField("ownScopeWorld", flags);
            return actor != null && world != null
                && g.Ships.TryGetValue(g.You, out var own)
                && ReferenceEquals(actor.GetValue(g), own)
                && ReferenceEquals(world.GetValue(g), g.World)
                && ReferenceEquals(g.Predictor.World, g.World);
        }
        bool SelfScope(Game g) => g.Ships.TryGetValue(g.You, out var own)
            && ExactScope(g.Generation, g.Session.Generation, g.MatchMid,
                g.World.Edits.MatchId, g.WorldEpoch, g.World.Edits.WorldEpoch,
                g.Predictor.Spawn, own.ScopeGeneration, own.ScopeMid,
                own.ScopeWorldEpoch, own.ScopeSpawn, g.World.Edits.Ready, own.Hidden);
        bool Hub(Game g) => g != null && g.Generation == g.Session.Generation
            && g.Session.Connected && app.FlightControlsReady && g.World.Ready
            && app.View.VisualReady && app.View.InitialGeometryCompleted == app.View.InitialGeometryTotal
            && g.Sector == "hub" && g.Playing && g.LocalAlive
            && g.World.StrictSector && g.World.DeclaredBodyCount == g.World.Bodies.Count
            && SelfScope(g) && PrivateOwn(g);
        bool Arena(Game g) => g != null && g.Generation == initialGeneration
            && g.Generation == g.Session.Generation && g.Session.Connected
            && g.CompetitiveSupported && g.World.CompetitiveArena && g.World.StrictSector
            && CompetitiveMatchState.Arena(g.Sector) && g.Sector != "hub"
            && g.Playing && g.LocalAlive && app.FlightControlsReady
            && g.World.Ready && app.View.VisualReady
            && app.View.InitialGeometryCompleted == app.View.InitialGeometryTotal
            && g.World.DeclaredBodyCount == g.World.Bodies.Count
            && SelfScope(g) && PrivateOwn(g)
            && g.Predictor.LastAck > 0 && g.Predictor.LastAck <= g.Predictor.Sequence
            && g.Matches.Current(g.Generation, g.WorldEpoch, g.MatchMid)
            && g.WorldEpoch > hubEpoch && g.MatchMid != hubMid && g.MatchMid >= 0
            && g.PilotId == pilot;
        void Observe(Game g)
        {
            if (g == null || Now - sampleAt < .35 || samples.Count >= 240) return;
            sampleAt = Now;
            samples.Add(new JObject { ["phase"] = phase.ToString(), ["seconds"] = Now - start,
                ["generation"] = g.Generation, ["sessionGeneration"] = g.Session.Generation,
                ["connected"] = g.Session.Connected, ["sector"] = g.Sector, ["mid"] = g.MatchMid,
                ["epoch"] = g.WorldEpoch, ["spawn"] = g.Predictor.Spawn,
                ["worldReady"] = g.World.Ready, ["editsReady"] = g.World.Edits.Ready,
                ["declaredBodies"] = g.World.DeclaredBodyCount, ["bodies"] = g.World.Bodies.Count,
                ["visualReady"] = app.View.VisualReady,
                ["loadingPhase"] = app.Loading.Snapshot.Phase.ToString(),
                ["loadingReady"] = app.Loading.Snapshot.IsReady,
                ["geometryCompleted"] = app.View.InitialGeometryCompleted,
                ["geometryTotal"] = app.View.InitialGeometryTotal, ["flightReady"] = app.FlightControlsReady,
                ["matchCurrent"] = g.Matches.Current(g.Generation, g.WorldEpoch, g.MatchMid),
                ["worldArena"] = g.World.CompetitiveArena, ["localAlive"] = g.LocalAlive,
                ["privateOwnCurrent"] = PrivateOwn(g),
                ["selfAck"] = g.Predictor.LastAck, ["selfSequence"] = g.Predictor.Sequence,
                ["ownPresent"] = g.Ships.TryGetValue(g.You, out var own),
                ["ownScopeCurrent"] = own != null && own.ScopeGeneration == g.Generation
                    && own.ScopeMid == g.MatchMid && own.ScopeWorldEpoch == g.WorldEpoch
                    && own.ScopeSpawn == g.Predictor.Spawn,
                ["chatEcho"] = echo, ["pilotSame"] = pilot != null && g.PilotId == pilot,
                ["neutral"] = Neutral() });
        }
        bool Neutral()
        {
            var c = app.LastCommand;
            return !c.FirePrimary && !c.FireSecondary && !c.FishingTool
                && (c.Flags & 35) == 0 && !c.Boost && !c.EngineOff
                && c.Throttle == 0 && c.Strafe == 0 && c.Lift == 0;
        }
        void LateUpdate()
        {
            if (done) return;
            try
            {
                Need(Now - start < TotalLimit, "overall-timeout");
                Need(errors == 0, "unity-error");
                var g = app.CurrentGame;
                Observe(g);
                double age = Now - entered;
                if (phase != Phase.Recover && phase != Phase.Arena && phase != Phase.Hub)
                    Need(g != null && g.Session.Connected && g.Generation == initialGeneration
                        && g.PilotId == pilot, "original-pilot-scope-lost");
                switch (phase)
                {
                    case Phase.Hub:
                        if (!Hub(g)) { Need(age < 65, "hub-world-self-readiness-timeout"); break; }
                        Need(g.CompetitiveSupported && g.Social.Supported && !g.Social.ChatDisabled
                            && g.Session.RequestedMinor == 9 && g.PilotId != null, "1.9-chat-not-admitted");
                        initialGeneration = g.Generation; hubMid = g.MatchMid; hubEpoch = g.WorldEpoch;
                        hubSpawn = g.Predictor.Spawn; ownShip = g.You; pilot = g.PilotId;
                        Capture("hub"); To(Phase.Panel); Queue(Key.Tab); break;
                    case Phase.Panel:
                        Need(age < 4, "social-panel-open-timeout");
                        if (age < .18) break;
                        Need(GetComponent<NativeSocialPanel>()?.OwnsInput == true
                            && app.IsOverlayOpen && !app.MenuOpenForSocial && Neutral(), "tab-panel-leaked-flight-or-fire");
                        Capture("social-open"); To(Phase.PanelClose); Queue(Key.Escape); break;
                    case Phase.PanelClose:
                        if (age < .18) break;
                        Need(GetComponent<NativeSocialPanel>()?.OwnsInput == false
                            && !app.IsOverlayOpen && Neutral(), "social-close-leaked-flight-or-fire");
                        To(Phase.ChatOpen); Queue(Key.Enter); break;
                    case Phase.ChatOpen:
                        if (age < .24) break;
                        Need(GetComponent<NativeSocialPanel>()?.OwnsInput == true
                            && app.IsOverlayOpen && !app.MenuOpenForSocial && Neutral(), "enter-chat-leaked-flight-or-fire");
                        Capture("chat-open"); To(Phase.Type); break;
                    case Phase.Type:
                        if (age < .2) { Queue(); break; } // IMGUI field must receive focus first
                        if (age > 5) throw new InvalidOperationException("virtual-chat-text-not-accepted-by-imgui");
                        // QueueTextEvent reaches the normal Unity IMGUI TextField. No direct
                        // SendSocial call or synthetic packet; if the field rejects it, refuse.
                        if (age < .8)
                        {
                            foreach (char ch in Message) InputSystem.QueueTextEvent(keyboard, ch);
                            To(Phase.Submit);
                        }
                        break;
                    case Phase.Submit:
                        if (age < .3) break;
                        // Only the actual UI field may supply the message. No private field write.
                        var panel = GetComponent<NativeSocialPanel>();
                        var field = typeof(NativeSocialPanel).GetField("message", BindingFlags.Instance | BindingFlags.NonPublic);
                        if (panel == null || field == null || (string)field.GetValue(panel) != Message)
                        { Need(age < 4, "imgui-did-not-receive-virtual-chat-text"); break; }
                        Capture("chat-typed"); To(Phase.Echo); Queue(Key.Enter); break;
                    case Phase.Echo:
                        foreach (var line in g.Social.Lines)
                            if (line.Text == Message && line.From == g.Callsign && !line.Bot) echo = true;
                        if (!echo) { Need(age < 9, "server-chat-echo-timeout"); break; }
                        Need(Neutral(), "chat-submit-leaked-flight-or-fire");
                        Capture("server-chat-echo"); To(Phase.Menu); Queue(Key.Escape); break;
                    case Phase.Menu:
                        if (age < .18) break;
                        Need(!app.IsOverlayOpen, "chat-close-not-neutral");
                        To(Phase.Practice); Queue(Key.Escape); break;
                    case Phase.Practice:
                        if (!app.MenuOpenForSocial) { Need(age < 4, "flight-menu-open-timeout"); break; }
                        Need(Neutral() && Hub(g) && g.MatchMid == hubMid && g.Predictor.Spawn == hubSpawn
                            && g.You == ownShip, "hub-menu-not-original-scope-or-input-leak");
                        if (age < .25) break;
                        if (!scrollRequested) { Queue(scroll: -220); scrollRequested = true; break; }
                        if (age < .55) break; // one normal virtual wheel event, then GUI repaint
                        Capture("hub-match-panel-request"); // screenshot request, NOT pixel verification
                        // Menu Draw includes the actual match panel; the observer has no
                        // focus ID for its IMGUI PRACTICE button.
                        // NativeMatchPanel has IMGUI buttons, but unlike flight menu it has
                        // no keyboard/pad focus navigation. Clearly labeled semantic UI
                        // activation is the same public button callback, not MatchControl here.
                        var matchField = typeof(NativeApp).GetField("matchPanel", BindingFlags.Instance | BindingFlags.NonPublic);
                        var matchPanel = matchField?.GetValue(app) as NativeMatchPanel;
                        Need(matchPanel != null && matchPanel.ActivatePracticeForSmoke(g),
                            "practice-ui-semantic-activation-refused");
                        practiceSent = true; checks.Add("practice-ui-semantic-fallback-no-navigation");
                        Capture("practice-ui-request"); To(Phase.Arena); Queue(Key.Escape); break;
                    case Phase.Arena:
                        if (!Arena(g)) { Need(age < 48, "authoritative-arena-world-self-ack-timeout"); break; }
                        arenaMid = g.MatchMid; arenaEpoch = g.WorldEpoch; arenaSpawn = g.Predictor.Spawn;
                        Need(echo && practiceSent && arenaSpawn >= 0 && g.Matches.Mode == "tdm",
                            "arena-admission-not-practice-tdm");
                        Capture("arena-render-intent"); To(Phase.RecoveryMenu); Queue(Key.Escape); break;
                    case Phase.RecoveryMenu:
                        if (!app.MenuOpenForSocial) { Need(age < 4, "arena-reconnect-menu-timeout"); break; }
                        Need(Neutral() && g.MatchMid == arenaMid && g.WorldEpoch == arenaEpoch
                            && g.Predictor.Spawn == arenaSpawn, "arena-menu-not-neutral-current-scope");
                        // Ordinary flight menu: Down selects RECONNECT TO SAME PILOT, Enter activates.
                        if (age < .3) break;
                        To(Phase.Recover); Queue(Key.DownArrow); break;
                    case Phase.Recover:
                        if (recoveryGeneration < 0)
                        {
                            if (age < .2) break;
                            Queue(Key.Enter); recoveryGeneration = initialGeneration; break;
                        }
                        if (g == null || !Hub(g) || g.Generation <= recoveryGeneration)
                        { Need(age < 38, "same-pilot-hub-recovery-timeout"); break; }
                        if (g.Predictor.LastAck <= 0)
                        { Need(age < 38, "same-pilot-self-ack-timeout"); break; }
                        Need(g.PilotId == pilot && g.CompetitiveSupported && g.MatchMid >= 0
                            && g.MatchMid != arenaMid && !g.Matches.InMatch && Neutral(),
                            "recovery-wrong-pilot-or-stale-match-input");
                        Capture("same-pilot-hub-reconnect"); To(Phase.Done);
                        Finish(true, "server chat echo, admitted practice arena, normal same-pilot menu reconnect"); break;
                }
            }
            catch (Exception ex) { Finish(false, ex is InvalidOperationException ? ex.Message : ex.GetType().Name); }
        }
        void Finish(bool success, string code)
        {
            if (done) return;
            done = true; passed = success && errors == 0; failure = code;
            try
            {
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(Path.Combine(dir, "native-social-match-smoke.json"),
                        new JObject { ["passed"] = passed, ["reason"] = code,
                            ["developmentOnly"] = true, ["virtualInputOnly"] = true,
                            ["physicalHardwareOrPixelsAccepted"] = false,
                            ["syntheticChatText"] = Message, ["serverEcho"] = echo,
                            ["practiceUiSemanticFallback"] = practiceSent,
                            ["hubGeneration"] = initialGeneration, ["hubMid"] = hubMid,
                            ["hubEpoch"] = hubEpoch, ["hubSpawn"] = hubSpawn,
                            ["arenaMid"] = arenaMid, ["arenaEpoch"] = arenaEpoch,
                            ["arenaSpawn"] = arenaSpawn, ["recoveredGeneration"] = app?.CurrentGame?.Generation,
                            ["samePilot"] = pilot != null && app?.CurrentGame?.PilotId == pilot,
                            ["checks"] = checks, ["observations"] = samples,
                            ["screenshotsRequested"] = captures, ["unityErrors"] = errors,
                            ["unity"] = Application.unityVersion }.ToString());
                }
            }
            catch (Exception ex) { passed = false; Debug.LogError("social-match evidence write failed: " + ex.GetType().Name); }
            Cleanup();
            Debug.Log("QUB3 social-match smoke " + (passed ? "PASS" : "FAIL") + ": " + code);
            Invoke(nameof(Quit), .85f); // screenshot writes finish asynchronously
        }
        void Cleanup()
        {
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
            if (pad != null && pad.added) InputSystem.RemoveDevice(pad);
            if (oldKeyboard != null && oldKeyboard.added) oldKeyboard.MakeCurrent();
            if (oldMouse != null && oldMouse.added) oldMouse.MakeCurrent();
            if (oldPad != null && oldPad.added) oldPad.MakeCurrent();
            if (backgroundChanged) InputSystem.settings.backgroundBehavior = previousBackground;
        }
        void Quit()
        {
            if (errors > 0 && !string.IsNullOrEmpty(dir))
            {
                passed = false;
                try
                {
                    string file = Path.Combine(dir, "native-social-match-smoke.json");
                    var report = JObject.Parse(File.ReadAllText(file));
                    report["passed"] = false; report["unityErrors"] = errors;
                    File.WriteAllText(file, report.ToString());
                }
                catch (Exception ex) { Debug.LogError("social-match final evidence write failed: " + ex.GetType().Name); }
            }
            Application.logMessageReceived -= Log;
            if (!Application.isEditor) Application.Quit(passed && errors == 0 ? 0 : 1);
        }
        void OnDestroy() { if (!done) { Cleanup(); Application.logMessageReceived -= Log; } }
    }
}
#endif
