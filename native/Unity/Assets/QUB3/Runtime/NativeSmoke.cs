#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Qub3.Native;

namespace Qub3.UnityClient
{
    // Opt-in development-only acceptance against the disposable loopback fixture. Never authenticates to live service.
    public sealed class NativeSmoke : MonoBehaviour
    {
        NativeApp app;
        Keyboard keyboard;
        Gamepad pad;
        bool PadMode => Array.IndexOf(Environment.GetCommandLineArgs(), "--native-pad-smoke") >= 0;
        bool CockpitSoak =>
            Array.IndexOf(Environment.GetCommandLineArgs(), "--native-cockpit-soak") >= 0;
        bool CockpitMode =>
            Array.IndexOf(Environment.GetCommandLineArgs(), "--native-cockpit-smoke") >= 0
            || CockpitSoak;
        bool cockpitToggled;
        bool padThrottle,
            padPitch,
            padLiftUp,
            padLiftDown,
            padBoost,
            padBrake;
        V3 initialForward;
        double forwardDistance;
        double started,
            ready = -1;
        bool captured,
            reconnecting,
            complete;
        string pilot;
        int generation;
        bool reconnectCaptured;
        int renderErrors;
        V3 initial;
        double distance,
            maxSpeed;
        string Dir =>
            Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR")
            ?? Path.Combine(Application.persistentDataPath, "acceptance");

        void Awake()
        {
            Application.logMessageReceived += Log;
            app = GetComponent<NativeApp>();
            // Development automation must keep its VIRTUAL device active even if the batch Editor takes focus.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            keyboard = InputSystem.AddDevice<Keyboard>("QUB3SmokeKeyboard");
            keyboard.MakeCurrent();
            if (PadMode)
            {
                pad = InputSystem.AddDevice<Gamepad>("QUB3SmokeGamepad");
                pad.MakeCurrent();
            }
            started = Time.realtimeSinceStartupAsDouble;
            Directory.CreateDirectory(Dir);
        }

        void Update()
        {
            if (complete)
                return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now - started > (CockpitSoak ? 400 : 90))
            {
                Finish(false, "timed out");
                return;
            }
            keyboard.MakeCurrent();
            var game = app.CurrentGame;
            if (game == null)
                return;
            if (game.Fatal)
            {
                Finish(false, game.Note);
                return;
            }
            if (!game.Playing)
                return;
            if (ready < 0)
            {
                ready = now;
                pilot = game.PilotId;
                generation = game.Session.Generation;
                initial = game.Predictor.State.Position;
                initialForward = game.Predictor.State.Rotation.Rotate(new V3(0, 0, -1));
            }
            if (!reconnecting && game.Session.Generation != generation)
            {
                Finish(false, "unexpected reconnect before flight completion");
                return;
            }
            double t = now - ready;
            maxSpeed = Math.Max(maxSpeed, game.Predictor.State.Velocity.Length);
            distance = Math.Max(distance, (game.Predictor.State.Position - initial).Length);
            forwardDistance = Math.Max(
                forwardDistance,
                (game.Predictor.State.Position - initial).Dot(initialForward)
            );
            if (PadMode)
            {
                pad.MakeCurrent();
                var last = app.LastCommand;
                padThrottle |= last.Throttle > .25;
                padPitch |= last.Pitch > .5;
                padLiftUp |= last.Lift > .5;
                padLiftDown |= last.Lift < -.5;
                padBoost |= last.Boost;
                padBrake |= last.Brake;
                var state = new GamepadState();
                if (t < 1.5)
                    state.leftStick = new Vector2(0, 1); // Unity positive UP must accelerate forward.
                else if (t < 2)
                    state.rightStick = new Vector2(0, 1);
                else if (t < 2.5)
                    state = state.WithButton(GamepadButton.South);
                else if (t < 3)
                    state = state.WithButton(GamepadButton.East);
                else if (t < 5)
                    state = state.WithButton(GamepadButton.LeftStick);
                else if (t < 7)
                    state = state.WithButton(GamepadButton.West);
                InputSystem.QueueStateEvent(pad, state);
            }
            else if (CockpitMode && !cockpitToggled)
            {
                cockpitToggled = true;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.V));
            }
            else if (t < 3)
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            else if (t < 5)
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift));
            else if (t < 7)
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.X));
            else
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            if (t > 1.5 && !captured)
            {
                captured = true;
                ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "native-hub.png"));
                File.WriteAllText(
                    Path.Combine(Dir, "native-frame-state.json"),
                    new JObject
                    {
                        ["position"] = new JArray(
                            game.Predictor.State.Position.X,
                            game.Predictor.State.Position.Y,
                            game.Predictor.State.Position.Z
                        ),
                        ["rotation"] = new JArray(
                            game.Predictor.State.Rotation.X,
                            game.Predictor.State.Rotation.Y,
                            game.Predictor.State.Rotation.Z,
                            game.Predictor.State.Rotation.W
                        ),
                        ["radius"] = game.Predictor.State.Radius,
                        ["camera"] = new JArray(
                            app.View.FlightCamera.transform.position.x,
                            app.View.FlightCamera.transform.position.y,
                            app.View.FlightCamera.transform.position.z
                        ),
                        ["fov"] = app.View.FlightCamera.fieldOfView,
                    }.ToString()
                );
            }
            if (t > (CockpitSoak ? 307 : 7) && !reconnecting)
            {
                reconnecting = true;
                game.Reconnect();
            }
            if (
                !reconnectCaptured
                && reconnecting
                && game.Session.Generation > generation
                && game.Playing
            )
            {
                reconnectCaptured = true;
                ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "native-reconnected.png"));
                Finish(
                    game.PilotId == pilot
                        && distance > 10
                        && maxSpeed > 10
                        && (
                            !PadMode
                            || (
                                forwardDistance > 10
                                && padThrottle
                                && padPitch
                                && padLiftUp
                                && padLiftDown
                                && padBoost
                                && padBrake
                            )
                        ),
                    PadMode
                        ? "same-pilot reconnect / virtual InputSystem gamepad / positive-up axis and default buttons"
                        : "same-pilot reconnect / real native keyboard event path"
                );
            }
        }

        void Finish(bool ok, string reason)
        {
            if (complete)
                return;
            complete = true;
            ok = ok && renderErrors == 0;
            File.WriteAllText(
                Path.Combine(Dir, "native-smoke.json"),
                new JObject
                {
                    ["passed"] = ok,
                    ["reason"] = reason,
                    ["unity"] = Application.unityVersion,
                    ["platform"] = Application.platform.ToString(),
                    ["graphics"] = SystemInfo.graphicsDeviceName,
                    ["graphicsApi"] = SystemInfo.graphicsDeviceType.ToString(),
                    ["inputDevice"] = PadMode
                        ? "virtual InputSystem Gamepad"
                        : "virtual InputSystem Keyboard",
                    ["padChecks"] = new JObject
                    {
                        ["throttle"] = padThrottle,
                        ["pitch"] = padPitch,
                        ["liftUp"] = padLiftUp,
                        ["liftDown"] = padLiftDown,
                        ["boost"] = padBoost,
                        ["brake"] = padBrake,
                        ["forwardDistance"] = forwardDistance,
                    },
                    ["maxSpeed"] = maxSpeed,
                    ["distance"] = distance,
                    ["elapsedSeconds"] = Time.realtimeSinceStartupAsDouble - started,
                    ["physicalInputTested"] = false,
                    ["renderingErrors"] = renderErrors,
                    ["cockpitMode"] = CockpitMode,
                    ["cockpitSoakRequestedSeconds"] = CockpitSoak ? 300 : 0,
                    ["cockpitVisible"] = app.View.Cockpit,
                    ["nativeSignup"] =
                        Array.IndexOf(Environment.GetCommandLineArgs(), "--native-signup-smoke")
                        >= 0,
                }.ToString()
            );
            Debug.Log("QUB3 native player smoke " + (ok ? "PASS" : "FAIL") + ": " + reason);
            Invoke(nameof(Quit), .75f);
            exitCode = ok ? 0 : 1;
        }

        void Log(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
                renderErrors++;
        }

        int exitCode;

        void Quit()
        {
            Application.Quit(exitCode);
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= Log;
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
            if (pad != null)
                InputSystem.RemoveDevice(pad);
        }
    }
}
#endif
