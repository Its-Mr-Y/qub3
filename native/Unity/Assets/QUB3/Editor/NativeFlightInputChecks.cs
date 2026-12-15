using System;
using Qub3.Native;
using Qub3.UnityClient;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Qub3.UnityClient.Editor
{
    // Real InputSystem event processing in edit mode. No network, settings writes, or mocked devices.
    public static class NativeFlightInputChecks
    {
        static void Near(double actual, double expected, string name)
        {
            if (double.IsNaN(actual) || Math.Abs(actual - expected) > .0005)
                throw new InvalidOperationException(
                    "Flight input " + name + ": " + actual + " != " + expected
                );
        }

        public static void Run()
        {
            // Use genuine player/manual update semantics for edge assertions. The
            // installed InputManager defaults to Editor updates outside Play Mode;
            // its separate editor step count is not the player's button-edge clock.
            // This is the same run-player-updates switch used by Unity input tests,
            // with the REAL runtime/devices (no mock InputRuntime or fabricated state).
            var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            var managerField = typeof(InputSystem).GetField("s_Manager", flags);
            if (managerField == null) throw new InvalidOperationException("Missing installed InputSystem manager");
            object manager = managerField.GetValue(null);
            var playerUpdates = manager.GetType().GetField("m_RunPlayerUpdatesInEditMode",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
                    | System.Reflection.BindingFlags.Public);
            if (playerUpdates == null) throw new InvalidOperationException("Missing genuine manual player update seam");
            bool oldPlayerUpdates = (bool)playerUpdates.GetValue(manager);
            var oldUpdateMode = InputSystem.settings.updateMode;
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            playerUpdates.SetValue(manager, true);
            Gamepad original = Gamepad.current;
            Keyboard originalKeyboard = Keyboard.current,
                keyboard = null;
            Mouse originalMouse = Mouse.current,
                mouse = null;
            bool originalMerging = InputSystem.settings.disableRedundantEventsMerging;
            Gamepad pad = null;
            var host = new NativeFlightInput();
            try
            {
                host.Attach();
                keyboard = InputSystem.AddDevice<Keyboard>("QUB3FlightEditorKeyboard");
                keyboard.MakeCurrent();
                pad = InputSystem.AddDevice<Gamepad>("QUB3FlightEditorCheck");
                pad.MakeCurrent();
                void State(float lx, float ly, float rx, float ry)
                {
                    InputSystem.QueueStateEvent(
                        pad,
                        new GamepadState
                        {
                            leftStick = new Vector2(lx, ly),
                            rightStick = new Vector2(rx, ry),
                        }
                    );
                    InputSystem.Update();
                    pad.MakeCurrent();
                }
                void ResetAndRelease()
                {
                    host.Reset();
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    State(0, 0, 0, 0);
                    var neutral = host.Poll(true, false, true, 1280, 720);
                    Near(neutral.CursorX, 0, "overlay release frame cursor remains neutral");
                    Near(neutral.PadThrottleY, 0, "overlay release frame throttle remains neutral");
                }
                State(.5f, .25f, .5f, .25f);
                var raw = pad.rightStick.ReadUnprocessedValue();
                var processed = pad.rightStick.ReadValue();
                Near(raw.x, .5, "raw right stick X");
                Near(raw.y, .25, "raw right stick Y");
                if (Math.Abs(raw.x - processed.x) < .002f || Math.Abs(raw.y - processed.y) < .002f)
                    throw new InvalidOperationException(
                        "Default Unity stickDeadzone did not distinguish raw .5/.25 axes"
                    );
                var cmd = host.Poll(true, false, true, 1280, 720);
                Near(cmd.Yaw, -.26719640694039404, "browser raw stick yaw");
                Near(cmd.Pitch, .13359820347019702, "browser raw stick pitch, Unity Y inverted");
                Near(cmd.Strafe, .2985579461433701, "browser raw left stick X");
                Near(cmd.PadThrottleY, -.14927897307168506, "browser raw left stick Y");
                ResetAndRelease();
                State(0, 0, .12f, 0);
                cmd = host.Poll(true, false, true, 1280, 720);
                Near(cmd.Yaw, 0, "subdeadzone yaw");
                Near(cmd.CursorX, 0, "subdeadzone cursor");
                ResetAndRelease();
                State(0, 0, .2f, 0);
                cmd = host.Poll(true, false, true, 1280, 720);
                Near(cmd.Yaw, 0, "second cursor .05 radial deadzone");
                Near(cmd.CursorX, .014266801472725474, "pre-second-deadzone cursor");
                ResetAndRelease();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                InputSystem.Update();
                host.Reset();
                cmd = host.Poll(true, false, true, 1280, 720);
                if (cmd.ThrottleUp)
                    throw new InvalidOperationException("Held W leaked across overlay reset");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                cmd = host.Poll(true, false, true, 1280, 720);
                if (cmd.ThrottleUp)
                    throw new InvalidOperationException("Release frame must stay neutral");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                InputSystem.Update();
                cmd = host.Poll(true, false, true, 1280, 720);
                if (!cmd.ThrottleUp)
                    throw new InvalidOperationException("Fresh W edge after release was lost");
                ResetAndRelease();
                host.PadChanged();
                State(0, .7f, 0, 0);
                cmd = host.Poll(true, false, true, 1280, 720);
                Near(cmd.PadThrottleY, 0, "hotplug held stick refused");
                host.Reset();
                host.Poll(true, false, true, 1280, 720); // Overlay release must not clear pending pad guard.
                cmd = host.Poll(true, false, true, 1280, 720);
                Near(cmd.PadThrottleY, 0, "overlay reset cannot waive hotplug release");
                State(0, 0, 0, 0);
                cmd = host.Poll(true, false, true, 1280, 720);
                Near(cmd.PadThrottleY, 0, "hotplug neutral release frame cannot steer");
                State(0, .7f, 0, 0);
                cmd = host.Poll(true, false, true, 1280, 720);
                if (Math.Abs(cmd.PadThrottleY) < .1)
                    throw new InvalidOperationException("Fresh pad stick after release lost");
                // Real InputSystem physical edges, not just synthetic mapper frames.
                // This is the actual build5c refusal: a NEW T after the last
                // readiness reset must reach the host before Poll on that frame.
                ResetAndRelease();
                host.Reset(); // No intervening Poll: fresh first-ready T must not be treated as retained.
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.T));
                InputSystem.Update();
                if (!host.Pressed("mode", keyboard, Mouse.current))
                    throw new InvalidOperationException("Fresh T after readiness reset must toggle mode");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.X));
                InputSystem.Update();
                host.Reset();
                cmd = host.Poll(true, false, true, 1280, 720);
                if (cmd.ThrottleUp || host.Held("brake", keyboard, Mouse.current))
                    throw new InvalidOperationException("Retained W/X leaked through reset");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.X, Key.T));
                InputSystem.Update();
                if (!host.Pressed("mode", keyboard, Mouse.current))
                    throw new InvalidOperationException("Held unrelated W/X stole fresh T");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.X));
                InputSystem.Update();
                host.Poll(true, false, true, 1280, 720);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.X, Key.W));
                InputSystem.Update();
                cmd = host.Poll(true, false, true, 1280, 720);
                if (!cmd.ThrottleUp || host.Held("brake", keyboard, Mouse.current))
                    throw new InvalidOperationException("Fresh W lost or retained X leaked");
                ResetAndRelease();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.R));
                InputSystem.Update();
                host.Options.SetKey(host.Options.Index("mode"), "KeyR");
                host.Reset(); // Settings capture/overlay boundary while R remains held.
                if (host.Held("mode", keyboard, Mouse.current))
                    throw new InvalidOperationException("Rebound held R leaked");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                host.Poll(true, false, true, 1280, 720);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.R));
                InputSystem.Update();
                if (!host.Pressed("mode", keyboard, Mouse.current))
                    throw new InvalidOperationException("Rebound R did not work after release");
                host.Options.SetKey(host.Options.Index("mode"), "KeyT");
                host.Options.SetKey(host.Options.Index("repair"), "KeyR");
                ResetAndRelease();
                mouse = InputSystem.AddDevice<Mouse>("QUB3FlightEditorWheel");
                mouse.MakeCurrent();
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                InputSystem.Update();
                host.Reset();
                if (host.Held("fire1", keyboard, mouse))
                    throw new InvalidOperationException("Held mouse fire leaked from overlay");
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left).WithButton(MouseButton.Right));
                InputSystem.Update();
                if (!host.Held("fire2", keyboard, mouse) || host.Held("fire1", keyboard, mouse))
                    throw new InvalidOperationException("New mouse button blocked by held left button");
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                host.Poll(true, false, true, 1280, 720);
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                InputSystem.Update();
                if (!host.Held("fire1", keyboard, mouse))
                    throw new InvalidOperationException("Mouse fire not restored after release");
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                ResetAndRelease();
                int actionFrame = 100;
                void PadFrame() { host.ObserveActionFrame(pad, actionFrame++); }
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.Start));
                InputSystem.Update();
                PadFrame();
                host.Reset();
                if (host.PadHeld("menu", pad))
                    throw new InvalidOperationException("Retained menu button leaked");
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.Start).WithButton(GamepadButton.DpadRight));
                InputSystem.Update();
                PadFrame();
                if (!host.PadPressed("mode", pad) || host.PadHeld("menu", pad))
                    throw new InvalidOperationException("New pad mode blocked by held menu");
                InputSystem.QueueStateEvent(pad, new GamepadState());
                InputSystem.Update();
                PadFrame();
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.Start));
                InputSystem.Update();
                PadFrame();
                if (!host.PadPressed("menu", pad))
                    throw new InvalidOperationException("Pad menu not restored after physical release");
                ResetAndRelease();
                // Unity's physical enum is Digit1..Digit9, then Digit0 (not 0..9).
                // Validate real device bits, independently of the native decoder.
                var physicalDigits = new[] { Key.Digit0, Key.Digit1, Key.Digit2, Key.Digit3,
                    Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
                for (int number = 0; number < physicalDigits.Length; number++)
                {
                    host.Options.SetKey(host.Options.Index("mode"), "Digit" + number);
                    ResetAndRelease();
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(physicalDigits[number]));
                    InputSystem.Update();
                    if (!host.Pressed("mode", keyboard, mouse)
                        || !NativeFlightInput.ReadKey("Digit" + number, keyboard, mouse))
                        throw new InvalidOperationException("Physical digit binding differs: " + number);
                }
                host.Options.SetKey(host.Options.Index("mode"), "Backquote");
                ResetAndRelease();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Backquote));
                InputSystem.Update();
                if (!host.Pressed("mode", keyboard, mouse))
                    throw new InvalidOperationException("Physical Backquote binding differs");
                // New ordinary physical codes: actual InputSystem device bits, capture,
                // wrong-key refusal and retained-key release across overlay reset.
                foreach (var sample in new[] {
                    (code: "Minus", key: Key.Minus), (code: "Backspace", key: Key.Backspace),
                    (code: "Home", key: Key.Home), (code: "F1", key: Key.F1),
                    (code: "NumpadEnter", key: Key.NumpadEnter),
                    (code: "NumpadAdd", key: Key.NumpadPlus) })
                {
                    host.Options.SetKey(host.Options.Index("mode"), sample.code);
                    ResetAndRelease();
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.RightArrow));
                    InputSystem.Update();
                    if (host.Pressed("mode", keyboard, mouse) ||
                        NativeFlightInput.ReadKey(sample.code, keyboard, mouse) ||
                        NativeFlightInput.ReadKey("NumpadUnknown", keyboard, mouse) ||
                        NativeFlightInput.ReadKey("Key[", keyboard, mouse) ||
                        NativeFlightInput.ReadKey(null, keyboard, mouse) ||
                        NativeFlightInput.CaptureCode(Key.OEM1) != null)
                        throw new InvalidOperationException("Unrelated physical key aliased " + sample.code);
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(sample.key));
                    InputSystem.Update();
                    if (!host.Pressed("mode", keyboard, mouse) ||
                        !NativeFlightInput.ReadKey(sample.code, keyboard, mouse, true) ||
                        NativeFlightInput.CaptureCode(sample.key) != sample.code)
                        throw new InvalidOperationException("Physical capture/read mismatch " + sample.code);
                    host.Reset();
                    if (host.Held("mode", keyboard, mouse))
                        throw new InvalidOperationException("Retained physical key leaked " + sample.code);
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    InputSystem.Update();
                    host.Poll(true, false, true, 1280, 720);
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(sample.key));
                    InputSystem.Update();
                    if (!host.Pressed("mode", keyboard, mouse))
                        throw new InvalidOperationException("Fresh physical key lost " + sample.code);
                }
                host.Options.SetKey(host.Options.Index("mode"), "KeyT");
                ResetAndRelease();
                mouse.MakeCurrent();
                void Scroll(int count, float sign)
                {
                    for (int n = 0; n < count; n++)
                        InputSystem.QueueStateEvent(
                            mouse,
                            new MouseState { scroll = new Vector2(0, sign) }
                        );
                }
                // Deliberate old-runtime negative control: coalescing happens BEFORE onEvent.
                InputSystem.settings.disableRedundantEventsMerging = false;
                ResetAndRelease();
                Scroll(10, 120);
                InputSystem.Update();
                host.Poll(true, false, true, 1280, 720);
                var coalesced = new ThrottleInput();
                host.ApplyWheels(coalesced);
                Near(
                    coalesced.Throttle,
                    .1,
                    "old merged ten-event control really loses nine steps"
                );
                InputSystem.settings.disableRedundantEventsMerging = true;
                ResetAndRelease();
                Scroll(10, 120);
                InputSystem.Update();
                host.Poll(true, false, true, 1280, 720);
                var ordered = new ThrottleInput();
                host.ApplyWheels(ordered);
                Near(ordered.Throttle, 1, "ten original wheel events clamp at one");
                Scroll(1, 120);
                Scroll(1, -120);
                InputSystem.Update();
                host.Poll(true, false, true, 1280, 720);
                host.ApplyWheels(ordered);
                Near(
                    ordered.Throttle,
                    .9,
                    "opposite wheel events preserve clamp order, not net zero"
                );
                // Regression control: the 65th
                // opposite-sign event after 64 saturated steps must survive.
                ResetAndRelease();
                Scroll(64, 120);
                Scroll(1, -120);
                InputSystem.Update();
                host.Poll(true, false, true, 1280, 720);
                var highBoundary = new ThrottleInput(1);
                host.ApplyWheels(highBoundary);
                Near(highBoundary.Throttle, .9, "65th down event after high clamp");
                ResetAndRelease();
                Scroll(64, -120);
                Scroll(1, 120);
                InputSystem.Update();
                host.Poll(true, false, true, 1280, 720);
                var lowBoundary = new ThrottleInput(-.45);
                host.ApplyWheels(lowBoundary);
                Near(lowBoundary.Throttle, -.35, "65th up event after low clamp");
            }
            finally
            {
                host.Detach();
                if (keyboard != null && keyboard.added)
                    InputSystem.RemoveDevice(keyboard);
                if (originalKeyboard != null && originalKeyboard.added)
                    originalKeyboard.MakeCurrent();
                if (mouse != null && mouse.added)
                    InputSystem.RemoveDevice(mouse);
                if (originalMouse != null && originalMouse.added)
                    originalMouse.MakeCurrent();
                // Keep editor focus/current device as close to its prior state as possible.
                if (pad != null && pad.added)
                    InputSystem.RemoveDevice(pad);
                if (original != null && original.added)
                    original.MakeCurrent();
                playerUpdates.SetValue(manager, oldPlayerUpdates);
                InputSystem.settings.updateMode = oldUpdateMode;
            }
            if ((bool)playerUpdates.GetValue(manager) != oldPlayerUpdates
                || InputSystem.settings.updateMode != oldUpdateMode)
                throw new InvalidOperationException("Input player/manual clock policy was not restored");
            if (InputSystem.settings.disableRedundantEventsMerging != originalMerging)
                throw new InvalidOperationException(
                    "Input merging policy not restored after owned checks"
                );
            Debug.Log(
                "PASS NativeFlightInputChecks: actual raw/processed axes, old merged-wheel negative control, ordered wheel events, independent physical key/mouse/pad release, hotplug and policy teardown"
            );
        }
    }
}
