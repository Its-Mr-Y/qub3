#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Qub3.UnityClient
{
    // Only the disposable fixture's existing NativeApp sign-in owns authentication.
    // No Game.Step/Drive, predictor writes, transport writes, physics or outcome injection.
    [DefaultExecutionOrder(1000)]
    public sealed class NativeFlightInputSmoke : MonoBehaviour
    {
        const double LimitSeconds = 90;
        const double Tolerance = .015;
        NativeApp app;
        Keyboard keyboard,
            previousKeyboard;
        Mouse mouse,
            previousMouse;
        Gamepad pad,
            previousPad;
        InputSettings.BackgroundBehavior previousBackground;
        bool backgroundChanged,
            finished,
            armed,
            receivedAck;
        double started;
        int phase,
            frames;
        int capturedPhase = -1;
        bool capturePending;
        readonly List<string> screenshots = new List<string>();
        long initialAck,
            observedSeq;
        int generation,
            spawn;
        string pilot;
        readonly List<string> passed = new List<string>();
        readonly List<string> errors = new List<string>();
        string Dir =>
            Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR")
            ?? Path.Combine(Application.persistentDataPath, "acceptance");

        void Awake()
        {
            app = GetComponent<NativeApp>();
            started = Time.realtimeSinceStartupAsDouble;
            Application.logMessageReceived += OnLog;
            try
            {
                if (!app || !app.SmokeMode)
                    throw new InvalidOperationException(
                        "flight input smoke requires existing SmokeMode fixture sign-in"
                    );
                // Virtual devices only. Restore global focus policy after the test.
                previousBackground = InputSystem.settings.backgroundBehavior;
                InputSystem.settings.backgroundBehavior = InputSettings
                    .BackgroundBehavior
                    .IgnoreFocus;
                backgroundChanged = true;
                previousKeyboard = Keyboard.current;
                previousMouse = Mouse.current;
                previousPad = Gamepad.current;
                keyboard = InputSystem.AddDevice<Keyboard>("QUB3FlightInputKeyboard");
                mouse = InputSystem.AddDevice<Mouse>("QUB3FlightInputMouse");
                pad = InputSystem.AddDevice<Gamepad>("QUB3FlightInputGamepad");
                Current();
            }
            catch (Exception e)
            {
                Finish(false, "device setup: " + e);
            }
        }

        void Current()
        {
            if (keyboard != null && keyboard.added)
                keyboard.MakeCurrent();
            if (mouse != null && mouse.added)
                mouse.MakeCurrent();
            if (pad != null && pad.added)
                pad.MakeCurrent();
        }

        void OnLog(string message, string stack, LogType type)
        {
            if (
                finished
                || (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)
            )
                return;
            errors.Add(message + (stack.Length == 0 ? "" : "\n" + stack));
        }

        static void Near(double actual, double expected, string label)
        {
            if (Math.Abs(actual - expected) > Tolerance || double.IsNaN(actual))
                throw new InvalidOperationException(
                    label + ": expected " + expected + ", actual " + actual
                );
        }

        static void Assert(bool condition, string label)
        {
            if (!condition)
                throw new InvalidOperationException(label);
        }

        // This callback runs AFTER NativeApp (-100); input queued here is consumed on the NEXT
        // InputSystem update, then by NativeApp.Update. Check on the third LateUpdate, never
        // immediately after queueing a state or relying on an old LastCommand.
        void LateUpdate()
        {
            if (finished)
                return;
            try
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (now - started > LimitSeconds)
                    throw new TimeoutException("90s sign-in/readiness/input/ack timeout");
                if (errors.Count > 0)
                    throw new InvalidOperationException("Unity error/exception: " + errors[0]);
                if (capturePending)
                    return;
                Game game = app.CurrentGame;
                if (game != null && game.Fatal)
                    throw new InvalidOperationException("fatal: " + game.Note);
                if (
                    !app.FlightControlsReady
                    || game == null
                    || !game.LocalAlive
                    || app.IsOverlayOpen
                )
                {
                    if (armed)
                        throw new InvalidOperationException(
                            "flight became unavailable or overlay acquired input"
                        );
                    return;
                }
                Assert(Screen.width > 0 && Screen.height > 0, "viewport not ready");
                if (!armed)
                {
                    armed = true;
                    pilot = game.PilotId;
                    Assert(
                        pilot == "nativefixture" || !string.IsNullOrEmpty(pilot),
                        "missing fixture pilot"
                    );
                    generation = game.Session.Generation;
                    spawn = game.Predictor.Spawn;
                    initialAck = game.Predictor.LastAck;
                    // Newly current mouse at (0,0): first poll must NOT synthesize a DOM mousemove.
                    Queue(phase);
                    return;
                }
                Assert(
                    game.PilotId == pilot
                        && game.Session.Generation == generation
                        && game.Predictor.Spawn == spawn,
                    "pilot/connection/spawn changed"
                );
                Current();
                if (++frames < 3)
                    return;
                Check(phase, app.LastCommand);
                if ((phase == 2 || phase == 6) && capturedPhase != phase)
                {
                    StartCoroutine(CaptureFrame(phase));
                    return;
                }
                if (phase == Names.Length - 1)
                {
                    receivedAck = observedSeq > initialAck && game.Predictor.LastAck >= observedSeq;
                    if (!receivedAck)
                    {
                        frames = 2;
                        return;
                    } // still bounded by 90s
                    passed.Add(Names[phase]);
                    Finish(
                        true,
                        "virtual InputSystem states -> NativeApp.LastCommand -> server ACK"
                    );
                    return;
                }
                passed.Add(Names[phase]);
                phase++;
                frames = 0;
                Queue(phase);
            }
            catch (Exception e)
            {
                Finish(false, e.ToString());
            }
        }

        IEnumerator CaptureFrame(int capturePhase)
        {
            capturePending = true;
            // Freeze this virtual-device phase until its own final rendered frame is read.
            yield return new WaitForEndOfFrame();
            Texture2D image = null;
            try
            {
                image = ScreenCapture.CaptureScreenshotAsTexture();
                if (image == null)
                    throw new InvalidOperationException("no rendered flight input screenshot");
                string name = capturePhase == 2 ? "native-input-mouse.png" : "native-input-pad.png";
                Directory.CreateDirectory(Dir);
                File.WriteAllBytes(Path.Combine(Dir, name), image.EncodeToPNG());
                screenshots.Add(name);
                capturedPhase = capturePhase;
            }
            catch (Exception e)
            {
                Finish(false, "flight input screenshot: " + e);
            }
            finally
            {
                if (image != null)
                    Destroy(image);
                capturePending = false;
            }
        }

        static readonly string[] Names =
        {
            "initial-zero-no-spin",
            "mouse-center",
            "mouse-right-up",
            "mouse-recenter",
            "pad-subdeadzone",
            "pad-second-deadzone",
            "pad-moderate-raw-axes",
            "mouse-reclaim",
            "keyboard-OR-additive-brake-arrows",
            "arrows-no-steer",
            "wheel-ten-up-clamp",
            "wheel-up-then-down-order",
            "wheel-down",
            "wheel-65th-down-after-high-clamp",
            "wheel-65th-up-after-low-clamp",
            "ack-advance",
        };

        void Queue(int p)
        {
            Current();
            var keys = new KeyboardState();
            var buttons = new GamepadState();
            var pointer = new MouseState
            {
                position = new Vector2(Screen.width / 2f, Screen.height / 2f),
            };
            bool sendMouse = p == 0 || p == 1 || p == 2 || p == 3 || p == 7 || p == 8;
            if (p == 0)
                pointer.position = Vector2.zero;
            if (p == 7)
                pointer.position.x += Screen.height * .03f; // changed absolute position reclaims pad
            if (p == 2)
            {
                pointer.position += new Vector2(Screen.height * .15f, Screen.height * .075f);
                pointer.delta = new Vector2(Screen.height * .15f, Screen.height * .075f);
            }
            if (p == 4)
                buttons.rightStick = new Vector2(.12f, 0);
            if (p == 5)
                buttons.rightStick = new Vector2(.2f, 0);
            if (p == 6)
            {
                buttons.leftStick = new Vector2(.5f, .25f);
                buttons.rightStick = new Vector2(.5f, .25f);
            }
            if (p == 8)
            {
                buttons.leftStick = new Vector2(.5f, 0);
                buttons = buttons
                    .WithButton(GamepadButton.LeftShoulder)
                    .WithButton(GamepadButton.South);
                keys = new KeyboardState(
                    Key.Q,
                    Key.Space,
                    Key.D,
                    Key.LeftShift,
                    Key.X,
                    Key.LeftArrow,
                    Key.UpArrow
                );
            }
            if (p == 9)
                keys = new KeyboardState(Key.LeftArrow, Key.UpArrow);
            InputSystem.QueueStateEvent(keyboard, keys);
            InputSystem.QueueStateEvent(pad, buttons);
            if (sendMouse)
                InputSystem.QueueStateEvent(mouse, pointer);
            if (p == 10)
                for (int i = 0; i < 10; i++)
                    Wheel(120);
            if (p == 11)
            {
                Wheel(120);
                Wheel(-120);
            } // at 1, up clamps to 1, down gives .9
            if (p == 12)
                Wheel(-120); // .9 -> .8
            if (p == 13)
            {
                for (int i = 0; i < 64; i++)
                    Wheel(120);
                Wheel(-120); // .8 -> upper clamp -> .9; the 65th event must survive
            }
            if (p == 14)
            {
                for (int i = 0; i < 64; i++)
                    Wheel(-120);
                Wheel(120); // .9 -> reverse clamp -> -.35
            }
        }

        void Wheel(float scrollY)
        {
            // Event signs are observed by the attached NativeFlightInput.OnInputEvent.
            InputSystem.QueueStateEvent(
                mouse,
                new MouseState
                {
                    position = mouse.position.ReadValue(),
                    scroll = new Vector2(0, scrollY),
                }
            );
        }

        void Check(int p, Command c)
        {
            Assert(!c.EngineOff && !c.GearDown, "unexpected engine/gear input");
            if (p == 0 || p == 1 || p == 3 || p == 4 || p == 5 || p == 9 || p == 13)
            {
                Near(c.Yaw, 0, Names[p] + " yaw");
                Near(c.Pitch, 0, Names[p] + " pitch");
            }
            if (p == 2)
            {
                // Browser source: cursor (0.5,-0.25), second radial .05 -> (-.479240674,+.239620337).
                Near(c.Yaw, -.4792406741578991, "absolute mouse right yaw");
                Near(c.Pitch, .23962033707894956, "Unity Y -> client up pitch");
            }
            if (p == 7)
                Assert(c.Yaw < -.04, "changed mouse position must reclaim pad cursor");
            if (p == 6)
            {
                // Raw sticks (.5,.25) in Unity => browser (.5,-.25) for both axes.
                // ReadValue()'s default Unity stickDeadzone would FAIL these values.
                Near(c.Yaw, -.26719640694039404, "raw pad yaw");
                Near(c.Pitch, .13359820347019702, "raw pad pitch");
                Near(c.Strafe, .2985579461433701, "raw pad strafe");
            }
            if (p == 8)
            {
                Near(c.Roll, 1, "Q OR LB");
                Near(c.Lift, 1, "Space OR South");
                Near(c.Strafe, 1, "D + left stick clamped");
                Assert(c.Brake && c.Boost, "boost and brake are both reported; the server times overload");
                Near(c.Yaw, 0, "arrow left must not yaw");
            }
            if (p == 9)
            {
                Near(c.Roll, 0, "arrows roll");
                Near(c.Lift, 0, "arrows lift");
                Near(c.Strafe, 0, "arrows strafe");
            }
            if (p == 10)
                Near(c.Throttle, 1, "10 wheel-up events clamp at 1");
            if (p == 11)
                Near(c.Throttle, .9, "up then down at cap: order, NOT net sum");
            if (p == 12)
                Near(c.Throttle, .8, "wheel down reduces by one event step");
            if (p == 13)
                Near(c.Throttle, .9, "65th down event at upper clamp");
            if (p == 14)
                Near(c.Throttle, -.35, "65th up event at reverse clamp");
            if (p == 15)
            {
                if (observedSeq == 0)
                    observedSeq = app.CurrentGame.Predictor.Sequence;
                Assert(observedSeq > initialAck, "no commands predicted");
            }
        }

        void Finish(bool ok, string reason)
        {
            if (finished)
                return;
            finished = true;
            if (errors.Count != 0)
                ok = false;
            if (!ok)
                errors.Add(reason);
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(
                    Path.Combine(Dir, "native-flight-input-smoke.json"),
                    new JObject
                    {
                        ["passed"] = ok,
                        ["checks"] = new JArray(passed),
                        ["errors"] = new JArray(errors),
                        ["physical"] = false,
                        ["screenshots"] = new JArray(screenshots),
                        ["unity"] = Application.unityVersion,
                        ["pilot"] = pilot,
                        ["ackAdvanced"] = receivedAck,
                        ["initialAck"] = initialAck,
                        ["lastAck"] = app?.CurrentGame?.Predictor.LastAck ?? 0,
                        ["description"] = reason,
                    }.ToString()
                );
            }
            catch (Exception e)
            {
                Debug.LogError("Unable to write flight input report: " + e);
                ok = false;
            }
            Debug.Log((ok ? "PASS" : "FAIL") + " native flight input smoke: " + reason);
            Cleanup();
            if (!Application.isEditor)
            {
                Application.Quit(ok ? 0 : 1);
            }
            else if (!ok)
                Debug.LogError("Native flight input smoke failed");
        }

        void Cleanup()
        {
            Application.logMessageReceived -= OnLog;
            if (keyboard != null && keyboard.added)
                InputSystem.RemoveDevice(keyboard);
            if (mouse != null && mouse.added)
                InputSystem.RemoveDevice(mouse);
            if (pad != null && pad.added)
                InputSystem.RemoveDevice(pad);
            if (previousKeyboard != null && previousKeyboard.added)
                previousKeyboard.MakeCurrent();
            if (previousMouse != null && previousMouse.added)
                previousMouse.MakeCurrent();
            if (previousPad != null && previousPad.added)
                previousPad.MakeCurrent();
            if (backgroundChanged)
                InputSystem.settings.backgroundBehavior = previousBackground;
        }

        void OnDestroy()
        {
            if (!finished)
                Cleanup();
        }
    }
}
#endif
