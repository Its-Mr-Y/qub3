using System;
using System.Globalization;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.ProposedTargetAdapter;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // Pump and risk ownership must be resolved before StationUI reads this frame's buttons.
    [DefaultExecutionOrder(-100)]
    public sealed class NativeApp : MonoBehaviour
    {
        public Game CurrentGame => game;
        public bool MenuOpenForSocial => menu;
        readonly NativeMatchPanel matchPanel = new NativeMatchPanel();
        public string CurrentStationNotice => sourceNotices?.StationNotice;
        public bool FishingToolMode => nativeFishingRequested && fishingToolMode;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        public bool MiningToolModeForSmoke => nativeMiningRequested && toolMode;
        public MiningView MiningViewForSmoke => miningView;
#endif

        // Menu and station own the screen; signed-out and fatal screens suppress flight instruments.
        public bool IsOverlayOpen =>
            game == null
            || !game.Playing
            || game.Fatal
            || menu
            || freecam.Active // original #hud.freecam hides flight HUD/cockpit/UI overlays
            || (socialPanel?.OwnsInput ?? false)
            || (salvageView?.Open ?? false)
            || SettingsOpen
            || hostFailed
            || (riskPanel?.OwnsInput ?? false)
            || !game.LocalAlive
            || !FlightControlsReady
            || (stationUI != null && stationUI.Open);
        public WorldView View => view;
        public SectorNavigation NavigationForCues => sectorNavigation;
        public string MiningReadout => miningView != null && !IsOverlayOpen ? miningView.Readout : null;
        public string MiningReadoutColor => miningView != null && !IsOverlayOpen ? miningView.ReadoutColor : null;
        public bool TryMiningReadout(out string text, out string color)
        {
            text = color = null;
            return miningView != null && !IsOverlayOpen && miningView.TryReadout(out text, out color);
        }
        public bool SettingsOpen => settings != null && settings.Open;
        // PAD.active is earned by actual InputSystem button/stick activity in Poll,
        // not merely by a paired controller. Keyboard/mouse activity clears it.
        public string InputCardHint(string action)
        {
            if (settings == null) return "UNBOUND";
            var current = Gamepad.current;
            bool padWasUsed = current != null && current.added && flightInput.PadActive;
            return settings.Input.BindingHint(action, padWasUsed);
        }

        public Command LastCommand { get; private set; }
        public AdvisoryResult TargetFrame => nativeTargetingRequested && !IsOverlayOpen ? targetAdapter?.ReadFrameResult() : null;
        public double FlightCursorX => flightInput.CursorX;
        public double FlightCursorY => flightInput.CursorY;
        public bool SmokeMode;
        bool settingsSmokeMode;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        bool noticeDiagnosticsRequested;
#endif
        readonly NativeAccountUI accounts = new NativeAccountUI();
        public SectorLoadingOverlay Loading { get; } = new SectorLoadingOverlay();
        public bool FlightControlsReady =>
            game != null
            && game.Playing
            && !game.Fatal
            && session != null
            && session.Connected
            && !hostFailed
            && worldBuilt
            && ReferenceEquals(builtWorld, game.World)
            && builtWorldEpoch == game.WorldEpoch
            && view.VisualReady
            && (Loading.Snapshot.Phase == SectorLoadingPhase.Inactive || Loading.Snapshot.IsReady);
        public bool StationInputBlocked =>
            !FlightControlsReady
            || game == null
            || !game.LocalAlive
            || menu
            || freecam.Active
            || (socialPanel?.OwnsInput ?? false)
            || SettingsOpen
            || (riskPanel?.OwnsInput ?? false);
        readonly SectorNavigation sectorNavigation = new SectorNavigation();
        NativeHUD hud;
        readonly NativeDeathOverlay deathOverlay = new NativeDeathOverlay();
        NativeSourceNoticeBridge sourceNotices;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        NativeNoticeDiagnostics noticeDiagnostics;
        public void FinishNoticeDiagnostics() => noticeDiagnostics?.Finish();
#endif
        bool worldBuilt,
            hostFailed,
            nativeSectorsRequested,
            nativeCombatRequested,
            nativeSkillsRequested,
            nativeTargetingRequested,
            nativeFishingRequested,
            nativeSocialRequested,
            nativeMatchesRequested,
            fishingToolMode,
            nativeMiningRequested,
            nativeSalvageRequested,
            nativeRaceRequested,
            toolMode;
        ProposedTargetAdapter targetAdapter;
        long targetFrameNumber;
        World builtWorld;
        int loadingGeneration = -1;
        long loadingWorldEpoch = -1,
            builtWorldEpoch = -1;
        string loadingMid;
        bool presentationReadyMarked;
        Session session;
        Game game;
        Task network;
        WorldView view;
        MiningView miningView;
        NativeSalvageView salvageView;
        NativeFishingView fishingView;
        NativeSocialPanel socialPanel;
        EngineAudio sound;
        CombatSfxVoice combatSfx;
        public CombatSfxVoice CombatAudio => combatSfx;
        StationUI stationUI;
        NativeFirstOuting firstOuting;
        SectorRiskPanel riskPanel;
        public SectorRiskPanel Risks => riskPanel;
        public StationUI Services => stationUI;
        NativeMetrics metrics;
        NativeSettingsPanel settings;
        CockpitInstruments cockpitInstruments;
        string endpoint = "http://127.0.0.1:18080",
            user = "nativefixture",
            password = "",
            error = "";
        bool busy,
            menu,
            engineOff,
            gearDown,
            focused = true;
        double accumulator, sourceNoticeFrameSeconds;
        readonly ThrottleInput throttleInput = new ThrottleInput();
        readonly NativeFlightInput flightInput = new NativeFlightInput();
        readonly SourceFreecam freecam = new SourceFreecam();
        float throttle;
        int selected;
        int controlGeneration = -1,
            controlSpawn = -1;
        Gamepad previousPad;
        V3 visual;
        bool visualReady;
        bool appPaused, combatAudioWasAlive;
        long lastInput;
        long controlWorldEpoch = -1;

        bool EngineBusMuted =>
            PlayerPrefs.GetInt("qub3.native.soundtrack.bgMute", 1) != 0 && (!focused || appPaused);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            // The offline art inspector must not create a session or display sign-in.
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--creature-gallery") >= 0)
                return;
#endif
            if (FindFirstObjectByType<NativeApp>() == null)
            {
                var root = new GameObject("QUB3 Native");
                DontDestroyOnLoad(root);
                root.AddComponent<NativeApp>();
            }
        }

        void Awake()
        {
            Application.runInBackground = true;
            Application.targetFrameRate = 120;
            QualitySettings.vSyncCount = 1;
            flightInput.Attach(); // native wheel event signs; detach on teardown
            view = gameObject.AddComponent<WorldView>();
            view.Freecam = freecam;
            sound = gameObject.AddComponent<EngineAudio>();
            metrics = gameObject.AddComponent<NativeMetrics>();
            stationUI = gameObject.AddComponent<StationUI>();
            firstOuting = gameObject.AddComponent<NativeFirstOuting>();
            settings = new NativeSettingsPanel(view, GetComponent<NativeSoundtrack>());
            flightInput.Options = settings.Input;
            settings.OnInputChanged = ResetInput;
            hud = gameObject.AddComponent<NativeHUD>();
            accounts.User = user;
            riskPanel = gameObject.AddComponent<SectorRiskPanel>();
        }

        void Start()
        {
            settings.AttachAudio(GetComponent<NativeSoundtrack>());
            settings.AttachEngine(sound);
            var args = Environment.GetCommandLineArgs();
            int serverArg = Array.IndexOf(args, "--native-server");
            if (serverArg >= 0 && serverArg + 1 < args.Length)
                endpoint = args[serverArg + 1];
            nativeTargetingRequested = Array.IndexOf(args, "--native-targeting") >= 0;
            nativeRaceRequested = Array.IndexOf(args, "--native-races") >= 0;
            nativeSalvageRequested = nativeRaceRequested || Array.IndexOf(args, "--native-salvage") >= 0;
            nativeMatchesRequested = nativeSalvageRequested || Array.IndexOf(args, "--native-matches") >= 0;
            nativeSocialRequested = nativeMatchesRequested || Array.IndexOf(args, "--native-social") >= 0;
            nativeMiningRequested = nativeSocialRequested || Array.IndexOf(args, "--native-mining") >= 0;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            nativeMiningRequested |= Array.IndexOf(args, "--native-mining-smoke") >= 0;
#endif
            nativeFishingRequested = nativeMiningRequested || Array.IndexOf(args, "--native-fishing") >= 0;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            nativeFishingRequested |= Array.IndexOf(args, "--native-fishing-smoke") >= 0;
#endif
            if (nativeSocialRequested) { socialPanel = gameObject.AddComponent<NativeSocialPanel>(); socialPanel.Attach(this); }
            if (nativeFishingRequested) fishingView = gameObject.AddComponent<NativeFishingView>();
            if (nativeFishingRequested) gameObject.AddComponent<NativeFishingHUD>().Attach(this);
            if (nativeMiningRequested) miningView = gameObject.AddComponent<MiningView>();
            if (nativeSalvageRequested)
            {
                salvageView = gameObject.AddComponent<NativeSalvageView>();
                salvageView.Attach(this);
            }
            nativeSkillsRequested = nativeFishingRequested || Array.IndexOf(args, "--native-skills") >= 0
                || Array.IndexOf(args, "--native-skills-smoke") >= 0;
            nativeSkillsRequested |= nativeMiningRequested;
            nativeCombatRequested = nativeTargetingRequested || nativeSkillsRequested || Array.IndexOf(args, "--native-combat") >= 0
                || Array.IndexOf(args, "--native-combat-smoke") >= 0;
            if (nativeCombatRequested) combatSfx = gameObject.AddComponent<CombatSfxVoice>();
            nativeSectorsRequested =
                nativeSocialRequested || nativeCombatRequested
                || Array.IndexOf(args, "--native-sectors") >= 0
                || Array.IndexOf(args, "--native-sector-smoke") >= 0
                || Array.IndexOf(args, "--native-death-smoke") >= 0;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (Array.IndexOf(args, "--native-death-smoke") >= 0
                || Array.IndexOf(args, "--native-notice-check") >= 0)
                noticeDiagnosticsRequested = true;
            // Passive acceptance only: combat smoke retains all driving, reconnect and quit ownership.
            if (Array.IndexOf(args, "--native-remote-check") >= 0)
                gameObject.AddComponent<NativeRemoteAcceptance>();
            if (nativeTargetingRequested && Array.IndexOf(args, "--native-target-check") >= 0)
                gameObject.AddComponent<NativeTargetObserver>(); // passive; never drives a player or a smoke
            // Passive observer; the ordinary smoke alone owns fire and process exit.
            if (nativeCombatRequested && Array.IndexOf(args, "--native-combat-smoke") >= 0
                && Array.IndexOf(args, "--native-combat-audio-acceptance") >= 0)
                gameObject.AddComponent<NativeCombatAudioAcceptance>();
            if (Array.IndexOf(args, "--native-death-smoke") >= 0)
            {
                SmokeMode = true;
                password = "fixture-native-password";
                gameObject.AddComponent<NativeDeathSmoke>();
                SignIn();
                return;
            }
            if (Array.IndexOf(args, "--native-mining-smoke") >= 0)
            {
                SmokeMode = true;
                password = "fixture-native-password";
                gameObject.AddComponent<NativeMiningSmoke>();
                SignIn();
                return;
            }
            if (Array.IndexOf(args, "--native-fishing-smoke") >= 0)
            {
                SmokeMode = true;
                password = "fixture-native-password";
                gameObject.AddComponent<NativeFishingSmoke>();
                SignIn();
                return;
            }
            if (Array.IndexOf(args, "--native-skills-smoke") >= 0)
            {
                SmokeMode = true;
                password = "fixture-native-password";
                gameObject.AddComponent<NativeSkillsSmoke>();
                SignIn();
                return;
            }
            if (Array.IndexOf(args, "--native-combat-smoke") >= 0)
            {
                SmokeMode = true;
                password = "fixture-native-password";
                gameObject.AddComponent<NativeCombatSmoke>();
                SignIn();
                return;
            }
            if (Array.IndexOf(args, "--native-flight-input-smoke") >= 0)
            {
                SmokeMode = true;
                password = "fixture-native-password";
                gameObject.AddComponent<NativeFlightInputSmoke>();
                SignIn();
                return;
            }
            if (
                Array.IndexOf(args, "--native-settings-smoke") >= 0
                || Array.IndexOf(args, "--native-engine-audio-smoke") >= 0
            )
            {
                SmokeMode = true;
                password = "fixture-native-password";
                if (Array.IndexOf(args, "--native-settings-smoke") >= 0)
                {
                    settingsSmokeMode = true;
                    gameObject.AddComponent<NativeSettingsSmoke>();
                }
                SignIn();
                return;
            }
            if (Array.IndexOf(args, "--native-account-ui-smoke") >= 0)
            {
                SmokeMode = true;
                gameObject.AddComponent<NativeAccountUiSmoke>();
                return;
            }
            if (Array.IndexOf(args, "--native-sector-smoke") >= 0)
            {
                SmokeMode = true;
                password = "fixture-native-password";
                gameObject.AddComponent<NativeSectorSmoke>();
                SignIn();
            }
            else if (
                Array.IndexOf(args, "--native-smoke") >= 0
                || Array.IndexOf(args, "--native-pad-smoke") >= 0
                || Array.IndexOf(args, "--native-cockpit-smoke") >= 0
                || Array.IndexOf(args, "--native-cockpit-soak") >= 0
                || Array.IndexOf(args, "--native-signup-smoke") >= 0
            )
            {
                SmokeMode = true;
                password = "fixture-native-password";
                gameObject.AddComponent<NativeSmoke>();
                if (
                    Array.IndexOf(args, "--native-cockpit-smoke") >= 0
                    || Array.IndexOf(args, "--native-cockpit-soak") >= 0
                )
                    gameObject.AddComponent<NativeCockpitAcceptance>();
                if (Array.IndexOf(args, "--native-signup-smoke") >= 0)
                {
                    accounts.User = "native" + Guid.NewGuid().ToString("N").Substring(0, 10);
                    accounts.PilotName = "Native Created";
                    accounts.Invite = "native-disposable-only";
                    SignUp();
                }
                else
                    SignIn();
            }
            else if (
                Array.IndexOf(args, "--native-docking-smoke") >= 0
                || Array.IndexOf(args, "--native-station-smoke") >= 0
                || Array.IndexOf(args, "--native-collection-smoke") >= 0
            )
            {
                SmokeMode = true;
                password = "fixture-native-password";
                if (
                    Array.IndexOf(args, "--native-station-smoke") >= 0
                    || Array.IndexOf(args, "--native-collection-smoke") >= 0
                )
                    gameObject.AddComponent<NativeStationSmoke>();
                gameObject.AddComponent<NativeDockingSmoke>();
                SignIn();
            }
#endif
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        public void ReconnectForMiningSmoke()
        {
            if (!SmokeMode || !nativeMiningRequested)
                throw new InvalidOperationException("Mining smoke recovery requires explicit 1.7 smoke mode");
            Reconnect(); // ordinary same-pilot socket recovery
        }

        public void ReconnectForFishingSmoke()
        {
            if (!SmokeMode || !nativeFishingRequested)
                throw new InvalidOperationException("Fishing smoke recovery requires explicit 1.6 smoke mode");
            Reconnect(); // ordinary same-pilot socket recovery, not a synthetic match or respawn
        }

        public void ReconnectForSkillsSmoke()
        {
            if (!SmokeMode || !nativeSkillsRequested)
                throw new InvalidOperationException("Skills smoke recovery requires explicit 1.5 smoke mode");
            Reconnect();
        }

        public NativeSettingsPanel SettingsForSmoke => settings;
        public NativeAccountUI AccountFormsForSmoke => accounts;
        public bool AccountBusyForSmoke => busy;

        public void SubmitAccountForSmoke()
        {
            if (!SmokeMode)
                throw new InvalidOperationException(
                    "Account automation requires explicit development smoke mode"
                );
            SignUp();
        }
#endif

        async void SignIn() => await Authenticate(false);

        async void SignUp() => await Authenticate(true);

        async Task Authenticate(bool create)
        {
            if (busy)
                return;
            busy = true;
            error = "";
            string pass = password.Length > 0 ? password : accounts.Password;
            string invite = accounts.Invite;
            string name = accounts.PilotName;
            string login = accounts.User;
            password = "";
            accounts.ClearSecrets();
            try
            {
                session?.Dispose();
                if (network != null)
                    await network;
                hostFailed = false;
                worldBuilt = false;
                builtWorld = null;
                Loading.Clear();
                loadingGeneration = -1;
                loadingWorldEpoch = builtWorldEpoch = -1;
                loadingMid = null;
                presentationReadyMarked = false;
                NativeSectorMetrics.Active?.BeginSession();
                session = new Session(
                    endpoint,
                    nativeRaceRequested ? 11 : nativeSalvageRequested ? 10 : nativeMatchesRequested ? 9 : nativeSocialRequested ? 8 : nativeMiningRequested ? 7 : nativeFishingRequested ? 6
                        : nativeSkillsRequested ? 5 : nativeCombatRequested ? 4
                        : nativeSectorsRequested ? 3
                        : 2
                );
                AccountResult result = create
                    ? await session.SignUp(login, pass, name, invite)
                    : await session.SignIn(login, pass);
                accounts.User = result.User;
                user = result.User;
                accounts.Message = result.Carried
                    ? "Your existing tester pilot was carried over."
                    : "";
                if (!result.Named)
                    error =
                        "Pilot naming is blocked on native protocol 1.2. Use the browser to name this pilot.";

                targetAdapter?.Dispose();
                game = new Game(session, stationUI.CatalogHash);
                sourceNotices = new NativeSourceNoticeBridge(game, () => stationUI != null && stationUI.Open);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                noticeDiagnostics?.Finish();
                noticeDiagnostics = noticeDiagnosticsRequested
                    ? new NativeNoticeDiagnostics(game, sourceNotices,
                        Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR")) : null;
                if (noticeDiagnostics != null)
                    game.NoticeIngressAccepted += noticeDiagnostics.Ingress;
#endif
                game.NoticeAccepted += OnNoticeAccepted;
                game.RaceMessageAccepted += OnRaceMessageAccepted;
                game.LeftAccepted += OnLeftAccepted;
                if (nativeTargetingRequested)
                    targetAdapter = new ProposedTargetAdapter(game, g =>
                        ProposedBrowserTargetFacts.TryResolve(g, out var facts, out _) ? facts : null);
                game.WorldLoading += OnWorldLoading;
                game.MatchAccepted += OnMatchAccepted;
                game.OwnRegistrationAccepted += sourceNotices.OwnRegistration;
                game.CombatSoundAccepted += OnCombatSound;
                game.CombatImpactAccepted += OnCombatImpact;
                game.WorldDownloadStarted += OnDownloadStarted;
                game.WorldDownloadCompleted += OnDownloadCompleted;
                game.WorldChanged += OnWorldChanged;
                network = session.Run();
                menu = false;
                ResetInput();
                metrics.MarkLogin();
            }
            catch (Exception e)
            {
                error = e.Message;
                accounts.Message = e.Message;
                accounts.Field = (e as AccountException)?.Field ?? "";
                session?.Dispose();
                session = null;
                if (game != null && sourceNotices != null) game.OwnRegistrationAccepted -= sourceNotices.OwnRegistration;
                if (game != null) { game.CombatSoundAccepted -= OnCombatSound; game.NoticeAccepted -= OnNoticeAccepted; game.RaceMessageAccepted -= OnRaceMessageAccepted; game.LeftAccepted -= OnLeftAccepted; }
                sourceNotices?.Retire();
                sourceNotices = null;
                targetAdapter?.Dispose();
                targetAdapter = null;
                if (game != null) game.CombatImpactAccepted -= OnCombatImpact;
                game = null;
                combatSfx?.ResetVoices();
            }
            finally
            {
                pass = invite = null;
                busy = false;
            }
        }

        void OnWorldLoading()
        {
            freecam.Stop();
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            noticeDiagnostics?.WorldLoading();
#endif
            sourceNotices?.Retire();
            combatSfx?.ResetVoices();
            combatAudioWasAlive = false;
            fishingToolMode = false;
            toolMode = false;
            // Core invokes this before teardown/chunks; no old Hub art or held input survives.
            view.Clear();
            worldBuilt = visualReady = false;
            miningView?.Retire();
            builtWorld = null;
            loadingWorldEpoch = builtWorldEpoch = -1;
            riskPanel?.Reset();
            stationUI?.Close();
            ResetInput();
            accumulator = 0;
            sound.SetFlight(0, false);
        }

        bool LoadingIdentityCurrent =>
            game != null
            && loadingMid != null
            && game.Generation == loadingGeneration
            && session.Generation == loadingGeneration
            && game.MatchMid.ToString(CultureInfo.InvariantCulture) == loadingMid
            && loadingWorldEpoch >= 0
            && game.WorldEpoch == loadingWorldEpoch;

        void OnMatchAccepted()
        {
            menu = false; // Original startMatch closes the prior menu before arrival.
            combatSfx?.ResetVoices();
            combatAudioWasAlive = game.LocalAlive;
            if (!CompetitiveMatchState.Arena(game.Sector)) sourceNotices?.Match(sourceNoticeFrameSeconds);
            else sourceNotices?.Retire();
            fishingToolMode = nativeFishingRequested && game.Sector == "haven"; // source default
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            noticeDiagnostics?.MatchAccepted();
#endif
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            GetComponent<NativeSectorSmoke>()?.ObserveAcceptedMatch(game);
            GetComponent<NativeDeathSmoke>()?.ObserveAcceptedMatch(game);
#endif
            loadingGeneration = game.Generation;
            loadingWorldEpoch = game.WorldEpoch;
            loadingMid = game.MatchMid.ToString(CultureInfo.InvariantCulture);
            presentationReadyMarked = false;
            Loading.Reset(loadingGeneration, loadingMid);
            NativeSectorMetrics.Active?.MarkTransition(
                loadingGeneration,
                loadingMid,
                game.Sector,
                worldEpoch: loadingWorldEpoch
            );
            ReportLoading();
        }

        void OnLeftAccepted()
        {
            freecam.Stop();
            // Browser `left` switches to menu before its subsequent note. UI only:
            // authoritative flight, automatic respawn and ACK remain in Core/Node.
            sourceNotices?.Retire();
            stationUI?.Close();
            menu = true;
            ResetInput();
        }

        void OnRaceMessageAccepted(SourceRace.Message message) => sourceNotices?.RaceMessage(message);

        void OnNoticeAccepted(string message, bool loss, bool match, double frameSeconds)
        {
            // Accepted Core publication, not Game.Note polling or diagnostic strings.
            var route = sourceNotices?.Accepted(message, loss, match, frameSeconds);
            if (route == Qub3.Native.NoticeAssist.SourceNoticeRoute.LossIntent)
            {
                freecam.Stop();
                // Original opens the menu after accepting the server loss. The menu
                // draws only CurrentRimLoss, never a reconstructed cargo ledger.
                stationUI?.Close();
                menu = true;
                ResetInput();
            }
        }

        void OnDownloadStarted()
        {
            if (!LoadingIdentityCurrent)
                return;
            NativeSectorMetrics.Active?.MarkDownloadStarted(
                loadingGeneration,
                loadingMid,
                worldEpoch: loadingWorldEpoch
            );
            ReportLoading();
        }

        void OnDownloadCompleted()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            noticeDiagnostics?.WorldReady();
#endif
            if (!LoadingIdentityCurrent)
                return;
            // Packed voxel integers are not network bytes. Unavailable bytes remain null.
            NativeSectorMetrics.Active?.MarkDownloadComplete(
                loadingGeneration,
                loadingMid,
                worldEpoch: loadingWorldEpoch
            );
            ReportLoading();
        }

        void ReportLoading(string safeError = null)
        {
            if (!LoadingIdentityCurrent)
                return;
            bool currentBuild =
                worldBuilt
                && ReferenceEquals(builtWorld, game.World)
                && builtWorldEpoch == loadingWorldEpoch;
            bool rendererReady = currentBuild && view.VisualReady;
            bool controlsAvailable =
                !hostFailed
                && game.Playing
                && !game.Fatal
                && session.Connected
                && game.World.Ready
                && currentBuild
                && rendererReady
                && controlGeneration == session.Generation
                && controlSpawn == game.Predictor.Spawn
                && controlWorldEpoch == game.WorldEpoch;
            Loading.Report(
                new SectorLoadingReport
                {
                    Generation = loadingGeneration,
                    WorldId = loadingMid,
                    DownloadReceived = game.World.DownloadVoxelIntegersReceived,
                    DownloadTotalKnown = game.World.DownloadVoxelIntegersExpected >= 0,
                    DownloadTotal = Math.Max(0, game.World.DownloadVoxelIntegersExpected),
                    WorldValidated = game.World.Ready,
                    GeometryTotalKnown = currentBuild,
                    GeometryCompleted = currentBuild ? view.InitialGeometryCompleted : 0,
                    GeometryTotal = currentBuild ? view.InitialGeometryTotal : 0,
                    RequiredAssetsReady = currentBuild,
                    RendererReady = rendererReady,
                    ControlsReady = controlsAvailable,
                    Error = safeError,
                }
            );
            if (rendererReady && !presentationReadyMarked)
            {
                NativeSectorMetrics.Active?.MarkReady(
                    loadingGeneration,
                    loadingMid,
                    worldEpoch: builtWorldEpoch
                );
                presentationReadyMarked = true;
            }
        }

        static void ValidatePresentationAssets(string sector)
        {
            foreach (
                string name in new[]
                {
                    "QUB3/OriginalVertexLit",
                    "QUB3/OriginalVertexGlow",
                    "QUB3/OriginalSky",
                    "QUB3/SectorCloud",
                }
            )
            {
                if (sector == "hub" && name == "QUB3/SectorCloud")
                    continue;
                var shader = Shader.Find(name);
                if (!shader || !shader.isSupported)
                    throw new InvalidOperationException(
                        "Required sector shader unavailable: " + name
                    );
            }
            var catalogAsset = Resources.Load<TextAsset>("OriginalSectors/catalog");
            if (!catalogAsset)
                throw new InvalidOperationException("Missing sector catalog");
            var catalog = JObject.Parse(catalogAsset.text);
            var look = catalog["sectors"]?[sector];
            string panoramaName = (string)look?["panoramaResource"];
            if (
                (string)catalog["format"] != "QUB3-original-sectors-1"
                || string.IsNullOrEmpty(panoramaName)
                || panoramaName.IndexOf('/') >= 0
                || panoramaName.IndexOf('\\') >= 0
            )
                throw new InvalidOperationException("Invalid required sector panorama");
            foreach (
                string resource in new[] { "OriginalSectors/" + panoramaName, "OriginalArt/stars" }
            )
            {
                var texture = Resources.Load<Texture2D>(resource);
                if (!texture || texture.width <= 0 || texture.height <= 0 || texture.isDataSRGB)
                    throw new InvalidOperationException(
                        "Required unmanaged sky texture unavailable: " + resource
                    );
            }
            foreach (
                string resource in new[]
                {
                    "OriginalArt/catalog",
                    "OriginalArt/manifest",
                    "OriginalSectors/clouds",
                    "OriginalSectors/" + (string)catalog["gateGeometry"],
                }
            )
                if (!Resources.Load<TextAsset>(resource))
                    throw new InvalidOperationException(
                        "Missing required sector resource: " + resource
                    );
            // View helpers strictly validate actual geometry/cloud payloads and source identity.
            // This checks resource imports/support, not GPU fences, physical hardware or first present.
        }

        void OnWorldChanged()
        {
            worldBuilt = false;
            long buildEpoch = loadingWorldEpoch; // Identity captured when this accepted world schedules work.
            if (LoadingIdentityCurrent)
                NativeSectorMetrics.Active?.MarkLoadingPhase(
                    loadingGeneration,
                    loadingMid,
                    "mesh-build",
                    worldEpoch: buildEpoch
                );
            ValidatePresentationAssets(game.World.CompetitiveArena ? "hub" : game.Sector);
            view.Build(game.World);
            builtWorld = game.World;
            builtWorldEpoch = buildEpoch;
            worldBuilt = true;
            visualReady = false;
            metrics.MarkWorld();
            ReportLoading();
        }

        void FailHost(string message)
        {
            error = message;
            hostFailed = true;
            ReportLoading("Sector processing failed. Sign out and sign in to recover.");
            OnWorldLoading();
            session?.Dispose();
            menu = true; // Keep reconnect/sign-out/quit reachable, including protocol/render errors.
        }

        void SyncControlEpoch()
        {
            if (
                controlGeneration == session.Generation
                && controlSpawn == game.Predictor.Spawn
                && controlWorldEpoch == game.WorldEpoch
            )
                return;
            controlGeneration = session.Generation;
            controlSpawn = game.Predictor.Spawn;
            controlWorldEpoch = game.WorldEpoch;
            freecam.Stop(); // a new spawn or world never inherits the prior camera
            // Original match entry selects tool only in Haven; not retained across world epochs.
            toolMode = nativeMiningRequested && game.MiningSupported && game.Sector == "haven";
            miningView?.Retire();
            // New matches may reuse spawn numbers; take host toggles from authoritative flight state.
            gearDown = game.Predictor.State.GearDown;
            engineOff = game.Predictor.State.EngineOff;
            ResetInput();
        }

        void ResetInput()
        {
            flightInput.Reset();
            throttleInput.Reset();
            throttle = 0;
        }

        void Update()
        {
            ApplyAudioPolicy();
            bool settingsAtFrameStart = SettingsOpen;
            bool servicesAtFrameStart = stationUI != null && stationUI.Open;
            bool riskAtFrameStart = riskPanel != null && riskPanel.OwnsInput;
            bool menuAtFrameStart =
                menu || servicesAtFrameStart || settingsAtFrameStart || riskAtFrameStart
                || (salvageView?.Open ?? false);
            var k = Keyboard.current;
            var pad = Gamepad.current;
            if (previousPad != pad) flightInput.PadChanged();
            if (previousPad != null && previousPad != pad)
            {
                // Browser pollPad removes pad axes but retains the cursor;
                // host safety reset on overlays/focus loss is intentionally separate.
                throttleInput.Reset();
                game?.SkillEdges.Clear();
                throttle = 0;
                // Pad removal never toggles the persistent engine state.
            }
            previousPad = pad;
            flightInput.ObserveActionFrame(pad, Time.frameCount);
            if (settingsAtFrameStart)
            {
                if (focused || settingsSmokeMode)
                    settings.Navigate(k, pad);
                // Even the closing frame must be neutral; escape/start is not also a menu toggle.
                ResetInput();
            }
            if (game == null)
            {
                freecam.Stop();
                socialPanel?.Retire();
                if (settingsAtFrameStart)
                    settings.ClosePanel();
                if (
                    !settingsAtFrameStart
                    && !busy
                    && (
                        (k?.enterKey.wasPressedThisFrame ?? false)
                        || (pad?.buttonSouth.wasPressedThisFrame ?? false)
                    )
                )
                    if (accounts.Current == NativeAccountUI.Form.SignIn)
                        SignIn();
                return;
            }
            // Capture monotonic frame time before Pump and fixed input steps. The existing
            // clock observes snapshots in Pump; rendering later reuses this same frame time.
            double remoteFrameSeconds = Time.realtimeSinceStartupAsDouble;
            sourceNoticeFrameSeconds = remoteFrameSeconds;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            noticeDiagnostics?.BeforePump(Time.frameCount, remoteFrameSeconds,
                menu, SettingsOpen, FlightControlsReady, hostFailed, stationUI != null && stationUI.Open,
                riskPanel != null && riskPanel.OwnsInput);
#endif
            try
            {
                if (!hostFailed)
                    game.Pump(remoteFrameSeconds);
            }
            catch (Exception e)
            {
                FailHost("Protocol or world presentation error: " + e.Message);
            }
            // Browser interpolation precedes all local fixed steps. Pump reconciliation
            // intentionally used the prior frame's captured owner pose; refresh only now.
            if (!hostFailed)
                game.CaptureTetherOwnerFrame(remoteFrameSeconds);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            noticeDiagnostics?.AfterPump();
#endif
            if (!hostFailed)
                sourceNotices?.Frame(remoteFrameSeconds);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            noticeDiagnostics?.AfterFrame();
#endif
            if (game?.Matches.Finished != null) { freecam.Stop(); menu = true; ResetInput(); }
            if (combatAudioWasAlive && !game.LocalAlive) combatSfx?.ResetVoices();
            combatAudioWasAlive = game.LocalAlive;
            if (game.Playing && !hostFailed)
                SyncControlEpoch();
            ReportLoading();
            // Reviewed protocol1.3 seam only: no raw rimok, no inferred sector support.
            var riskGame = game;
            riskPanel.Sync(
                riskGame,
                riskGame.PendingRimWarning,
                riskGame.SectorTravelSupported && riskGame.LocalAlive,
                expected =>
                    ReferenceEquals(riskGame.PendingRimWarning, expected) && riskGame.ConfirmRim(),
                key =>
                    (string)StationUI.Catalog?["NAMES2"]?[key]
                    ?? (string)StationUI.Catalog?["CRAFT"]?[key]?["name"]
                    ?? key
            );
            riskPanel.HandleInput(SmokeMode);
            if (!game.LocalAlive)
            {
                freecam.Stop();
                stationUI?.Close();
                ResetInput();
            }
            bool riskInput = riskAtFrameStart || riskPanel.OwnsInput;
            menuAtFrameStart |= riskInput;
            if (riskInput)
            {
                freecam.Stop();
                settings.ClosePanel();
                stationUI.Close();
                menu = false;
                ResetInput();
            }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            GetComponent<NativeDeathSmoke>()?.Observe(game, game.PendingRimWarning,
                Risks.ActivateForSmoke, remoteFrameSeconds);
            var sectorAcceptance = GetComponent<NativeSectorSmoke>();
            if (sectorAcceptance)
                sectorAcceptance.ObserveSector(
                    game.Sector,
                    game.SectorTravelSupported,
                    game.PendingRimWarning,
                    Risks.ActivateForSmoke
                );
#endif
            // Social capture precedes menu/flight dispatch; the opening edge is entirely neutral.
            if (!freecam.Active && nativeSocialRequested && socialPanel.Capture(game,
                servicesAtFrameStart || settingsAtFrameStart || riskInput || hostFailed || !focused || appPaused,
                k, pad, remoteFrameSeconds, flightInput))
            {
                ResetInput();
                game.SkillEdges.Clear();
                sound.SetFlight(0, false);
                return;
            }
            // _freecam.js is public match camera control, not a new server capability.
            bool freecamFrameOwned = HandleFreecam(k, pad, servicesAtFrameStart,
                settingsAtFrameStart, riskInput, hackModal: salvageView?.Open ?? false);
            if (freecamFrameOwned) menuAtFrameStart = true; // opening/closing edge never leaks to a menu or flight
            // Semantic smoke actions can close a panel too; retain ownership through that frame.
            riskInput |= riskPanel.OwnsInput;
            menuAtFrameStart |= riskInput;
            bool hackModal = salvageView?.Open ?? false; // A source hk can be pumped this frame.
            menuAtFrameStart |= hackModal;
            // StationUI.Update runs after this host Update. Claim its opening F/Y frame now,
            // so simultaneous throttle/gear/engine input cannot reach Game.Step first.
            if (
                !menuAtFrameStart
                && !freecam.Active
                && FlightControlsReady
                && game.Docked
                && game.Station.Supported
                && (
                    (k?.fKey.wasPressedThisFrame ?? false)
                    || (pad?.buttonNorth.wasPressedThisFrame ?? false)
                )
            )
            {
                menuAtFrameStart = true;
                ResetInput();
            }
            bool menuOpenedThisFrame = false;
            if (
                !freecamFrameOwned
                && !freecam.Active
                && !servicesAtFrameStart
                && !settingsAtFrameStart
                && !riskInput
                && !hackModal
                && (
                    (k?.escapeKey.wasPressedThisFrame ?? false) // reserved physical safety exit
                    || flightInput.Pressed("menu", k, Mouse.current)
                    || flightInput.PadPressed("menu", pad)
                    || (!game.LocalAlive && (pad?.buttonEast.wasPressedThisFrame ?? false))
                )
            )
            {
                menu = game.Matches.Finished != null || !menu;
                menuOpenedThisFrame = menu;
                if (menuOpenedThisFrame) menuFocusRequested = true;
                if (menuOpenedThisFrame && !game.LocalAlive)
                    selected = 0;
                if (!menu)
                    accounts.Switch(NativeAccountUI.Form.SignIn);
                ResetInput();
            }
            if (
                menu
                && !freecamFrameOwned
                && !menuOpenedThisFrame
                && !settingsAtFrameStart
                && !riskInput
                && (focused || settingsSmokeMode)
            )
            {
                bool up =
                    (k?.upArrowKey.wasPressedThisFrame ?? false)
                    || (
                        pad != null
                        && !pad.selectButton.isPressed
                        && pad.dpad.up.wasPressedThisFrame
                    );
                bool down =
                    (k?.downArrowKey.wasPressedThisFrame ?? false)
                    || (
                        pad != null
                        && !pad.selectButton.isPressed
                        && pad.dpad.down.wasPressedThisFrame
                    );
                if (up || down) menuFocusRequested = true;
                int menuCount = firstOuting != null && firstOuting.WorkshopAction(game) ? 4 : 3;
                if (selected >= menuCount) selected = 0;
                if (up)
                    selected = (selected + menuCount - 1) % menuCount;
                if (down)
                    selected = (selected + 1) % menuCount;
                if (
                    (k?.enterKey.wasPressedThisFrame ?? false)
                    || (pad?.buttonSouth.wasPressedThisFrame ?? false)
                )
                {
                    if (selected == 0 && game.Matches.Finished == null)
                    {
                        menu = false;
                        ResetInput();
                    }
                    else if (selected == 1)
                        Reconnect();
                    else if (selected == 3)
                        OpenJourneyWorkshop();
                    else
                    {
                        settings.OpenPanel();
                        ResetInput();
                    }
                }
                if (game.Matches.Finished == null && (pad?.buttonEast.wasPressedThisFrame ?? false))
                {
                    menu = false;
                    ResetInput();
                }
            }
            if (!freecam.Active && !freecamFrameOwned && !game.SkillRequestsSupported && !settingsAtFrameStart && !riskInput
                && (k?.rKey.wasPressedThisFrame ?? false)
                && !settings.Input.KeyOwnedByOtherAction("KeyR", "repair"))
                Reconnect();
            if (
                !freecam.Active
                && !settingsAtFrameStart
                && !riskInput
                && !servicesAtFrameStart
                && !menu
                && (
                    (flightInput.Pressed("pov", k, Mouse.current))
                    || (flightInput.PadPressed("pov", pad))
                )
            )
                settings.SetCockpit(!view.Cockpit);
            if (
                (
                    flightInput.Pressed("engine", k, Mouse.current) || flightInput.PadPressed("engine", pad)
                )
                && !menu
                && !menuAtFrameStart
                && !freecam.Active
                && (focused || SmokeMode)
                && !appPaused
                && FlightControlsReady
                && game.LocalAlive
            )
                engineOff = !engineOff;
            if (!game.Playing || hostFailed)
            {
                freecam.Stop();
                targetAdapter?.Suspend();
                game.SkillEdges.Clear();
                ResetInput();
                accumulator = 0;
                visualReady = false;
                sound.SetFlight(0, false);
                return;
            }
            if (
                !menu
                && !menuAtFrameStart
                && !freecam.Active
                && (focused || SmokeMode)
                && game.DockingSupported
                && FlightControlsReady
                && game.LocalAlive
                && !appPaused
                && (
                    flightInput.Pressed("gear", k, Mouse.current) || flightInput.PadPressed("gear", pad)
                        || (SmokeMode && (k?.gKey.wasPressedThisFrame ?? false)
                            && !settings.Input.KeyOwnedByOtherAction("KeyG", "invite"))
                )
            )
                gearDown = !gearDown;
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);
            bool enabled =
                FlightControlsReady
                && game.LocalAlive
                && (focused || SmokeMode)
                && !appPaused
                && !menu
                && !menuAtFrameStart
                && !SettingsOpen
                && !riskInput
                && (stationUI == null || !stationUI.Open)
                && !freecam.Active
                && !freecamFrameOwned;
            // Same captured unrounded frame clock as WorldView; interpolation precedes
            // every admitted Step. Never acquire or send a target through an overlay.
            // Source HUD clock is separate from the existing .1s-capped flight dt.
            // A zero raw frame advances lock by .016; invalid negative/nonfinite
            // host time cannot grant local lock or transmit a retained target.
            double targetFrameSeconds = 0;
            bool targetingFrame = nativeTargetingRequested && game.CombatFireSupported && enabled
                && TargetFrameClock.TrySeconds(Time.unscaledDeltaTime, out targetFrameSeconds);
            if (targetingFrame)
                targetAdapter.CaptureAfterPump(++targetFrameNumber, remoteFrameSeconds);
            else
                targetAdapter?.Suspend();
            // Source KeyT / pad mode intent; overlays and loss of admission never toggle.
            if (nativeMiningRequested && enabled && game.MiningSupported
                && ((flightInput.Pressed("mode", k, Mouse.current))
                    || (flightInput.PadPressed("mode", pad))))
            {
                toolMode = !toolMode;
                miningView?.Retire();
            }
            // Free-flight collection only; Game.Step/prediction, positive-seq ACK drain,
            // sector readiness, risk, UI, authority and engine m/s hooks stay unchanged.
            FreeFlightCommandAxes axes = flightInput.Poll(
                enabled || freecam.Active,
                !enabled && !freecam.Active,
                (focused || SmokeMode) && !appPaused,
                Screen.width,
                Screen.height,
                Cursor.lockState == CursorLockMode.Locked
            );
            if (flightInput.PointerLockReleased)
            {
                // Browser pointerlockchange releases on a formerly locked exit.
                if (freecam.Active) { freecam.Stop(); ResetInput(); }
                menu = true;
                enabled = false;
                targetAdapter?.Suspend();
                axes = default(FreeFlightCommandAxes);
            }
            // NativeInputOptions consumes every mapped chord component through its
            // physical release. Docked F/Y remain reserved service shortcuts.
            int skillHeld = (flightInput.Held("flare", k, Mouse.current) || flightInput.PadHeld("flare", pad) ? 1 : 0)
                | (flightInput.Held("repair", k, Mouse.current) || flightInput.PadHeld("repair", pad) ? 2 : 0)
                | (flightInput.Held("skill", k, Mouse.current) || flightInput.PadHeld("skill", pad) ? 4 : 0);
            int skillPress = (flightInput.Pressed("flare", k, Mouse.current) || flightInput.PadPressed("flare", pad) ? 1 : 0)
                | (flightInput.Pressed("repair", k, Mouse.current) || flightInput.PadPressed("repair", pad) ? 2 : 0)
                | (flightInput.Pressed("skill", k, Mouse.current) || flightInput.PadPressed("skill", pad) ? 4 : 0);
            game.SkillEdges.Observe(game.SkillScope,
                enabled && game.SkillRequestsSupported && !servicesAtFrameStart
                && !menuOpenedThisFrame && !hostFailed && !game.Fatal,
                skillHeld, skillPress);
            // Source KeyT / unchorded D-pad Right. D-pad Up repair remains 1.5's
            // existing shortcut and the source repair default even in opt-in6.
            if (nativeFishingRequested && enabled && game.FishingScopeCurrent()
                && ((flightInput.Pressed("mode", k, Mouse.current))
                    || (flightInput.PadPressed("mode", pad))))
            {
                fishingToolMode = !fishingToolMode;
                if (!fishingToolMode) game.FishingRequest("fishx");
            }
            // Source Hack action on H / D-pad Down first resolves a Peachskip
            // offer, then a discovered pocket. These remain Node requests only.
            if (nativeFishingRequested && enabled && game.FishingScopeCurrent()
                && ((flightInput.Pressed("hack", k, Mouse.current))
                    || (flightInput.PadPressed("hack", pad))))
            {
                if (game.Fishing.OfferedTag.HasValue)
                    game.FishingRequest("fishTag", game.Fishing.OfferedTag.Value);
                else if (game.Fishing.PocketTag.HasValue)
                    game.FishingRequest("fishMark", game.Fishing.PocketTag.Value);
                else if (nativeSalvageRequested && game.SalvageScopeCurrent())
                    game.TryHackWreck(); // Peachskip retains first refusal.
            }
            if (!enabled && !freecam.Active)
                ResetInput(); // host safety neutralization, not browser blur behavior
            else if (freecam.Active)
            {
                throttleInput.Reset(); // _freecam.js P.thr=0: discard accumulated wheel, not a ship command
                throttle = 0;
                flightInput.DiscardWheels();
                game.SkillEdges.Clear();
            }
            else if (flightInput.WheelEvent)
                flightInput.ApplyWheels(throttleInput);
            float yaw = (float)axes.Yaw,
                pitch = (float)axes.Pitch,
                roll = (float)axes.Roll,
                strafe = (float)axes.Strafe,
                lift = (float)axes.Lift;
            bool boost = axes.Boost,
                brake = !enabled || axes.Brake;
            bool upPress = axes.UpPress,
                downPress = axes.DownPress;
            var predicted = game.Predictor.State;
            double forwardSpeed = predicted.Velocity.Dot(
                predicted.Rotation.Rotate(new V3(0, 0, -1))
            );
            bool stop = throttleInput.Update(
                dt,
                Time.realtimeSinceStartupAsDouble * 1000,
                forwardSpeed,
                axes.ThrottleUp,
                axes.ThrottleDown,
                ref upPress,
                ref downPress,
                axes.PadThrottleY,
                engineOff,
                brake
            );
            if (enabled && (k?.zKey.wasPressedThisFrame ?? false)
                && !settings.Input.KeyOwnedByOtherAction("KeyZ"))
            {
                ResetInput(); // Native-only neutral shortcut; not a browser default binding.
                stop = false;
            }
            throttle = (float)throttleInput.Throttle;
            if (brake)
                boost = false;
            bool input =
                Mathf.Abs(yaw)
                    + Mathf.Abs(pitch)
                    + Mathf.Abs(roll)
                    + Mathf.Abs(strafe)
                    + Mathf.Abs(lift)
                    > 0
                || boost
                || brake
                || Mathf.Abs(throttle) > 0;
            if (input)
            {
                lastInput = System.Diagnostics.Stopwatch.GetTimestamp();
                metrics.InputSample(lastInput);
            }
            var cmd = new Command
            {
                Yaw = yaw,
                Pitch = pitch,
                Roll = roll,
                Strafe = strafe,
                Lift = lift,
                Throttle = throttle,
                Boost = boost,
                Brake = brake,
                EngineOff = engineOff,
                GearDown = gearDown,
                Stop = stop,
            };
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            var dockingSmoke = GetComponent<NativeDockingSmoke>();
            if (dockingSmoke && enabled)
                cmd = dockingSmoke.Drive(cmd);

            var sectorSmoke = GetComponent<NativeSectorSmoke>();
            if (sectorSmoke && enabled)
                cmd = sectorSmoke.Drive(cmd);

            var deathSmoke = GetComponent<NativeDeathSmoke>();
            if (deathSmoke && enabled)
                cmd = deathSmoke.Drive(cmd);

            var combatSmoke = GetComponent<NativeCombatSmoke>();
            if (combatSmoke && enabled)
                cmd = combatSmoke.Drive(cmd);

            var miningSmoke = GetComponent<NativeMiningSmoke>();
            if (miningSmoke && enabled)
                cmd = miningSmoke.Drive(cmd);

            var fishingSmoke = GetComponent<NativeFishingSmoke>();
            if (fishingSmoke && enabled)
                cmd = fishingSmoke.Drive(cmd);
#endif
            // Intent only. Node owns weapon eligibility, heat, lock, hit and damage.
            var mouse = Mouse.current;
            var fire = FireInput.Sample(
                new FireButtons
                {
                    MousePrimary = flightInput.Held("fire1", k, mouse),
                    MouseSecondary = flightInput.Held("fire2", k, mouse),
                    PadPrimary = flightInput.PadHeld("fire1", pad),
                    PadSecondary = flightInput.PadHeld("fire2", pad),
                },
                enabled && game.CombatFireSupported,
                predicted.Rotation,
                game.ShotMilliseconds(Time.realtimeSinceStartupAsDouble)
            );
            // Corrected 1.6 fishing mode never degrades to weapon fire. The 1.7
            // mining discriminator is independent: a supported laser may use
            // either slot; an admitted rig uses primary fishing only.
            bool fishingMode = nativeFishingRequested && fishingToolMode;
            bool miningMode = nativeMiningRequested && toolMode;
            bool miningContext = miningMode && game.MiningInputAllowed;
            cmd.FirePrimary = fire.Primary;
            cmd.FireSecondary = fire.Secondary;
            cmd = NativeFishingState.ModeCommand(cmd, fishingMode && !miningContext,
                enabled && game.FishingInputAllowed);
            if (miningMode)
            {
                bool miningHeld = enabled && miningContext && (fire.Primary || fire.Secondary);
                cmd.MiningTool = miningHeld;
                if (!miningHeld && !cmd.FishingTool)
                    cmd.FirePrimary = cmd.FireSecondary = false;
            }
            cmd.FireAimPrimary = fire.AimPrimary;
            cmd.FireAimSecondary = fire.AimSecondary;
            cmd.FireTimeMs = fire.ClientMilliseconds;
            if (freecam.Active || freecamFrameOwned)
                cmd = SourceFreecam.Neutral(engineOff, gearDown); // before LAST command and every Game.Step
            LastCommand = cmd;
            accumulator += dt;
            try
            {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                if (sectorSmoke && sectorSmoke.DrainInputAcknowledgements)
                {
                    game.Flush(); // Fixture only: send any odd batch, stop NEW predicted input.
                    accumulator = 0; // No catch-up burst. Pump/view.Draw/render/audio continue below.
                }
                else
#endif
                {
                    int steps = 0;
                    while (accumulator >= Flight.Step && steps++ < 6)
                    {
                        game.Step(cmd);
                        accumulator -= Flight.Step;
                    }
                }
                if (targetingFrame)
                    targetAdapter.CompleteAfterSteps(targetFrameNumber, targetFrameSeconds);
            }
            catch (Exception e)
            {
                targetAdapter?.Suspend();
                error = e.Message;
                Reconnect();
            }
            var state = game.Predictor.State;
            V3 target = state.Position;
            if (!visualReady || (target - visual).Length > 25)
            {
                visual = target;
                visualReady = true;
            }
            else
                visual += (target - visual) * (1 - Math.Exp(-Time.unscaledDeltaTime * 25));
            try
            {
                if (freecam.Active && freecam.SameScope(game.Generation, game.WorldEpoch,
                    game.MatchMid, game.Predictor.Spawn, game.Sector) && game.LocalAlive)
                    AdvanceFreecam(Time.unscaledDeltaTime, k, pad);
                // Continue scheduling geometry before readiness; the draw also binds cockpit screens.
                view.Draw(game, visual, remoteFrameSeconds); // Core uses unrounded srvNow()-130, not ShotMilliseconds.
                if (nativeSalvageRequested) salvageView?.Draw(game, view);
                if (nativeFishingRequested) fishingView.Draw(game, view, visual, remoteFrameSeconds);
                if (nativeMiningRequested)
                    miningView?.Draw(game, view, visual,
                        enabled && FlightControlsReady && game.MiningSupported
                        && ReferenceEquals(builtWorld, game.World) && builtWorldEpoch == game.WorldEpoch,
                        toolMode, cmd.MiningTool && cmd.FirePrimary, cmd.MiningTool && cmd.FireSecondary,
                        game.FishingScopeCurrent(), game.Fishing.Phase.Snapshot != null);
                if (view.Cockpit && !cockpitInstruments)
                {
                    cockpitInstruments = gameObject.AddComponent<CockpitInstruments>();
                    cockpitInstruments.Initialize(this);
                    for (int i = 0; i < CockpitInstruments.ScreenIds.Length; i++)
                        view.BindCockpitScreen(
                            CockpitInstruments.ScreenIds[i],
                            cockpitInstruments.Screens[i]
                        );
                }
            }
            catch (Exception e)
            {
                FailHost("World presentation failed: " + e.Message);
                return;
            }
            ReportLoading();
            // Predicted local m/s and boost, server health and current match gate.
            // Menus are not an engine-off command; focus mutes only when bgMute is set.
            sound.SetEngineState(
                (float)state.Velocity.Length,
                game.LocalAlive,
                state.EngineOff,
                game.Playing,
                state.Boosting,
                EngineBusMuted
            );
            metrics.SetNetwork(session.BytesReceived, session.BytesSent, game.Predictor.Correction);
        }

        bool FreecamAdmission => FlightControlsReady && game.LocalAlive && !game.Fatal
            && game.Playing && game.World.Ready && game.Sector != "tut"
            && !(game.Matches.InMatch && game.Matches.Countdown > 0)
            && !(salvageView?.Open ?? false) && !(riskPanel?.OwnsInput ?? false);

        bool HandleFreecam(Keyboard k, Gamepad pad, bool services, bool settingsOpen, bool risk, bool hackModal)
        {
            if (freecam.Active && (!FreecamAdmission || !freecam.SameScope(game.Generation,
                game.WorldEpoch, game.MatchMid, game.Predictor.Spawn, game.Sector)))
            {
                freecam.Stop(); ResetInput(); // source sector/death/reconnect exit: no menu
                return true;
            }
            if (!focused || appPaused || services || settingsOpen || risk || hackModal) return false;
            var mouse = Mouse.current;
            bool mappedMouse = settings.Input.Key(settings.Input.Index("freecam")).StartsWith("Mouse", StringComparison.Ordinal);
            // Source mousedown only accepts canvas/HUD, not a menu or the freecam exit panel.
            bool overFreecamPanel = freecam.Active && mouse != null
                && mouse.position.ReadValue().y < 112 && mouse.position.ReadValue().x < 790;
            bool toggle = (flightInput.Pressed("freecam", k, mouse)
                && (!mappedMouse || (!menu && !overFreecamPanel))
                && (mappedMouse || (!(k?.ctrlKey.isPressed ?? false) && !(k?.altKey.isPressed ?? false)
                    && !(k?.leftMetaKey.isPressed ?? false) && !(k?.rightMetaKey.isPressed ?? false))))
                || flightInput.PadPressed("freecam", pad);
            if (freecam.Active)
            {
                if (toggle) // toggleFreecam -> takeStick(false): return to flight, NOT menu
                {
                    freecam.Stop(); menu = false; ResetInput(); game.SkillEdges.Clear();
                    return true;
                }
                if ((k?.escapeKey.wasPressedThisFrame ?? false)
                    || flightInput.Pressed("menu", k, mouse)
                    || flightInput.PadPressed("menu", pad)
                    || flightInput.PhysicalStartPressed(pad))
                {
                    freecam.Stop(); menu = true; menuFocusRequested = true;
                    ResetInput(); game.SkillEdges.Clear();
                    return true;
                }
                return false;
            }
            if (!toggle || !FreecamAdmission || (GUIUtility.keyboardControl != 0 && !menu)) return false;
            var state = game.Predictor.State;
            if (!freecam.Start(true, state.Position, state.Rotation, state.Radius,
                game.Generation, game.WorldEpoch, game.MatchMid, game.Predictor.Spawn, game.Sector)) return false;
            socialPanel?.Retire(); // held board must not persist under the exclusive camera
            menu = false; ResetInput(); game.SkillEdges.Clear();
            // The source unlocks on entry. The native host never acquires a lock here.
            if (Cursor.lockState == CursorLockMode.Locked) Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            return true;
        }

        void AdvanceFreecam(double dt, Keyboard k, Gamepad pad)
        {
            if (!focused || appPaused) return;
            var options = settings.Input;
            var mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.isPressed || mouse.rightButton.isPressed
                || mouse.middleButton.isPressed || mouse.backButton.isPressed || mouse.forwardButton.isPressed
                || Cursor.lockState == CursorLockMode.Locked))
            {
                var delta = mouse.delta.ReadValue(); // source browser movementY is down-positive
                freecam.MouseLook(delta.x, -delta.y, options.MouseSensitivity, options.InvertY);
            }
            double lx = 0, ly = 0, rx = 0, ry = 0;
            if (pad != null && flightInput.PadInputReady)
            {
                flightInput.FreecamSticks(pad, out var left, out var right);
                var a = options.PadSwap ? right : left;
                var b = options.PadSwap ? left : right;
                SourceFreecam.Dead(a.x, -a.y, options.PadDeadzone, out lx, out ly);
                SourceFreecam.Dead(b.x, -b.y, options.PadDeadzone, out rx, out ry);
            }
            bool Act(string name) => flightInput.Held(name, k, mouse) || flightInput.PadHeld(name, pad);
            // _partC.js frame dt = min(.05, raw seconds) || .016; not the host's .1 flight cap.
            double cameraDt = Math.Min(.05, dt);
            if (cameraDt <= 0) cameraDt = .016;
            freecam.Update(cameraDt, rx, ry, options.PadSensitivity, options.PadInvert,
                Act("strafeR") ? 1 : 0, Act("strafeL") ? 1 : 0,
                Act("up") ? 1 : 0, Act("down") ? 1 : 0,
                Act("thrDown") ? 1 : 0, Act("thrUp") ? 1 : 0,
                lx, ly, Act("boost"), game.World.Bound > 0 ? game.World.Bound : 1000);
        }

        void Reconnect()
        {
            freecam.Stop();
            // Dispose cancels the transport permanently, and Core Fatal is latched.
            if (hostFailed || game?.Fatal == true)
            {
                menu = true;
                return;
            }
            riskPanel?.Reset();
            stationUI?.Close();
            hostFailed = false;
            error = "";
            OnWorldLoading();
            sourceNotices?.Retire();
            targetAdapter?.Suspend();
            game?.Reconnect();
            ResetInput();
            engineOff = gearDown = false;
            accumulator = 0;
            visualReady = false;
            menu = false;
            settings.ClosePanel();
        }

        // Shared BUS policy is refreshed even while no match is playing. Settings and
        // soundtrack widgets call this immediately after changing their mute policy.
        public void ApplyAudioPolicy()
        {
            sound?.ApplyBackgroundPolicy(EngineBusMuted);
            combatSfx?.SetBus(EngineBusMuted);
        }

        // Game.Pump invokes this only after Combat.Accept has admitted a record.
        // Keep the original event array on the main thread; no speculative client fire.
        void OnCombatSound(JArray e)
        {
            if (combatSfx == null || game == null || !game.Playing || !game.World.Ready
                || game.Fatal || !game.Session.Connected || game.Generation != game.Session.Generation
                || !game.CombatFireSupported || view?.FlightCamera == null) return;
            int id = (int)e[1]; // already checked by CombatPresentation.Id
            if (!game.Ships.TryGetValue(id, out var ship)) return;
            bool own = id == game.You;
            if (own && !game.LocalAlive) return;
            Qub3.Native.AudioPreview.CombatSound soundKey;
            Vector3? source = null;
            if ((string)e[0] == "bz")
            {
                soundKey = Qub3.Native.AudioPreview.CombatSound.Laser;
                if (!own)
                {
                    // Browser hears s.pos from the preceding render frame. A current
                    // receipt-time Pose() would pull newly received data and be wrong.
                    if (!view.TryCombatAudioPreviousRemotePosition(game, id, out var prior)) return;
                    source = prior;
                }
            }
            else if ((string)e[0] == "f")
            {
                // Server origin is the bolt muzzle; source wsfx is keyed by fitted weapon.
                if (!CombatPresentation.WeaponOf(ship.Loadout, (int)e[4], out var weapon)) return;
                soundKey = (Qub3.Native.AudioPreview.CombatSound)weapon;
                if (!own)
                {
                    var p = (JArray)e[2]; // already validated by CombatPresentation.Vec
                    source = view.Relative(new V3((double)p[0], (double)p[1], (double)p[2]));
                }
            }
            else return;
            combatSfx.SetBus(EngineBusMuted);
            combatSfx.Play(soundKey, source, view.FlightCamera.transform.position,
                AudioSettings.dspTime, EngineBusMuted, own);
        }

        // Typed impact fact was admitted inside the same ready/current event Pump.
        // Remote death uses the server's finite event coordinate, never a pose fallback.
        void OnCombatImpact(CombatImpactSoundEvent impact)
        {
            if (combatSfx == null || game == null || !game.Playing || !game.World.Ready
                || game.Fatal || !game.Session.Connected || game.Generation != game.Session.Generation
                || !game.CombatFireSupported || view?.FlightCamera == null) return;
            var camera = view.FlightCamera.transform.position;
            bool busMuted = EngineBusMuted;
            combatSfx.SetBus(busMuted);
            if (impact.Kind != CombatImpactKind.KillOnly)
                combatSfx.Play(impact.Kind == CombatImpactKind.Pop
                    ? Qub3.Native.AudioPreview.CombatSound.Pop
                    : Qub3.Native.AudioPreview.CombatSound.Boom,
                    view.Relative(impact.Position), camera, AudioSettings.dspTime, busMuted, false);
            if (impact.OwnKill)
                combatSfx.Play(Qub3.Native.AudioPreview.CombatSound.Kill,
                    null, camera, AudioSettings.dspTime, busMuted, false);
        }

        void OnApplicationFocus(bool focus)
        {
            if (!focus && freecam.Active) { freecam.Stop(); menu = true; }
            focused = focus;
            ApplyAudioPolicy();
            if (!focus)
            {
                game?.SkillEdges.Clear();
                ResetInput();
                engineOff = false;
            }
        }

        void OnApplicationPause(bool pause)
        {
            if (pause && freecam.Active) { freecam.Stop(); menu = true; }
            appPaused = pause;
            if (pause)
            {
                game?.SkillEdges.Clear();
                ResetInput();
            }
            ApplyAudioPolicy();
        }

        Vector2 accountScroll,
            menuScroll;
        Rect menuSelectionRect, menuContentOrigin;
        bool menuSelectionMeasured, menuFocusRequested;
        GUIStyle label,
            title,
            small,
            button,
            field;
        static readonly Color Teal = new Color(.24f, .91f, .82f),
            Ink = new Color(.025f, .06f, .085f, .94f),
            Muted = new Color(.52f, .64f, .69f);

        void Panel(Rect rect)
        {
            GUI.color = Ink;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Teal;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 2), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        void MeasureMenuSelection(int index)
        {
            if (selected == index && Event.current.type == EventType.Repaint)
            {
                menuSelectionRect = GUILayoutUtility.GetLastRect();
                menuSelectionMeasured = true;
            }
        }

        void OpenJourneyWorkshop()
        {
            if (firstOuting == null || !firstOuting.WorkshopAction(game) || !FlightControlsReady) return;
            menu = false;
            ResetInput();
            stationUI.ShowPage(2); // Native Workshop page; no transaction or local reward.
        }

        void OnGUI()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (Event.current != null && Event.current.type == EventType.Repaint)
                noticeDiagnostics?.GuiEnter(Time.frameCount, Time.realtimeSinceStartupAsDouble,
                    menu, SettingsOpen, FlightControlsReady, hostFailed,
                    stationUI != null && stationUI.Open, riskPanel != null && riskPanel.OwnsInput);
#endif
            // Social and risk have exclusive UI input while open.
            if (socialPanel != null && socialPanel.OwnsInput) return;
            // Risk owns all UI while open; keep station/HUD/menu buttons from taking its inputs.
            if (riskPanel != null && riskPanel.OwnsInput)
                return;
            // Overlay owns all UI while open: do not draw flight HUD or world labels over services.
            if (stationUI != null && stationUI.Open)
            {
                settings.ClosePanel();
                return;
            }
            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label) { fontSize = 16 };
                NativeFonts.Apply(label, NativeFonts.Face.ChakraRegular);
                label.normal.textColor = new Color(.87f, .94f, .94f);
                title = NativeFonts.Apply(
                    new GUIStyle(label) { fontSize = 32 },
                    NativeFonts.Face.OxaniumExtraBold
                );
                small = new GUIStyle(label) { fontSize = 13, wordWrap = true };
                small.normal.textColor = Muted;
                button = NativeFonts.Apply(
                    new GUIStyle(GUI.skin.button) { fontSize = 16, fixedHeight = 36 },
                    NativeFonts.Face.ChakraSemiBold
                );
                field = NativeFonts.Apply(
                    new GUIStyle(GUI.skin.textField) { fontSize = 18, fixedHeight = 34 },
                    NativeFonts.Face.ChakraRegular
                );
            }
            if (freecam.Active && game != null && game.LocalAlive)
            {
                var ship = game.Predictor.State;
                double distance = (freecam.Position - ship.Position).Length;
                string range = distance < 1000 ? Math.Round(distance).ToString("F0", CultureInfo.InvariantCulture) + " m"
                    : (distance / 1000).ToString("F1", CultureInfo.InvariantCulture) + " km";
                bool padHint = flightInput.PadActive;
                string Hint(string action) => settings.Input.BindingHint(action, padHint);
                var panel = new Rect(12, Mathf.Max(12, Screen.height - 112),
                    Mathf.Min(Screen.width - 24, 790), 104);
                Panel(panel);
                GUI.Label(new Rect(panel.x + 8, panel.y + 4, panel.width - 16, 23),
                    "FREE CAMERA · " + range + " from ship · world keeps running", label);
                GUI.Label(new Rect(panel.x + 8, panel.y + 28, panel.width - 16, 42),
                    "Drag mouse / aim stick look · " + Hint("thrUp") + "/" + Hint("thrDown")
                    + " forward/back · " + Hint("strafeL") + "/" + Hint("strafeR")
                    + " strafe · " + Hint("up") + "/" + Hint("down")
                    + " rise/lower · " + Hint("boost") + " faster", small);
                if (GUI.Button(new Rect(panel.x + 8, panel.y + 74, Mathf.Min(220, panel.width - 16), 27),
                    Hint("freecam") + " / MENU · FLIGHT DECK", button))
                {
                    freecam.Stop(); menu = true; menuFocusRequested = true;
                    ResetInput(); game.SkillEdges.Clear();
                }
                return;
            }
            if (game == null)
            {
                var bounds = NativePanelLayout.Account(Screen.width, Screen.height);
                Panel(new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height));
                var content = bounds.Inset(25, 20, 25, 20);
                GUILayout.BeginArea(new Rect(content.X, content.Y, content.Width, content.Height));
                GUI.color = Teal;
                GUILayout.Label("Q U B 3", title);
                GUI.color = Color.white;
                GUILayout.Label("FLIGHT DECK", label);
                GUILayout.Space(12);
                GUILayout.Label("Native client · development branch", small);
                GUILayout.Label("Server", small);
                GUI.enabled = !busy;
                endpoint = GUILayout.TextField(endpoint, NativeFonts.ForText(field, endpoint));
                GUI.enabled = true;
                accountScroll = GUILayout.BeginScrollView(accountScroll);
                accounts.Draw(
                    busy,
                    form =>
                    {
                        if (form == NativeAccountUI.Form.Signup)
                            SignUp();
                        else if (form == NativeAccountUI.Form.SignIn)
                            SignIn();
                    }
                );
                GUILayout.Label(
                    "Local preview only. Your account and flight outcomes remain server-owned.",
                    small
                );
                GUILayout.EndScrollView();
                GUILayout.EndArea();
                return;
            }
            bool loadingVisible = Loading.Snapshot.IsVisible || !worldBuilt || !view.VisualReady;
            if (loadingVisible && !menu && !game.Fatal && !hostFailed)
            {
                float width = Mathf.Min(600, Mathf.Max(0, Screen.width - 32));
                var area = new Rect((Screen.width - width) * .5f, 130, width, 220);
                if (Loading.Snapshot.IsVisible)
                    Loading.Draw(area);
                else
                {
                    Panel(area);
                    GUI.Label(
                        new Rect(area.x + 16, area.y + 12, width - 32, 36),
                        worldBuilt
                            ? "PREPARING " + SectorTitle(game.Sector)
                            : "RECEIVING AUTHORITATIVE WORLD",
                        label
                    );
                }
                if (GUI.Button(new Rect(area.x, area.yMax + 12, 180, 36), "FLIGHT MENU", button))
                {
                    menu = true;
                    ResetInput();
                }
                return;
            }
            // Automatic server respawn only: there is no native respawn request.
            bool sourceCenterDrawn = sourceNotices != null && sourceNotices.DeathCenterAdmitted;
            bool deathMenuOpen = menu || SettingsOpen || game.Fatal || hostFailed;
            deathOverlay.Draw(
                game.Death,
                deathMenuOpen,
                Time.realtimeSinceStartupAsDouble,
                () =>
                {
                    menu = true;
                    ResetInput();
                },
                sourceCenterDrawn
            );
            // Source center and warning use raw viewport pixels, never HUD scaled matrix.
            bool sourceDrawAllowed = !menu && !SettingsOpen && !game.Fatal && !hostFailed
                && FlightControlsReady;
            if (sourceDrawAllowed)
            {
                int priorDepth = GUI.depth;
                try { GUI.depth = -95; sourceNotices?.Draw(true, Screen.width, Screen.height); }
                finally { GUI.depth = priorDepth; }
            }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (Event.current != null && Event.current.type == EventType.Repaint)
                noticeDiagnostics?.GuiResult(Time.frameCount, Time.realtimeSinceStartupAsDouble,
                    sourceDrawAllowed, sourceCenterDrawn,
                    game.Death.HasShip && game.Death.Show && !deathMenuOpen && !sourceCenterDrawn,
                    sourceDrawAllowed && sourceNotices != null);
#endif
            // NativeHUD owns flight readouts; WorldView owns labels, SectorNavigation owns gate cues.
            bool navigationVisible = FlightControlsReady && game.Hp > 0 && !IsOverlayOpen;
            sectorNavigation.Update(
                game.World,
                game.Sector,
                visual,
                game.Predictor.State.Rotation,
                navigationVisible,
                Time.realtimeSinceStartupAsDouble
            );
            var targetCard = hud != null && hud.TryTargetCardBounds(out var reservedCard)
                ? reservedCard : default;
            var nav = HudCollisionLayout.Navigation(Screen.width, Screen.height, targetCard,
                sectorNavigation.Gates.Count, sectorNavigation.ArrivalVisible);
            if (nav.CanDraw && (hud == null || !hud.ProjectedCuesActive))
                // Fallback only when projected HUD cannot draw; do not double-label gates.
                sectorNavigation.Draw(new Rect((float)nav.Bounds.X, (float)nav.Bounds.Y,
                    (float)nav.Bounds.Width, Mathf.Max(48f, (float)nav.Bounds.Height)), navigationVisible);
            firstOuting?.DrawFlight(this, navigationVisible);
            if (navigationVisible && game.RaceSupported && ReferenceEquals(game.Race.Track, game.World.RaceCourse))
                SourceRaceHud.Draw(game, view, visual, Time.realtimeSinceStartupAsDouble, StationUI.Catalog);
            if (!IsOverlayOpen)
                view.Labels(game, hud != null && hud.ProjectedCuesActive ? WorldView.ProjectedLabelsOwned
                    : hud != null ? hud.SelectedProjectedLabelId() : -1);
            if (!string.IsNullOrEmpty(error))
                GUI.Label(new Rect(30, 140, 900, 40), error, NativeFonts.ForText(label, error));
            if (stationUI != null && stationUI.Open)
            {
                settings.ClosePanel();
                return;
            }
            if (game.Fatal)
                settings.ClosePanel();
            if (SettingsOpen)
            {
                settings.Draw();
                return;
            }
            if (menu || game.Fatal || hostFailed)
            {
                var bounds = NativePanelLayout.Menu(Screen.width, Screen.height);
                Panel(new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height));
                var content = bounds.Inset(20, 20, 20, 10);
                GUILayout.BeginArea(new Rect(content.X, content.Y, content.Width, content.Height));
                GUILayout.Label(game.Fatal ? "CONNECTION CLOSED" : "FLIGHT MENU", title);
                string menuMessage = game.Fatal ? game.Note
                    : sourceNotices?.MenuNotice != null
                        ? sourceNotices.MenuNotice
                        : "Online simulation continues while this menu is open.";
                menuScroll = GUILayout.BeginScrollView(menuScroll);
                // Keep unbounded server text scrollable, rather than letting it consume
                // the viewport before the Resume/Recovery/Sign-out controls.
                GUILayoutUtility.GetRect(0, 0, GUILayout.Height(0));
                if (Event.current.type == EventType.Repaint)
                {
                    menuContentOrigin = GUILayoutUtility.GetLastRect();
                    menuSelectionMeasured = false;
                }
                GUILayout.Label(menuMessage, NativeFonts.ForText(small, menuMessage));
                if (!hostFailed && !game.Fatal)
                    firstOuting?.DrawMenu(game, session != null && session.Connected);
                var rimReceipt = !hostFailed && !game.Fatal
                    ? NativeRimLossMenu.For(game, StationUI.Catalog) : null;
                if (rimReceipt != null)
                {
                    GUILayout.Label(NativeRimLossMenu.Heading, title);
                    GUILayout.Label(NativeRimLossMenu.DroppedLabel, small);
                    GUILayout.Label(rimReceipt.Dropped, NativeFonts.ForText(small, rimReceipt.Dropped));
                    GUILayout.Label(NativeRimLossMenu.KeptLabel, small);
                    GUILayout.Label(rimReceipt.Kept, NativeFonts.ForText(small, rimReceipt.Kept));
                }
                if (game.Matches.Finished != null)
                    GUILayout.Label("Server result accepted. Reconnect to return to Hub.", small);
                if (
                    !game.Fatal
                    && !hostFailed
                    && game.Matches.Finished == null
                    && GUILayout.Button((selected == 0 ? "> " : "") + "RESUME", button)
                )
                {
                    accounts.Switch(NativeAccountUI.Form.SignIn);
                    menu = game.Matches.Finished != null;
                    ResetInput();
                }
                matchPanel.Draw(game);
                if (!game.Fatal && !hostFailed)
                    MeasureMenuSelection(0);
                if (hostFailed || game.Fatal)
                    GUILayout.Label("Session closed. Sign out, then sign in to recover.", small);
                else
                {
                    if (GUILayout.Button((selected == 1 ? "> " : "") + "RECONNECT TO SAME PILOT", button))
                        Reconnect();
                    MeasureMenuSelection(1);
                }
                if (!game.Fatal)
                {
                    if (GUILayout.Button((selected == 2 ? "> " : "") + "SETTINGS", button))
                    {
                        settings.OpenPanel();
                        ResetInput();
                    }
                    MeasureMenuSelection(2);
                }
                if (!game.Fatal && !hostFailed && firstOuting != null
                    && firstOuting.DrawWorkshopButton(game, selected == 3, OpenJourneyWorkshop))
                    MeasureMenuSelection(3);
                if (GUILayout.Button(view.Cockpit ? "CHASE CAMERA" : "COCKPIT CAMERA", button))
                {
                    settings.SetCockpit(!view.Cockpit);
                    menu = false;
                    ResetInput();
                }
                if (!game.Fatal && accounts.Current == NativeAccountUI.Form.Password)
                    accounts.Draw(
                        busy,
                        form =>
                        {
                            if (form == NativeAccountUI.Form.Password)
                                ChangePassword();
                        }
                    );
                else if (!game.Fatal && GUILayout.Button("CHANGE PASSWORD", button))
                    accounts.Switch(NativeAccountUI.Form.Password);
                GUI.enabled = !busy;
                if (GUILayout.Button("SIGN OUT", button))
                    SignOut();
                GUI.enabled = true;
                if (GUILayout.Button("QUIT", button))
                    Application.Quit();
                GUILayout.EndScrollView();
                if (Event.current.type == EventType.Repaint && menuSelectionMeasured)
                {
                    var viewport = GUILayoutUtility.GetLastRect();
                    menuScroll.y = NativePanelLayout.MenuScroll(menuScroll.y,
                        menuSelectionRect.yMin - menuContentOrigin.yMin,
                        menuSelectionRect.yMax - menuContentOrigin.yMin, viewport.height, menuFocusRequested);
                    menuFocusRequested = false;
                }
                GUILayout.EndArea();
            }
        }

        async void ChangePassword()
        {
            if (busy || session == null || game == null || game.Fatal)
                return;
            busy = true;
            string oldPassword = accounts.OldPassword,
                next = accounts.Password;
            accounts.ClearSecrets();
            try
            {
                await session.Accounts.ChangePassword(oldPassword, next);
                accounts.Message =
                    "Password updated. Other sessions have been signed out by the server.";
                accounts.Field = "";
            }
            catch (Exception e)
            {
                accounts.Message = e.Message;
                accounts.Field = (e as AccountException)?.Field ?? "";
            }
            finally
            {
                oldPassword = next = null;
                busy = false;
            }
        }

        static string SectorTitle(string sector)
        {
            switch (sector)
            {
                case "hub":
                    return "THE HUB";
                case "haven":
                    return "HAVEN";
                case "drift":
                    return "THE DRIFT";
                case "rim":
                    return "BLACK RIM";
                default:
                    return "SECTOR UNAVAILABLE";
            }
        }

        async void SignOut()
        {
            if (busy)
                return;
            busy = true;
            accounts.ClearSecrets();
            bool canLogout = session != null && game != null;
            bool logoutFailed = false;
            // Hide the game before awaiting HTTP: no flight controls during sign-out.
            if (game != null) game.CombatSoundAccepted -= OnCombatSound;
            if (game != null && sourceNotices != null) game.OwnRegistrationAccepted -= sourceNotices.OwnRegistration;
            if (game != null) { game.NoticeAccepted -= OnNoticeAccepted; game.RaceMessageAccepted -= OnRaceMessageAccepted; game.LeftAccepted -= OnLeftAccepted; }
            sourceNotices?.Retire();
            sourceNotices = null;
            if (game != null) game.CombatImpactAccepted -= OnCombatImpact;
            socialPanel?.Retire();
            game = null;
            combatSfx?.ResetVoices();
            view.Clear();
            sound.SetFlight(0, false);
            ResetInput();
            riskPanel?.Reset();
            stationUI?.Close();
            try
            {
                if (canLogout)
                    await session.SignOut();
                else
                    session?.Dispose();
            }
            catch (Exception)
            {
                logoutFailed = true;
                session?.Dispose();
            }
            if (network != null)
            {
                try
                {
                    await network;
                }
                catch (Exception)
                { /* Transport is already stopped; never strand the form. */
                }
            }
            network = null;
            session = null;
            targetAdapter?.Dispose();
            targetAdapter = null;
            game = null;
            view.Clear();
            Loading.Clear();
            loadingGeneration = -1;
            loadingMid = null;
            presentationReadyMarked = false;
            builtWorld = null;
            worldBuilt = hostFailed = false;
            sound.SetFlight(0, false);
            password = "";
            accounts.ClearSecrets();
            accounts.Switch(NativeAccountUI.Form.SignIn);
            if (logoutFailed)
                accounts.Message =
                    "Server sign-out could not be confirmed. Local session closed; another session may remain active.";
            ResetInput();
            engineOff = gearDown = false;
            busy = false;
        }

        void OnDestroy()
        {
            freecam.Stop();
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            noticeDiagnostics?.Finish();
#endif
            flightInput.Detach();
            if (game != null && sourceNotices != null) game.OwnRegistrationAccepted -= sourceNotices.OwnRegistration;
            if (game != null) { game.CombatSoundAccepted -= OnCombatSound; game.NoticeAccepted -= OnNoticeAccepted; game.RaceMessageAccepted -= OnRaceMessageAccepted; game.LeftAccepted -= OnLeftAccepted; }
            sourceNotices?.Retire();
            targetAdapter?.Dispose();
            if (game != null) game.CombatImpactAccepted -= OnCombatImpact;
            combatSfx?.ResetVoices();
            session?.Dispose();
        }
    }
}
