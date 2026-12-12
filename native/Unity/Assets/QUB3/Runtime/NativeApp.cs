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
        public WorldView View => view;
        public bool SmokeMode;
        Session session;
        Game game;
        Task network;
        WorldView view;
        EngineAudio sound;
        NativeMetrics metrics;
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
        float throttle;
        int selected;
        int controlGeneration = -1,
            controlSpawn = -1;
        bool hadPad;
        V3 visual;
        bool visualReady;
        long lastInput;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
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
        }

        void Start()
        {
            var args = Environment.GetCommandLineArgs();
            int serverArg = Array.IndexOf(args, "--native-server");
            if (serverArg >= 0 && serverArg + 1 < args.Length)
                endpoint = args[serverArg + 1];
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--native-smoke") >= 0)
            {
                SmokeMode = true;
                password = "fixture-native-password";
                gameObject.AddComponent<NativeSmoke>();
                SignIn();
            }
            else if (Array.IndexOf(args, "--native-docking-smoke") >= 0)
            {
                SmokeMode = true;
                password = "fixture-native-password";
                gameObject.AddComponent<NativeDockingSmoke>();
                SignIn();
            }
#endif
        }

        async void SignIn()
        {
            if (busy)
                return;
            busy = true;
            error = "";
            try
            {
                session?.Dispose();
                if (network != null)
                    await network;
                session = new Session(endpoint);
                string pass = password;
                password = "";
                await session.SignIn(user, pass);
                pass = null;
                game = new Game(session);
                game.WorldChanged += () =>
                {
                    view.Build(game.World);
                    visualReady = false;
                    metrics.MarkWorld();
                };
                network = session.Run();
                menu = false;
                metrics.MarkLogin();
            }
            catch (Exception e)
            {
                error = e.Message;
                session?.Dispose();
                session = null;
                game = null;
            }
            finally
            {
                busy = false;
            }
        }

        static float Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);

        static float Dead(float n) =>
            Mathf.Abs(n) < .18f ? 0 : Mathf.Sign(n) * (Mathf.Abs(n) - .18f) / .82f;

        void Update()
        {
            bool menuAtFrameStart = menu;
            var k = Keyboard.current;
            var pad = Gamepad.current;
            bool connected = pad != null;
            if (hadPad && !connected)
            {
                throttle = 0;
                engineOff = false;
            }
            hadPad = connected;
            if (game == null)
            {
                if (
                    !busy
                    && (
                        (k?.enterKey.wasPressedThisFrame ?? false)
                        || (pad?.buttonSouth.wasPressedThisFrame ?? false)
                    )
                )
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
                (k?.escapeKey.wasPressedThisFrame ?? false)
                || (pad?.startButton.wasPressedThisFrame ?? false)
            )
            {
                menu = !menu;
                throttle = 0;
            }
            if (menu && pad != null)
            {
                if (pad.dpad.down.wasPressedThisFrame || pad.dpad.up.wasPressedThisFrame)
                    selected = 1 - selected;
                if (pad.buttonSouth.wasPressedThisFrame)
                {
                    if (selected == 0)
                        menu = false;
                    else
                        Reconnect();
                }
                if (pad.buttonEast.wasPressedThisFrame)
                    menu = false;
            }
            if (
                (k?.rKey.wasPressedThisFrame ?? false)
                || (pad?.selectButton.wasPressedThisFrame ?? false)
            )
                Reconnect();
            if (k?.vKey.wasPressedThisFrame ?? false)
                view.Cockpit = !view.Cockpit;
            if (
                (
                    (k?.oKey.wasPressedThisFrame ?? false)
                    || (pad?.rightStickButton.wasPressedThisFrame ?? false)
                )
                && !menu
                && focused
                && game.Playing
            )
                engineOff = !engineOff;
            if ((k?.zKey.wasPressedThisFrame ?? false) && !menu)
                throttle = 0;
            if (!game.Playing)
            {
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
            }
            if (
                !menu
                && !menuAtFrameStart
                && (focused || SmokeMode)
                && game.DockingSupported
                && (
                    (k?.gKey.wasPressedThisFrame ?? false)
                    || (pad?.buttonEast.wasPressedThisFrame ?? false)
                )
            )
                gearDown = !gearDown;
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);
            bool enabled = (focused || SmokeMode) && !menu;
            float yaw = 0,
                pitch = 0,
                roll = 0,
                strafe = 0,
                lift = 0;
            bool boost = false,
                brake = !enabled;
            if (enabled)
            {
                if (k != null)
                {
                    yaw = Axis(k.leftArrowKey.isPressed, k.rightArrowKey.isPressed);
                    pitch = Axis(k.upArrowKey.isPressed, k.downArrowKey.isPressed);
                    roll = Axis(k.qKey.isPressed, k.eKey.isPressed);
                    strafe = Axis(k.dKey.isPressed, k.aKey.isPressed);
                    lift = Axis(k.spaceKey.isPressed, k.leftCtrlKey.isPressed);
                    throttle = Mathf.Clamp(
                        throttle + Axis(k.wKey.isPressed, k.sKey.isPressed) * dt * .7f,
                        -.45f,
                        1
                    );
                    boost = k.leftShiftKey.isPressed;
                    brake = k.xKey.isPressed;
                }
                if (pad != null)
                {
                    var left = pad.leftStick.ReadValue();
                    var right = pad.rightStick.ReadValue();
                    yaw = Mathf.Clamp(yaw - Dead(right.x), -1, 1);
                    pitch = Mathf.Clamp(pitch + Dead(right.y), -1, 1);
                    strafe = Mathf.Clamp(strafe + Dead(left.x), -1, 1);
                    lift = Mathf.Clamp(lift + Dead(left.y), -1, 1);
                    roll = Mathf.Clamp(
                        roll + Axis(pad.leftShoulder.isPressed, pad.rightShoulder.isPressed),
                        -1,
                        1
                    );
                    throttle = Mathf.Clamp(
                        throttle
                            + (pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue())
                                * dt
                                * .7f,
                        -.45f,
                        1
                    );
                    boost |= pad.buttonSouth.isPressed;
                    brake |= pad.buttonWest.isPressed;
                    if (pad.buttonNorth.wasPressedThisFrame)
                        throttle = 0;
                }
            }
            else
                throttle = 0;
            if (brake)
                throttle = 0;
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
                Stop = true,
            };
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            var dockingSmoke = GetComponent<NativeDockingSmoke>();
            if (dockingSmoke)
                cmd = dockingSmoke.Drive(cmd);
#endif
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
            sound.SetFlight(
                (float)(state.Velocity.Length / Math.Max(1, state.Speed)),
                focused && !menu && !state.EngineOff
            );
            metrics.SetNetwork(session.BytesReceived, session.BytesSent, game.Predictor.Correction);
        }

        void Reconnect()
        {
            game?.Reconnect();
            throttle = 0;
            engineOff = gearDown = false;
            accumulator = 0;
            visualReady = false;
            menu = false;
        }

        void OnApplicationFocus(bool focus)
        {
            focused = focus;
            if (!focus)
            {
                throttle = 0;
                engineOff = false;
            }
        }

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

        void Bar(Rect rect, float value, Color color)
        {
            GUI.color = new Color(.1f, .18f, .22f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = color;
            GUI.DrawTexture(
                new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(value), rect.height),
                Texture2D.whiteTexture
            );
            GUI.color = Color.white;
        }

        void OnGUI()
        {
            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label) { fontSize = 16 };
                label.normal.textColor = new Color(.87f, .94f, .94f);
                title = new GUIStyle(label) { fontSize = 32, fontStyle = FontStyle.Bold };
                small = new GUIStyle(label) { fontSize = 13 };
                small.normal.textColor = Muted;
                button = new GUIStyle(GUI.skin.button) { fontSize = 16, fixedHeight = 36 };
                field = new GUIStyle(GUI.skin.textField) { fontSize = 18, fixedHeight = 34 };
            }
            if (game == null)
            {
                float x = Screen.width * .5f - 240,
                    y = Screen.height * .5f - 245;
                Panel(new Rect(x - 25, y - 20, 530, 510));
                GUILayout.BeginArea(new Rect(x, y, 480, 470));
                GUI.color = Teal;
                GUILayout.Label("Q U B 3", title);
                GUI.color = Color.white;
                GUILayout.Label("FLIGHT DECK", label);
                GUILayout.Space(12);
                GUILayout.Label("Native client · development branch", small);
                GUILayout.Label("Server", small);
                endpoint = GUILayout.TextField(endpoint, field);
                GUILayout.Label("Pilot account", small);
                user = GUILayout.TextField(user, field);
                GUILayout.Label("Password", small);
                password = GUILayout.PasswordField(password, '*', field);
                GUILayout.Space(15);
                GUI.enabled = !busy;
                if (GUILayout.Button(busy ? "CONNECTING…" : "SIGN IN  →", button))
                    SignIn();
                GUI.enabled = true;
                GUILayout.Label(error, label);
                GUILayout.Label(
                    "Local preview only. Your account and flight outcomes remain server-owned.",
                    small
                );
                GUILayout.EndArea();
                return;
            }
            GUI.color = Teal;
            GUI.Label(new Rect(28, 20, 200, 50), "Q U B 3", title);
            GUI.color = Color.white;
            GUI.Label(new Rect(30, 65, 300, 26), "THE HUB  /  " + game.Callsign, label);
            GUI.Label(new Rect(30, 92, 480, 24), session.Status, small);
            var flight = game.Predictor.State;
            string landing =
                !game.DockingSupported ? "GEAR UNAVAILABLE · server protocol 1.0"
                : game.Docked ? "DOCKED · SERVER CONFIRMED"
                : flight.Parked ? "SECURING · waiting for server"
                : flight.GearDown ? "GEAR DOWN · level over ring, below 12 m/s"
                : "GEAR UP · G / pad B to deploy";
            GUI.Label(new Rect(30, 115, 600, 26), landing, small);
            if (game.Docked)
                GUI.Label(
                    new Rect(30, 141, 720, 26),
                    "G / pad B: retract and lift off. Hub service screens are not ported yet.",
                    small
                );
            float y0 = Screen.height - 124;
            Panel(new Rect(24, y0, 285, 102));
            GUI.Label(
                new Rect(38, y0 + 10, 250, 26),
                string.Format(
                    "{0:0} m/s     THR {1:0}%",
                    game.Predictor.State.Velocity.Length,
                    throttle * 100
                ),
                label
            );
            float hpMax =
                (float?)
                    OriginalArt.Catalog["hulls"][
                        game.Ships.TryGetValue(game.You, out var local) ? local.Hull : "fighter"
                    ]["hp"] ?? 700;
            float shieldMax =
                (float?)OriginalArt.Catalog["hulls"][local?.Hull ?? "fighter"]["sh"] ?? 450;
            GUI.Label(
                new Rect(38, y0 + 42, 220, 20),
                "HULL " + game.Hp + "    SHIELD " + game.Shield,
                small
            );
            Bar(new Rect(38, y0 + 67, 120, 5), game.Hp / hpMax, Teal);
            Bar(new Rect(168, y0 + 67, 120, 5), game.Shield / shieldMax, new Color(.4f, .7f, 1));
            GUI.Label(
                new Rect(Screen.width * .5f - 10, Screen.height * .5f - 16, 30, 32),
                "+",
                label
            );
            GUI.Label(
                new Rect(Screen.width - 470, Screen.height - 52, 440, 30),
                "W/S THROTTLE   ARROWS AIM   X BRAKE   ESC MENU",
                small
            );
            if (!string.IsNullOrEmpty(game.Note))
                GUI.Label(
                    new Rect(Screen.width * .5f - 300, Screen.height - 85, 600, 48),
                    game.Note,
                    label
                );
            view.Labels(game);
            if (!string.IsNullOrEmpty(error))
                GUI.Label(new Rect(30, 140, 900, 40), error, label);
            if (menu || game.Fatal)
            {
                float x = Screen.width * .5f - 220,
                    y = Screen.height * .5f - 170;
                Panel(new Rect(x - 20, y - 20, 480, 350));
                GUILayout.BeginArea(new Rect(x, y, 440, 320));
                GUILayout.Label(game.Fatal ? "CONNECTION CLOSED" : "FLIGHT MENU", title);
                GUILayout.Label(
                    game.Fatal ? game.Note : "Online simulation continues while this menu is open.",
                    small
                );
                if (!game.Fatal && GUILayout.Button("RESUME", button))
                    menu = false;
                if (!game.Fatal && GUILayout.Button("RECONNECT TO SAME PILOT", button))
                    Reconnect();
                if (
                    GUILayout.Button(
                        view.Cockpit ? "CHASE CAMERA" : "FIRST-PERSON CAMERA (shell not ported)",
                        button
                    )
                )
                {
                    view.Cockpit = !view.Cockpit;
                    menu = false;
                }
                if (GUILayout.Button("SIGN OUT", button))
                    SignOut();
                if (GUILayout.Button("QUIT", button))
                    Application.Quit();
                GUILayout.EndArea();
            }
        }

        async void SignOut()
        {
            try
            {
                if (session != null && game != null && !game.Fatal)
                    await session.SignOut();
                else
                    session?.Dispose();
            }
            catch (Exception e)
            {
                error = e.Message;
                session?.Dispose();
            }
            if (network != null)
                await network;
            session = null;
            game = null;
            view.Clear();
            sound.SetFlight(0, false);
            password = "";
            throttle = 0;
            engineOff = gearDown = false;
        }

        void OnDestroy()
        {
            session?.Dispose();
        }
    }
}
