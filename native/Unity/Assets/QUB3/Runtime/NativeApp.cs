using System;
using System.Threading.Tasks;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    public sealed class NativeApp : MonoBehaviour
    {
        public Game CurrentGame => game;

        // Menu and station own the screen; signed-out and fatal screens suppress flight instruments.
        public bool IsOverlayOpen =>
            game == null
            || !game.Playing
            || game.Fatal
            || menu
            || SettingsOpen
            || (stationUI != null && stationUI.Open);
        public WorldView View => view;
        public bool SettingsOpen => settings != null && settings.Open;
        public Command LastCommand { get; private set; }
        public bool SmokeMode;
        bool settingsSmokeMode;
        readonly NativeAccountUI accounts = new NativeAccountUI();
        Session session;
        Game game;
        Task network;
        WorldView view;
        EngineAudio sound;
        StationUI stationUI;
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
        double accumulator;
        readonly ThrottleInput throttleInput = new ThrottleInput();
        float throttle;
        int selected;
        int controlGeneration = -1,
            controlSpawn = -1;
        Gamepad previousPad;
        V3 visual;
        bool visualReady;
        bool appPaused;
        long lastInput;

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
            view = gameObject.AddComponent<WorldView>();
            sound = gameObject.AddComponent<EngineAudio>();
            metrics = gameObject.AddComponent<NativeMetrics>();
            stationUI = gameObject.AddComponent<StationUI>();
            settings = new NativeSettingsPanel(view, GetComponent<NativeSoundtrack>());
            gameObject.AddComponent<NativeHUD>();
            accounts.User = user;
        }

        void Start()
        {
            settings.AttachAudio(GetComponent<NativeSoundtrack>());
            settings.AttachEngine(sound);
            var args = Environment.GetCommandLineArgs();
            int serverArg = Array.IndexOf(args, "--native-server");
            if (serverArg >= 0 && serverArg + 1 < args.Length)
                endpoint = args[serverArg + 1];
#if DEVELOPMENT_BUILD || UNITY_EDITOR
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
            if (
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
                session = new Session(endpoint);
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
                game = new Game(session, stationUI.CatalogHash);
                game.WorldChanged += () =>
                {
                    view.Build(game.World);
                    visualReady = false;
                    metrics.MarkWorld();
                };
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
                game = null;
            }
            finally
            {
                pass = invite = null;
                busy = false;
            }
        }

        void ResetInput()
        {
            throttleInput.Reset();
            throttle = 0;
        }

        void Update()
        {
            ApplyAudioPolicy();
            bool settingsAtFrameStart = SettingsOpen;
            bool servicesAtFrameStart = stationUI != null && stationUI.Open;
            bool menuAtFrameStart = menu || servicesAtFrameStart || settingsAtFrameStart;
            var k = Keyboard.current;
            var pad = Gamepad.current;
            if (previousPad != null && previousPad != pad)
            {
                ResetInput();
                engineOff = false;
            }
            previousPad = pad;
            if (settingsAtFrameStart)
            {
                if (focused || settingsSmokeMode)
                    settings.Navigate(k, pad);
                // Even the closing frame must be neutral; escape/start is not also a menu toggle.
                ResetInput();
            }
            if (game == null)
            {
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
            try
            {
                game.Pump(Time.realtimeSinceStartupAsDouble);
            }
            catch (Exception e)
            {
                error = "Protocol error: " + e.Message;
                session.Dispose();
                return;
            }
            if (
                !servicesAtFrameStart
                && !settingsAtFrameStart
                && (
                    (k?.escapeKey.wasPressedThisFrame ?? false)
                    || (pad?.startButton.wasPressedThisFrame ?? false)
                )
            )
            {
                menu = !menu;
                if (!menu)
                    accounts.Switch(NativeAccountUI.Form.SignIn);
                ResetInput();
            }
            if (menu && !settingsAtFrameStart && (focused || settingsSmokeMode))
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
                if (up)
                    selected = (selected + 2) % 3;
                if (down)
                    selected = (selected + 1) % 3;
                if (
                    (k?.enterKey.wasPressedThisFrame ?? false)
                    || (pad?.buttonSouth.wasPressedThisFrame ?? false)
                )
                {
                    if (selected == 0)
                    {
                        menu = false;
                        ResetInput();
                    }
                    else if (selected == 1)
                        Reconnect();
                    else
                    {
                        settings.OpenPanel();
                        ResetInput();
                    }
                }
                if (pad?.buttonEast.wasPressedThisFrame ?? false)
                {
                    menu = false;
                    ResetInput();
                }
            }
            if (!settingsAtFrameStart && (k?.rKey.wasPressedThisFrame ?? false))
                Reconnect();
            if (
                !settingsAtFrameStart
                && !servicesAtFrameStart
                && !menu
                && (
                    (k?.vKey.wasPressedThisFrame ?? false)
                    || (pad?.rightStickButton.wasPressedThisFrame ?? false)
                )
            )
                settings.SetCockpit(!view.Cockpit);
            if (
                (
                    FlightInputMap.EngineToggle(
                        k?.yKey.wasPressedThisFrame ?? false,
                        pad?.selectButton.isPressed ?? false,
                        pad?.dpad.up.wasPressedThisFrame ?? false
                    )
                )
                && !menu
                && !menuAtFrameStart
                && (focused || SmokeMode)
                && game.Playing
            )
                engineOff = !engineOff;
            if (!game.Playing)
            {
                ResetInput();
                accumulator = 0;
                visualReady = false;
                sound.SetFlight(0, false);
                return;
            }
            if (controlGeneration != session.Generation || controlSpawn != game.Predictor.Spawn)
            {
                controlGeneration = session.Generation;
                controlSpawn = game.Predictor.Spawn;
                gearDown = game.Predictor.State.GearDown;
                engineOff = game.Predictor.State.EngineOff;
                ResetInput();
            }
            if (
                !menu
                && !menuAtFrameStart
                && (focused || SmokeMode)
                && game.DockingSupported
                && (
                    FlightInputMap.GearToggle(
                        (k?.nKey.wasPressedThisFrame ?? false)
                            || (SmokeMode && (k?.gKey.wasPressedThisFrame ?? false)),
                        pad?.selectButton.isPressed ?? false,
                        pad?.dpad.down.wasPressedThisFrame ?? false
                    )
                )
            )
                gearDown = !gearDown;
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);
            bool enabled = (focused || SmokeMode) && !menu && !menuAtFrameStart;
            FlightAxes axes = new FlightAxes();
            if (enabled)
            {
                if (k != null)
                    axes = FlightInputMap.Keyboard(
                        new KeyboardFlightInput
                        {
                            W = k.wKey.isPressed,
                            S = k.sKey.isPressed,
                            WPressed = k.wKey.wasPressedThisFrame,
                            SPressed = k.sKey.wasPressedThisFrame,
                            Left = k.leftArrowKey.isPressed,
                            Right = k.rightArrowKey.isPressed,
                            Up = k.upArrowKey.isPressed,
                            Down = k.downArrowKey.isPressed,
                            Q = k.qKey.isPressed,
                            E = k.eKey.isPressed,
                            A = k.aKey.isPressed,
                            D = k.dKey.isPressed,
                            Space = k.spaceKey.isPressed,
                            Ctrl = k.leftCtrlKey.isPressed,
                            Shift = k.leftShiftKey.isPressed,
                            X = k.xKey.isPressed,
                        }
                    );
                if (pad != null)
                {
                    var left = pad.leftStick.ReadValue();
                    var right = pad.rightStick.ReadValue();
                    axes = FlightInputMap.Combine(
                        axes,
                        FlightInputMap.Gamepad(
                            new GamepadFlightInput
                            {
                                LeftX = left.x,
                                LeftY = -left.y,
                                RightX = right.x,
                                RightY = -right.y,
                                South = pad.buttonSouth.isPressed,
                                East = pad.buttonEast.isPressed,
                                West = pad.buttonWest.isPressed,
                                LeftShoulder = pad.leftShoulder.isPressed,
                                RightShoulder = pad.rightShoulder.isPressed,
                                LeftStickClick = pad.leftStickButton.isPressed,
                            }
                        )
                    );
                }
            }
            else
                ResetInput();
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
            if (enabled && (k?.zKey.wasPressedThisFrame ?? false))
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
            if (dockingSmoke)
                cmd = dockingSmoke.Drive(cmd);
#endif
            LastCommand = cmd;
            accumulator += dt;
            try
            {
                int steps = 0;
                while (accumulator >= Flight.Step && steps++ < 6)
                {
                    game.Step(cmd);
                    accumulator -= Flight.Step;
                }
            }
            catch (Exception e)
            {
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
            view.Draw(game, visual, Time.realtimeSinceStartupAsDouble);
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

        void Reconnect()
        {
            stationUI?.Close();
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
        public void ApplyAudioPolicy() => sound?.ApplyBackgroundPolicy(EngineBusMuted);

        void OnApplicationFocus(bool focus)
        {
            focused = focus;
            ApplyAudioPolicy();
            if (!focus)
            {
                ResetInput();
                engineOff = false;
            }
        }

        void OnApplicationPause(bool pause)
        {
            appPaused = pause;
            ApplyAudioPolicy();
        }

        Vector2 accountScroll,
            menuScroll;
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

        void OnGUI()
        {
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
                small = new GUIStyle(label) { fontSize = 13 };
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
            if (game == null)
            {
                float x = Screen.width * .5f - 240,
                    y = Screen.height * .5f - 295;
                Panel(new Rect(x - 25, y - 20, 530, 610));
                GUILayout.BeginArea(new Rect(x, y, 480, 570));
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
            // NativeHUD owns the flight instruments; world labels remain view-owned.
            if (!IsOverlayOpen)
                view.Labels(game);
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
            if (menu || game.Fatal)
            {
                float x = Screen.width * .5f - 220,
                    y = Screen.height * .5f - 245;
                Panel(new Rect(x - 20, y - 20, 480, 500));
                GUILayout.BeginArea(new Rect(x, y, 440, 470));
                GUILayout.Label(game.Fatal ? "CONNECTION CLOSED" : "FLIGHT MENU", title);
                GUILayout.Label(
                    game.Fatal ? game.Note : "Online simulation continues while this menu is open.",
                    NativeFonts.ForText(
                        small,
                        game.Fatal
                            ? game.Note
                            : "Online simulation continues while this menu is open."
                    )
                );
                menuScroll = GUILayout.BeginScrollView(menuScroll);
                if (!game.Fatal && GUILayout.Button((selected == 0 ? "> " : "") + "RESUME", button))
                {
                    accounts.Switch(NativeAccountUI.Form.SignIn);
                    menu = false;
                    ResetInput();
                }
                if (
                    !game.Fatal
                    && GUILayout.Button(
                        (selected == 1 ? "> " : "") + "RECONNECT TO SAME PILOT",
                        button
                    )
                )
                    Reconnect();
                if (
                    !game.Fatal
                    && GUILayout.Button((selected == 2 ? "> " : "") + "SETTINGS", button)
                )
                {
                    settings.OpenPanel();
                    ResetInput();
                }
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

        async void SignOut()
        {
            if (busy)
                return;
            busy = true;
            accounts.ClearSecrets();
            bool canLogout = session != null && game != null;
            bool logoutFailed = false;
            // Hide the game before awaiting HTTP: no flight controls during sign-out.
            game = null;
            view.Clear();
            sound.SetFlight(0, false);
            ResetInput();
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
            game = null;
            view.Clear();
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
            session?.Dispose();
        }
    }
}
