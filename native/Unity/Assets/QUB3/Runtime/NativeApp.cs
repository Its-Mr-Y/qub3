using System;
using System.Threading.Tasks;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    public sealed class NativeApp : MonoBehaviour
    {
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
            focused = true;
        double accumulator;
        float throttle;
        int selected;
        bool hadPad;
        Vector3 visual;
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
            if ((k?.oKey.wasPressedThisFrame ?? false) && !menu)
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
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);
            bool enabled = focused && !menu;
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
                        -.35f,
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
                        -.35f,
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
                Stop = true,
            };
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
            Vector3 target = WorldView.Position(state.Position);
            if (!visualReady || (target - visual).sqrMagnitude > 625)
            {
                visual = target;
                visualReady = true;
            }
            else
                visual = Vector3.Lerp(visual, target, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 25));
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
            engineOff = false;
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

        void OnGUI()
        {
            GUI.skin.label.fontSize = 18;
            GUI.skin.button.fontSize = 18;
            GUI.skin.textField.fontSize = 18;
            if (game == null)
            {
                GUILayout.BeginArea(new Rect(30, 30, 500, 470), GUI.skin.box);
                GUILayout.Label("QUB3 · NATIVE HUB PREVIEW");
                GUILayout.Label("Unity renderer · local disposable server only");
                GUILayout.Label("Server root");
                endpoint = GUILayout.TextField(endpoint);
                GUILayout.Label("Account");
                user = GUILayout.TextField(user);
                GUILayout.Label("Password (kept in memory only)");
                password = GUILayout.PasswordField(password, '*');
                GUI.enabled = !busy;
                if (GUILayout.Button(busy ? "Signing in…" : "Sign in / Enter / A"))
                    SignIn();
                GUI.enabled = true;
                GUILayout.Label(error);
                GUILayout.Label(
                    @"Start native/tools/local-server.cjs first.
Fixture account: nativefixture
Fixture password: fixture-native-password"
                );
                GUILayout.EndArea();
                return;
            }
            GUILayout.BeginArea(new Rect(20, 20, 650, 230), GUI.skin.box);
            GUILayout.Label("QUB3 · " + session.Status + " · " + game.Callsign);
            GUILayout.Label(
                "Pilot " + game.PilotId + " | hull " + game.Hp + " | shield " + game.Shield
            );
            GUILayout.Label(
                string.Format(
                    "{0:0.0} m/s · throttle {1:0}% · pending {2} · correction {3:0.000} m",
                    game.Predictor.State.Velocity.Length,
                    throttle * 100,
                    game.Predictor.Pending.Count,
                    game.Predictor.Correction
                )
            );
            GUILayout.Label(
                Gamepad.current == null
                    ? "Keyboard active · controller not detected"
                    : "Controller: " + Gamepad.current.displayName
            );
            GUILayout.Label(game.Note);
            GUILayout.Label(error);
            GUILayout.EndArea();
            GUILayout.BeginArea(new Rect(20, Screen.height - 150, 850, 145), GUI.skin.box);
            GUILayout.Label(
                @"W/S throttle · arrows pitch/yaw · A/D strafe · Q/E roll · Space/Ctrl lift
Shift boost · X brake · Z neutral · O engine · Esc pause · R reconnect
Pad: right stick aim · left stick strafe/lift · triggers throttle · shoulders roll
A boost · X brake · Y neutral · Start menu · Back reconnect"
            );
            GUILayout.EndArea();
            if (menu || game.Fatal)
            {
                GUILayout.BeginArea(
                    new Rect(Screen.width / 2 - 200, Screen.height / 2 - 120, 400, 250),
                    GUI.skin.box
                );
                GUILayout.Label(
                    game.Fatal
                        ? "Sign-in required / preview stopped"
                        : "Flight menu (server remains authoritative)"
                );
                if (!game.Fatal && GUILayout.Button((selected == 0 ? "> " : "") + "Resume / B"))
                    menu = false;
                if (
                    !game.Fatal
                    && GUILayout.Button((selected == 1 ? "> " : "") + "Reconnect to same pilot")
                )
                    Reconnect();
                if (GUILayout.Button("Sign out"))
                    SignOut();
                if (GUILayout.Button("Quit"))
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
            engineOff = false;
        }

        void OnDestroy()
        {
            session?.Dispose();
        }
    }
}
