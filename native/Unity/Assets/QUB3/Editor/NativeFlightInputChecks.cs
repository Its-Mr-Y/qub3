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
            Gamepad original = Gamepad.current;
            Mouse originalMouse = Mouse.current,
                mouse = null;
            bool originalMerging = InputSystem.settings.disableRedundantEventsMerging;
            Gamepad pad = null;
            var host = new NativeFlightInput();
            try
            {
                host.Attach();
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
                host.Reset();
                State(0, 0, .12f, 0);
                cmd = host.Poll(true, false, true, 1280, 720);
                Near(cmd.Yaw, 0, "subdeadzone yaw");
                Near(cmd.CursorX, 0, "subdeadzone cursor");
                host.Reset();
                State(0, 0, .2f, 0);
                cmd = host.Poll(true, false, true, 1280, 720);
                Near(cmd.Yaw, 0, "second cursor .05 radial deadzone");
                Near(cmd.CursorX, .014266801472725474, "pre-second-deadzone cursor");
                mouse = InputSystem.AddDevice<Mouse>("QUB3FlightEditorWheel");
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
                host.Reset();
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
                host.Reset();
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
                host.Reset();
                Scroll(64, 120);
                Scroll(1, -120);
                InputSystem.Update();
                host.Poll(true, false, true, 1280, 720);
                var highBoundary = new ThrottleInput(1);
                host.ApplyWheels(highBoundary);
                Near(highBoundary.Throttle, .9, "65th down event after high clamp");
                host.Reset();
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
                if (mouse != null && mouse.added)
                    InputSystem.RemoveDevice(mouse);
                if (originalMouse != null && originalMouse.added)
                    originalMouse.MakeCurrent();
                // Keep editor focus/current device as close to its prior state as possible.
                if (pad != null && pad.added)
                    InputSystem.RemoveDevice(pad);
                if (original != null && original.added)
                    original.MakeCurrent();
            }
            if (InputSystem.settings.disableRedundantEventsMerging != originalMerging)
                throw new InvalidOperationException(
                    "Input merging policy not restored after owned checks"
                );
            Debug.Log(
                "PASS NativeFlightInputChecks: actual raw/processed axes, old merged-wheel negative control, ordered wheel events and policy teardown"
            );
        }
    }
}
