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
    // Disposable ORIGINAL Node only. This observer never steps the game, fabricates a
    // packet/result, changes world state, or claims pixels/hardware from a screenshot.
    [DefaultExecutionOrder(1000)]
    public sealed class NativeSocialMatchSmoke : MonoBehaviour
    {
        enum Phase { Hub, PanelMenu, Panel, PanelClose, PanelFlight, PanelExit, ChatOpen, Type, Submit, Echo, Menu,
            Practice, PracticeCapture, Arena, RecoveryMenu, Recover, Done }
        const double TotalLimit = 210;
        const string Message = "native social match smoke"; // valid original Node chat text
        readonly JArray checks = new JArray(), samples = new JArray(), captures = new JArray();
        NativeApp app;
        Keyboard keyboard, oldKeyboard;
        Mouse mouse, oldMouse;
        Gamepad pad, oldPad;
        InputSettings.BackgroundBehavior previousBackground;
        bool backgroundChanged, done, passed, echo, practiceSent, scrollRequested, virtualTextSent;
        bool osVirtualText, osTextReady;
        int errors, frameCaptured = -1, initialGeneration, hubMid, hubSpawn, ownShip;
        int arenaMid = -1, arenaSpawn = -1, recoveryGeneration = -1;
        long hubEpoch, arenaEpoch;
        string pilot, dir, failure;
        double start, entered, sampleAt;
        Phase phase;
        double Now => Time.realtimeSinceStartupAsDouble;
        static bool Flag(string flag) => Array.IndexOf(Environment.GetCommandLineArgs(), flag) >= 0;
        // Pure startup admission. No fallback to NativeApp's default endpoint or a
        // higher-capability request; unrecognized/duplicate server values fail closed.
        internal static bool ConfigAdmitted(string[] args, string configuredEndpoint,
            bool configuredMatches, bool configuredSocial, bool hostStarted)
        {
            if (!hostStarted || !configuredMatches || !configuredSocial || args == null) return false;
            int serverCount = 0, matchCount = 0, observerCount = 0;
            string explicitEndpoint = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == null) return false;
                if (args[i] == "--native-server")
                {
                    serverCount++;
                    if (i + 1 < args.Length) explicitEndpoint = args[++i];
                }
                else if (args[i] == "--native-matches") matchCount++;
                else if (args[i] == "--native-social-match-smoke") observerCount++;
                else if (args[i] == "--native-races" || args[i] == "--native-salvage"
                    || args[i].EndsWith("-smoke", StringComparison.Ordinal)
                    || args[i] == "--native-cockpit-soak") return false;
            }
            if (serverCount != 1 || matchCount != 1 || observerCount != 1
                || explicitEndpoint == null || configuredEndpoint != explicitEndpoint) return false;
            const string prefix = "http://127.0.0.1:";
            if (!explicitEndpoint.StartsWith(prefix, StringComparison.Ordinal)) return false;
            string portText = explicitEndpoint.Substring(prefix.Length);
            if (portText.EndsWith("/", StringComparison.Ordinal))
                portText = portText.Substring(0, portText.Length - 1);
            if (portText.Length == 0 || portText.Length > 5) return false;
            foreach (char digit in portText)
                if (digit < '0' || digit > '9') return false;
            return int.TryParse(portText, out int port) && port >= 1024
                && port <= 65535 && port != 18080;
        }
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
                // Awake runs BEFORE NativeApp.Start parses --native-server and the
                // requested minor. Never invoke SignIn or set SmokeMode here.
                Need(app != null && !app.SmokeMode, "exclusive-development-host-required");
                var rawArgs = Environment.GetCommandLineArgs();
                int serverIndex = Array.IndexOf(rawArgs, "--native-server");
                string explicitServer = serverIndex >= 0 && serverIndex + 1 < rawArgs.Length
                    ? rawArgs[serverIndex + 1] : null;
                // Reject bad flags BEFORE NativeApp.Start; disable the host on any
                // refusal so another smoke's Start path cannot authenticate either.
                Need(ConfigAdmitted(rawArgs, explicitServer, true, true, true),
                    "explicit-loopback-1.9-flags-required-before-host-start");
                Need(!string.IsNullOrEmpty(dir), "capture-directory-required");
                Directory.CreateDirectory(dir);
                osVirtualText = Flag("--native-social-match-os-text"); // development observer only
                if (osVirtualText)
                {
                    Need(Array.FindAll(rawArgs, a => a == "--native-social-match-os-text").Length == 1,
                        "duplicate-os-virtual-text-flag");
                    Need(Directory.GetFileSystemEntries(dir).Length == 0, "os-virtual-text-needs-empty-capture-dir");
                }
                previousBackground = InputSystem.settings.backgroundBehavior;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                backgroundChanged = true;
                oldKeyboard = Keyboard.current; oldMouse = Mouse.current; oldPad = Gamepad.current;
                keyboard = InputSystem.AddDevice<Keyboard>("QUB3SocialMatchSmokeKeyboard");
                mouse = InputSystem.AddDevice<Mouse>("QUB3SocialMatchSmokeMouse");
                pad = InputSystem.AddDevice<Gamepad>("QUB3SocialMatchSmokePad");
                Queue();
                checks.Add("awake-no-authentication");
            }
            catch (Exception ex)
            {
                if (app != null) app.enabled = false; // no NativeApp.Start / default endpoint on refusal
                Finish(false, ex is InvalidOperationException ? ex.Message : "setup-" + ex.GetType().Name);
            }
        }
        // NativeApp.Start is a synchronous Unity lifecycle method at execution order
        // -100. This coroutine resumes AFTER its Start has returned; no timeout or
        // guessed wall-clock delay is used as a configuration-ready signal.
        IEnumerator Start()
        {
            yield return null;
            if (done) yield break;
            try
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var endpointField = typeof(NativeApp).GetField("endpoint", flags);
                var matchesField = typeof(NativeApp).GetField("nativeMatchesRequested", flags);
                var socialField = typeof(NativeApp).GetField("nativeSocialRequested", flags);
                Need(endpointField != null && matchesField != null && socialField != null,
                    "host-configuration-fields-unavailable");
                // The panel is created only inside NativeApp.Start after parsing the
                // server endpoint and requested capabilities. Its presence, plus the
                // lifecycle yield and exact host-field comparison, rules out Awake.
                bool hostStarted = GetComponent<NativeSocialPanel>() != null;
                Need(ConfigAdmitted(Environment.GetCommandLineArgs(),
                    endpointField.GetValue(app) as string,
                    (bool)matchesField.GetValue(app), (bool)socialField.GetValue(app), hostStarted),
                    "explicit-loopback-1.9-configuration-not-admitted");
                Need(app.CurrentGame == null && !app.SmokeMode && !app.AccountBusyForSmoke,
                    "unexpected-prior-authentication");
                // Only NOW call the existing ordinary fixture sign-in; never connect
                // to the host's default 18080 or change any authoritative game state.
                var signIn = typeof(NativeApp).GetMethod("SignIn", flags);
                Need(signIn != null, "ordinary-sign-in-unavailable");
                app.SmokeMode = true;
                app.AccountFormsForSmoke.User = "nativefixture";
                app.AccountFormsForSmoke.Password = "fixture-native-password";
                signIn.Invoke(app, null);
                checks.Add("post-start-exact-loopback-1.9-ordinary-sign-in-requested");
            }
            catch (Exception ex)
            {
                Finish(false, ex is InvalidOperationException ? ex.Message : "startup-" + ex.GetType().Name);
            }
        }
        void Log(string message, string stack, LogType type)
        { if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) errors++; }
        void Queue(Key key = Key.None, float scroll = 0, bool socialShoulder = false)
        {
            if (keyboard == null || !keyboard.added) return;
            keyboard.MakeCurrent(); mouse.MakeCurrent(); pad.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, key == Key.None ? new KeyboardState() : new KeyboardState(key));
            InputSystem.QueueStateEvent(mouse, new MouseState { position = new Vector2(Screen.width / 2f, Screen.height / 2f), scroll = new Vector2(0, scroll) });
            InputSystem.QueueStateEvent(pad, socialShoulder
                ? new GamepadState().WithButton(GamepadButton.LeftShoulder) : new GamepadState());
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
                ["connected"] = g.Session.Connected,
                ["requestedMinor"] = g.Session.RequestedMinor,
                ["competitiveSupported"] = g.CompetitiveSupported,
                ["socialSupported"] = g.Social.Supported,
                ["welcomed"] = g.Welcomed, ["sector"] = g.Sector, ["mid"] = g.MatchMid,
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
                if (g != null)
                {
                    Need(g.Session.RequestedMinor == 9, "requested-protocol-is-not-9");
                    if (g.Welcomed)
                        Need(g.CompetitiveSupported && g.Social.Supported,
                            "server-did-not-negotiate-exact-1.9");
                }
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
                        Capture("hub"); To(Phase.PanelMenu); Queue(Key.Escape); break;
                    case Phase.PanelMenu:
                        if (!app.MenuOpenForSocial) { Need(age < 4, "social-menu-open-timeout"); break; }
                        // The flight menu itself owns the overlay; neutral input must remain blocked.
                        Need(Neutral() && app.IsOverlayOpen, "social-menu-leaked-flight-or-fire");
                        if (age < .18) break;
                        To(Phase.Panel); Queue(socialShoulder: true); break;
                    case Phase.Panel:
                        Need(age < 4, "social-panel-open-timeout");
                        if (age < .18) break;
                        Need(GetComponent<NativeSocialPanel>()?.OwnsInput == true
                            && app.IsOverlayOpen && app.MenuOpenForSocial && Neutral(), "menu-shoulder-panel-leaked-flight-or-fire");
                        Capture("social-open"); To(Phase.PanelClose); Queue(Key.Escape); break;
                    case Phase.PanelClose:
                        if (age < .18) break;
                        Need(GetComponent<NativeSocialPanel>()?.OwnsInput == false
                            && app.MenuOpenForSocial && Neutral(), "social-close-leaked-flight-or-fire");
                        To(Phase.PanelFlight); break;
                    case Phase.PanelFlight:
                        if (age < .18) break; // release the closing Escape on the player clock
                        Need(app.MenuOpenForSocial && !GetComponent<NativeSocialPanel>().OwnsInput,
                            "social-panel-must-return-to-menu");
                        To(Phase.PanelExit); Queue(Key.Escape); break;
                    case Phase.PanelExit:
                        if (age < .18) break;
                        Need(!app.MenuOpenForSocial && !app.IsOverlayOpen && Neutral(),
                            "social-menu-close-leaked-flight-or-fire");
                        To(Phase.ChatOpen); Queue(Key.Enter); break;
                    case Phase.ChatOpen:
                        if (age < .24) break;
                        Need(GetComponent<NativeSocialPanel>()?.OwnsInput == true
                            && app.IsOverlayOpen && !app.MenuOpenForSocial && Neutral(), "enter-chat-leaked-flight-or-fire");
                        Capture("chat-open"); To(Phase.Type); break;
                    case Phase.Type:
                        if (age < .2) { Queue(); break; } // IMGUI field must receive focus first
                        if (age > 5) throw new InvalidOperationException(osVirtualText
                            ? "os-virtual-chat-field-focus-timeout" : "virtual-chat-text-not-accepted-by-imgui");
                        // OS-virtual mode waits for an actual IMGUI focus observation in OnGUI.
                        // The observer never sends text or edits the panel in this mode.
                        if (osVirtualText) break;
                        // QueueTextEvent reaches the normal Unity IMGUI TextField. No direct
                        // SendSocial call or synthetic packet; if the field rejects it, refuse.
                        if (!virtualTextSent)
                        {
                            virtualTextSent = true;
                            foreach (char ch in Message)
                            {
                                InputSystem.QueueTextEvent(keyboard, ch);
                                ForwardVirtualChar(ch);
                            }
                            To(Phase.Submit);
                        }
                        break;
                    case Phase.Submit:
                        if (age < .3) break;
                        // Only the actual UI field may supply the message. No private field write.
                        var panel = GetComponent<NativeSocialPanel>();
                        var field = typeof(NativeSocialPanel).GetField("message", BindingFlags.Instance | BindingFlags.NonPublic);
                        if (panel == null || field == null || (string)field.GetValue(panel) != Message)
                        { Need(age < 4, osVirtualText ? "imgui-did-not-receive-os-virtual-text"
                            : "imgui-did-not-receive-virtual-chat-text"); break; }
                        Capture("chat-typed"); To(Phase.Echo); Queue(Key.Enter); break;
                    case Phase.Echo:
                        foreach (var line in g.Social.Lines)
                            if (line.Text == Message && line.From == g.Callsign && !line.Bot) echo = true;
                        if (!echo) { Need(age < 9, "server-chat-echo-timeout"); break; }
                        Need(Neutral(), "chat-submit-leaked-flight-or-fire");
                        Capture("server-chat-echo"); To(Phase.Menu); break;
                    case Phase.Menu:
                        if (age < .18) break;
                        Need(!app.IsOverlayOpen && Neutral(), "chat-close-not-neutral");
                        To(Phase.Practice); Queue(Key.Escape); break;
                    case Phase.Practice:
                        if (!app.MenuOpenForSocial) { Need(age < 4, "flight-menu-open-timeout"); break; }
                        Need(Neutral() && Hub(g) && g.MatchMid == hubMid && g.Predictor.Spawn == hubSpawn
                            && g.You == ownShip, "hub-menu-not-original-scope-or-input-leak");
                        if (age < .25) break;
                        if (!scrollRequested) { Queue(scroll: -220); scrollRequested = true; break; }
                        if (age < .55) break; // one normal virtual wheel event, then GUI repaint
                        Capture("hub-match-panel-request"); // screenshot request, NOT pixel verification
                        To(Phase.PracticeCapture); // capture the Hub panel BEFORE the semantic request
                        break;
                    case Phase.PracticeCapture:
                        Need(app.MenuOpenForSocial && Neutral() && Hub(g) && g.MatchMid == hubMid
                            && g.Predictor.Spawn == hubSpawn && g.You == ownShip,
                            "hub-menu-not-original-scope-or-input-leak");
                        // The screenshot guard is strict: wait until the next Unity frame,
                        // never weaken it or request two screenshots from one LateUpdate.
                        if (Time.frameCount <= frameCaptured) break;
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
                        // Ordinary flight menu: Up wraps to the last row (reconnect), Enter activates.
                        if (age < .3) break;
                        To(Phase.Recover); Queue(Key.UpArrow); break;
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
        // Development-only OS-virtual-text observation. The installed Social panel
        // must own the *actual named IMGUI field* on a repaint before external input
        // is permitted. No synthetic UI writes, Event.KeyboardEvent, or chat send.
        void OnGUI()
        {
            if (done || !osVirtualText || osTextReady || phase != Phase.Type
                || Now - entered < .2 || Now - entered > 5
                || Event.current.type != EventType.Repaint || app?.CurrentGame == null
                || !app.CurrentGame.Social.Supported || app.MenuOpenForSocial) return;
            var panel = GetComponent<NativeSocialPanel>();
            if (panel == null || !panel.OwnsInput) return;
            var chatField = typeof(NativeSocialPanel).GetField("chatEntry",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (chatField == null || !(bool)chatField.GetValue(panel)
                || GUI.GetNameOfFocusedControl() != "sectorChatEntry") return;
            try
            {
                To(Phase.Submit); // release managed keys before the external runner sees readiness
                File.WriteAllText(Path.Combine(dir, "native-social-match-os-text-ready.json"),
                    new JObject { ["ready"] = true, ["osVirtualInputOnly"] = true,
                        ["physicalHardwareAccepted"] = false, ["focusedControl"] = "sectorChatEntry",
                        ["phase"] = "Submit", ["frame"] = Time.frameCount,
                        ["processId"] = System.Diagnostics.Process.GetCurrentProcess().Id }.ToString());
                osTextReady = true;
                checks.Add("actual-imgui-chat-field-focused-os-virtual-text-pending");
            }
            catch (Exception ex) { Finish(false, "os-virtual-text-readiness-write-" + ex.GetType().Name); }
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
                            ["chatTextSource"] = osVirtualText ? "OS-virtual-unverified" : "managed-virtual",
                            ["osVirtualTextReady"] = osTextReady,
                            ["practiceUiSemanticFallback"] = practiceSent,
                            ["requestedMinor"] = app?.CurrentGame != null
                                ? app.CurrentGame.Session.RequestedMinor : -1,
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
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        IntPtr cachedUnityHwnd;
        delegate bool EnumWindowProc(IntPtr hwnd, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowProc proc, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder text, int maxCount);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool PostMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        IntPtr FindUnityWindow()
        {
            if (cachedUnityHwnd != IntPtr.Zero && IsWindowVisible(cachedUnityHwnd)) return cachedUnityHwnd;
            uint selfPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            IntPtr found = IntPtr.Zero;
            EnumWindows((hwnd, _) =>
            {
                GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid != selfPid || !IsWindowVisible(hwnd)) return true;
                var cls = new System.Text.StringBuilder(64);
                GetClassName(hwnd, cls, cls.Capacity);
                if (cls.ToString().StartsWith("UnityWndClass", StringComparison.Ordinal)) { found = hwnd; return false; }
                return true;
            }, IntPtr.Zero);
            cachedUnityHwnd = found;
            return found;
        }
#endif
        void ForwardVirtualChar(char ch)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            IntPtr hwnd = FindUnityWindow();
            if (hwnd != IntPtr.Zero) PostMessageW(hwnd, 0x0102u, (IntPtr)ch, (IntPtr)1);
#endif
        }
    }
}
#endif
