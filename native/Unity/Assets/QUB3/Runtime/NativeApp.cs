using System;
using System.Globalization;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.FishingPolicy;
using Qub3.Native.ProposedTargetAdapter;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // Pump and risk ownership must be resolved before StationUI reads this frame's buttons.
    [DefaultExecutionOrder(-100)]
    public sealed partial class NativeApp : MonoBehaviour
    {
        public Game CurrentGame => game;
        int shownGardenMid = -1;
        public bool MenuOpenForSocial => menu;
        readonly NativeMatchPanel matchPanel = new NativeMatchPanel();
        readonly NativeFlightManifest flightManifest = new NativeFlightManifest();
        readonly NativeMatchScoreboard matchScoreboard = new NativeMatchScoreboard();
        readonly NativeMatchLoadout matchLoadout = new NativeMatchLoadout(); // pre-match loadout/countdown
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
            || StudioOwnsInput
            || freecam.Active // original #hud.freecam hides flight HUD/cockpit/UI overlays
            || (socialPanel?.OwnsInput ?? false)
            || (salvageView?.Open ?? false)
            || SettingsOpen
            || hostFailed
            || (riskPanel?.OwnsInput ?? false)
            || !game.LocalAlive
            || !FlightControlsReady
            || (stationUI != null && stationUI.Open)
            || (mmoPanel != null && mmoPanel.Open)
            || (starMap != null && starMap.Open)
            || (pilotGuide != null && pilotGuide.Open);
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
            return SourceControlLabels.Hud(settings.Input, action, padWasUsed);
        }

        // Integration of the separate reviewed ContextControlLegend leaf only.
        // Observe existing local input; do not capture or dispatch new commands.
        public ContextControlLegend.Row[] ControlLegendRows()
        {
            if (settings == null || game == null || view == null) return Array.Empty<ContextControlLegend.Row>();
            var options = settings.Input;
            var k = Keyboard.current;
            var m = Mouse.current;
            var pad = Gamepad.current;
            bool padWitnessed = pad != null && pad.added && flightInput.PadActive;
            double moveX = 0, moveY = 0, aimX = 0, aimY = 0;
            if (padWitnessed && flightInput.PadInputReady)
            {
                flightInput.FreecamSticks(pad, out var left, out var right);
                var axes = FlightInputMap.Gamepad(new GamepadFlightInput {
                    LeftX = left.x, LeftY = -left.y, RightX = right.x, RightY = -right.y
                }, options.Controller);
                moveX = axes.Strafe; moveY = axes.PadThrottleY;
                aimX = -axes.Yaw; aimY = -axes.Pitch;
            }
            var state = new ContextControlLegend.State {
                Alive = game.LocalAlive, Released = !FlightControlsReady || !focused || appPaused,
                Overlay = IsOverlayOpen || TutorialCompletionOwnsInput, Cockpit = view.Cockpit,
                TutorialActive = game.Sector == "tut" && game.Tutorial.Active,
                TutorialStep = game.Tutorial.Step,
                Sector = !string.IsNullOrEmpty(game.Sector) && game.Sector != "tut"
                    && !CompetitiveMatchState.Arena(game.Sector),
                PadActive = padWitnessed,
                KeyDown = code => NativeFlightInput.ReadKey(code, k, m),
                PadDown = action => flightInput.PadHeld(action, pad),
                MoveX = moveX, MoveY = moveY, AimX = aimX, AimY = aimY
            };
            return ContextControlLegend.Build(options, state);
        }

        public Command LastCommand { get; private set; }
        public AdvisoryResult TargetFrame => nativeTargetingRequested && !IsOverlayOpen ? targetAdapter?.ReadFrameResult() : null;
        public double FlightCursorX => flightInput.CursorX;
        public double FlightCursorY => flightInput.CursorY;
        public bool SmokeMode;
        bool settingsSmokeMode;
        bool pointerCaptureAllowed;
        Rect tutorialCardRect;
        GUIStyle deathCauseMeasureStyle;
        string deathCauseMeasuredText;
        float deathCauseMeasuredWidth, deathCauseMeasuredHeight;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        bool noticeDiagnosticsRequested;
#endif
        readonly NativeAccountUI accounts = new NativeAccountUI();
        readonly NativeHumanLeaderboards humanBoards = new NativeHumanLeaderboards();
        readonly NativeFeedbackUI feedback = new NativeFeedbackUI();
        public SectorLoadingOverlay Loading { get; } = new SectorLoadingOverlay();
        bool SectorArtPreloadReady => zoneLandmarks != null && zoneLandmarks.PreloadReady
            && view != null && view.StaticArtPreloadReady;
        string SectorArtPreloadError => zoneLandmarks?.PreloadError ?? view?.StaticArtPreloadError;
        int SectorArtPreloadCompleted => (zoneLandmarks?.PreloadCompleted ?? 0)
            + (view?.StaticArtPreloadCompleted ?? 0);
        int SectorArtPreloadTotal => (zoneLandmarks?.PreloadTotal ?? 0)
            + WorldView.StaticArtPreloadTotal;
        // Browser nextTut releases held keys and pointer lock when the final
        // lesson panel owns input. This is UI ownership, never server progress.
        bool TutorialCompletionOwnsInput =>
            game != null && game.TutorialSupported && game.Sector == "tut"
            && game.Tutorial.Active && game.Tutorial.Complete && game.Playing
            && game.World.Ready && game.World.StrictSector && game.World.AllowTutorial
            && game.World.Mid == game.MatchMid && game.LocalAlive && !game.Fatal && session != null
            && session.Connected && game.Generation == session.Generation;
        bool tutorialCompletionOwned, tutorialFocusRequested;
        int tutorialSelection;

        public bool FlightControlsReady =>
            game != null
            && game.Playing
            && !accountNeedsNaming
            && !game.Fatal
            && session != null
            && session.Connected
            && !hostFailed
            && worldBuilt
            && ReferenceEquals(builtWorld, game.World)
            && builtWorldEpoch == game.WorldEpoch
            && view.VisualReady
            && SectorArtPreloadReady
            && (Loading.Snapshot.Phase == SectorLoadingPhase.Inactive || Loading.Snapshot.IsReady);
        public bool StationInputBlocked =>
            !FlightControlsReady
            || StudioOwnsInput
            || game == null
            || !game.LocalAlive
            || menu
            || freecam.Active
            || (socialPanel?.OwnsInput ?? false)
            || SettingsOpen
            || (riskPanel?.OwnsInput ?? false)
            || (mmoPanel != null && mmoPanel.Open)
            || (starMap != null && starMap.Open)
            || (pilotGuide != null && pilotGuide.Open);
        readonly SectorNavigation sectorNavigation = new SectorNavigation();
        NativeHUD hud;
        NativeWorldEventHUD worldEventHud;
        NativeZoneLandmarks zoneLandmarks;
        NativeZoneAtmosphere zoneAtmosphere;
        NativePartyHud partyHud;
        NativeMmoPanel mmoPanel;
        NativeStarMap starMap;
        NativePilotGuide pilotGuide;
        public bool MmoOpen => mmoPanel != null && mmoPanel.Open;
        public bool StarMapOpen => starMap != null && starMap.Open;
        public bool PilotGuideOpen => pilotGuide != null && pilotGuide.Open;
        public bool DockedQuickBarVisible =>
            game != null
            && game.Welcomed
            && game.Playing
            && !game.Fatal
            && game.Docked
            && !menu
            && !StudioOwnsInput
            && !SettingsOpen
            && !(starMap != null && starMap.Open)
            && !(pilotGuide != null && pilotGuide.Open)
            && !hostFailed
            && !SmokeMode
            && !accountNeedsNaming
            && !(riskPanel?.OwnsInput ?? false)
            && !feedback.Draft.Open
            && !(socialPanel?.OwnsInput ?? false);

        public void OpenPilotGuide()
        {
            if (pilotGuide == null || game == null || !game.Welcomed || !game.Playing || game.Fatal) return;
            if (dockedFreecam)
            {
                freecam.Stop();
                dockedFreecam = false;
            }
            if (menu) CloseMenu();
            stationUI?.Close();
            mmoPanel?.Close();
            starMap?.Close();
            pilotGuide.OpenBriefing(0);
            ResetOverlayInput();
        }

        public void OpenDockGuide()
        {
            if (pilotGuide == null || game == null || !game.Welcomed || !game.Playing || game.Fatal) return;
            if (dockedFreecam)
            {
                freecam.Stop();
                dockedFreecam = false;
            }
            if (menu) CloseMenu();
            stationUI?.Close();
            mmoPanel?.Close();
            starMap?.Close();
            pilotGuide.OpenDockDirectory();
            ResetOverlayInput();
        }

        public void OpenMmoFromGuide()
        {
            if (mmoPanel == null || game == null || !game.Welcomed || !game.Playing || game.Fatal) return;
            if (dockedFreecam)
            {
                freecam.Stop();
                dockedFreecam = false;
            }
            pilotGuide?.CloseAll();
            stationUI?.Close();
            starMap?.Close();
            mmoPanel.SetOpen(true, game);
            ResetOverlayInput();
        }

        public void OpenStarMapFromGuide()
        {
            if (starMap == null || game == null || !game.Welcomed || !game.Playing || game.Fatal) return;
            if (dockedFreecam)
            {
                freecam.Stop();
                dockedFreecam = false;
            }
            pilotGuide?.CloseAll();
            stationUI?.Close();
            mmoPanel?.Close();
            starMap.SetOpen(true, game);
            ResetOverlayInput();
        }

        public void ResetOverlayInputFromGuide() => ResetOverlayInput();

        public bool StartFlightTutorialFromGuide()
        {
            if (game == null || !game.Welcomed || !game.Playing || game.Fatal || !game.TutorialSupported)
                return false;
            if (dockedFreecam)
            {
                freecam.Stop();
                dockedFreecam = false;
            }
            pilotGuide?.CloseAll();
            stationUI?.Close();
            mmoPanel?.Close();
            starMap?.Close();
            if (menu) CloseMenu();
            bool started = game.StartTutorial();
            ResetOverlayInput();
            return started;
        }

        public bool IsMmoPanelOpen => mmoPanel != null && mmoPanel.Open;
        public bool IsStarMapOpen => starMap != null && starMap.Open;
        public bool IsCockpitView => view != null && view.Cockpit;

        public void OpenDockedStationPage(int page)
        {
            if (game == null || !game.Docked || !game.Station.Supported || stationUI == null) return;
            if (dockedFreecam)
            {
                freecam.Stop();
                dockedFreecam = false;
            }
            pilotGuide?.CloseAll();
            mmoPanel?.Close();
            starMap?.Close();
            stationUI.ShowPage(page);
            ResetOverlayInput();
        }

        public bool RankedPvpOpen => mmoPanel != null && mmoPanel.IsRankedPvpOpen;
        public bool BioLabOpen => mmoPanel != null && mmoPanel.IsBioLabOpen;
        public bool PilotCommandOpen => mmoPanel != null && mmoPanel.Open && !mmoPanel.IsRankedPvpOpen && !mmoPanel.IsBioLabOpen;
        double nextSkimSendAt;

        public void ToggleRankedPvpFromDock()
        {
            if (mmoPanel == null || game == null || !game.Welcomed || !game.Playing || game.Fatal) return;
            if (mmoPanel.IsRankedPvpOpen)
            {
                mmoPanel.Close();
                ResetOverlayInput();
                return;
            }
            if (dockedFreecam)
            {
                freecam.Stop();
                dockedFreecam = false;
            }
            if (menu) CloseMenu();
            pilotGuide?.CloseAll();
            stationUI?.Close();
            starMap?.Close();
            mmoPanel.OpenRankedPvp(game);
            ResetOverlayInput();
        }

        public void ToggleBioLabFromDock()
        {
            if (mmoPanel == null || game == null || !game.Welcomed || !game.Playing || game.Fatal) return;
            if (mmoPanel.IsBioLabOpen)
            {
                mmoPanel.Close();
                ResetOverlayInput();
                return;
            }
            if (dockedFreecam)
            {
                freecam.Stop();
                dockedFreecam = false;
            }
            if (menu) CloseMenu();
            pilotGuide?.CloseAll();
            stationUI?.Close();
            starMap?.Close();
            mmoPanel.OpenBioLab(game);
            ResetOverlayInput();
        }

        public void TogglePilotFromDock()
        {
            if (mmoPanel == null || game == null || !game.Welcomed || !game.Playing || game.Fatal) return;
            if (PilotCommandOpen)
            {
                mmoPanel.Close();
                ResetOverlayInput();
                return;
            }
            if (dockedFreecam)
            {
                freecam.Stop();
                dockedFreecam = false;
            }
            if (menu) CloseMenu();
            pilotGuide?.CloseAll();
            stationUI?.Close();
            starMap?.Close();
            mmoPanel.OpenPilotGear(game);
            ResetOverlayInput();
        }

        public void OpenBioLabFromMenu()
        {
            if (mmoPanel == null || game == null || !game.Welcomed || !game.Playing || game.Fatal) return;
            CloseMenu();
            pilotGuide?.CloseAll();
            stationUI?.Close();
            starMap?.Close();
            mmoPanel.OpenBioLab(game);
            ResetOverlayInput();
        }

        public void OpenPvpHubFromMenu()
        {
            if (mmoPanel == null || game == null || !game.Welcomed || !game.Playing || game.Fatal) return;
            CloseMenu();
            pilotGuide?.CloseAll();
            stationUI?.Close();
            starMap?.Close();
            mmoPanel.OpenRankedPvp(game);
            ResetOverlayInput();
        }

        public void OpenPilotGearFromMenu()
        {
            if (mmoPanel == null || game == null || !game.Welcomed || !game.Playing || game.Fatal) return;
            CloseMenu();
            pilotGuide?.CloseAll();
            stationUI?.Close();
            starMap?.Close();
            mmoPanel.OpenPilotGear(game);
            ResetOverlayInput();
        }

        public void OpenGuildFromMenu()
        {
            if (mmoPanel == null || game == null || !game.Welcomed || !game.Playing || game.Fatal) return;
            CloseMenu();
            pilotGuide?.CloseAll();
            stationUI?.Close();
            starMap?.Close();
            mmoPanel.OpenGuildTab(game);
            ResetOverlayInput();
        }

        public void ToggleMmoFromDock()
        {
            if (mmoPanel == null || game == null || !game.Welcomed || !game.Playing || game.Fatal) return;
            if (mmoPanel.Open)
            {
                mmoPanel.Close();
                ResetOverlayInput();
                return;
            }
            if (dockedFreecam)
            {
                freecam.Stop();
                dockedFreecam = false;
            }
            pilotGuide?.CloseAll();
            stationUI?.Close();
            starMap?.Close();
            mmoPanel.SetOpen(true, game);
            ResetOverlayInput();
        }

        public void ToggleStarMapFromDock()
        {
            if (starMap == null || game == null || !game.Welcomed || !game.Playing || game.Fatal) return;
            if (starMap.Open)
            {
                starMap.Close();
                ResetOverlayInput();
                return;
            }
            if (dockedFreecam)
            {
                freecam.Stop();
                dockedFreecam = false;
            }
            pilotGuide?.CloseAll();
            stationUI?.Close();
            mmoPanel?.Close();
            starMap.SetOpen(true, game);
            ResetOverlayInput();
        }
        readonly NativeDeathOverlay deathOverlay = new NativeDeathOverlay();
        readonly NativeDeathSpectatorCamera deathSpectator = new NativeDeathSpectatorCamera();
        double spectatorSceneSeconds;
        bool spectatorPhysicalReleased;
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
            nativeTutorialRequested,
            toolMode;
        int requestedFeatureMinor = 2;
        // BEGIN NORMAL_LAUNCH_FEATURES (pure source model compiled by the focused checks)
        internal readonly struct NormalLaunchFeatures
        {
            internal readonly bool Tutorial, Race, Salvage, Matches, Social, Mining,
                Fishing, Skills, Combat, Sectors, Targeting;
            internal readonly int Minor;
            internal NormalLaunchFeatures(bool tutorial, bool race, bool salvage, bool matches,
                bool social, bool mining, bool fishing, bool skills, bool combat, bool sectors,
                bool targeting)
            {
                Tutorial = tutorial; Race = race; Salvage = salvage; Matches = matches;
                Social = social; Mining = mining; Fishing = fishing; Skills = skills;
                Combat = combat; Sectors = sectors; Targeting = targeting;
                // Use the exact already-reviewed ascending protocol capability chain.
                Minor = tutorial ? 12 : race ? 11 : salvage ? 10 : matches ? 9
                    : social ? 8 : mining ? 7 : fishing ? 6 : skills ? 5
                    : combat ? 4 : sectors ? 3 : 2;
            }
        }
        internal static NormalLaunchFeatures ResolveLaunchFeatures(string[] args)
        {
            // Only an ordinary launch (plus an optional server address) earns the
            // whole reviewed feature set by default. Every explicit --native-* trial,
            // passive check, and smoke keeps its historical lower-minor selection;
            // a typo must not silently enable full 1.12 capabilities.
            bool ordinary = args != null;
            if (args != null)
                foreach (var arg in args)
                    if (arg == null || arg.StartsWith("--native-", StringComparison.Ordinal)
                        && arg != "--native-server") { ordinary = false; break; }
            bool Flag(string flag) => args != null && Array.IndexOf(args, flag) >= 0;
            bool tutorial = ordinary || Flag("--native-tutorial");
            bool race = tutorial || Flag("--native-races");
            bool salvage = race || Flag("--native-salvage");
            bool matches = salvage || Flag("--native-matches");
            bool social = matches || Flag("--native-social");
            bool mining = social || Flag("--native-mining");
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            mining |= Flag("--native-mining-smoke");
#endif
            bool fishing = mining || Flag("--native-fishing");
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            fishing |= Flag("--native-fishing-smoke");
#endif
            bool skills = fishing || mining || Flag("--native-skills") || Flag("--native-skills-smoke");
            bool targeting = ordinary || Flag("--native-targeting");
            bool combat = targeting || skills || Flag("--native-combat") || Flag("--native-combat-smoke");
            bool sectors = social || combat || Flag("--native-sectors")
                || Flag("--native-sector-smoke") || Flag("--native-death-smoke");
            return new NormalLaunchFeatures(tutorial, race, salvage, matches, social, mining,
                fishing, skills, combat, sectors, targeting);
        }
        // END NORMAL_LAUNCH_FEATURES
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
        NativeMiningHarvestFeedback harvestFeedback;
        readonly WeaponContactPresentation contacts = new WeaponContactPresentation();
        NativeWeaponContacts contactView;
        NativeSalvageView salvageView;
        NativeFishingView fishingView;
        NativePeachskipView peachskipView; // fishing2: Peachskip trail/pocket visuals
        internal NativePeachskipView PeachskipField => peachskipView; // HUD hook: peach label positions
        NativeFishingAudio fishingAudio;
        NativeNoticeAudio uiNoticeAudio;
        NativeNoticeAudio fishingNoticeAudio;
        NativeFishingEventParticles fishingParticles;
        NativeFishingState fishingPresentationOwner;
        Game fishingPresentationGame;
        long fishingEventOrdinal;
        double fishingReceiveSeconds;

        // Private menu projections. An in-match widget is NEVER a listener owner;
        // only an eligible outside-match successful screen Repaint may publish.
        // Never a transport, account identity source, or world actor.
        NativeLobbyFleetPreview menuFleet;
        Game menuFleetGame;
        int menuFleetGeneration = -1, menuFleetProfileRevision = -1;
        long menuFleetPartyRevision = -1, menuFleetWorldEpoch = -1;
        string menuFleetPid;
        bool menuFleetAttempted;
        bool outsideMatchMenu; // accepted welcome/left, never an in-match Esc/pause menu

        bool MainMenuCameraOwner => outsideMatchMenu && MenuPresentationCurrent
            && !game.Playing && game.Matches.Finished == null && !freecam.Active
            && ReferenceEquals(game.Session, session) && game.Station.GuideProfile != null
            && focused && !appPaused && !Loading.Snapshot.IsVisible;

        // Dedicated on-screen, OUTSIDE-scroll surface: bounds never intersect the
        // central menu panel. Without safe visible space the listener is UNKNOWN.
        static bool TryMainMenuCameraBounds(NativePanelLayout.Bounds panel,
            int screenWidth, int screenHeight, out Rect rect)
        {
            rect=default;
            float right=screenWidth-panel.X-panel.Width-12, left=panel.X-12;
            float width=Mathf.Min(320, Mathf.Max(right,left)-12);
            float height=Mathf.Min(200,screenHeight-24);
            if (screenWidth<=0 || screenHeight<=0 || width<140 || height<140) return false;
            float x=right>=left ? panel.X+panel.Width+12 : panel.X-12-width;
            float y=Mathf.Clamp(panel.Y+22,12,screenHeight-height-12);
            if (x<0 || x+width>screenWidth || y<0 || y+height>screenHeight) return false;
            rect=new Rect(x,y,width,height);
            return true;
        }

        void DrawMainMenuCamera(NativePanelLayout.Bounds panel)
        {
            if (!MainMenuCameraOwner || menuFleet==null || !menuFleet.Ready
                || !ReferenceEquals(menuFleetGame,game) || menuFleetGeneration!=game.Generation
                || menuFleetProfileRevision!=game.Station.Revision
                || menuFleetPartyRevision!=game.Social.PartyVisualRevision
                || menuFleetWorldEpoch!=game.WorldEpoch || menuFleetPid!=game.PilotId
                || Event.current==null || Event.current.type!=EventType.Repaint
                || !TryMainMenuCameraBounds(panel,Screen.width,Screen.height,out var rect))
            return;
            // Multiple OnGUI Repaints in the same Unity frame cannot mint another
            // render revision or discard the already completed visible frame.
            if (menuFleet.CompletedThisFrame(Time.frameCount)) return;
            try
            {
                if (!menuFleet.RenderMainMenu(Mathf.RoundToInt(rect.width),Mathf.RoundToInt(rect.height),
                    Screen.width,Screen.height,Time.unscaledDeltaTime)
                    || !menuFleet.DrawMainMenu(rect,Screen.width,Screen.height,Time.frameCount,out var display))
                return;
                // GUI Repaint displayed this actual camera/RT after synchronous Render.
                // Stage is source-preview-space (+Z), NOT WorldView.Relative's flipped Z.
            }
            catch (Exception) { menuFleet?.Clear(); }
        }

        bool MenuPresentationCurrent => menu && game != null && session != null
            && session.Connected && game.Generation == session.Generation && game.Welcomed
            && game.NameConfirmed && !accountNeedsNaming && game.PilotId != null
            && game.Station.Supported && !game.Fatal && !hostFailed && !busy
            && !SettingsOpen && !(stationUI?.Open ?? false) && !(riskPanel?.OwnsInput ?? false)
            && !(socialPanel?.OwnsInput ?? false) && !humanBoards.Opened && !feedback.Draft.Open;

        void RetireMenuFleet()
        {
            menuFleet?.Clear();
            menuFleetGame = null; menuFleetPid = null;
            menuFleetGeneration = menuFleetProfileRevision = -1;
            menuFleetWorldEpoch = menuFleetPartyRevision = -1;
            menuFleetAttempted = false;
        }

        void DrawMenuPresentation(GUIStyle text, GUIStyle heading)
        {
            if (!MenuPresentationCurrent) { RetireMenuFleet(); return; }
            // GuideProfile starts ONLY at a full accepted welcome/prof, then accepts the
            // current Station's cg deltas; Profile alone can merge old partial fields.
            var profile = game.Station.GuideProfile;
            if (profile == null) { RetireMenuFleet(); return; }
            if (PilotCareerPresentation.TryBuild(profile, StationUI.Catalog,
                game.Station.Revision, out var card))
            {
                GUILayout.Label("PILOT CAREER", heading);
                NativePilotCareer.Draw(card, (value, strong) =>
                    GUILayout.Label(value, NativeFonts.ForText(strong ? heading : text, value)));
            }
            else GUILayout.Label("Loading…", text);

            var social = game.Social;
            int revision = game.Station.Revision;
            long partyRevision = social.PartyVisualRevision;
            if (!ReferenceEquals(menuFleetGame, game) || menuFleetGeneration != game.Generation
                || menuFleetWorldEpoch != game.WorldEpoch || menuFleetPid != game.PilotId
                || menuFleetProfileRevision != revision || menuFleetPartyRevision != partyRevision)
            {
                RetireMenuFleet();
                menuFleetGame = game; menuFleetGeneration = game.Generation;
                menuFleetWorldEpoch = game.WorldEpoch; menuFleetPid = game.PilotId;
                menuFleetProfileRevision = revision; menuFleetPartyRevision = partyRevision;
            }
            if (!menuFleetAttempted)
            {
                menuFleetAttempted = true; // no per-OnGUI retry on invalid optional art
                string ownLivery = profile["equippedLivery"]?.Type == JTokenType.String
                    ? (string)profile["equippedLivery"] : game.AcceptedAccountEquippedLivery;
                var admittedFrame = social.Code == null ? null : social.AcceptedPartyVisualFrame;
                bool partyVisualCurrent = social.Code != null && admittedFrame != null;
                // Keep the accepted own hull visible while a cross-sector party frame
                // is pending, but never reuse or manufacture an old peer loadout.
                try
                {
                    if (LobbyFleetPresentation.TryCreate(profile, game.PilotId, ownLivery,
                        partyVisualCurrent ? social.Code : null,
                        partyVisualCurrent ? social.Members : null,
                        partyVisualCurrent ? admittedFrame : null, partyVisualCurrent,
                        StationUI.Catalog, out var plan))
                        (menuFleet ??= new NativeLobbyFleetPreview()).Present(plan);
                }
                catch (Exception) { menuFleet?.Clear(); } // optional malformed visuals cannot fail the menu
            }
            // The wide panel often leaves no side space: then the preview stays inside the scroll.
            if (menuFleet != null && menuFleet.Ready && MainMenuCameraOwner
                && TryMainMenuCameraBounds(menuPanelBounds, Screen.width, Screen.height, out _))
            {
                // Shown beside the menu: no caption, so the layout does not shift.
            }
            else if (menuFleet != null && menuFleet.Ready)
            {
                GUILayout.Label(social.Code == null ? "YOUR SHIP" : "PARTY " + social.Code, heading);
                // Visible in the existing scroll, before action rows; no new focus/input target.
                var rect = GUILayoutUtility.GetRect(140, 200, GUILayout.ExpandWidth(true));
                if (Event.current.type == EventType.Repaint)
                {
                    try
                    {
                        menuFleet.Render(Mathf.Max(1, Mathf.RoundToInt(rect.width)), 200, 60,
                            Time.unscaledDeltaTime);
                        menuFleet.Draw(rect);
                    }
                    catch (Exception) { menuFleet.Clear(); } // optional GPU art cannot fail menu input
                }
            }
            else GUILayout.Label("Loading…", text);
        }

        NativeSocialPanel socialPanel;
        EngineAudio sound;
        NativeNearbyEngines nearbyEngines;
        CombatSfxVoice combatSfx;
        Game combatAudioGame;
        public CombatSfxVoice CombatAudio => combatSfx;
        StationUI stationUI;
        NativeFirstOuting firstOuting;
        SectorRiskPanel riskPanel;
        NativeSectorNotices sectorNotices; // RIM-PARITY hook 2/3
        public SectorRiskPanel Risks => riskPanel;
        public StationUI Services => stationUI;
        NativeMetrics metrics;
        NativeSettingsPanel settings;
        NativeHapticOutput hapticOutput;
        CockpitInstruments cockpitInstruments;
        NativeSkillRemoteEffects skillRemoteEffects;
        bool stayInMenuOnNextHubMatch;
        const string ServerSetting = "qub3.native.serverRoot.v1";
        const string UnsupportedClientMessage =
            "This server needs a different version of QUB3. Update the game or try another server.";
        string endpoint = "",
            serverDraft = "",
            user = "",
            password = "",
            error = "";
        bool busy,
            serverChosen,
            allowServerSwitch,
            accountNeedsNaming,
            namingBusy,
            menu,
            engineOff,
            gearDown,
            focused = true;
        double accumulator, sourceNoticeFrameSeconds;
        readonly ThrottleInput throttleInput = new ThrottleInput();
        readonly NativeFlightInput flightInput = new NativeFlightInput();
        readonly SourceFreecam freecam = new SourceFreecam();
        bool dockedFreecam,
            dockedFreecamDismissed;
        float throttle;
        int selected;
        int controlGeneration = -1,
            controlSpawn = -1;
        Gamepad previousPad;
        V3 visual;
        bool visualReady;
        bool appPaused;
        long lastInput;
        long controlWorldEpoch = -1;

        public bool EngineBusMuted =>
            PlayerPrefs.GetInt("qub3.native.soundtrack.bgMute", 1) != 0 && (!focused || appPaused);

        public bool SkillsInputBlocked =>
            game == null
            || StudioOwnsInput
            || !game.Welcomed
            || !game.Station.Supported
            || game.Fatal
            || hostFailed
            || session == null
            || !session.Connected
            || accountNeedsNaming
            || menu
            || freecam.Active
            || (socialPanel?.OwnsInput ?? false)
            || SettingsOpen
            || (riskPanel?.OwnsInput ?? false)
            || (salvageView?.Open ?? false)
            || (humanBoards?.Opened ?? false)
            || feedback.Draft.Open
            || (mmoPanel != null && mmoPanel.Open)
            || (starMap != null && starMap.Open)
            || (pilotGuide != null && pilotGuide.Open)
            || CompetitiveMatchState.Arena(game.Sector)
            || game.Sector == "tut";

        public bool IsFireHeld(bool secondary)
        {
            if (IsOverlayOpen || (!focused && !SmokeMode) || appPaused) return false;
            string action = secondary ? "fire2" : "fire1";
            return flightInput.Held(action, Keyboard.current, Mouse.current)
                || flightInput.PadHeld(action, Gamepad.current);
        }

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
            QualitySettings.vSyncCount = 1;
            pointerCaptureAllowed = ComputePointerCaptureAllowed(SmokeMode, Environment.GetCommandLineArgs());
            flightInput.Attach(); // native wheel event signs; detach on teardown
            hapticOutput = new NativeHapticOutput();
            view = gameObject.AddComponent<WorldView>();
            view.Freecam = freecam;
            view.DeathSpectator = deathSpectator;
            { skillRemoteEffects = gameObject.AddComponent<NativeSkillRemoteEffects>(); skillRemoteEffects.App = this; skillRemoteEffects.View = view; } // CLAUDE-HOOK mining-skills: remote skill FX
            sound = gameObject.AddComponent<EngineAudio>();
            nearbyEngines = gameObject.AddComponent<NativeNearbyEngines>();
            try { uiNoticeAudio = gameObject.AddComponent<NativeNoticeAudio>(); }
            catch (Exception) { uiNoticeAudio = null; }
            metrics = gameObject.AddComponent<NativeMetrics>();
            stationUI = gameObject.AddComponent<StationUI>();
            firstOuting = gameObject.AddComponent<NativeFirstOuting>();
            settings = new NativeSettingsPanel(view, GetComponent<NativeSoundtrack>());
            flightInput.Options = settings.Input;
            settings.OnInputChanged = ResetOverlayInput;
            hud = gameObject.AddComponent<NativeHUD>();
            worldEventHud = gameObject.AddComponent<NativeWorldEventHUD>();
            worldEventHud.App = this;
            zoneLandmarks = gameObject.AddComponent<NativeZoneLandmarks>();
            zoneLandmarks.View = view;
            zoneLandmarks.BeginPreload();
            zoneAtmosphere = gameObject.AddComponent<NativeZoneAtmosphere>();
            partyHud = gameObject.AddComponent<NativePartyHud>();
            partyHud.App = this;
            mmoPanel = gameObject.AddComponent<NativeMmoPanel>();
            mmoPanel.App = this;
            starMap = gameObject.AddComponent<NativeStarMap>();
            starMap.App = this;
            pilotGuide = gameObject.AddComponent<NativePilotGuide>();
            pilotGuide.App = this;
            accounts.User = user;
            riskPanel = gameObject.AddComponent<SectorRiskPanel>();
            sectorNotices = gameObject.AddComponent<NativeSectorNotices>(); // RIM-PARITY hook 1/3
            gameObject.AddComponent<NativeDiscordPresence>().PresenceSource = () =>
                PlayerPrefs.GetInt("QUB3.DiscordActivity", 0) == 1 && game?.Welcomed == true && game.Session.Connected
                    ? (SectorNotices.Presence(game.Sector) ?? (game.Sector == "crucible" ? "In the Crucible"
                        : game.Sector == "strike" ? "Running a strike" : "Flying in QUB3"))
                    : null;
            gameObject.AddComponent<NativeSteamHost>().PresenceSource = () => SteamHello.Presence(game?.Welcomed == true, game?.Sector, game?.Matches.Trial != null ? true : game?.Matches.Practice); // STEAM hook (off without --steam)
        }

        void Start()
        {
            settings.AttachAudio(GetComponent<NativeSoundtrack>());
            settings.AttachEngine(sound);
            NativeUiTheme.Apply(settings.Model);
            var args = Environment.GetCommandLineArgs();
            pointerCaptureAllowed = ComputePointerCaptureAllowed(SmokeMode, args);
            string saved = PlayerPrefs.GetString(ServerSetting, "");
            string envServer = Environment.GetEnvironmentVariable("QUB3_NATIVE_SERVER");
            string proposed = ServerEndpoint.LaunchAddress(args, envServer, saved);
            allowServerSwitch = Array.IndexOf(args, "--native-choose-server") >= 0;
            bool explicitServer = Array.IndexOf(args, "--native-server") >= 0
                || !string.IsNullOrWhiteSpace(envServer)
                || ServerEndpoint.AutomationRequested(args);
            if (!explicitServer && !allowServerSwitch)
                proposed = ServerEndpoint.OfficialServer;
            serverDraft = proposed ?? "";
            if (!ServerEndpoint.AutomationAllowed(args, proposed))
            {
                Debug.LogError("QUB3 automated trials run only against a server on this computer.");
                enabled = false;
                Application.Quit(2);
                return;
            }
            // An explicit launch override is not a settings write. Neither a malformed
            // saved address nor a missing --native-server value permits authentication.
            if (Uri.TryCreate(proposed, UriKind.Absolute, out var root)
                && ServerEndpoint.Allowed(root))
            {
                endpoint = root.AbsoluteUri;
                serverDraft = endpoint;
                serverChosen = true;
            }
            accounts.DiscardDiscord = DiscardDiscord;
            var launch = ResolveLaunchFeatures(args);
            nativeTutorialRequested = launch.Tutorial;
            nativeRaceRequested = launch.Race;
            nativeSalvageRequested = launch.Salvage;
            nativeMatchesRequested = launch.Matches;
            nativeSocialRequested = launch.Social;
            nativeMiningRequested = launch.Mining;
            nativeFishingRequested = launch.Fishing;
            nativeSkillsRequested = launch.Skills;
            nativeCombatRequested = launch.Combat;
            nativeSectorsRequested = launch.Sectors;
            nativeTargetingRequested = launch.Targeting;
            requestedFeatureMinor = launch.Minor;
            if (nativeSocialRequested) { socialPanel = gameObject.AddComponent<NativeSocialPanel>(); socialPanel.Attach(this); }
            if (nativeFishingRequested) fishingView = gameObject.AddComponent<NativeFishingView>();
            if (nativeFishingRequested) peachskipView = gameObject.AddComponent<NativePeachskipView>();
            if (nativeFishingRequested) gameObject.AddComponent<NativeFishingHUD>().Attach(this);
            if (nativeFishingRequested)
            {
                GameObject fishingNoticeObj = null;
                try
                {
                    fishingAudio = gameObject.AddComponent<NativeFishingAudio>();
                    fishingNoticeObj = new GameObject("QUB3 fishing notice audio");
                    fishingNoticeObj.transform.SetParent(transform, false);
                    fishingNoticeAudio = fishingNoticeObj.AddComponent<NativeNoticeAudio>();
                    fishingAudio.SharedSoundRequested += OnFishingSharedSound;
                }
                catch (Exception)
                {
                    fishingAudio = null;
                    fishingNoticeAudio = null;
                    if (fishingNoticeObj != null) Destroy(fishingNoticeObj);
                }
                try { fishingParticles = new NativeFishingEventParticles(); }
                catch (Exception) { fishingParticles = null; } // optional shader failure cannot fail world
            }
            if (nativeMiningRequested)
            {
                miningView = gameObject.AddComponent<MiningView>();
                try { harvestFeedback = gameObject.AddComponent<NativeMiningHarvestFeedback>(); }
                catch (Exception)
                {
                    var partial = gameObject.GetComponent<NativeMiningHarvestFeedback>();
                    if (partial != null) Destroy(partial);
                    harvestFeedback = null; // optional asset/audio failure cannot fail world
                }
            }
            if (nativeSalvageRequested)
            {
                salvageView = gameObject.AddComponent<NativeSalvageView>();
                salvageView.Attach(this);
            }
            if (nativeCombatRequested)
            {
                combatSfx = gameObject.AddComponent<CombatSfxVoice>();
                try { contactView = new NativeWeaponContacts(contacts); }
                catch (Exception) { contactView = null; } // optional shader failure
            }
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
                UseFixtureCredentials();
                gameObject.AddComponent<NativeDeathSmoke>();
                SignIn();
                return;
            }
            if (Array.IndexOf(args, "--native-mining-smoke") >= 0)
            {
                SmokeMode = true;
                UseFixtureCredentials();
                gameObject.AddComponent<NativeMiningSmoke>();
                SignIn();
                return;
            }
            if (Array.IndexOf(args, "--native-fishing-smoke") >= 0)
            {
                SmokeMode = true;
                UseFixtureCredentials();
                gameObject.AddComponent<NativeFishingSmoke>();
                SignIn();
                return;
            }
            if (Array.IndexOf(args, "--native-skills-smoke") >= 0)
            {
                SmokeMode = true;
                UseFixtureCredentials();
                gameObject.AddComponent<NativeSkillsSmoke>();
                SignIn();
                return;
            }
            if (Array.IndexOf(args, "--native-combat-smoke") >= 0)
            {
                SmokeMode = true;
                UseFixtureCredentials();
                gameObject.AddComponent<NativeCombatSmoke>();
                SignIn();
                return;
            }
            if (Array.IndexOf(args, "--native-flight-input-smoke") >= 0)
            {
                SmokeMode = true;
                UseFixtureCredentials();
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
                UseFixtureCredentials();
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
                UseFixtureCredentials();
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
                UseFixtureCredentials();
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
                UseFixtureCredentials();
                if (
                    Array.IndexOf(args, "--native-station-smoke") >= 0
                    || Array.IndexOf(args, "--native-collection-smoke") >= 0
                )
                    gameObject.AddComponent<NativeStationSmoke>();
                gameObject.AddComponent<NativeDockingSmoke>();
                SignIn();
            }
#endif
            string launcherSession = Environment.GetEnvironmentVariable("QUB3_SESSION_COOKIE");
            if (!string.IsNullOrEmpty(launcherSession))
            {
                Environment.SetEnvironmentVariable("QUB3_SESSION_COOKIE", null);
                if (serverChosen)
                {
                    launcherSessionCookie = launcherSession;
                    SignIn();
                }
            }
            else
            {
                string launcherProof = Environment.GetEnvironmentVariable("QUB3_DISCORD_PROOF");
                string launcherHandle = Environment.GetEnvironmentVariable("QUB3_DISCORD_HANDLE") ?? "discord";
                if (!string.IsNullOrEmpty(launcherProof))
                {
                    Environment.SetEnvironmentVariable("QUB3_DISCORD_PROOF", null);
                    Environment.SetEnvironmentVariable("QUB3_DISCORD_HANDLE", null);
                    if (serverChosen && endpoint == ServerEndpoint.OfficialServer)
                    {
                        preauthorizedDiscord = new DiscordAuthorization(launcherHandle, true, launcherProof);
                        accounts.Switch(NativeAccountUI.Form.Discord);
                        SignIn();
                    }
                }
                else if (serverChosen && endpoint == ServerEndpoint.OfficialServer && Array.IndexOf(args, "--discord-login") >= 0)
                {
                    accounts.Switch(NativeAccountUI.Form.Discord);
                    SignIn();
                }
            }
        }

        // Also used by the release player's F11 key (NativeFullscreenKey): not development-only.
        public NativeSettingsPanel SettingsForSmoke => settings;

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // Smoke runs only (loopback enforced above). Players start with an empty username.
        void UseFixtureCredentials()
        {
            accounts.User = "nativefixture";
            password = "fixture-native-password";
        }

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



        void OnAccountRefusalAccepted(AccountServerProblem problem)
        {
            if (game == null || session == null || game.Generation != session.Generation
                || game.RefusalProblem != problem) return;
            // This event is raised only for an accepted, typed server refusal. A
            // network error, anonymous /me:null or generic note never invokes it.
            accounts.PresentServerRefusal(problem);
            ResetInput();
        }

        void OnMatchResultActionAccepted(bool again)
        {
            stayInMenuOnNextHubMatch = !again;
        }

        void OnPilotRenameRefused(string err)
        {
            pilotError = err;
            pilotSent = null;
            if (game != null) pilotEdit = pilotSynced = game.Callsign ?? "";
        }

        void CloseMenu()
        {
            menu = false;
            pilotError = null;
            pilotWasFocused = false;
            ResetLeaveArm();
            if (accounts.Current == NativeAccountUI.Form.Password)
                accounts.Switch(NativeAccountUI.Form.SignIn);
            ResetOverlayInput();
        }

        static bool ComputePointerCaptureAllowed(bool smokeMode, string[] args)
        {
            if (smokeMode || Application.isBatchMode) return false;
            if (args != null)
                foreach (var arg in args)
                {
                    if (string.IsNullOrEmpty(arg)) continue;
                    if (arg == "--native-cockpit-soak" || arg == "--native-smoke"
                        || (arg.StartsWith("--native-", StringComparison.Ordinal)
                            && arg.EndsWith("-smoke", StringComparison.Ordinal)))
                        return false;
                }
            return true;
        }

        void ReleasePointerCapture()
        {
            if (!pointerCaptureAllowed || SmokeMode) return;
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible) Cursor.visible = true;
        }

        static bool IsFreeFlightSector(string sector) =>
            sector == "hub" || sector == "haven" || sector == "abyss"
            || sector == "quarry" || sector == "drift" || sector == "foundry" || sector == "reach" || sector == "rim"
            || sector == "crucible" || sector == "strike" || sector == "gravlab";

        static bool ContainsBox(FishingCatchCardLayout.Box box, double x, double y) =>
            x >= box.X && x <= box.Right && y >= box.Y && y <= box.Bottom;

        bool ClickingOverHudOffer(Mouse mouse)
        {
            if (mouse == null || game == null) return false;
            var pos = mouse.position.ReadValue();
            float guiY = Screen.height - pos.y;
            if ((game.Fishing.OfferedTag.HasValue || game.Fishing.PocketTag.HasValue)
                && game.Sector == "haven"
                && FishingCatchCardLayout.TryFor(Screen.width, Screen.height,
                    out _, out var tagBox, out var keepBox, out var markBox))
            {
                if (game.Fishing.OfferedTag.HasValue
                    && (ContainsBox(tagBox, pos.x, guiY) || ContainsBox(keepBox, pos.x, guiY)))
                    return true;
                if (game.Fishing.PocketTag.HasValue && ContainsBox(markBox, pos.x, guiY))
                    return true;
            }
            if (game.TutorialSupported && game.Sector == "tut" && game.Tutorial.Active
                && tutorialCardRect.width > 0f && tutorialCardRect.Contains(new Vector2(pos.x, guiY)))
                return true;
            if (NativeDuelToast.Visible(game))
            {
                float s = NativeHUD.HudScale;
                if (s > 0f)
                {
                    float cw = Screen.width / s;
                    float w = Mathf.Min(380f, Mathf.Max(220f, cw * .9f));
                    var toast = new Rect((cw - w) * .5f, 104f, w, 130f);
                    if (toast.Contains(new Vector2(pos.x / s, guiY / s)))
                        return true;
                }
            }
            return false;
        }

        void RetireToSignedOutAccountScreen()
        {
            RetirePilotStudio();
            string preservedMessage = !string.IsNullOrEmpty(accounts.Message)
                ? accounts.Message
                : game?.Note;
            view?.RetireOwnSkillFeedback();
            outsideMatchMenu = false;
            stayInMenuOnNextHubMatch = false;
            menu = false;
            pilotError = null;
            pilotWasFocused = false;
            pilotEdit = pilotSynced = pilotSent = null;
            hiddenGoalPilot = null;
            hiddenGoalText = null;
            devNotesOpen = false;
            projectsMenuOpen = false;
            tutorialCardRect = default;
            ResetLeaveArm();
            RetireAcceptedEffects();
            deathSpectator.Clear();
            spectatorPhysicalReleased = false;
            humanBoards.Close();
            nearbyEngines?.RetireAll();
            feedback.Forget();
            flightManifest.Clear();
            RetireMenuFleet();
            if (Uri.TryCreate(endpoint, UriKind.Absolute, out var signedOutRoot))
                secureSignIn.Forget(signedOutRoot);
            accounts.RememberedUser = "";
            accounts.Remember = false;
            accounts.ClearSecrets();
            hapticOutput?.Stop();
            game?.Haptics.DropPending();
            if (game != null)
            {
                game.OwnSkillActivationFeedback -= OnOwnSkillActivation;
                game.PilotNameAccepted -= OnPilotNameAccepted;
                game.PilotRenameRefused -= OnPilotRenameRefused;
                game.MatchResultActionAccepted -= OnMatchResultActionAccepted;
                game.AccountRefusalAccepted -= OnAccountRefusalAccepted;
                if (sourceNotices != null) game.OwnRegistrationAccepted -= sourceNotices.OwnRegistration;
                game.RemoteEventAccepted -= OnRemoteEventForSkills;
                game.CombatSoundAccepted -= OnCombatSound;
                game.NoticeAccepted -= OnNoticeAccepted;
                game.RaceMessageAccepted -= OnRaceMessageAccepted;
                game.LeftAccepted -= OnLeftAccepted;
                game.CombatImpactAccepted -= OnCombatImpact;
                game.OwnDeathSpectatorAccepted -= OnDeathSpectatorAccepted;
                game.MiningHarvestAccepted -= OnMiningHarvestAccepted;
                game.ProjectileBlastAccepted -= OnProjectileBlastAccepted;
            }
            sourceNotices?.Retire();
            sourceNotices = null;
            socialPanel?.Retire();
            mmoPanel?.Close();
            starMap?.Close();
            pilotGuide?.ResetSessionTracking();
            targetAdapter?.Dispose();
            targetAdapter = null;
            BindCombatAudio(null);
            game = null;
            combatSfx?.ResetVoices();
            uiNoticeAudio?.Retire();
            UnbindFishingPresentation();
            session?.Dispose();
            session = null;
            network = null;
            zoneLandmarks?.Clear();
            zoneAtmosphere?.Clear();
            view.Clear();
            Loading.Clear();
            loadingGeneration = -1;
            loadingMid = null;
            presentationReadyMarked = false;
            builtWorld = null;
            worldBuilt = hostFailed = false;
            sound.SetFlight(0, false);
            password = "";
            accountNeedsNaming = namingBusy = false;
            accounts.Switch(NativeAccountUI.Form.SignIn);
            if (!string.IsNullOrEmpty(preservedMessage))
                accounts.Message = preservedMessage;
            ResetInput();
            engineOff = gearDown = false;
        }

        void OnPilotNameAccepted(AccountNameOutcome outcome)
        {
            if (!accountNeedsNaming || game == null || game.Fatal || !game.NameSupported
                || game.Generation != game.Session.Generation || accounts.Current != NativeAccountUI.Form.Naming)
                return;
            namingBusy = false;
            accounts.PresentNameOutcome(outcome);
            if (outcome == AccountNameOutcome.Named && game.NameConfirmed)
            {
                accountNeedsNaming = false;
                accounts.Switch(NativeAccountUI.Form.SignIn);
                error = "";
            }
        }

        void SubmitPilotName()
        {
            if (!accountNeedsNaming || namingBusy || accounts.Current != NativeAccountUI.Form.Naming
                || game == null || game.Fatal) return;
            if (string.IsNullOrWhiteSpace(accounts.PilotName))
            {
                accounts.Field = "name";
                accounts.Message = "Choose a pilot name (letters, numbers, spaces, . or -).";
                return;
            }
            if (game.TryNamePilot(accounts.PilotName))
                namingBusy = true;
            else
                accounts.Message = "Wait for the authenticated pilot to reconnect before naming.";
        }

        void OnWorldLoading()
        {
            RetirePilotStudio();
            outsideMatchMenu=false;
            deathSpectator.Clear(); spectatorSceneSeconds = 0; spectatorPhysicalReleased = false;
            RetireAcceptedEffects();
            nearbyEngines?.RetireAll();
            RetireMenuFleet();
            hapticOutput?.Stop();
            game?.Haptics.DropPending();
            freecam.Stop();
            dockedFreecam = dockedFreecamDismissed = false;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            noticeDiagnostics?.WorldLoading();
#endif
            sourceNotices?.Retire();
            combatSfx?.ResetVoices();
            uiNoticeAudio?.Retire();
            RetireFishingPresentation();
            fishingToolMode = false;
            toolMode = false;
            // Core invokes this before teardown/chunks; no old Hub art or held input survives.
            zoneLandmarks?.Clear();
            zoneAtmosphere?.Clear();
            view.Clear();
            worldBuilt = visualReady = false;
            miningView?.Retire();
            builtWorld = null;
            loadingWorldEpoch = builtWorldEpoch = -1;
            riskPanel?.Reset();
            stationUI?.Close();
            tutorialCompletionOwned = tutorialFocusRequested = false;
            tutorialSelection = 0;
            tutorialCardRect = default;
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
            outsideMatchMenu=false;
            deathSpectator.Clear(); spectatorSceneSeconds = 0; spectatorPhysicalReleased = false;
            RetireAcceptedEffects();
            humanBoards.Close();
            bool keepMenu = stayInMenuOnNextHubMatch && game.Sector == "hub";
            stayInMenuOnNextHubMatch = false;
            menu = keepMenu; // Original startMatch closes the prior menu before arrival, unless MENU was pressed at match results.
            if (keepMenu) menuFocusRequested = menuClearFocus = true;
            combatSfx?.ResetVoices();
            sourceNotices?.Match(sourceNoticeFrameSeconds);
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
            // Preserve completed flight history and stage only immutable menu metadata.
            // Terminal sealing/drain/audio happen AFTER the complete Pump, never here.
            outsideMatchMenu=true;
            stayInMenuOnNextHubMatch = false;
            deathSpectator.Clear(); spectatorPhysicalReleased = false;
            RetireAcceptedEffects();
            nearbyEngines?.RetireAll();
            freecam.Stop();
            dockedFreecam = dockedFreecamDismissed = false;
            // Browser `left` switches to menu before its subsequent note. UI only:
            // authoritative flight, automatic respawn and ACK remain in Core/Node.
            sourceNotices?.Retire();
            stationUI?.Close();
            tutorialCompletionOwned = tutorialFocusRequested = false;
            tutorialSelection = 0;
            tutorialCardRect = default;
            menu = true;
            ResetInput();
        }


        // SOURCE41-OWN-SKILL-APP-BEGIN
        void OnOwnSkillActivation(Game.OwnSkillActivation fact)
        {
            // Synchronous successful Use callback BEFORE throttle/flight, never a raw packet or m.sk.
            try { view?.ConsumeOwnSkillActivation(game,fact,Time.realtimeSinceStartupAsDouble,EngineBusMuted); }
            catch (Exception) { /* optional optimistic feedback cannot veto the command */ }
        }
        // SOURCE41-OWN-SKILL-APP-END


        void OnDeathSpectatorAccepted(SpectatorDeathFact fact)
        {
            // Game publishes only after real accepted own k/s; no name lookup or request.
            if (deathSpectator.AcceptedDeath(game, fact)) spectatorPhysicalReleased = false;
        }

        bool SpectatorCanvasClick(Mouse mouse)
        {
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return false;
            // The death overlay's menu button/center card is NOT the canvas/HUD.
            float s = NativeHUD.HudScale;
            if (s <= 0f) return false;
            float cw = Screen.width / s, ch = Screen.height / s;
            var p = mouse.position.ReadValue();
            float x = p.x / s, y = (Screen.height - p.y) / s;
            float width = Mathf.Min(480f, cw - 32f), left = (cw - width) / 2f;
            bool sourceCenterDrawn = (sourceNotices != null && sourceNotices.DeathCenterAdmitted)
                || (game.CompetitiveSupported && CompetitiveMatchState.Arena(game.Sector)
                    && game.Matches.Current(game.Generation, game.WorldEpoch, game.MatchMid)
                    && game.Matches.Phase == CompetitiveMatchState.SourcePhase.Over);
            float top, cardHeight;
            if (!sourceCenterDrawn)
            {
                top = Mathf.Max(12f, ch * .5f - 98f);
                cardHeight = 172f;
            }
            else
            {
                float causeH = 0f;
                if (game.Death.Cause != null)
                {
                    causeH = deathCauseMeasuredText == game.Death.Cause
                        && Mathf.Abs(deathCauseMeasuredWidth - width) < 0.5f
                        ? deathCauseMeasuredHeight
                        : Mathf.Max(22f, Mathf.Ceil(game.Death.Cause.Length / Mathf.Max(1f, (width - 24f) / 7f)) * 18f);
                }
                cardHeight = (game.Death.Cause != null ? 12f + causeH + 10f : 12f) + 36f + 12f;
                top = Mathf.Clamp(Mathf.Max(ch * .30f + 92f, ch * .5f - 10f), 12f, Mathf.Max(12f, ch - cardHeight - 12f));
            }
            bool deathCard = game.Death.Show
                && x >= left && x <= left + width && y >= top && y <= top + cardHeight;
            return x >= 0 && x <= cw && y >= 0 && y <= ch && !deathCard;
        }

        void RetireDeathAfterPump()
        {
            if (game == null || session == null || !session.Connected || game.Fatal || hostFailed
                || !game.Playing || !game.World.Ready || !game.Death.Show || game.LocalAlive
                || game.Generation != session.Generation || game.MatchMid < 0
                || !worldBuilt || !ReferenceEquals(builtWorld, game.World)
                || builtWorldEpoch != game.WorldEpoch || game.Matches.Finished != null
                || (deathSpectator.Active && !deathSpectator.Current(game)))
            {
                deathSpectator.Retire(); spectatorPhysicalReleased = false;
            }
            // Browser G.t is a single bounded update(dt) clock, never an OnGUI clock.
            double dt = Math.Min(.05, Time.unscaledDeltaTime);
            if (DeathSpectatorCameraPolicy.Finite(dt) && dt >= 0 && game != null && game.Playing
                && session != null && session.Connected && game.Generation == session.Generation
                && !game.Fatal && !hostFailed)
            {
                if (dt == 0) dt = .016;
                spectatorSceneSeconds += dt;
                view.DeathFrameSeconds = dt;
                view.DeathSceneSeconds = spectatorSceneSeconds;
            }
            else view.DeathFrameSeconds = double.NaN;
        }

        void OnRaceMessageAccepted(SourceRace.Message message) => sourceNotices?.RaceMessage(message);

        // Live toggleMode: "Tool mode" / "Combat mode" with the sector-specific detail, 1.3 s, step sound.
        void ToolModeMessage()
        {
            bool on = CockpitToolMode() != 0;
            string detail;
            if (on)
                detail = game.FishingRigFitted
                    ? "Click to cast · tow the hook through gas clouds"
                    : game.FuelScoopFitted
                        ? "Hold [K] or left click inside a gas cloud to skim nebula gas"
                        : "Both mouse buttons run your mining laser";
            else
                detail = game.Sector == "gravlab" || (FishingCatalog.SectorPve.TryGetValue(game.Sector, out var pve) && pve)
                    ? "Mouse buttons fire your guns"
                    : "Weapons stay offline in " + SectorNavigation.SectorName(game.Sector);
            sourceNotices?.ControlStep(Time.realtimeSinceStartupAsDouble);
            sourceNotices?.ControlMessage(on ? "Tool mode" : "Combat mode", detail, 1.3);
        }

        void OnNoticeAccepted(string message, bool loss, bool match, double frameSeconds)
        {
            // Accepted Core publication, not Game.Note polling or diagnostic strings.
            var route = sourceNotices?.Accepted(message, loss, match, frameSeconds);
            if (route == Qub3.Native.NoticeAssist.SourceNoticeRoute.LossIntent)
            {
                freecam.Stop();
                dockedFreecam = dockedFreecamDismissed = false;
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
            bool presentationAssetsReady = SectorArtPreloadReady;
            bool rendererReady = currentBuild && view.VisualReady && presentationAssetsReady;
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
                    RequiredAssetsReady = currentBuild && presentationAssetsReady,
                    RendererReady = rendererReady,
                    ControlsReady = controlsAvailable,
                    Error = safeError ?? SectorArtPreloadError,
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

        internal static void ValidatePresentationAssets(string sector,
            Action<UnityEngine.Object> retain = null)
        {
            foreach (
                string name in new[]
                {
                    "QUB3/OriginalVertexLit",
                    "QUB3/OriginalVertexGlow",
                    "QUB3/CreatureTransparent",
                    "QUB3/OriginalSky",
                    "QUB3/SectorCloud",
                }
            )
            {
                if ((sector == "hub" || sector == "tut") && name == "QUB3/SectorCloud")
                    continue;
                var shader = Shader.Find(name);
                if (!shader || !shader.isSupported)
                    throw new InvalidOperationException(
                        "Required sector shader unavailable: " + name
                    );
                retain?.Invoke(shader);
            }
            if (sector == "tut")
            {
                var stars = Resources.Load<Texture2D>("OriginalArt/stars");
                if (!stars || stars.width <= 0 || stars.height <= 0 || stars.isDataSRGB)
                    throw new InvalidOperationException("Missing unmanaged original arena stars");
                retain?.Invoke(stars);
                return;
            }
            var catalog = CurrentSectorResources.LoadCatalog();
            retain?.Invoke(Resources.Load<TextAsset>(CurrentSectorResources.Path("catalog")));
            var look = CurrentSectorResources.Sector(catalog, sector);
            string panoramaName = (string)look?["panoramaResource"];
            if (
                (string)catalog["format"] != CurrentSectorResources.Format
                || string.IsNullOrEmpty(panoramaName)
                || panoramaName.IndexOf('/') >= 0
                || panoramaName.IndexOf('\\') >= 0
            )
                throw new InvalidOperationException("Invalid required sector panorama");
            foreach (
                string resource in new[] { CurrentSectorResources.Path(panoramaName), "OriginalArt/stars" }
            )
            {
                var texture = Resources.Load<Texture2D>(resource);
                if (!texture || texture.width <= 0 || texture.height <= 0 || texture.isDataSRGB)
                    throw new InvalidOperationException(
                        "Required unmanaged sky texture unavailable: " + resource
                    );
                retain?.Invoke(texture);
            }
            foreach (
                string resource in new[]
                {
                    "OriginalArt/catalog",
                    "OriginalArt/manifest",
                    CurrentSectorResources.Path((string)catalog["clouds"]),
                    CurrentSectorResources.Path((string)catalog["gateGeometry"]),
                }
            )
            {
                var asset = Resources.Load<TextAsset>(resource);
                if (!asset)
                    throw new InvalidOperationException(
                        "Missing required sector resource: " + resource
                    );
                retain?.Invoke(asset);
            }
            CurrentSectorResources.LoadClouds(catalog, sector);
            // View helpers strictly validate actual geometry/cloud payloads and source identity.
            // This checks resource imports/support, not GPU fences, physical hardware or first present.
        }

        void OnWorldChanged()
        {
            RetireMenuFleet();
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
            view?.RetireOwnSkillFeedback(); outsideMatchMenu=false; stayInMenuOnNextHubMatch = false;
            feedback.Close();
            RetireMenuFleet();
            BindCombatAudio(null);
            error = message;
            hostFailed = true;
            ApplyHapticPolicy();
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
            dockedFreecam = dockedFreecamDismissed = false;
            // Original match entry selects tool only in Haven; not retained across world epochs.
            toolMode = nativeMiningRequested && game.MiningSupported && (game.Sector == "haven" || game.Sector == "quarry");
            fishingToolMode = nativeFishingRequested && game.FishingSupported && game.Sector == "haven";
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

        void ResetOverlayInput()
        {
            flightInput.Reset();
        }

        // The settings row may change while a pulse is active; focus and app pause
        // also stop the motor synchronously without waiting for the next frame.
        public void ApplyHapticPolicy()
        {
            if (game != null && settings != null && settings.Model.Vibration
                && focused && !appPaused && !hostFailed) return;
            hapticOutput?.Stop();
            game?.Haptics.DropPending();
        }

        void Update()
        {
            matchScoreboard.BeginFrame(); // Every early return/focus/overlay retires the previous hold.
            if (zoneLandmarks != null && zoneLandmarks.PreloadReady && view != null
                && !view.StaticArtPreloadReady && view.StaticArtPreloadError == null)
                view.WarmStaticArtStep();
            ApplyAudioPolicy();
            ApplyHapticPolicy();
            if (!MenuPresentationCurrent) RetireMenuFleet();
            // A mouse close happens in OnGUI, a key close in Update. Restore the
            // launcher only after its child has really closed, never on a new session.
            bool returning = RestoreDeckParent();
            if (!menu)
            {
                ForgetMenuRows();
                cargoOpen = false;
            }
            bool settingsAtFrameStart = SettingsOpen;
            bool boardAtFrameStart = humanBoards.Opened;
            bool servicesAtFrameStart = stationUI != null && stationUI.Open;
            bool riskAtFrameStart = riskPanel != null && riskPanel.OwnsInput;
            bool spectatorAtFrameStart = game != null && game.Death.Show && deathSpectator.Active;
            bool menuAtFrameStart =
                menu || boardAtFrameStart || servicesAtFrameStart || settingsAtFrameStart || riskAtFrameStart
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
            ReadMenuPad(pad);
            // A controller connected on the account screen has not seen a flight Poll
            // yet. Observe neutral before accepting a fresh A for sign-in or naming.
            if (!flightInput.PadInputReady && game?.Playing != true)
                flightInput.Poll(false, true, focused && !appPaused, Screen.width, Screen.height);
            if (settingsAtFrameStart)
            {
                if (focused || settingsSmokeMode)
                {
                    settings.MenuPad = MenuPad;
                    settings.Navigate(k, pad);
                }
                // Even the closing frame must be neutral; escape/start is not also a menu toggle.
                ResetOverlayInput();
            }
            if (game == null)
            {
                BindCombatAudio(null);
                CaptureSignedOutInput(settingsAtFrameStart, k, pad);
                ReleasePointerCapture();
                return;
            }
            // Board owns its opening/closing frame; never turn Back/Escape into Resume or fire.
            if (boardAtFrameStart)
            {
                if (session == null || !session.Connected || game.Generation != session.Generation
                    || game.Fatal || hostFailed) humanBoards.Close();
                else
                {
                    humanBoards.Tick(new Uri(endpoint), game.PilotId, session, session.Generation,
                        true, Time.realtimeSinceStartupAsDouble);
                    if (focused && !appPaused) humanBoards.Navigate((k?.leftArrowKey.wasPressedThisFrame ?? false)
                        || (flightInput.PadInputReady && (pad?.dpad.left.wasPressedThisFrame ?? false)),
                        (k?.rightArrowKey.wasPressedThisFrame ?? false)
                        || (flightInput.PadInputReady && (pad?.dpad.right.wasPressedThisFrame ?? false)),
                        (k?.escapeKey.wasPressedThisFrame ?? false)
                        || (flightInput.PadInputReady && (pad?.buttonEast.wasPressedThisFrame ?? false)));
                }
                menu = true; ResetOverlayInput();
            }
            BindCombatAudio(game);
            view.BindLocalFire(game); // WorldView.Clear can retire an old renderer on rebuild.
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
            if (!hostFailed && game != null && game.Fatal && game.RefusalProblem == AccountServerProblem.SignInRequired)
            {
                RetireToSignedOutAccountScreen();
                ReleasePointerCapture();
                return;
            }
            if (session?.UnsupportedClient == true && !game.Fatal && !hostFailed)
            {
                // Core rejected a downgraded/incomplete welcome before Game could
                // accept it. Stop the dead transport; keep sign-out/quit reachable.
                hostFailed = true;
                error = UnsupportedClientMessage;
                session.Dispose();
                menu = true;
                ResetInput();
            }
            try { view.SyncOwnSkillFeedbackScope(game,EngineBusMuted); }
            catch (Exception) { view.RetireOwnSkillFeedback(); }
            if (game.Welcomed && game.MatchMid < 0 && !game.Playing && !game.Fatal
                && session.Connected && game.Generation == session.Generation)
                outsideMatchMenu=true; // first accepted welcome before first match
            RetireDeathAfterPump(); // no previous life survives this Pump.
            // Retire local-fire graphics on accepted death/left/session changes in
            // THIS receive frame, including frames where CombatView.Draw returns early.
            view.SyncLocalFire(game, remoteFrameSeconds);
            // Pump may have accepted death/left/world reset after the earlier mix refresh;
            // retire prior-life fishing voices/effects in this very receive frame.
            SyncFishingPresentation();
            SyncAcceptedEffects();
            hapticOutput?.Frame(game, settings != null && settings.Model.Vibration
                && focused && !appPaused && !hostFailed, remoteFrameSeconds);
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
            // Like the browser's me.named && acct.named check, an HTTP named flag
            // cannot override a current socket profile that still needs naming.
            if (game.Welcomed && game.NameRequired && game.Generation == session.Generation)
                accountNeedsNaming = true;
            if (pilotEntry != PilotEntry.None && !StudioCurrent) RetirePilotStudio();
            if (accountNeedsNaming && !game.Fatal && !hostFailed)
            {
                // This is an overlay/input barrier, NOT an optimistic named pilot.
                if (game.NameConfirmed && game.Welcomed && game.Generation == session.Generation)
                {
                    accountNeedsNaming = namingBusy = false;
                    accounts.Switch(NativeAccountUI.Form.SignIn);
                }
                else
                {
                    namingBusy = game.NamePending;
                    if (game.Welcomed && game.NameSupported && game.NameRequired
                        && accounts.Current != NativeAccountUI.Form.Naming)
                        accounts.BeginNaming();
                    if (!namingBusy && (focused || SmokeMode) && !appPaused && !settingsAtFrameStart
                        && game.NameSupported && game.NameRequired
                        && accounts.Current == NativeAccountUI.Form.Naming && GUIUtility.hotControl == 0)
                    {
                        bool enterEdge = (k?.enterKey.wasPressedThisFrame ?? false) || (k?.numpadEnterKey.wasPressedThisFrame ?? false);
                        bool southEdge = flightInput.PadInputReady && (pad?.buttonSouth.wasPressedThisFrame ?? false);
                        if (enterEdge || southEdge) SubmitPilotName();
                    }
                    ResetInput();
                    ReleasePointerCapture();
                    return;
                }
            }
            if (game?.Matches.Finished != null) { freecam.Stop(); dockedFreecam = dockedFreecamDismissed = false; menu = true; ResetInput(); }
            // Release BEFORE unlocking, so intentional lesson focus is not a
            // pointerlockchange-style Pause/menu request on the next Poll.
            bool tutorialInputOwned = TutorialCompletionOwnsInput;
            bool tutorialJustOpened = tutorialInputOwned && !tutorialCompletionOwned;
            if (tutorialJustOpened)
            {
                ResetInput();
                game.SkillEdges.Clear();
                targetAdapter?.Suspend();
                if (Cursor.lockState == CursorLockMode.Locked) Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                tutorialFocusRequested = true;
                tutorialSelection = 0;
            }
            tutorialCompletionOwned = tutorialInputOwned;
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
                dockedFreecam = dockedFreecamDismissed = false;
                stationUI?.Close();
                ResetInput();
            }
            bool riskInput = riskAtFrameStart || riskPanel.OwnsInput;
            menuAtFrameStart |= riskInput;
            if (riskInput)
            {
                freecam.Stop();
                dockedFreecam = false;
                settings.ClosePanel();
                stationUI.Close();
                menu = false;
                ResetOverlayInput();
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
            // The lesson-complete panel, like the source browser, owns controls
            // ahead of social, free flight, engine/gear, skills and weapon sampling.
            menuAtFrameStart |= tutorialInputOwned;
            if (tutorialInputOwned && !tutorialJustOpened && !menu && !settingsAtFrameStart
                && !servicesAtFrameStart && !riskInput && (focused || SmokeMode))
            {
                bool up = (k?.upArrowKey.wasPressedThisFrame ?? false)
                    || (pad?.dpad.up.wasPressedThisFrame ?? false);
                bool down = (k?.downArrowKey.wasPressedThisFrame ?? false)
                    || (pad?.dpad.down.wasPressedThisFrame ?? false);
                if (up || down) { tutorialSelection = down ? 1 : 0; tutorialFocusRequested = true; }
                if ((k?.enterKey.wasPressedThisFrame ?? false)
                    || (k?.numpadEnterKey.wasPressedThisFrame ?? false)
                    || (pad?.buttonSouth.wasPressedThisFrame ?? false))
                {
                    if (tutorialSelection == 1)
                    {
                        if (game.SkipTutorial()) ResetInput();
                    }
                    else if (game.FinishTutorial()) ResetInput();
                }
            }
            // The feedback form owns every keyboard/pad/fire/freecam/menu edge after Pump.
            // Keep the authoritative game ticking, but never dispatch this frame to flight.
            bool feedbackOwned = feedback.Draft.Open;
            if (feedbackOwned)
            {
                if (!menu || settingsAtFrameStart || servicesAtFrameStart || riskInput
                    || (salvageView?.Open ?? false) || (socialPanel?.OwnsInput ?? false)
                    || hostFailed || game.Fatal)
                    feedback.Close();
                else
                    feedback.Navigate(pad, MenuPad,
                        (k?.escapeKey.wasPressedThisFrame ?? false)
                            || flightInput.PhysicalStartPressed(pad),
                        flightInput.PadInputReady, session, () => session,
                        focused && !appPaused && !busy && session != null && session.Connected);
                ResetOverlayInput();
                game.SkillEdges.Clear();
                targetAdapter?.Suspend();
            }
            // Social capture precedes menu/flight dispatch; the opening edge is entirely neutral.
            // Share the feedback form's exclusive input lane through the closing frame.
            // Continue pumping/stepping a docked world, but never sample the editor as flight.
            feedbackOwned |= UpdatePilotStudio(k, pad, remoteFrameSeconds,
                feedbackOwned || riskInput || boardAtFrameStart || settingsAtFrameStart || tutorialInputOwned);
            bool socialOwned = !feedbackOwned && !freecam.Active && nativeSocialRequested && socialPanel.Capture(game,
                boardAtFrameStart || humanBoards.Opened || servicesAtFrameStart || settingsAtFrameStart
                    || StarMapOpen || MmoOpen || PilotGuideOpen || returning || tutorialInputOwned || riskInput
                    || hostFailed || !focused || appPaused || (menu && menuTextFocused)
                    || (salvageView?.Open ?? false) || (feedback != null && feedback.Draft.Open),
                k, pad, remoteFrameSeconds, flightInput);
            if (socialOwned)
            {
                ResetOverlayInput();
                game.SkillEdges.Clear();
                targetAdapter?.Suspend();
            }
            // _freecam.js is public match camera control, not a new server capability.
            bool freecamFrameOwned = !feedbackOwned && !socialOwned && HandleFreecam(k, pad, servicesAtFrameStart,
                settingsAtFrameStart, riskInput, hackModal: salvageView?.Open ?? false,
                boardsOpen: boardAtFrameStart || humanBoards.Opened);
            if (freecamFrameOwned) menuAtFrameStart = true; // opening/closing edge never leaks to a menu or flight
            // Semantic smoke actions can close a panel too; retain ownership through that frame.
            riskInput |= riskPanel.OwnsInput;
            menuAtFrameStart |= riskInput || feedbackOwned || socialOwned;
            bool hackModal = salvageView?.Open ?? false; // A source hk can be pumped this frame.
            menuAtFrameStart |= hackModal;
            // StationUI.Update runs after this host Update. Claim its opening F/Y frame now,
            // so simultaneous throttle/gear/engine input cannot reach Game.Step first.
            if (
                !menuAtFrameStart
                && (!freecam.Active || dockedFreecam)
                && FlightControlsReady
                && game.Docked
                && game.Station.Supported
                && (
                    (k?.fKey.wasPressedThisFrame ?? false)
                    || (pad?.buttonNorth.wasPressedThisFrame ?? false)
                )
            )
            {
                if (dockedFreecam)
                {
                    freecam.Stop();
                    dockedFreecam = false;
                }
                menuAtFrameStart = true;
                ResetOverlayInput();
            }
            bool overlayBack = (k?.escapeKey.wasPressedThisFrame ?? false)
                || (flightInput.PadInputReady && (pad?.buttonEast.wasPressedThisFrame ?? false));
            bool mapPressed = k?.mKey.wasPressedThisFrame ?? false;
            bool pilotGuideOwned = false;
            if (pilotGuide != null && pilotGuide.Open)
            {
                pilotGuideOwned = true;
                menuAtFrameStart = true;
                if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
                if (!Cursor.visible) Cursor.visible = true;
                if (focused && !appPaused && overlayBack)
                {
                    pilotGuide.DismissCurrent();
                    ResetOverlayInput();
                }
            }
            bool stationTextFocused = stationUI != null && stationUI.Open && stationUI.TextFocused;
            bool mmoTextFocused = mmoPanel != null && mmoPanel.Open && mmoPanel.TextFocused;
            bool dockHotkeysReady =
                game.Docked
                && game.Station.Supported
                && stationUI != null
                && !SmokeMode
                && !pilotGuideOwned
                && !(pilotGuide != null && pilotGuide.Open)
                && focused
                && !appPaused
                && !menu
                && !SettingsOpen
                && !settingsAtFrameStart
                && !riskInput
                && !hackModal
                && !feedbackOwned
                && !socialOwned
                && !feedback.Draft.Open
                && !(socialPanel?.OwnsInput ?? false)
                && !(starMap != null && starMap.Open)
                && !hostFailed
                && !boardAtFrameStart
                && !accountNeedsNaming
                && (!freecam.Active || dockedFreecam)
                && game.Welcomed
                && game.Playing
                && !game.Fatal
                && GUIUtility.keyboardControl == 0
                && !stationTextFocused
                && !mmoTextFocused;
            int dockedPageKey = -1;
            if (dockHotkeysReady && k != null)
            {
                if (k.digit1Key.wasPressedThisFrame) dockedPageKey = 0;      // Flight Deck
                else if (k.digit2Key.wasPressedThisFrame) dockedPageKey = 2; // Workshop
                else if (k.digit3Key.wasPressedThisFrame) dockedPageKey = 1; // Hangar
                else if (k.digit4Key.wasPressedThisFrame) dockedPageKey = 3; // Storage / Vault
                else if (k.digit5Key.wasPressedThisFrame) dockedPageKey = 4; // Exchange
                else if (k.digit6Key.wasPressedThisFrame) dockedPageKey = 5; // Skills & Collection
            }
            if (dockedPageKey >= 0)
            {
                OpenDockedStationPage(dockedPageKey);
                menuAtFrameStart = true;
            }

            // Once per arrival. Closing the console lets the pilot look around; J or pad
            // south opens it again. Never steal focus from another active input owner.
            if (!game.GardenDocked && shownGardenMid >= 0)
            {
                if (mmoPanel?.IsBioLabOpen == true) { mmoPanel.Close(); ResetOverlayInput(); }
                shownGardenMid = -1;
            }
            bool openBerth = game.GardenDocked && shownGardenMid != game.MatchMid;
            bool mmoOwned = false;
            bool pvpKeyPressed = (k?.lKey.wasPressedThisFrame ?? false)
                || ((k?.vKey.wasPressedThisFrame ?? false) && (game.Docked || !settings.Input.KeyOwnedByOtherAction("KeyV")));
            bool bioKeyPressed = (k?.jKey.wasPressedThisFrame ?? false)
                || (game.GardenDocked && !(mmoPanel?.Open ?? false) && flightInput.PadInputReady
                    && (pad?.buttonSouth.wasPressedThisFrame ?? false));
            if (mmoPanel != null && mmoPanel.Open)
            {
                mmoOwned = true;
                menuAtFrameStart = true;
                if (focused && !appPaused && (
                    overlayBack
                    || (!mmoPanel.TextFocused && (k?.gKey.wasPressedThisFrame ?? false))
                    || (!mmoPanel.TextFocused && mmoPanel.IsRankedPvpOpen && pvpKeyPressed)
                    || (!mmoPanel.TextFocused && mmoPanel.IsBioLabOpen && bioKeyPressed)))
                {
                    mmoPanel.Close();
                    ResetOverlayInput();
                }
                else if (focused && !appPaused && !mmoPanel.TextFocused && !mmoPanel.IsRankedPvpOpen && pvpKeyPressed)
                {
                    mmoPanel.OpenRankedPvp(game);
                    ResetOverlayInput();
                }
                else if (focused && !appPaused && !mmoPanel.TextFocused && !mmoPanel.IsBioLabOpen && bioKeyPressed)
                {
                    mmoPanel.OpenBioLab(game);
                    ResetOverlayInput();
                }
            }
            else if (
                mmoPanel != null
                && dockedPageKey < 0
                && !pilotGuideOwned
                && !(pilotGuide != null && pilotGuide.Open)
                && !(starMap != null && starMap.Open)
                && !SmokeMode
                && focused
                && !appPaused
                && !menu
                && !freecamFrameOwned
                && (!freecam.Active || dockedFreecam)
                && !feedbackOwned
                && !socialOwned
                && !feedback.Draft.Open
                && !(socialPanel?.OwnsInput ?? false)
                && !hostFailed
                && !boardAtFrameStart
                && !settingsAtFrameStart
                && !SettingsOpen
                && !riskInput
                && !hackModal
                && !stationTextFocused
                && GUIUtility.keyboardControl == 0
                && ((!menuAtFrameStart && !servicesAtFrameStart) || (game.Docked && (stationUI != null && stationUI.Open)))
                && game.Welcomed
                && game.Playing
                && !game.Fatal
                && !accountNeedsNaming
                && !overlayBack && ((k?.gKey.wasPressedThisFrame ?? false) || pvpKeyPressed || bioKeyPressed || openBerth)
            )
            {
                if (dockedFreecam)
                {
                    freecam.Stop();
                    dockedFreecam = false;
                }
                stationUI?.Close();
                if (pvpKeyPressed)
                    mmoPanel.OpenRankedPvp(game);
                else if (bioKeyPressed || openBerth)
                {
                    mmoPanel.OpenBioLab(game);
                    if (game.GardenDocked) shownGardenMid = game.MatchMid;
                }
                else
                    mmoPanel.SetOpen(true, game);
                mmoOwned = true;
                menuAtFrameStart = true;
                ResetOverlayInput();
            }
            bool starMapOwned = false;
            if (starMap != null && starMap.Open)
            {
                starMapOwned = true;
                menuAtFrameStart = true;
                if (focused && !appPaused)
                {
                    if (overlayBack || mapPressed)
                    {
                        starMap.Close();
                        ResetOverlayInput();
                    }
                    else starMap.Navigate(k, flightInput.PadInputReady ? pad : null, MenuPad);
                }
            }
            else if (
                starMap != null
                && dockedPageKey < 0
                && !pilotGuideOwned
                && !(pilotGuide != null && pilotGuide.Open)
                && !mmoOwned
                && !(mmoPanel != null && mmoPanel.Open)
                && !SmokeMode
                && focused
                && !appPaused
                && !menu
                && !freecamFrameOwned
                && (!freecam.Active || dockedFreecam)
                && !feedbackOwned
                && !socialOwned
                && !feedback.Draft.Open
                && !(socialPanel?.OwnsInput ?? false)
                && !hostFailed
                && !boardAtFrameStart
                && !settingsAtFrameStart
                && !SettingsOpen
                && !riskInput
                && !hackModal
                && !stationTextFocused
                && ((!menuAtFrameStart && !servicesAtFrameStart) || (game.Docked && (stationUI != null && stationUI.Open)))
                && GUIUtility.keyboardControl == 0
                && game.Welcomed
                && game.Playing
                && !game.Fatal
                && !accountNeedsNaming
                && mapPressed && !overlayBack
            )
            {
                if (dockedFreecam)
                {
                    freecam.Stop();
                    dockedFreecam = false;
                }
                stationUI?.Close();
                starMap.SetOpen(true, game);
                starMapOwned = true;
                menuAtFrameStart = true;
                ResetOverlayInput();
            }
            if (RestoreDeckParent()) returning = true;
            bool preMatchLoadout = game.Matches.InMatch && game.Matches.Countdown > MatchLoadoutPreview.CountdownBoundary;
            bool menuToggleBlocked = menu ? (!game.Playing || game.Matches.Finished != null) : preMatchLoadout;
            // Give Back precedence over a simultaneous Confirm. The cargo page
            // is a child, not a second path to resume or a second inventory.
            bool back = focused && !appPaused && !settingsAtFrameStart && !feedbackOwned
                && !socialOwned && !riskInput && !boardAtFrameStart && !servicesAtFrameStart && !hackModal
                && menu && !returning && overlayBack;
            if (back && cargoOpen)
            {
                BackFromCargo();
                returning = true;
            }
            bool menuOpenedThisFrame = returning;
            if (
                !pilotGuideOwned
                && !mmoOwned
                && !starMapOwned
                && !freecamFrameOwned
                && !freecam.Active
                && !feedbackOwned
                && !socialOwned
                && !hostFailed
                && !boardAtFrameStart
                && !servicesAtFrameStart
                && !settingsAtFrameStart
                && !riskInput
                && !hackModal
                && !menuToggleBlocked
                && !returning && (focused || SmokeMode) && !appPaused
                && (
                    (k?.escapeKey.wasPressedThisFrame ?? false) // reserved physical safety exit
                    || (!(menu && menuTextFocused) && flightInput.Pressed("menu", k, Mouse.current))
                    // Browser shortcut: P toggles the menu only while no action is bound to it.
                    || (!(menu && menuTextFocused) && (k?.pKey.wasPressedThisFrame ?? false)
                        && !settings.Input.KeyOwnedByOtherAction("KeyP"))
                    || flightInput.PadPressed("menu", pad)
                    || back
                    || (!game.LocalAlive && game.Playing && (pad?.buttonEast.wasPressedThisFrame ?? false))
                )
            )
            {
                if (!menu)
                {
                    menu = true;
                    menuOpenedThisFrame = true;
                    menuFocusRequested = menuClearFocus = true;
                    // A fresh pause must always be safe to confirm. A child return
                    // instead preserves its originating row and reading position.
                    selected = 0;
                    selectedRowId = null;
                    menuScroll = Vector2.zero;
                    ResetOverlayInput();
                }
                else
                    CloseMenu();
            }
            if (
                menu
                && !hostFailed
                && !feedbackOwned
                && !socialOwned
                && !boardAtFrameStart
                && !freecamFrameOwned
                && !menuOpenedThisFrame
                && !settingsAtFrameStart
                && !riskInput
                && (focused || settingsSmokeMode)
            )
            {
                // Live moveFocus(dy || dx): sideways steps the same list.
                bool padNav = pad != null && !pad.selectButton.isPressed;
                if (cargoOpen)
                {
                    if ((k?.pageUpKey.wasPressedThisFrame ?? false) || (padNav && MenuPad.Left))
                        menuScroll.y = Mathf.Max(0, menuScroll.y - cargoPageHeight);
                    if ((k?.pageDownKey.wasPressedThisFrame ?? false) || (padNav && MenuPad.Right))
                        menuScroll.y += cargoPageHeight;
                }
                bool up =
                    (k?.upArrowKey.wasPressedThisFrame ?? false)
                    || (padNav && (MenuPad.Up || (!cargoOpen && MenuPad.Left)));
                bool down =
                    (k?.downArrowKey.wasPressedThisFrame ?? false)
                    || (padNav && (MenuPad.Down || (!cargoOpen && MenuPad.Right)));
                if (up || down) menuFocusRequested = true;
                int menuCount = menuRows.Count; // rows of the last repaint, disabled ones skipped
                if (menuCount > 0)
                {
                    if (selected >= menuCount) selected = 0;
                    if (up)
                        selected = (selected + menuCount - 1) % menuCount;
                    if (down)
                        selected = (selected + 1) % menuCount;
                    selectedRowId = menuRows[selected].Id;
                    if (up || down) menuClearFocus = true;
                    // Enter belongs to a focused text field (rename, party code, password).
                    else if ((((k?.enterKey.wasPressedThisFrame ?? false)
                            || (k?.numpadEnterKey.wasPressedThisFrame ?? false)) && !menuTextFocused)
                        || ((pad?.buttonSouth.wasPressedThisFrame ?? false)
                            && accounts.Current != NativeAccountUI.Form.Password))
                    {
                        RunDeckAction(menuRows[selected].Activate);
                        if (game == null) { ReleasePointerCapture(); return; } // Sign out retires the session at once
                    }
                }
            }
            if (!freecam.Active && !freecamFrameOwned && !feedbackOwned && !socialOwned && !boardAtFrameStart && !humanBoards.Opened
                && (menu || !game.SkillRequestsSupported)
                && !settingsAtFrameStart && !riskInput && !servicesAtFrameStart
                && !(salvageView?.Open ?? false) && !(socialPanel?.OwnsInput ?? false)
                && !feedback.Draft.Open && (focused || SmokeMode) && !appPaused
                && (k?.rKey.wasPressedThisFrame ?? false)
                && !(menu && menuTextFocused)
                && !settings.Input.KeyOwnedByOtherAction("KeyR", "repair"))
                Reconnect();
            // Source dead canvas/HUD click or active pad A/RT. A press held before death,
            // the opening/closing frame of ANY UI owner, and the card's menu button
            // are not spectator edges. No alive-only FlightControlsReady admission.
            var spectatorMouse = Mouse.current;
            bool spectatorHeld = (spectatorMouse?.leftButton.isPressed ?? false)
                || (pad?.buttonSouth.isPressed ?? false) || (pad?.rightTrigger.isPressed ?? false);
            bool spectatorOwner = spectatorAtFrameStart && deathSpectator.Active && game.Death.Show
                && game.Playing && !game.LocalAlive && !game.Fatal && !hostFailed && !busy
                && worldBuilt && ReferenceEquals(builtWorld, game.World)
                && builtWorldEpoch == game.WorldEpoch && session != null && session.Connected
                && game.Generation == session.Generation && game.Matches.Finished == null
                && focused && !appPaused && !menu && !menuAtFrameStart && !menuOpenedThisFrame
                && !boardAtFrameStart && !humanBoards.Opened && !servicesAtFrameStart
                && !flightInput.Held("board", k, Mouse.current) && !flightInput.PadHeld("board", pad)
                // The source death center is informational, not an input owner.
                // The native fallback CARD still excludes its hit rectangle in SpectatorCanvasClick.
                && !(stationUI?.Open ?? false) && !settingsAtFrameStart && !SettingsOpen
                && !riskInput && !hackModal && !(salvageView?.Open ?? false)
                && !feedbackOwned && !socialOwned
                && !(socialPanel?.OwnsInput ?? false) && !feedback.Draft.Open
                && !freecam.Active && !freecamFrameOwned && !tutorialInputOwned
                && !accountNeedsNaming
                && (Loading.Snapshot.Phase == SectorLoadingPhase.Inactive || Loading.Snapshot.IsReady)
                && GUIUtility.hotControl == 0 && GUIUtility.keyboardControl == 0;
            if (!spectatorOwner) spectatorPhysicalReleased = false;
            else if (!spectatorHeld) spectatorPhysicalReleased = true;
            else if (spectatorPhysicalReleased &&
                (SpectatorCanvasClick(spectatorMouse)
                    || (flightInput.PadInputReady && pad != null
                        && ((pad.buttonSouth.wasPressedThisFrame)
                            || (pad.rightTrigger.wasPressedThisFrame)))))
            {
                deathSpectator.Click(true);
                spectatorPhysicalReleased = false; // next switch needs a fresh physical release
                menuAtFrameStart = true; // no flight/pov/skill edge in this same frame
                ResetInput(); game.SkillEdges.Clear(); targetAdapter?.Suspend();
            }
            if (
                game.Playing
                && !hostFailed
                && !freecam.Active
                && !settingsAtFrameStart
                && !riskInput
                && !servicesAtFrameStart
                && !menu
                && !menuAtFrameStart
                && FlightControlsReady
                && (focused || SmokeMode)
                && !appPaused
                && !(socialPanel?.OwnsInput ?? false)
                && !tutorialInputOwned
                && !game.Death.Show
                && (
                    (flightInput.Pressed("pov", k, Mouse.current))
                    || (flightInput.PadPressed("pov", pad))
                )
            )
            {
                bool cockpit = !view.CockpitPreference;
                settings.SetCockpit(cockpit);
                string pov = InputCardHint("pov");
                sourceNotices?.ControlStep(Time.realtimeSinceStartupAsDouble);
                sourceNotices?.ControlMessage("", cockpit
                    ? $"Cockpit view · {pov} switches back" : $"Chase view · {pov} for cockpit", 1.6);
            }
            if (
                (
                    flightInput.Pressed("engine", k, Mouse.current) || flightInput.PadPressed("engine", pad)
                )
                && !menu
                && !menuAtFrameStart
                && !feedbackOwned
                && !socialOwned
                && !freecam.Active
                && (focused || SmokeMode)
                && !appPaused
                && FlightControlsReady
                && game.LocalAlive
                && !(game.Matches.InMatch && game.Matches.Countdown > 0)
            )
            {
                engineOff = !engineOff;
                // Live toggleEngine centerMsg, 2.5 s.
                sourceNotices?.ControlMessage(engineOff ? "Engines off" : "Engines online",
                    !engineOff ? "Throttle up to fly"
                        : game.Sector == "gravlab" ? "Coasting · gravity bends your path · " + CockpitKey("engine") + " to restart"
                        : "Untargetable · coasting · " + CockpitKey("gear") + " gear down to land", 2.5);
            }
            if (!game.Playing || hostFailed)
            {
                freecam.Stop();
                dockedFreecam = dockedFreecamDismissed = false;
                targetAdapter?.Suspend();
                game.SkillEdges.Clear();
                ResetInput();
                accumulator = 0;
                visualReady = false;
                sound.SetFlight(0, false);
                nearbyEngines?.RetireAll();
                ReleasePointerCapture();
                return;
            }
            if (
                !menu
                && !menuAtFrameStart
                && !feedbackOwned
                && !socialOwned
                && (!freecam.Active || dockedFreecam || game.GardenDocked)
                && (focused || SmokeMode)
                && game.DockingSupported
                && FlightControlsReady
                && game.LocalAlive
                && !appPaused
                && !(game.Matches.InMatch && game.Matches.Countdown > 0)
                && (
                    flightInput.Pressed("gear", k, Mouse.current) || flightInput.PadPressed("gear", pad)
                        || (SmokeMode && (k?.gKey.wasPressedThisFrame ?? false)
                            && !settings.Input.KeyOwnedByOtherAction("KeyG", "invite"))
                )
            )
            {
                if (game.GardenDocked)
                {
                    // The private berth auto-docks within 65 m, so lifting gear here
                    // would park again in the same server tick. Use the console's
                    // guarded departure path for the mapped undock control too.
                    game.SendBio("leaveGreenhouse");
                    sourceNotices?.ControlMessage("Returning to Hub", "Greenhouse · hold intact", 2);
                }
                else
                {
                    gearDown = !gearDown;
                    if (dockedFreecam && !gearDown)
                    {
                        freecam.Stop();
                        dockedFreecam = dockedFreecamDismissed = false;
                        ResetInput();
                    }
                    // Live toggleGear centerMsg, 2 s. CockpitKey is PAD.active ? pad : key.
                    sourceNotices?.ControlMessage(gearDown ? "Landing gear down" : "Landing gear up",
                        CockpitKey("gear") + " · landing gear", 2);
                }
            }
            // v32.0 Nebula Skimming ([K] held inside a gas cloud) and Frontline Tactical Cells ([7]-[0])
            bool bioFlightInputReady = !menu && !menuAtFrameStart && !servicesAtFrameStart && !mmoOwned
                && !starMapOwned && !feedbackOwned && !socialOwned && !freecam.Active && !SettingsOpen
                && !riskInput && !hackModal && !tutorialInputOwned
                && !(stationUI != null && stationUI.Open) && !(mmoPanel != null && mmoPanel.Open)
                && !(starMap != null && starMap.Open) && !(socialPanel?.OwnsInput ?? false)
                && !feedback.Draft.Open && !(pilotGuide != null && pilotGuide.Open)
                && focused && !appPaused && FlightControlsReady && game.Welcomed && game.Playing
                && !game.Fatal && game.LocalAlive && !game.Docked && GUIUtility.keyboardControl == 0;
            if (bioFlightInputReady && k != null)
            {
                bool inCloud = game.IsInsideGasCloud(out _);
                bool scoopMouseHeld = game.FuelScoopFitted && nativeMiningRequested && toolMode
                    && Mouse.current != null && (Mouse.current.leftButton.isPressed || Mouse.current.rightButton.isPressed)
                    && GUIUtility.hotControl == 0;
                if (inCloud && (k.kKey.isPressed || scoopMouseHeld))
                {
                    if (game.FuelScoopFitted)
                    {
                        double nowSkim = Time.realtimeSinceStartupAsDouble;
                        if (!game.ScoopHoldFull && nowSkim >= nextSkimSendAt)
                        {
                            game.SendBio("skim");
                            nextSkimSendAt = nowSkim + game.FuelScoopIntervalSec;
                        }
                    }
                    else if (k.kKey.wasPressedThisFrame)
                    {
                        game.SendBio("skim");
                    }
                }
                if (k.digit7Key.wasPressedThisFrame) game.UseTacticalConsumable("cons_hull_patch");
                else if (k.digit8Key.wasPressedThisFrame) game.UseTacticalConsumable("cons_shield_cell");
                else if (k.digit9Key.wasPressedThisFrame) game.UseTacticalConsumable("cons_thermal_purge");
                else if (k.digit0Key.wasPressedThisFrame) game.UseTacticalConsumable("cons_overdrive_cell");
            }
            bool canAutoOpenBriefing = !SmokeMode && FlightControlsReady && game.Welcomed && game.Playing
                && !game.Fatal && game.LocalAlive && !accountNeedsNaming && !menu && !menuAtFrameStart
                && !SettingsOpen && !riskInput && !feedbackOwned && !socialOwned && !feedback.Draft.Open
                && !(socialPanel?.OwnsInput ?? false) && !(stationUI != null && stationUI.Open)
                && !(mmoPanel != null && mmoPanel.Open) && !(starMap != null && starMap.Open)
                && !freecam.Active && !boardAtFrameStart && !humanBoards.Opened
                && !(salvageView?.Open ?? false) && !tutorialInputOwned
                && game.Sector != "tut" && !CompetitiveMatchState.Arena(game.Sector);
            bool canAutoOpenDock = !SmokeMode && FlightControlsReady && game.Welcomed && game.Playing
                && !game.Fatal && game.LocalAlive && !accountNeedsNaming && !menu
                && !SettingsOpen && !riskInput && !feedbackOwned && !socialOwned && !feedback.Draft.Open
                && !(socialPanel?.OwnsInput ?? false) && !(mmoPanel != null && mmoPanel.Open)
                && !(starMap != null && starMap.Open) && !boardAtFrameStart && !humanBoards.Opened
                && !(salvageView?.Open ?? false) && !tutorialInputOwned
                && game.Sector != "tut" && !CompetitiveMatchState.Arena(game.Sector);
            pilotGuide?.TickTriggers(SmokeMode, canAutoOpenBriefing, game.Docked, canAutoOpenDock);
            bool dockedOverlay = menu || menuAtFrameStart || SettingsOpen || riskInput || feedbackOwned
                || socialOwned || feedback.Draft.Open || (socialPanel?.OwnsInput ?? false)
                || (stationUI != null && stationUI.Open) || boardAtFrameStart || humanBoards.Opened
                || (salvageView?.Open ?? false) || tutorialInputOwned
                || (pilotGuide != null && pilotGuide.Open);
            if (!game.Docked)
            {
                dockedFreecamDismissed = false;
                if (dockedFreecam)
                {
                    freecam.Stop();
                    dockedFreecam = false;
                    ResetInput();
                }
            }
            else if (dockedOverlay)
            {
                if (dockedFreecam)
                {
                    freecam.Stop();
                    dockedFreecam = false;
                    ResetInput();
                }
            }
            else if (!freecam.Active && !freecamFrameOwned && !dockedFreecamDismissed
                && !SmokeMode && focused && !appPaused && gearDown && FreecamAdmission)
            {
                var dockState = game.Predictor.State;
                if (freecam.Start(true, visualReady ? visual : dockState.Position,
                    dockState.Rotation, dockState.Radius, game.Generation, game.WorldEpoch,
                    game.MatchMid, game.Predictor.Spawn, game.Sector))
                {
                    dockedFreecam = true;
                    socialPanel?.Retire();
                    mmoPanel?.Close();
                    starMap?.Close();
                    pilotGuide?.CloseAll();
                    if (Cursor.lockState == CursorLockMode.Locked) Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                    ResetInput();
                    game.SkillEdges.Clear();
                }
            }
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
                && !feedbackOwned
                && !socialOwned
                && !feedback.Draft.Open
                && !(socialPanel?.OwnsInput ?? false)
                && (stationUI == null || !stationUI.Open)
                && !freecam.Active
                && !freecamFrameOwned
                && !tutorialInputOwned
                && !(pilotGuide != null && pilotGuide.Open);
            // Original act('board') is a held mapped action: Tab / unchorded
            // View by default. Recheck scope at OnGUI; no gameplay input is sent.
            matchScoreboard.Capture(game,
                flightInput.Held("board", k, Mouse.current) || flightInput.PadHeld("board", pad),
                focused && !appPaused && !busy,
                menu || menuAtFrameStart || SettingsOpen || riskInput || feedbackOwned || socialOwned
                    || feedback.Draft.Open || freecam.Active || freecamFrameOwned || hostFailed || game.Fatal
                    || (socialPanel?.OwnsInput ?? false) || (stationUI != null && stationUI.Open),
                FlightControlsReady);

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
            bool freeFlightSector = IsFreeFlightSector(game.Sector);
            bool inHub = game.Sector == "hub";
            if (!freeFlightSector || inHub)
            {
                toolMode = false;
                fishingToolMode = false;
            }
            // Source KeyT / pad mode intent; overlays and loss of admission never toggle.
            bool toolChanged = false;
            if (nativeMiningRequested && enabled && game.MiningSupported && freeFlightSector && !inHub
                && ((flightInput.Pressed("mode", k, Mouse.current))
                    || (flightInput.PadPressed("mode", pad))))
            {
                toolMode = !toolMode;
                miningView?.Retire();
                toolChanged = true;
            }
            if (sectorNotices != null && sectorNotices.Tick(game, CockpitToolMode() != 0)) { toolMode = false; fishingToolMode = false; miningView?.Retire(); } // RIM-PARITY hook 3/3
            bool liveFlightCapture = pointerCaptureAllowed && !SmokeMode && enabled && game.Playing
                && !game.Death.Show && !IsOverlayOpen && focused && !appPaused
                && !freecam.Active && !TutorialCompletionOwnsInput && !preMatchLoadout;
            if (liveFlightCapture)
            {
                if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame
                    && Cursor.lockState != CursorLockMode.Locked
                    && GUIUtility.hotControl == 0
                    && !ClickingOverHudOffer(Mouse.current))
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
            else
            {
                if (!enabled && !freecam.Active)
                    ResetOverlayInput();
                ReleasePointerCapture();
            }
            // Free-flight collection only; Game.Step/prediction, positive-seq ACK drain,
            // sector readiness, risk, UI, authority and engine m/s hooks stay unchanged.
            FreeFlightCommandAxes axes = flightInput.Poll(
                enabled || freecam.Active,
                !enabled && !freecam.Active,
                (focused || SmokeMode) && !appPaused,
                Screen.width,
                Screen.height,
                (enabled || freecam.Active) && Cursor.lockState == CursorLockMode.Locked
            );
            if (flightInput.PointerLockReleased)
            {
                if (liveFlightCapture || freecam.Active)
                {
                    // Browser pointerlockchange releases on a formerly locked exit.
                    if (freecam.Active) { freecam.Stop(); dockedFreecam = false; ResetInput(); }
                    menu = true;
                    enabled = false;
                    targetAdapter?.Suspend();
                    axes = default(FreeFlightCommandAxes);
                }
                ReleasePointerCapture();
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
            if (nativeFishingRequested && enabled && game.FishingScopeCurrent() && freeFlightSector && !inHub
                && ((flightInput.Pressed("mode", k, Mouse.current))
                    || (flightInput.PadPressed("mode", pad))))
            {
                fishingToolMode = !fishingToolMode;
                if (!fishingToolMode) game.FishingRequest("fishx");
                toolChanged = true;
            }
            if (toolChanged) ToolModeMessage(); // live toggleMode: one message per key press
            // Source Hack action on H / D-pad Down first resolves a Peachskip
            // offer, then a discovered pocket. These remain Node requests only.
            if (enabled && ((flightInput.Pressed("hack", k, Mouse.current))
                || (flightInput.PadPressed("hack", pad))))
            {
                if (nativeFishingRequested && game.FishingScopeCurrent())
                {
                    if (game.Fishing.OfferedTag.HasValue)
                        game.FishingRequest("fishTag", game.Fishing.OfferedTag.Value);
                    else if (game.Fishing.PocketTag.HasValue)
                        game.FishingRequest("fishMark", game.Fishing.PocketTag.Value);
                    else if (nativeSalvageRequested && game.SalvageScopeCurrent())
                        game.TryHackWreck(); // Peachskip retains first refusal.
                }
                else if (nativeSalvageRequested && game.SalvageScopeCurrent())
                    game.TryHackWreck();
            }
            bool ctrlHeld = (k?.leftCtrlKey.isPressed ?? false) || (k?.rightCtrlKey.isPressed ?? false);
            bool wheelFlightOrFreecam = (enabled || freecam.Active)
                && !hackModal
                && !menu
                && !SettingsOpen
                && !riskInput
                && !feedbackOwned
                && !socialOwned
                && !feedback.Draft.Open
                && !(socialPanel?.OwnsInput ?? false)
                && (stationUI == null || !stationUI.Open)
                && !tutorialInputOwned
                && !boardAtFrameStart
                && !humanBoards.Opened
                && (focused || SmokeMode)
                && !appPaused;
            if (ctrlHeld)
            {
                int fovNotches = wheelFlightOrFreecam ? flightInput.ConsumeWheelNotches() : 0;
                flightInput.DiscardWheels();
                if (fovNotches != 0)
                    settings.AdjustFov(fovNotches * 2);
            }
            if (hackModal)
                ResetInput(); // _partB.js G.hack: hacking holds the ship still (P.thr = 0)
            else if (!enabled && !freecam.Active)
                ResetOverlayInput(); // _partB.js G.released: neutralize steering/fire without braking or clearing cruise throttle
            else if (freecam.Active)
            {
                if (!ctrlHeld)
                {
                    int zoomNotches = flightInput.ConsumeWheelNotches();
                    if (zoomNotches != 0)
                        freecam.Zoom(zoomNotches);
                }
                throttleInput.Reset(); // _freecam.js P.thr=0: discard accumulated wheel, not a ship command
                throttle = 0;
                flightInput.DiscardWheels();
                game.SkillEdges.Clear();
            }
            else if (!ctrlHeld && flightInput.WheelEvent)
                flightInput.ApplyWheels(throttleInput);
            float yaw = enabled ? (float)axes.Yaw : 0f,
                pitch = enabled ? (float)axes.Pitch : 0f,
                roll = enabled ? (float)axes.Roll : 0f,
                strafe = enabled ? (float)axes.Strafe : 0f,
                lift = enabled ? (float)axes.Lift : 0f;
            bool boost = enabled && axes.Boost,
                brake = freecam.Active || (enabled && axes.Brake);
            bool upPress = enabled && axes.UpPress,
                downPress = enabled && axes.DownPress;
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
            // Held boost + air brake both go to the server: it times the engine overload. The shared
            // flight step already gives no boost thrust while braking.
            if (!enabled)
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
                enabled && game.CombatFireSupported && !inHub,
                predicted.Rotation,
                game.ShotMilliseconds(Time.realtimeSinceStartupAsDouble)
            );
            // Corrected 1.6 fishing mode never degrades to weapon fire. The 1.7
            // mining discriminator is independent: a supported laser may use
            // either slot; an admitted rig uses primary fishing only.
            bool fishingMode = !inHub && nativeFishingRequested && fishingToolMode;
            bool miningMode = !inHub && nativeMiningRequested && toolMode;
            bool miningContext = miningMode && game.MiningInputAllowed;
            cmd.FirePrimary = !inHub && fire.Primary;
            cmd.FireSecondary = !inHub && fire.Secondary;
            cmd = NativeFishingState.ModeCommand(cmd, fishingMode && !miningContext,
                !inHub && enabled && game.FishingInputAllowed);
            if (miningMode)
            {
                bool miningHeld = enabled && miningContext && (fire.Primary || fire.Secondary);
                cmd.MiningTool = miningHeld;
                if (!miningHeld && !cmd.FishingTool)
                    cmd.FirePrimary = cmd.FireSecondary = false;
            }
            if (inHub)
            {
                cmd.FirePrimary = false;
                cmd.FireSecondary = false;
                cmd.MiningTool = false;
                cmd.FishingTool = false;
            }
            cmd.FireAimPrimary = fire.AimPrimary;
            cmd.FireAimSecondary = fire.AimSecondary;
            cmd.FireTimeMs = fire.ClientMilliseconds;
            if (freecam.Active || freecamFrameOwned)
                cmd = SourceFreecam.Neutral(engineOff, gearDown); // before LAST command and every Game.Step
            LastCommand = cmd;
            accumulator += dt;
            var skillCommandGame=game;
            try { view.PrepareOwnSkillFeedbackFrame(skillCommandGame); } // previous completed visual, all fixed steps
            catch (Exception) { skillCommandGame.EndOwnSkillFeedbackFrame(); } // UNKNOWN never vetoes flight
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
                    if (game.Sector == "hub")
                    {
                        double srvMs = game.ServerMilliseconds(Time.realtimeSinceStartupAsDouble);
                        double hubSec = srvMs / 1000.0;
                        CockpitDockGuidance.HubClockSeconds = hubSec;
                        game.World.SyncHubDiscs(hubSec);
                    }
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
            finally { skillCommandGame.EndOwnSkillFeedbackFrame(); }
            var state = game.Predictor.State;
            V3 target = state.Position;
            if (game.Sector == "hub" && (state.Parked || game.Docked)
                && state.DockDiscIndex >= 0 && state.DockDiscIndex < CockpitDockGuidance.DiscCount)
            {
                // Evaluate docked ship on the exact same server clock as NativeHubMegastructure.Tick(seconds)
                // so the orbiting docking platter never slips or rubber-bands underneath the docked ship.
                double drawSrvMs = game.ServerMilliseconds(remoteFrameSeconds);
                double drawHubSec = drawSrvMs / 1000.0;
                CockpitDockGuidance.DiscPosition(state.DockDiscIndex, drawHubSec, out double dx, out double dy, out double dz);
                double desiredY = dy + state.LandingHeight;
                double visY = visualReady ? visual.Y + (desiredY - visual.Y) * (1 - Math.Exp(-Time.unscaledDeltaTime * 10)) : desiredY;
                if (Math.Abs(visY - desiredY) > 12) visY = desiredY;
                visual = new V3(dx + state.DockOffsetX, visY, dz + state.DockOffsetZ);
                visualReady = true;
            }
            else if (!visualReady || (target - visual).Length > 25)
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
                    AdvanceFreecam(Time.unscaledDeltaTime, k, pad, visualReady ? visual : state.Position);
                // Continue scheduling geometry before readiness; WorldView applies a
                // death camera BEFORE dependent FX/cockpit/previous-camera capture.
                view.Draw(game, visual, remoteFrameSeconds); // Core uses unrounded srvNow()-130, not ShotMilliseconds.
                try { zoneLandmarks?.Tick(game, game.Sector, game.WvwState, game.MetaEventState, Time.unscaledDeltaTime); }
                catch (Exception) { } // cosmetic only; never fail WorldView or gameplay
                try { zoneAtmosphere?.Tick(game.Sector, view.FlightCamera, Time.unscaledDeltaTime); }
                catch (Exception) { } // cosmetic only; never fail WorldView or gameplay
                DrawAcceptedEffects();
                if (nativeSalvageRequested) salvageView?.Draw(game, view);
                if (nativeFishingRequested) fishingView.Draw(game, view, visual, remoteFrameSeconds);
                if (nativeFishingRequested) peachskipView?.Draw(game, view);
                // Optional visuals cannot make WorldView or gameplay fail on GPU/shader errors.
                DrawFishingParticles(Time.unscaledDeltaTime);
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
                Debug.LogException(e);
                FailHost("World presentation failed: " + e.Message);
                ReleasePointerCapture();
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
            // Same captured frame time as WorldView.TryRemotePose; never infer throttle.
            // Wire-frame predicted position and rotation are kept right-handed.
            nearbyEngines?.Sync(game, remoteFrameSeconds, state.Position, state.Rotation, EngineBusMuted);
            metrics.SetNetwork(session.BytesReceived, session.BytesSent, game.Predictor.Correction);
        }

        bool FreecamAdmission => FlightControlsReady && game.LocalAlive && !game.Fatal
            && game.Playing && game.World.Ready && game.Sector != "tut"
            && !(game.Matches.InMatch && game.Matches.Countdown > 0)
            && !(salvageView?.Open ?? false) && !(riskPanel?.OwnsInput ?? false)
            && !humanBoards.Opened && !(socialPanel?.OwnsInput ?? false);

        bool HandleFreecam(Keyboard k, Gamepad pad, bool services, bool settingsOpen, bool risk, bool hackModal, bool boardsOpen)
        {
            if (freecam.Active && (!FreecamAdmission || !freecam.SameScope(game.Generation,
                game.WorldEpoch, game.MatchMid, game.Predictor.Spawn, game.Sector)))
            {
                freecam.Stop(); dockedFreecam = false; ResetInput(); // source sector/death/reconnect exit: no menu
                return true;
            }
            if (!focused || appPaused || services || settingsOpen || risk || hackModal || boardsOpen) return false;
            var mouse = Mouse.current;
            bool mappedMouse = settings.Input.Key(settings.Input.Index("freecam")).StartsWith("Mouse", StringComparison.Ordinal);
            // Source mousedown only accepts canvas/HUD, not a menu or the freecam exit panel.
            var mousePos = mouse != null ? mouse.position.ReadValue() : default;
            float freecamCardRight = 12f + Mathf.Min(Mathf.Max(0f, Screen.width - 24f), 790f);
            float freecamCardTop = Mathf.Max(12f, Screen.height - 122f);
            float freecamCardMinY = Screen.height - (freecamCardTop + 112f);
            float freecamCardMaxY = Screen.height - freecamCardTop;
            bool overFreecamPanel = freecam.Active && mouse != null
                && mousePos.x >= 12f && mousePos.x <= freecamCardRight
                && mousePos.y >= freecamCardMinY && mousePos.y <= freecamCardMaxY;
            bool toggle = (flightInput.Pressed("freecam", k, mouse)
                && (!mappedMouse || (!menu && !overFreecamPanel))
                && (mappedMouse || (!(k?.ctrlKey.isPressed ?? false) && !(k?.altKey.isPressed ?? false)
                    && !(k?.leftMetaKey.isPressed ?? false) && !(k?.rightMetaKey.isPressed ?? false))))
                || flightInput.PadPressed("freecam", pad);
            if (freecam.Active)
            {
                if (toggle) // toggleFreecam -> takeStick(false): return to flight, NOT menu
                {
                    if (dockedFreecam) dockedFreecamDismissed = true;
                    dockedFreecam = false;
                    freecam.Stop(); menu = false; ResetInput(); game.SkillEdges.Clear();
                    return true;
                }
                if ((k?.escapeKey.wasPressedThisFrame ?? false)
                    || flightInput.Pressed("menu", k, mouse)
                    || flightInput.PadPressed("menu", pad)
                    || flightInput.PhysicalStartPressed(pad))
                {
                    dockedFreecam = false;
                    freecam.Stop(); menu = true; menuFocusRequested = true;
                    ResetInput(); game.SkillEdges.Clear();
                    return true;
                }
                return false;
            }
            if (!toggle || !FreecamAdmission || (GUIUtility.keyboardControl != 0 && (!menu || menuTextFocused))) return false;
            var state = game.Predictor.State;
            if (!freecam.Start(true, visualReady ? visual : state.Position, state.Rotation, state.Radius,
                game.Generation, game.WorldEpoch, game.MatchMid, game.Predictor.Spawn, game.Sector)) return false;
            dockedFreecam = false;
            socialPanel?.Retire();
            mmoPanel?.Close(); // held board must not persist under the exclusive camera
            starMap?.Close();
            pilotGuide?.CloseAll();
            // The source unlocks on entry. The native host never acquires a lock here.
            if (Cursor.lockState == CursorLockMode.Locked) Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            menu = false; ResetInput(); game.SkillEdges.Clear();
            return true;
        }

        void AdvanceFreecam(double dt, Keyboard k, Gamepad pad, V3 shipPosition)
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
            double rx = 0, ry = 0;
            if (pad != null && flightInput.PadInputReady)
            {
                flightInput.FreecamSticks(pad, out var left, out var right);
                var b = options.PadSwap ? left : right;
                SourceFreecam.Dead(b.x, -b.y, options.PadDeadzone, out rx, out ry);
            }
            // _partC.js frame dt = min(.05, raw seconds) || .016; not the host's .1 flight cap.
            double cameraDt = Math.Min(.05, dt);
            if (cameraDt <= 0) cameraDt = .016;
            freecam.Update(shipPosition, cameraDt, rx, ry, options.PadSensitivity, options.PadInvert);
        }

        bool HumanBoardAvailable => session != null && session.Connected && game != null
            && game.Generation == session.Generation && !game.Fatal && !hostFailed && !busy;

        void OpenHumanBoard()
        {
            if (session == null || !session.Connected || game == null ||
                game.Generation != session.Generation || game.Fatal || hostFailed || feedback.Draft.Open
                || !menu || busy || SettingsOpen || (stationUI?.Open ?? false)
                || (riskPanel?.OwnsInput ?? false) || (socialPanel?.OwnsInput ?? false))
                return;
            // Session already validated this exact loopback game endpoint at sign-in.
            humanBoards.Open(new Uri(endpoint), game.PilotId, session, session.Generation,
                Time.realtimeSinceStartupAsDouble);
            menu = true; ResetOverlayInput();
        }

        void Reconnect()
        {
            view?.RetireOwnSkillFeedback(); outsideMatchMenu=false; stayInMenuOnNextHubMatch = false;
            humanBoards.Close();
            feedback.Close();
            freecam.Stop();
            dockedFreecam = dockedFreecamDismissed = false;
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
            nearbyEngines?.ApplyMix(EngineBusMuted);
            view?.SetSkillAudioBus(EngineBusMuted);
            skillRemoteEffects?.SetBus(EngineBusMuted);
            combatSfx?.SetBus(EngineBusMuted);
            uiNoticeAudio?.SetBus(EngineBusMuted);
            fishingAudio?.SetBus(EngineBusMuted);
            fishingNoticeAudio?.SetBus(EngineBusMuted);
            try { harvestFeedback?.SetBus(EngineBusMuted); }
            catch (Exception) { harvestFeedback?.Retire(); harvestFeedback = null; }
            SyncFishingPresentation();
        }

        // Subscribe only to this Game's existing validated fishing state. The callbacks
        // run synchronously inside accepted Game.Pump; they never dispatch raw e/packet
        // data or reconstruct an old generation from the prior frame.
        void BindFishingPresentation(Game accepted)
        {
            UnbindFishingPresentation();
            if (!nativeFishingRequested || accepted == null) return;
            fishingPresentationGame = accepted;
            fishingPresentationOwner = accepted.Fishing;
            fishingPresentationOwner.PhaseAccepted += OnFishingPhase;
            fishingPresentationOwner.CatchAccepted += OnFishingCatch;
            fishingPresentationOwner.PublicAccepted += OnFishingPublic;
        }

        void RetireFishingPresentation()
        {
            fishingAudio?.Retire();
            fishingNoticeAudio?.Retire();
            fishingParticles?.Retire();
            fishingEventOrdinal = 0;
        }

        void UnbindFishingPresentation()
        {
            if (fishingPresentationOwner != null)
            {
                fishingPresentationOwner.PhaseAccepted -= OnFishingPhase;
                fishingPresentationOwner.CatchAccepted -= OnFishingCatch;
                fishingPresentationOwner.PublicAccepted -= OnFishingPublic;
            }
            fishingPresentationOwner = null;
            fishingPresentationGame = null;
            RetireFishingPresentation();
        }

        bool TryFishingScope(out FishingAudioScope scope)
        {
            scope = default;
            if (!nativeFishingRequested || game == null || session == null || hostFailed || game.Fatal
                || !ReferenceEquals(game, fishingPresentationGame)
                || !ReferenceEquals(game.Fishing, fishingPresentationOwner)
                || !ReferenceEquals(session, game.Session) || !game.FishingScopeCurrent()) return false;
            scope = new FishingAudioScope(game.Generation, game.WorldEpoch, game.MatchMid, game.Predictor.Spawn);
            return scope.Valid;
        }

        void SyncFishingPresentation()
        {
            if (!TryFishingScope(out var scope)) { RetireFishingPresentation(); return; }
            fishingAudio?.SetCurrent(scope);
            fishingNoticeAudio?.SetCurrent(new NoticeScope(scope.Generation, scope.WorldEpoch,
                scope.MatchMid, scope.Spawn));
            fishingParticles?.Bind(new FishingEventParticlePolicy.Scope(scope.Generation,
                scope.WorldEpoch, scope.MatchMid, scope.Spawn));
        }

        void OnFishingPhase(NativeFishingState.PhaseFact fact)
        {
            if (!TryFishingScope(out var scope) || fishingAudio == null) return;
            fishingReceiveSeconds = Time.realtimeSinceStartupAsDouble; // receive callback, not Pump-frame clock
            fishingAudio.AcceptedPhase(new FishingAudioStateFact(scope, fact.BeforeKnown,
                ToAudioPhase(fact.Before), fact.AfterKnown, ToAudioPhase(fact.After), fact.Reason),
                scope, fishingReceiveSeconds, EngineBusMuted);
        }

        static FishingAudioPhase? ToAudioPhase(FishingPhase? phase)
        {
            return phase.HasValue ? (FishingAudioPhase?)(FishingAudioPhase)phase.Value : null;
        }

        void OnFishingCatch(NativeFishingState.CatchFact fact)
        {
            if (!TryFishingScope(out var scope) || fishingAudio == null) return;
            fishingReceiveSeconds = Time.realtimeSinceStartupAsDouble;
            fishingAudio.AcceptedCatch(new FishingAudioCatchFact(scope, fact.Species, fact.Count,
                fact.Rarity, fact.Junk), scope, fishingReceiveSeconds, EngineBusMuted);
        }

        void OnFishingSharedSound(FishingSharedSound sound, FishingAudioScope issued)
        {
            if (!TryFishingScope(out var current) || !issued.Equals(current)) return;
            bool muted = EngineBusMuted;
            if (sound == FishingSharedSound.Kill)
            {
                if (combatSfx == null || view?.FlightCamera == null) return;
                combatSfx.SetBus(muted);
                combatSfx.Play(Qub3.Native.AudioPreview.CombatSound.Kill, null,
                    view.FlightCamera.transform.position, fishingReceiveSeconds, muted, true);
                return;
            }
            if (fishingNoticeAudio == null) return;
            var key = sound == FishingSharedSound.Locked ? NoticeSound.Locked
                : sound == FishingSharedSound.Ui ? NoticeSound.Ui : NoticeSound.Cap;
            var scope = new NoticeScope(issued.Generation, issued.WorldEpoch, issued.MatchMid, issued.Spawn);
            fishingNoticeAudio.PlaySound(key, scope, scope, fishingReceiveSeconds, muted);
        }

        void OnFishingPublic(NativeFishingState.PublicFact fact)
        {
            if (!TryFishingScope(out var scope) || fishingParticles == null) return;
            fishingReceiveSeconds = Time.realtimeSinceStartupAsDouble;
            var issued = new FishingEventParticlePolicy.Scope(scope.Generation, scope.WorldEpoch,
                scope.MatchMid, scope.Spawn);
            fishingParticles.Bind(issued);
            long ordinal = ++fishingEventOrdinal; // accepted callback order, no raw dispatch
            if (fact.Splash)
            {
                bool same = fact.AdmittedActor && fact.SameLineOwner
                    && game.Ships.TryGetValue(fact.ActorId, out var ship)
                    && ReferenceEquals(ship, fact.Actor)
                    && ship.ScopeGeneration == scope.Generation && ship.ScopeWorldEpoch == scope.WorldEpoch
                    && ship.ScopeMid == scope.MatchMid && ship.ScopeSpawn >= 0
                    && (fact.ActorId != game.You || ship.ScopeSpawn == scope.Spawn);
                fishingParticles.EmitSplash(issued, ordinal, true, same, same, fact.Hook, fact.Strong);
                // HUD-TUTORIAL hook: source sfx('splash') (own unattenuated, remote by camera distance).
                if (fishingNoticeAudio != null && view?.FlightCamera != null)
                {
                    var ns = new NoticeScope(scope.Generation, scope.WorldEpoch, scope.MatchMid, scope.Spawn);
                    Vector3? at = fact.ActorId != game.You && fact.Hook.HasValue ? view.Relative(fact.Hook.Value) : (Vector3?)null;
                    fishingNoticeAudio.PlaySplash(ns, ns, at, view.FlightCamera.transform.position,
                        fishingReceiveSeconds, EngineBusMuted);
                }
            }
            else fishingParticles.EmitCatch(issued, ordinal, true, fact.Species, fact.Point);
        }

        void DrawFishingParticles(double dt)
        {
            if (fishingParticles == null) return;
            bool current = TryFishingScope(out var scope)
                && ReferenceEquals(builtWorld, game.World) && builtWorldEpoch == scope.WorldEpoch;
            try
            {
                fishingParticles.Draw(dt, current, new V3(view.OriginX, view.OriginY, view.OriginZ));
            }
            catch (Exception)
            {
                fishingParticles.Dispose();
                fishingParticles = null; // optional renderer cannot fail the whole world
            }
        }

        // Game.Pump invokes this only after Combat.Accept has admitted a record.
        // Keep the original event array on the main thread; no speculative client fire.
        void OnRemoteEventForSkills(JArray e)
        {
            var fx = GetComponent<NativeSkillRemoteEffects>();
            if (fx == null) return;
            try { fx.Offer(e); } catch (Exception) { } // cosmetic only; never break packet handling
        }

        void BindCombatAudio(Game current)
        {
            if (ReferenceEquals(current, combatAudioGame)) return;
            if (combatAudioGame != null) combatAudioGame.OwnGunCommandAccepted -= OnOwnGunCommandAccepted;
            combatAudioGame = current;
            if (combatAudioGame != null) combatAudioGame.OwnGunCommandAccepted += OnOwnGunCommandAccepted;
        }

        static bool TryWeaponCombatSound(string weaponKey, out Qub3.Native.AudioPreview.CombatSound sound)
        {
            switch (weaponKey)
            {
                case "laser":
                case "medbeam": sound = Qub3.Native.AudioPreview.CombatSound.Laser; return true;
                case "kinetic":
                case "flak":
                case "gatling": sound = Qub3.Native.AudioPreview.CombatSound.Kinetic; return true;
                case "rocket":
                case "plasma": sound = Qub3.Native.AudioPreview.CombatSound.Rocket; return true;
                case "mag":
                case "arc": sound = Qub3.Native.AudioPreview.CombatSound.Mag; return true;
                default: sound = default; return false;
            }
        }

        void OnOwnGunCommandAccepted(Game.OwnGunCommandVisual record)
        {
            if (combatSfx == null || game == null || record == null || !ReferenceEquals(game, combatAudioGame)
                || !record.Current(game) || !game.CombatFireSupported || view?.FlightCamera == null)
                return;
            var camera = view.FlightCamera.transform.position;
            bool busMuted = EngineBusMuted;
            combatSfx.SetBus(busMuted);
            if (record.Primary.Result == OwnGunVisualState.Decision.Fired
                && TryWeaponCombatSound(record.Primary.WeaponKey, out var primarySound))
                combatSfx.Play(primarySound, null, camera, AudioSettings.dspTime, busMuted, true);
            if (record.Secondary.Result == OwnGunVisualState.Decision.Fired
                && TryWeaponCombatSound(record.Secondary.WeaponKey, out var secondarySound))
                combatSfx.Play(secondarySound, null, camera, AudioSettings.dspTime, busMuted, true);
        }

        void OnCombatSound(JArray e)
        {
            if (combatSfx == null || game == null || !game.Playing || !game.World.Ready
                || game.Fatal || !game.Session.Connected || game.Generation != game.Session.Generation
                || !game.CombatFireSupported || view?.FlightCamera == null) return;
            if ((string)e[0] == "tf")
            {
                var from = (JArray)e[2]; // already validated by CombatPresentation.Vec
                combatSfx.SetBus(EngineBusMuted);
                combatSfx.Play(Qub3.Native.AudioPreview.CombatSound.Laser,
                    view.Relative(new V3((double)from[0], (double)from[1], (double)from[2])),
                    view.FlightCamera.transform.position, AudioSettings.dspTime, EngineBusMuted, false);
                return;
            }
            int id = (int)e[1]; // already checked by CombatPresentation.Id
            if (!game.Ships.TryGetValue(id, out var ship)) return;
            bool own = id == game.You;
            if (own && (!game.LocalAlive || game.OwnGun.Known)) return;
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

        // This receive lease is checked again immediately after Pump, before haptics.
        // Never keep prior-world voices, flashes or particles after left/death/reload.
        bool AcceptedEffectsCurrent => game != null && session != null && !hostFailed
            && !game.Fatal && game.Playing && game.World != null && game.World.StrictSector
            && game.World.Ready && game.Session.Connected && ReferenceEquals(game.Session, session)
            && game.Generation == session.Generation && game.MatchMid >= 0
            && game.World.Edits.Ready && game.World.Edits.WorldEpoch == game.WorldEpoch
            && game.World.Edits.MatchId == game.MatchMid;
        World acceptedEffectsWorld;
        int acceptedEffectsGeneration = -1, acceptedEffectsMid = -1, acceptedEffectsSpawn = -1;
        long acceptedEffectsEpoch = -1;
        void RetireAcceptedEffects()
        {
            harvestFeedback?.Retire();
            contacts.Clear();
            acceptedEffectsWorld = null;
            acceptedEffectsGeneration = acceptedEffectsMid = acceptedEffectsSpawn = -1;
            acceptedEffectsEpoch = -1;
        }
        void SyncAcceptedEffects()
        {
            if (!AcceptedEffectsCurrent || !ReferenceEquals(acceptedEffectsWorld, game.World)
                || acceptedEffectsGeneration != game.Generation || acceptedEffectsEpoch != game.WorldEpoch
                || acceptedEffectsMid != game.MatchMid || acceptedEffectsSpawn != game.Predictor.Spawn
                || !game.LocalAlive)
                RetireAcceptedEffects();
            if (AcceptedEffectsCurrent && game.LocalAlive)
            {
                acceptedEffectsWorld = game.World;
                acceptedEffectsGeneration = game.Generation;
                acceptedEffectsEpoch = game.WorldEpoch;
                acceptedEffectsMid = game.MatchMid;
                acceptedEffectsSpawn = game.Predictor.Spawn;
            }
        }
        void DrawAcceptedEffects()
        {
            if (!AcceptedEffectsCurrent || view?.FlightCamera == null) return;
            try
            {
                harvestFeedback?.Draw(game, view, Time.unscaledDeltaTime);
            }
            catch (Exception) { harvestFeedback?.Retire(); harvestFeedback = null; }
            try
            {
                contactView?.Draw(Time.realtimeSinceStartupAsDouble,
                    view.FlightCamera.transform.rotation, view);
            }
            catch (Exception) { contacts.Clear(); contactView?.Dispose(); contactView = null; }
        }
        void OnMiningHarvestAccepted(MiningHarvestCut cut)
        {
            if (!nativeMiningRequested || harvestFeedback == null || !AcceptedEffectsCurrent
                || !ReferenceEquals(cut.WorldIdentity, game.World)) return;
            // Bind/retire BEFORE admission, so the post-Pump sync does not clear
            // a fresh cut that arrived with this world's first ready frame.
            SyncAcceptedEffects();
            try
            {
                harvestFeedback.Accept(cut, game,
                    settings != null && settings.Model.VisualQuality == NativeVisualQuality.Low,
                    AudioSettings.dspTime, EngineBusMuted);
            }
            catch (Exception) { harvestFeedback?.Retire(); harvestFeedback = null; }
        }
        void OnProjectileBlastAccepted(Game.AcceptedProjectileBlast blast)
        {
            if (contactView == null || !AcceptedEffectsCurrent
                || !ReferenceEquals(blast.WorldIdentity, game.World)
                || blast.Generation != game.Generation || blast.Epoch != game.WorldEpoch
                || blast.Mid != game.MatchMid) return;
            SyncAcceptedEffects(); // first accepted blast establishes its live presentation scope
            var quality = settings?.Model.VisualQuality ?? NativeVisualQuality.High;
            try { contacts.Blast(blast.Point, blast.Radius, Time.realtimeSinceStartupAsDouble,
                quality == NativeVisualQuality.Low ? ContactQuality.Low
                : quality == NativeVisualQuality.Medium ? ContactQuality.Medium : ContactQuality.High); }
            catch (Exception) { contacts.Clear(); contactView?.Dispose(); contactView = null; }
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
            if (!focus && freecam.Active)
            {
                if (!dockedFreecam) menu = true;
                freecam.Stop();
                dockedFreecam = false;
            }
            focused = focus;
            ApplyAudioPolicy();
            ApplyHapticPolicy();
            if (!focus)
            {
                game?.SkillEdges.Clear();
                ResetInput();
                ReleasePointerCapture();
                engineOff = false;
            }
        }

        void OnApplicationPause(bool pause)
        {
            if (pause && freecam.Active)
            {
                if (!dockedFreecam) menu = true;
                freecam.Stop();
                dockedFreecam = false;
            }
            appPaused = pause;
            ApplyHapticPolicy();
            if (pause)
            {
                game?.SkillEdges.Clear();
                ResetInput();
                ReleasePointerCapture();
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
        int themeRevision = -1;
        readonly System.Collections.Generic.List<Texture2D> appThemeTextures =
            new System.Collections.Generic.List<Texture2D>();
        static Color Teal => NativeUiTheme.Accent;
        static Color Muted => NativeUiTheme.InkDim;

        Texture2D BuildAppFramedTexture(Color fill, Color border)
        {
            const int size = 8;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    texture.SetPixel(x, y, x == 0 || x == size - 1 || y == 0 || y == size - 1 ? border : fill);
            texture.Apply();
            appThemeTextures.Add(texture);
            return texture;
        }

        void ReleaseAppThemeTextures()
        {
            for (int i = 0; i < appThemeTextures.Count; i++)
            {
                if (appThemeTextures[i] == null) continue;
                if (Application.isPlaying) Destroy(appThemeTextures[i]);
                else DestroyImmediate(appThemeTextures[i]);
            }
            appThemeTextures.Clear();
        }

        void Panel(Rect rect) => NativeMenuSkin.Panel(rect);

        void MeasureMenuSelection(int index)
        {
            if (selected == index && Event.current.type == EventType.Repaint)
            {
                menuSelectionRect = GUILayoutUtility.GetLastRect();
                menuSelectionMeasured = true;
            }
        }

        void NeutralizeFeedbackInput()
        {
            freecam.Stop();
            dockedFreecam = false;
            game?.SkillEdges.Clear();
            targetAdapter?.Suspend();
            if (game == null || !game.Playing || hostFailed)
            {
                ResetInput();
                sound.SetFlight(0, false);
                nearbyEngines?.RetireAll();
            }
            else
                ResetOverlayInput();
        }

        void OpenFeedback()
        {
            if (!menu || busy || session == null || !session.Connected || game == null
                || game.Fatal || hostFailed || SettingsOpen || (stationUI?.Open ?? false)
                || (riskPanel?.OwnsInput ?? false) || (socialPanel?.OwnsInput ?? false)) return;
            feedback.Show();
            NeutralizeFeedbackInput();
        }

        void OpenJourneyWorkshop()
        {
            if (firstOuting == null || !firstOuting.WorkshopAction(game) || !FlightControlsReady) return;
            var card = FirstOutingGuide.From(game.Station.GuideProfile, game.Sector);
            int subTab = card?.Tab == "equip" ? 1 : card?.Tab == "refine" ? 2 : 0;
            CloseMenu();
            stationUI.ShowWorkshopTab(subTab); // Native Workshop page; no transaction or local reward.
            if (!stationUI.Open) menu = true;
        }

        void DrawSectorPreloadStatus()
        {
            if (SectorArtPreloadReady) return;
            string message = SectorArtPreloadError ?? ("Preparing local sector art "
                + SectorArtPreloadCompleted + " / " + SectorArtPreloadTotal);
            var style = NativeFonts.ForText(small, message);
            float width = Mathf.Min(460f, Mathf.Max(0f, Screen.width - 32f));
            GUI.Label(new Rect((Screen.width - width) * .5f, Screen.height - 32f,
                width, 24f), message, style);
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
            if (StudioOwnsInput)
            {
                DrawPilotStudio();
                return;
            }
            // Overlay owns all UI while open: do not draw flight HUD or world labels over services.
            if (stationUI != null && stationUI.Open)
            {
                settings.ClosePanel();
                return;
            }
            if (humanBoards.Opened) { humanBoards.Draw(); return; }
            if (label == null || themeRevision != NativeUiTheme.Revision)
            {
                themeRevision = NativeUiTheme.Revision;
                ReleaseAppThemeTextures();
                label = new GUIStyle(GUI.skin.label) { fontSize = 16 };
                NativeFonts.Apply(label, NativeFonts.Face.ChakraRegular);
                label.normal.textColor = NativeUiTheme.Ink;
                title = NativeFonts.Apply(
                    new GUIStyle(label) { fontSize = 32, wordWrap = true },
                    NativeFonts.Face.OxaniumExtraBold
                );
                title.normal.textColor = NativeUiTheme.InkBright;
                small = new GUIStyle(label) { fontSize = 13, wordWrap = true };
                small.normal.textColor = NativeUiTheme.InkDim;
                field = NativeFonts.Apply(
                    new GUIStyle(GUI.skin.textField) { fontSize = 18, fixedHeight = 34 },
                    NativeFonts.Face.ChakraRegular
                );
                var fieldIdle = BuildAppFramedTexture(NativeUiTheme.InputBg, NativeUiTheme.Border);
                var fieldHot = BuildAppFramedTexture(NativeUiTheme.InputBg, NativeUiTheme.Accent);
                field.border = new RectOffset(1, 1, 1, 1);
                field.normal.background = field.hover.background = field.active.background = fieldIdle;
                field.focused.background = field.onFocused.background = fieldHot;
                field.normal.textColor = field.hover.textColor = field.active.textColor =
                    field.focused.textColor = field.onFocused.textColor = NativeUiTheme.Ink;
                button = null;
            }
            if (button == null || button.normal.background == null)
            {
                var btnIdle = BuildAppFramedTexture(NativeUiTheme.SurfaceHi, NativeUiTheme.Border);
                var btnHot = BuildAppFramedTexture(NativeUiTheme.SurfaceHover, NativeUiTheme.BorderStrong);
                button = NativeFonts.Apply(
                    new GUIStyle(NativeMenuSkin.Button(false)) { fontSize = 16, fixedHeight = 36 },
                    NativeFonts.Face.ChakraSemiBold
                );
                button.border = new RectOffset(1, 1, 1, 1);
                button.normal.background = button.focused.background = btnIdle;
                button.hover.background = button.active.background = btnHot;
                button.normal.textColor = button.focused.textColor = NativeUiTheme.Ink;
                button.hover.textColor = button.active.textColor = NativeUiTheme.InkBright;
            }
            if (freecam.Active && game != null && game.LocalAlive)
            {
                var ship = game.Predictor.State;
                double distance = (freecam.Position - ship.Position).Length;
                string range = distance < 1000 ? Math.Round(distance).ToString("F0", CultureInfo.InvariantCulture) + " m"
                    : (distance / 1000).ToString("F1", CultureInfo.InvariantCulture) + " km";
                bool padHint = flightInput.PadActive;
                string Hint(string action) => SourceControlLabels.Hud(settings.Input, action, padHint);
                bool dockedBar = game.Docked || ship.Parked || game.GardenDocked;
                bool gardenBar = dockedBar && game.Sector == "greenhouse";
                float panelW = Mathf.Min(Screen.width - 24, dockedBar ? 700f : 520f);
                float panelH = 98f;
                var panel = new Rect(14f, Mathf.Max(14f, Screen.height - panelH - 14f), panelW, panelH);
                Panel(panel);
                string headerText = gardenBar
                    ? "DOCKED IN GREENHOUSE  ·  ORBIT " + range
                    : dockedBar
                    ? "DOCKED AT THE HUB  ·  ORBIT " + range
                    : "ORBIT CAMERA  ·  " + range + "  ·  "
                        + (ship.EngineOff ? "COASTING" : "BRAKING " + Math.Round(ship.Velocity.Length).ToString("F0", CultureInfo.InvariantCulture) + " m/s");
                GUI.Label(new Rect(panel.x + 12f, panel.y + 8f, panel.width - 24f, 22f),
                    headerText, NativeFonts.ForText(label, headerText));
                string camHelp = gardenBar
                    ? "Drag to orbit  ·  Scroll zoom  ·  " + Hint("gear") + " return to Hub  ·  " + Hint("freecam") + " exit camera"
                    : dockedBar
                    ? "Drag to orbit  ·  Scroll zoom  ·  " + Hint("gear") + " take off  ·  " + Hint("freecam") + " exit camera"
                    : "Drag to orbit  ·  Scroll zoom  ·  Ctrl+Scroll FOV  ·  " + Hint("freecam") + " return to ship";
                GUI.Label(new Rect(panel.x + 12f, panel.y + 30f, panel.width - 24f, 20f),
                    camHelp, NativeFonts.ForText(small, camHelp));

                if (dockedBar)
                {
                    float bx = panel.x + 12f;
                    float by = panel.y + 56f;
                    float bh = 32f;
                    float gap = 8f;
                    float btnW = gardenBar
                        ? Mathf.Floor((panel.width - 24f - gap) / 2f)
                        : Mathf.Floor((panel.width - 24f - gap * 4f) / 5f);
                    void DockAction(string caption, Action onClick)
                    {
                        var st = NativeFonts.ForText(button, caption);
                        if (GUI.Button(new Rect(bx, by, btnW, bh), caption, st))
                        {
                            dockedFreecam = false;
                            freecam.Stop();
                            ResetInput();
                            game.SkillEdges.Clear();
                            onClick();
                        }
                        bx += btnW + gap;
                    }
                    if (gardenBar)
                    {
                        DockAction("BIO-LAB", () => { mmoPanel?.OpenBioLab(game); });
                        DockAction("RETURN TO HUB", () => game.SendBio("leaveGreenhouse"));
                    }
                    else
                    {
                        DockAction("FLIGHT DECK", () => { menu = true; menuFocusRequested = true; });
                        DockAction("HANGAR", () => OpenStationPage(1));
                        DockAction("WORKSHOP", () => OpenStationPage(2));
                        DockAction("STATION", () => OpenStationPage(0));
                        DockAction("COMMAND", () => { mmoPanel?.SetOpen(true, game); });
                    }
                }
                else
                {
                    string camBtn = Hint("freecam") + " · RETURN TO SHIP";
                    GUIStyle camBtnStyle = NativeFonts.ForText(button, camBtn);
                    float camBtnW = Mathf.Clamp(camBtnStyle.CalcSize(new GUIContent(camBtn)).x + 28f, 180f, panel.width - 24f);
                    if (GUI.Button(new Rect(panel.x + 12f, panel.y + 56f, camBtnW, 32f), camBtn, camBtnStyle))
                    {
                        dockedFreecam = false;
                        freecam.Stop();
                        ResetInput(); game.SkillEdges.Clear();
                    }
                }
                return;
            }
            if (game == null)
            {
                DrawSignedOutAccounts();
                DrawSectorPreloadStatus();
                return;
            }
            if (accountNeedsNaming && !game.Fatal && !hostFailed && game.Welcomed)
            {
                EnsureAccountStyles();
                var priorSkin = GUI.skin;
                GUI.skin = NativeMenuSkin.Skin;
                try
                {
                    var bounds = NativePanelLayout.Account(Screen.width, Screen.height);
                    Panel(new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height));
                    var area = bounds.Inset(25, 20, 25, 20);
                    GUILayout.BeginArea(new Rect(area.X, area.Y, area.Width, area.Height));
                    GUILayout.Label("PILOT NAME", title);
                    if (game.NameSupported && game.NameRequired)
                        accounts.Draw(namingBusy, form =>
                        {
                            if (form == NativeAccountUI.Form.Naming) SubmitPilotName();
                        });
                    else
                        GUILayout.Label("This server cannot name an unnamed native pilot. Use the browser to name your pilot first.", small);
                    GUI.enabled = !busy;
                    if (GUILayout.Button("SIGN OUT", button)) SignOut();
                    GUI.enabled = true;
                    GUILayout.EndArea();
                }
                finally { GUI.skin = priorSkin; }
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
                if (!SectorArtPreloadReady && SectorArtPreloadError == null)
                {
                    string progress = "Preparing local sector art " + SectorArtPreloadCompleted
                        + " / " + SectorArtPreloadTotal;
                    GUI.Label(new Rect(area.x + 14, area.y + area.height + 54, area.width - 28, 22),
                        progress, NativeFonts.ForText(small, progress));
                }
                if (GUI.Button(new Rect(area.x, area.yMax + 12, 180, 36), "Flight deck", button))
                {
                    menu = true;
                    ResetInput();
                }
                return;
            }
            // Automatic server respawn only: there is no native respawn request.
            bool sourceCenterDrawn = sourceNotices != null && sourceNotices.DeathCenterAdmitted;
            // Original hudDOM suppresses the death writer after actual 'over', even
            // while a dead actor remains in the arena's three-second results pause.
            bool arenaOver = game.CompetitiveSupported && CompetitiveMatchState.Arena(game.Sector)
                && game.Matches.Current(game.Generation, game.WorldEpoch, game.MatchMid)
                && game.Matches.Phase == CompetitiveMatchState.SourcePhase.Over;
            sourceCenterDrawn |= arenaOver;
            bool deathMenuOpen = menu || SettingsOpen || game.Fatal || hostFailed;
            if (sourceCenterDrawn && game.Death.HasShip && game.Death.Show && !deathMenuOpen
                && game.Death.Cause != null)
            {
                if (deathCauseMeasureStyle == null)
                {
                    deathCauseMeasureStyle = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = 14,
                        alignment = TextAnchor.MiddleCenter,
                        wordWrap = true,
                        font = NativeFonts.Get(NativeFonts.Face.ChakraRegular),
                    };
                }
                float scale = NativeHUD.HudScale;
                float cw = scale > 0f ? Screen.width / scale : Screen.width;
                float cardW = Mathf.Min(480f, cw - 32f);
                var causeStyle = NativeFonts.ForText(deathCauseMeasureStyle, game.Death.Cause);
                deathCauseMeasuredText = game.Death.Cause;
                deathCauseMeasuredWidth = cardW;
                deathCauseMeasuredHeight = Mathf.Max(22f, causeStyle.CalcHeight(new GUIContent(game.Death.Cause), cardW - 24f));
            }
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
            deathSpectator.DrawLabel(deathMenuOpen || arenaOver || game.Matches.Finished != null
                || !focused || appPaused
                || busy || !worldBuilt || (stationUI?.Open ?? false)
                || (socialPanel?.OwnsInput ?? false) || (riskPanel?.OwnsInput ?? false)
                || (salvageView?.Open ?? false) || feedback.Draft.Open || humanBoards.Opened
                || freecam.Active || matchScoreboard.Visible || accountNeedsNaming
                || GUIUtility.keyboardControl != 0,
                game.LocalAlive);
            // Source center and warning scale by the display-scale HUD matrix (CSS pixels), inside the view itself.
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
            if (game.Sector == "tut") view.TutorialMarker(game.Tutorial);
            DrawTutorial();
            if (navigationVisible && game.RaceSupported && ReferenceEquals(game.Race.Track, game.World.RaceCourse))
                SourceRaceHud.Draw(game, view, visual, Time.realtimeSinceStartupAsDouble, StationUI.Catalog);
            if (!IsOverlayOpen)
                view.Labels(game, hud != null && hud.ProjectedCuesActive ? WorldView.ProjectedLabelsOwned
                    : hud != null ? hud.SelectedProjectedLabelId() : -1);
            // Unlike flight controls, source held scoreboard can show while dead
            // awaiting authoritative respawn; never through a menu or freecam.
            matchScoreboard.Draw(game, focused && !appPaused && !busy,
                menu || SettingsOpen || hostFailed || game.Fatal || freecam.Active
                    || (socialPanel?.OwnsInput ?? false) || (salvageView?.Open ?? false)
                    || (riskPanel?.OwnsInput ?? false) || (stationUI != null && stationUI.Open),
                FlightControlsReady, StationUI.Catalog);
            matchLoadout.Draw(game, StationUI.Catalog);
            DrawQueueHud(small); // MENU-PARITY hook 3/3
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
            settings.FlushFocus();
            if (menu || game.Fatal || hostFailed) DrawFlightDeck();
        }

        // Centred live-style panel. Kept in this file: source guards read the draw order here.
        void DrawFlightDeck()
        {
            var priorSkin = GUI.skin;
            GUI.skin = NativeMenuSkin.Skin;
            menuClicked = null;
            try { DrawFlightDeckPanel(); }
            finally { GUI.skin = priorSkin; }
            if (menuClicked == null) return;
            var clicked = menuClicked;
            menuClicked = null;
            RunDeckAction(clicked);
            if (!menu || game == null) RetireMenuFleet();
        }

        // Only an action launched on the deck pushes a parent. Closing a direct
        // flight shortcut must never unexpectedly reopen the menu.
        Game deckParent;
        int deckGeneration;
        bool cargoOpen;
        float cargoPageHeight;
        Vector2 beforeCargo, lastDeckViewport;

        void RunDeckAction(Action action)
        {
            action();
            if (!menu && game != null && (StarMapOpen || MmoOpen || PilotGuideOpen))
            {
                deckParent = game;
                deckGeneration = game.Generation;
            }
        }

        bool RestoreDeckParent()
        {
            if (deckParent == null) return false;
            if (deckParent != game || deckGeneration != session?.Generation || game.Generation != deckGeneration
                || !session.Connected || hostFailed || game.Fatal
                || !game.Playing || menu || (stationUI?.Open ?? false) || busy)
            {
                deckParent = null;
                return false;
            }
            if (StarMapOpen || MmoOpen || PilotGuideOpen) return false;
            deckParent = null;
            ReturnToMenu();
            return true;
        }

        void OpenCargo()
        {
            beforeCargo = menuScroll;
            menuScroll = Vector2.zero;
            cargoOpen = true;
            selectedRowId = "cargo-back";
            selected = 0;
            menuClearFocus = true;
            ForgetMenuRows();
        }

        void BackFromCargo()
        {
            cargoOpen = false;
            menuScroll = beforeCargo;
            selectedRowId = "cargo";
            ForgetMenuRows();
            ReturnToMenu();
        }

        void DrawCargoPage(float height)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("CARGO", NativeMenuSkin.Heading);
            GUILayout.FlexibleSpace();
            MenuRowButton("cargo-back", "Back to Flight Deck", NativeMenuSkin.Button, true, BackFromCargo,
                GUILayout.Width(190), GUILayout.Height(38));
            GUILayout.EndHorizontal();
            MenuNote("Esc / B   Back     ·     PgUp / PgDn or D-pad left / right   Scroll");
            cargoPageHeight = Mathf.Max(40f, height - 104f);
            menuScroll = GUILayout.BeginScrollView(menuScroll);
            menuMeasureRows = true;
            menuSelectionMeasured = false;
            DrawManifest();
            GUILayout.EndScrollView();
            if (Event.current.type != EventType.Repaint) return;
            if (menuFocusRequested && selectedRowId == "cargo-back") menuScroll.y = 0;
            else if (menuSelectionMeasured && menuFocusRequested)
                menuScroll.y = NativePanelLayout.KeepVisible(menuScroll.y, menuSelectionRect.yMin,
                    menuSelectionRect.yMax, GUILayoutUtility.GetLastRect().height);
            menuFocusRequested = false;
        }

        void DrawManifest()
        {
            var owner = game;
            int generation = owner.Generation;
            bool visible = flightManifest.Draw(owner, StationUI.Catalog, intent =>
                {
                    if (intent.Kind != FlightManifestPresentation.IntentKind.OpenStorage || game != owner
                        || generation != session?.Generation || generation != owner.Generation
                        || !game.Docked || game.Station.Receipt == null || stationUI == null) return;
                    CloseMenu(); // StationUI.ShowPage checks StationInputBlocked (includes menu).
                    stationUI.ShowPage(3); // Vault, never a second station transport.
                    if (!stationUI.Open) { menu = true; return; }
                    if (intent.IdentifyItem == null) return;
                    var current = game.Station.Profile;
                    if (game.Station.Supported && (long?)current?["vault"]?[intent.IdentifyItem] > 0
                        && StationUI.Catalog?["PAINT_CASES"]?[intent.IdentifyItem] != null)
                        game.Service(new JObject { ["t"] = "workshopItem", ["action"] = "identify",
                            ["item"] = intent.IdentifyItem }, Time.realtimeSinceStartupAsDouble);
                    // Failure/unknown result does NOT resubmit: use the existing Vault UI
                    // only after authoritative profile/Station policy permits a manual action.
                }, (id, caption, enabled, activate) =>
                    MenuRowButton(id, caption, NativeMenuSkin.Button, enabled, () =>
                    {
                        if (owner == game && generation == owner.Generation && generation == session?.Generation
                            && session.Connected && !owner.Fatal && owner.Playing && owner.LocalAlive) activate();
                    }));
            if (!visible && cargoOpen) MenuNote("Manifest unavailable · requires a live ship and station data.");
        }

        void DrawFlightDeckPanel()
        {
            GUIStyle small = NativeMenuSkin.Note, title = NativeMenuSkin.Heading;
            if (menuClearFocus)
            {
                GUIUtility.keyboardControl = 0;
                menuClearFocus = false;
            }
            float margin = Screen.height < 600 || Screen.width < 700 ? 12 : 24;
            float width = Mathf.Min(1040, Screen.width - margin * 2), height = Screen.height - margin * 2;
            var bounds = new NativePanelLayout.Bounds((Screen.width - width) * .5f, margin, width, height);
            menuPanelBounds = bounds;
            NativeMenuSkin.Fill(new Rect(0, 0, Screen.width, Screen.height),
                NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, .72f));
            NativeMenuSkin.Panel(new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height));
            float side = width < 700 ? 16 : 30;
            var content = bounds.Inset(side, 18, side, 12);
            GUILayout.BeginArea(new Rect(content.X, content.Y, content.Width, content.Height));
            if (feedback.Draft.Open)
            {
                RetireMenuFleet();
                // Never draw an underlying menu action beneath a text-entry form.
                feedback.Draw(session, !game.Fatal && !hostFailed && !busy,
                    () => session, NeutralizeFeedbackInput);
                GUILayout.EndArea();
                ForgetMenuRows();
                return;
            }
            bool unsupportedClient = session?.UnsupportedClient == true
                || game.Fatal && !game.Welcomed
                    && (game.Note == "Unsupported server protocol"
                        || game.ProtocolFault?.StartsWith("welcome ·", StringComparison.Ordinal) == true);
            string heading = game.Fatal || unsupportedClient ? "CONNECTION CLOSED" : "FLIGHT DECK<color=" + NativeUiTheme.Hex(NativeUiTheme.Accent) + ">.</color>";
            string menuMessage = unsupportedClient ? UnsupportedClientMessage
                : game.Fatal ? game.Note
                : sourceNotices?.MenuNotice;
            Color? linkDot = null;
            if (menuMessage == null) menuMessage = ConnectionStatusLine(out linkDot);
            float inner = content.Width;
            BeginMenuRows();
            bool minimalPause = !hostFailed && !game.Fatal && game.Playing && game.Matches.Finished == null
                && (game.Sector == "tut" || CompetitiveMatchState.Arena(game.Sector));
            if (minimalPause)
            {
                RetireMenuFleet();
                menuScroll = GUILayout.BeginScrollView(menuScroll);
                GUILayoutUtility.GetRect(0, 0, GUILayout.Height(0));
                if (Event.current.type == EventType.Repaint)
                {
                    menuContentOrigin = GUILayoutUtility.GetLastRect();
                    menuSelectionMeasured = false;
                }
                menuMeasureRows = true;
                DrawMinimalPauseMenu(small, title);
                GUILayout.EndScrollView();
                if (Event.current.type == EventType.Repaint && menuSelectionMeasured)
                {
                    var viewport = GUILayoutUtility.GetLastRect();
                    bool resized = lastDeckViewport != viewport.size;
                lastDeckViewport = viewport.size;
                menuScroll.y = NativePanelLayout.MenuScroll(menuScroll.y,
                        menuSelectionRect.yMin - menuContentOrigin.yMin,
                        menuSelectionRect.yMax - menuContentOrigin.yMin, viewport.height, menuFocusRequested || resized);
                }
                if (Event.current.type == EventType.Repaint) menuFocusRequested = false;
                PublishMenuRows();
                GUILayout.EndArea();
                if (Event.current.type == EventType.MouseDown) GUIUtility.keyboardControl = 0;
                menuTextFocused = false;
                return;
            }
            if (cargoOpen && !hostFailed && !game.Fatal && game.Playing && game.Matches.Finished == null)
            {
                RetireMenuFleet();
                DrawCargoPage(content.Height);
                PublishMenuRows();
                GUILayout.EndArea();
                menuTextFocused = false;
                return;
            }
            cargoOpen = false;
            // Server text stays inside the scroll when it is unusable as a one-line status.
            bool longStatus = linkDot == null && menuMessage != null && menuMessage.Length > 90;
            // Sticky header like the browser; short windows scroll it with the body instead.
            bool sticky = height >= 560 && inner >= 620;
            if (sticky)
            {
                DrawMenuHeader(heading, longStatus ? "" : menuMessage, inner, linkDot);
                DrawMenuNav(inner);
            }
            menuScroll = GUILayout.BeginScrollView(menuScroll);
            // Keep unbounded server text scrollable, rather than letting it consume
            // the viewport before the Resume/Recovery/Sign-out controls.
            GUILayoutUtility.GetRect(0, 0, GUILayout.Height(0));
            if (Event.current.type == EventType.Repaint)
            {
                menuContentOrigin = GUILayoutUtility.GetLastRect();
                menuSelectionMeasured = false;
            }
            float body = inner - 24; // vertical scrollbar
            if (!sticky)
            {
                menuMeasureRows = true;
                DrawMenuHeader(heading, longStatus ? "" : menuMessage, body, linkDot);
                DrawMenuNav(body);
            }
            menuMeasureRows = true;
            if (longStatus) GUILayout.Label(menuMessage, NativeFonts.ForText(small, menuMessage));
            if (hostFailed || game.Fatal)
                GUILayout.Label("Session closed. Sign out, then sign in to recover.", small);
            matchPanel.Row = (id, caption, act) => MenuRowButton(id, caption, NativeMenuSkin.Button, true, act);
            if (game.CompetitiveSupported && (game.Matches.InMatch || game.Matches.Finished != null))
                matchPanel.Draw(game);
            DrawMenuQueueAndLeave(small); // MENU-PARITY hook 1/3
            bool columns = body >= 640;
            float leftWidth = columns ? Mathf.Floor((body - 26) * 1.1f / 2.1f) : body;
            float rightWidth = columns ? body - 26 - leftWidth : body;
            if (columns) GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(leftWidth));
            var rimReceipt = !hostFailed && !game.Fatal
                ? NativeRimLossMenu.For(game, StationUI.Catalog) : null;
            if (rimReceipt != null)
            {
                GUILayout.BeginVertical(NativeMenuSkin.Card);
                GUILayout.Label(NativeRimLossMenu.Heading, title);
                GUILayout.Label(NativeRimLossMenu.DroppedLabel, small);
                GUILayout.Label(rimReceipt.Dropped, NativeFonts.ForText(small, rimReceipt.Dropped));
                GUILayout.Label(NativeRimLossMenu.KeptLabel, small);
                GUILayout.Label(rimReceipt.Kept, NativeFonts.ForText(small, rimReceipt.Kept));
                GUILayout.EndVertical();
            }
            if (!hostFailed && !game.Fatal) DrawJourneyCard();
            if (StudioSession && game.Playing && game.LocalAlive)
            {
                if (game.Docked && FlightControlsReady)
                    MenuRowButton("pilot-look", game.Station.PilotConfirmed ? "Edit pilot" : "Create your pilot",
                        NativeMenuSkin.Button, true, () => RequestStudio(PilotEntry.Deck));
                else if (!game.Station.PilotConfirmed) MenuNote("Dock at the Hub to create your pilot in Hangar / Cosmetics.");
            }
            DrawPinnedOrderCard();
            DrawMenuPresentation(small, title);
            if (!hostFailed && !game.Fatal) DrawManifest();
            if (!hostFailed && !game.Fatal) DrawProjectsCard();
            DrawFlightSchool();
            GUILayout.EndVertical();
            if (columns) GUILayout.Space(26);
            GUILayout.BeginVertical(GUILayout.Width(rightWidth));
            DrawLatestUpdate();
            DrawFlyTogether();
            GUILayout.EndVertical();
            if (columns) GUILayout.EndHorizontal();
            DrawMenuFooter();
            if (!game.Fatal && accounts.Current == NativeAccountUI.Form.Password)
                accounts.Draw(
                    busy,
                    form =>
                    {
                        if (form == NativeAccountUI.Form.Password)
                            ChangePassword();
                    }
                );
            GUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint && menuSelectionMeasured)
            {
                var viewport = GUILayoutUtility.GetLastRect();
                bool resized = lastDeckViewport != viewport.size;
                lastDeckViewport = viewport.size;
                menuScroll.y = NativePanelLayout.MenuScroll(menuScroll.y,
                    menuSelectionRect.yMin - menuContentOrigin.yMin,
                    menuSelectionRect.yMax - menuContentOrigin.yMin, viewport.height, menuFocusRequested || resized);
            }
            if (Event.current.type == EventType.Repaint) menuFocusRequested = false;
            PublishMenuRows();
            GUILayout.EndArea();
            // A click outside a text field releases it, so hotkeys and Enter work again.
            if (Event.current.type == EventType.MouseDown) GUIUtility.keyboardControl = 0;
            // Only fields this menu draws; a stale focus id from another screen does not count.
            string focusedField = GUI.GetNameOfFocusedControl();
            menuTextFocused = menu && GUIUtility.keyboardControl != 0
                && (focusedField == "menuPilot" || focusedField == "menuPartyCode"
                    || accounts.Current == NativeAccountUI.Form.Password);
            // Main-menu camera is outside every area/scroll clip, genuinely on screen;
            // the in-match flight-menu widget never has listener authority.
            if (MainMenuCameraOwner) DrawMainMenuCamera(bounds);
            if (!menu) RetireMenuFleet(); // a clicked Resume/camera closes this frame
        }

        // Source "YOUR NEXT FLIGHT" card with its Workshop action.
        void DrawJourneyCard()
        {
            GUILayout.BeginVertical(NativeMenuSkin.Card);
            MenuEyebrow("YOUR NEXT FLIGHT");
            firstOuting?.DrawMenu(game, session != null && session.Connected);
            if (firstOuting != null && firstOuting.WorkshopAction(game))
            {
                var card = FirstOutingGuide.From(game.Station.GuideProfile, game.Sector);
                MenuRowButton("journey", "Workshop → " + (card.Tab == "equip" ? "Equip"
                    : card.Tab == "refine" ? "Refine" : "Craft"), NativeMenuSkin.Button, true, OpenJourneyWorkshop);
            }
            GUILayout.EndVertical();
        }

        void DrawFlightSchool()
        {
            if (hostFailed || game.Fatal) return;
            var guide = game.Station.GuideProfile;
            if (game.TutorialSupported && game.Sector == "tut")
            {
                MenuEyebrow("FLIGHT SCHOOL");
                MenuRowButton("lesson-leave", "Leave lesson", NativeMenuSkin.Button, true,
                    () => { if (game.SkipTutorial()) ResetInput(); });
                if (game.Tutorial.Complete)
                    MenuRowButton("lesson-finish", "Fly to the Hub", NativeMenuSkin.Primary, true,
                        () => { if (game.FinishTutorial()) ResetInput(); });
                if (pilotGuide != null)
                    MenuRowButton("pilot-guide", "Pilot Guide (5-Step Briefing)", NativeMenuSkin.Button, true, OpenPilotGuide);
            }
            else if (game.Playing && session != null && session.Connected)
            {
                MenuEyebrow("FLIGHT SCHOOL / PILOT GUIDE");
                if (pilotGuide != null)
                {
                    GUILayout.BeginHorizontal();
                    MenuNote("5-step interactive briefing · Flight, Gates, Gear & Galaxy");
                    MenuRowButton("pilot-guide", "Pilot Guide", NativeMenuSkin.Button, true, OpenPilotGuide, GUILayout.Width(120));
                    GUILayout.EndHorizontal();
                }
                if (game.TutorialSupported
                    && guide?["picked"]?.Type == JTokenType.Boolean && (bool)guide["picked"]
                    && guide["named"]?.Type == JTokenType.Boolean && (bool)guide["named"])
                {
                    GUILayout.BeginHorizontal();
                    MenuNote("Optional safe flight lesson · Replay any time");
                    MenuRowButton("lesson", "Flight lesson", NativeMenuSkin.Button, true,
                        () => { if (game.StartTutorial()) ResetInput(); }, GUILayout.Width(120));
                    GUILayout.EndHorizontal();
                }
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
                if (e is AccountException refusal)
                    accounts.Present(refusal);
                else
                {
                    accounts.Message = "Password change could not be completed. Check the connection and try again.";
                    accounts.Field = "";
                }
                error = accounts.Message;
            }
            finally
            {
                oldPassword = next = null;
                busy = false;
            }
        }

        void DrawTutorial()
        {
            if (!game.TutorialSupported || game.Sector != "tut" || !game.Tutorial.Active
                || IsOverlayOpen) { tutorialCardRect = default; return; }
            var lesson = game.Tutorial;
            int step = lesson.Step;
            if (step < 0 || step >= NativeTutorialLesson.Titles.Length) { tutorialCardRect = default; return; }
            float panelW = Mathf.Min(420, Screen.width - 48);
            float contentW = Mathf.Max(1f, panelW - 28f);
            string tutStep = "SAFE FLIGHT LESSON · " + (step + 1) + " / 5";
            GUIStyle stepStyle = NativeFonts.ForText(small, tutStep);
            string tutTitle = NativeTutorialLesson.Titles[step];
            GUIStyle titleStyle = NativeFonts.ForText(title, tutTitle);
            var tutSkill = game.Skills.Get(2)?.Skill; // HUD-TUTORIAL: browser TUT_STEPS prompts with bound keys + skill blurb
            string tutPrompt = NativeTutorialPrompts.Text(step, InputCardHint, tutSkill?.Name, tutSkill?.Key);
            GUIStyle promptStyle = NativeFonts.ForText(small, tutPrompt);
            float contentH = stepStyle.CalcHeight(new GUIContent(tutStep), contentW) + stepStyle.margin.vertical
                + titleStyle.CalcHeight(new GUIContent(tutTitle), contentW) + titleStyle.margin.vertical
                + promptStyle.CalcHeight(new GUIContent(tutPrompt), contentW) + promptStyle.margin.vertical;
            string statusText = lesson.Finishing ? (lesson.AcceptedDone ? "Lesson complete" : "Saving…") : null;
            GUIStyle statusStyle = statusText != null ? NativeFonts.ForText(small, statusText) : null;
            GUIStyle primaryBtnStyle = !lesson.Finishing && lesson.Complete ? NativeMenuSkin.Primary(tutorialSelection == 0) : null;
            GUIStyle leaveBtnStyle = NativeMenuSkin.Button(lesson.Complete && tutorialSelection == 1);
            if (statusStyle != null)
                contentH += statusStyle.CalcHeight(new GUIContent(statusText), contentW) + statusStyle.margin.vertical;
            else if (primaryBtnStyle != null)
                contentH += primaryBtnStyle.CalcHeight(new GUIContent("Fly to the Hub"), contentW) + primaryBtnStyle.margin.vertical;
            contentH += leaveBtnStyle.CalcHeight(new GUIContent("Leave lesson"), contentW) + leaveBtnStyle.margin.vertical;
            float panelH = Mathf.Max(160f, contentH + 32f);
            float panelY = Mathf.Clamp(105f, 12f, Mathf.Max(12f, Screen.height - panelH - 12f));
            var area = new Rect(24, panelY, panelW, panelH);
            tutorialCardRect = area;
            NativeMenuSkin.Panel(area);
            GUILayout.BeginArea(new Rect(area.x + 14, area.y + 12, area.width - 28, area.height - 24));
            GUILayout.Label(tutStep, stepStyle);
            GUILayout.Label(tutTitle, titleStyle);
            GUILayout.Label(tutPrompt, promptStyle);
            if (statusText != null)
                GUILayout.Label(statusText, statusStyle);
            else if (lesson.Complete)
            {
                GUI.SetNextControlName("tutorialDone");
                if (GUILayout.Button("Fly to the Hub", primaryBtnStyle))
                    if (game.FinishTutorial()) ResetInput();
            }
            GUI.SetNextControlName("tutorialLeave");
            if (GUILayout.Button("Leave lesson", leaveBtnStyle))
                if (game.SkipTutorial()) ResetInput();
            // Reclaim focus after an ordinary menu closes over a still-pending
            // lesson; never steal focus while another overlay owns the screen.
            if (lesson.Complete && Event.current.type == EventType.Repaint
                && (tutorialFocusRequested || (GUI.GetNameOfFocusedControl() != "tutorialDone"
                    && GUI.GetNameOfFocusedControl() != "tutorialLeave")))
            {
                GUI.FocusControl(tutorialSelection == 0 && !lesson.Finishing ? "tutorialDone" : "tutorialLeave");
                tutorialFocusRequested = false;
            }
            GUILayout.EndArea();
        }

        static string SectorTitle(string sector)
        {
            switch (sector)
            {
                case "hub":
                    return "THE HUB";
                case "tut":
                    return "SAFE FLIGHT LESSON";
                case "haven":
                    return "HAVEN";
                case "drift":
                    return "THE DRIFT";
                case "rim":
                    return "BLACK RIM";
                case "crucible":
                    return "THE CRUCIBLE";
                case "strike":
                    return "STRIKE ARENA";
                case "greenhouse": return "GREENHOUSE";
                case "gravlab":
                    return "GRAVITY TEST RANGE";
                default:
                    return "SECTOR UNAVAILABLE";
            }
        }



        void OnApplicationQuit()
        {
            accounts.ClearSecrets();
            try { ReleasePointerCapture(); } catch (Exception) { }
            try { session?.Dispose(); } catch (Exception) { }
        }

        void OnDestroy()
        {
            RetirePilotStudio();
            accounts.ClearSecrets();
            ReleasePointerCapture();
            if (game!=null) game.OwnSkillActivationFeedback-=OnOwnSkillActivation;
            view?.RetireOwnSkillFeedback(); outsideMatchMenu=false;
            RetireAcceptedEffects();
            deathSpectator.Clear(); spectatorPhysicalReleased = false;
            contactView?.Dispose();
            humanBoards.Dispose();
            menuFleet?.Dispose(); menuFleet = null;
            nearbyEngines?.RetireAll();
            feedback.Forget();
            hapticOutput?.Dispose();
            hapticOutput = null;
            freecam.Stop();
            dockedFreecam = dockedFreecamDismissed = false;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            noticeDiagnostics?.Finish();
#endif
            flightInput.Detach();
            if (game != null && sourceNotices != null) game.OwnRegistrationAccepted -= sourceNotices.OwnRegistration;
            if (game != null) { game.RemoteEventAccepted -= OnRemoteEventForSkills; game.CombatSoundAccepted -= OnCombatSound; game.NoticeAccepted -= OnNoticeAccepted; game.RaceMessageAccepted -= OnRaceMessageAccepted; game.LeftAccepted -= OnLeftAccepted; }
            sourceNotices?.Retire();
            targetAdapter?.Dispose();
            if (game != null)
            {
                game.PilotNameAccepted -= OnPilotNameAccepted;
                game.PilotRenameRefused -= OnPilotRenameRefused;
                game.MatchResultActionAccepted -= OnMatchResultActionAccepted;
                game.AccountRefusalAccepted -= OnAccountRefusalAccepted;
                game.CombatImpactAccepted -= OnCombatImpact;
                game.OwnDeathSpectatorAccepted -= OnDeathSpectatorAccepted;
                game.MiningHarvestAccepted -= OnMiningHarvestAccepted;
                game.ProjectileBlastAccepted -= OnProjectileBlastAccepted;
            }
            combatSfx?.ResetVoices();
            BindCombatAudio(null);
            uiNoticeAudio?.Retire();
            UnbindFishingPresentation();
            if (fishingAudio != null) fishingAudio.SharedSoundRequested -= OnFishingSharedSound;
            fishingParticles?.Dispose();
            fishingParticles = null;
            zoneLandmarks?.DisposePreload();
            zoneAtmosphere?.Clear();
            zoneLandmarks = null;
            ReleaseAppThemeTextures();
            session?.Dispose();
        }
    }
}
