using System;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Qub3.UnityClient
{
    // InputSystem host for the no-target browser free-flight command map. The caller owns
    // gameplay authority, throttle integration, menu state and fixed-step scheduling.
    // Construct once per NativeApp; Poll reads devices. Profile allocations on hardware.
    public sealed class NativeFlightInput
    {
        readonly ControllerCommandMap map = new ControllerCommandMap();
        public NativeInputOptions Options { get; set; } = new NativeInputOptions();
        Mouse lastMouse;
        float lastX,
            lastY;
        bool mousePositionKnown;
        bool padAwaitRelease;
        readonly PhysicalReleaseGate releaseGate = new PhysicalReleaseGate();
        Keyboard capturedKeyboard;
        Mouse capturedMouse;
        Gamepad capturedPad;
        bool lockKnown,
            wasLocked;

        // Fold every delivered sign in order; never replay a frame-sized event list.
        WheelBurst wheelBurst;
        bool wheelActivity;
        bool attached;
        InputSettings savedSettings;
        bool savedMergingPolicy;
        public bool WheelHasActivity => wheelActivity;
        public bool PointerLockReleased { get; private set; }

        public double CursorX => map.CursorX;
        public double CursorY => map.CursorY;
        public bool PadActive => map.PadActive;
        public bool PadInputReady => !padAwaitRelease;
        public bool PhysicalStartPressed(Gamepad pad) => !padAwaitRelease && pad != null
            && releaseGate.PadAllowed(9, pad.startButton.isPressed) && pad.startButton.wasPressedThisFrame;
        // Camera uses the SAME retained-control snapshot as flight, not unrestricted raw sticks.
        public void FreecamSticks(Gamepad pad, out Vector2 left, out Vector2 right)
        {
            left = right = Vector2.zero;
            if (pad == null || padAwaitRelease) return;
            var l = pad.leftStick.ReadUnprocessedValue();
            var r = pad.rightStick.ReadUnprocessedValue();
            left = new Vector2(releaseGate.StickAllowed(0, l.x) ? l.x : 0,
                releaseGate.StickAllowed(1, l.y) ? l.y : 0);
            right = new Vector2(releaseGate.StickAllowed(2, r.x) ? r.x : 0,
                releaseGate.StickAllowed(3, r.y) ? r.y : 0);
        }
        public bool PadSteer => map.PadSteer;
        public double WheelDelta { get; private set; }
        public bool WheelEvent { get; private set; }

        // Explicit lifecycle: do not initialize InputSystem in the constructor.
        public void Attach()
        {
            if (attached)
                return;
            // InputSystem otherwise merges wheel events BEFORE onEvent, losing the
            // original per-event sign/order (including opposite steps at a clamp).
            // This is process-local and restored on owned teardown; high-rate device
            // CPU cost still requires hardware profiling.
            savedSettings = InputSystem.settings;
            savedMergingPolicy = savedSettings.disableRedundantEventsMerging;
            savedSettings.disableRedundantEventsMerging = true;
            InputSystem.onEvent += OnInputEvent;
            attached = true;
        }

        public void Detach()
        {
            if (!attached)
                return;
            InputSystem.onEvent -= OnInputEvent;
            if (
                savedSettings != null
                && ReferenceEquals(InputSystem.settings, savedSettings)
                && savedSettings.disableRedundantEventsMerging
            )
                savedSettings.disableRedundantEventsMerging = savedMergingPolicy;
            savedSettings = null;
            attached = false;
            Reset();
        }

        void OnInputEvent(InputEventPtr inputEvent, InputDevice device)
        {
            Mouse mouse = device as Mouse;
            if (
                mouse != null
                && mouse.scroll.ReadValueFromEvent(inputEvent, out var scroll)
                && scroll.y != 0
            )
                RecordWheel(ScrollYToBrowserDelta(scroll.y));
        }

        // No per-event allocations; one bounded clamped-translation composition.
        public void RecordWheel(double browserDeltaY)
        {
            wheelBurst.Record(browserDeltaY);
            if (browserDeltaY != 0 && !double.IsNaN(browserDeltaY))
                wheelActivity = true;
        }

        public void DiscardWheels() { wheelBurst.Reset(); wheelActivity = WheelEvent = false; WheelDelta = 0; }

        public void ApplyWheels(ThrottleInput throttle)
        {
            if (wheelBurst.HasEvents)
                wheelBurst.Apply(throttle);
            else if (WheelEvent)
                throttle.AdjustWheel(WheelDelta, true, true, false);
            wheelBurst.Reset();
            wheelActivity = false;
            WheelEvent = false;
            WheelDelta = 0;
        }

        public void Reset()
        {
            map.Reset();
            CapturePhysicalRelease();
            mousePositionKnown = false;
            lastMouse = null;
            WheelEvent = false;
            WheelDelta = 0;
            lockKnown = wasLocked = false;
            PointerLockReleased = false;
            wheelBurst.Reset();
            wheelActivity = false;
            previousButtons = frameButtons = acceptedButtons = acceptedSource = null;
            acceptedPad = null;
            buttonsFrame = -1;
            // A general overlay/reset must NOT waive a pending hotplug stick/button release.
            // Poll retires padAwaitRelease only after the actual device becomes neutral.
        }

        // Snapshot only controls actually down at a disable/rebind boundary. Reset is
        // also called on EVERY overlay frame; capture those frames, never infer a
        // held key on the next enabled frame. ObserveActionFrame runs before host
        // menu/mode/gear dispatch, so releases retire even before Poll.
        static readonly string[] PhysicalCodes = PhysicalKeyCodes();
        static string[] PhysicalKeyCodes()
        {
            var codes = new string[26 + 10 + 15 + 5];
            int n = 0;
            for (char c = 'A'; c <= 'Z'; c++) codes[n++] = "Key" + c;
            for (char c = '0'; c <= '9'; c++) codes[n++] = "Digit" + c;
            foreach (string code in new[] { "Space", "ControlLeft", "ControlRight",
                "ShiftLeft", "ShiftRight", "AltLeft", "AltRight", "Enter", "Escape",
                "Tab", "Backquote", "ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight" })
                codes[n++] = code;
            for (int i = 0; i < 5; i++) codes[n++] = "Mouse" + i;
            return codes;
        }
        void ObservePhysicalRelease(Keyboard k, Mouse m, Gamepad p)
        {
            if (k != capturedKeyboard) { releaseGate.ClearKeyboard(); capturedKeyboard = k; }
            if (m != capturedMouse) { // Keyboard and mouse share the code set; clear only mouse codes.
                releaseGate.ClearMouse();
                capturedMouse = m;
            }
            if (p != capturedPad) { releaseGate.ClearPad(); capturedPad = p; }
            foreach (string code in PhysicalCodes)
                releaseGate.KeyAllowed(code, ReadKey(code, k, m));
            var buttons = PadButtons(p);
            for (int i = 0; i < 17; i++)
                releaseGate.PadAllowed(i, buttons != null && i < buttons.Length && buttons[i]);
            if (p != null)
            {
                var left = p.leftStick.ReadUnprocessedValue();
                var right = p.rightStick.ReadUnprocessedValue();
                releaseGate.StickAllowed(0, left.x);
                releaseGate.StickAllowed(1, left.y);
                releaseGate.StickAllowed(2, right.x);
                releaseGate.StickAllowed(3, right.y);
            }
        }
        void CapturePhysicalRelease()
        {
            Keyboard k = Keyboard.current;
            Mouse m = Mouse.current;
            Gamepad p = Gamepad.current;
            ObservePhysicalRelease(k, m, p);
            foreach (string code in PhysicalCodes)
                releaseGate.CaptureKey(code, ReadKey(code, k, m));
            releaseGate.CapturePad(PadButtons(p));
            if (p != null)
            {
                var left = p.leftStick.ReadUnprocessedValue();
                var right = p.rightStick.ReadUnprocessedValue();
                releaseGate.CaptureStick(0, left.x);
                releaseGate.CaptureStick(1, left.y);
                releaseGate.CaptureStick(2, right.x);
                releaseGate.CaptureStick(3, right.y);
            }
        }
        bool FreshKeyEdge(Keyboard k, Mouse m)
        {
            bool knownEdge = false;
            foreach (string code in PhysicalCodes)
                if (ReadKey(code, k, m, true))
                {
                    knownEdge = true;
                    if (releaseGate.KeyAllowed(code, ReadKey(code, k, m))) return true;
                }
            // An unmappable punctuation key still counts as fresh keyboard activity
            // in the browser; it cannot become a flight/menu action through Options.
            return !knownEdge && (k?.anyKey.wasPressedThisFrame ?? false);
        }
        bool[] FlightPadButtons(Gamepad p)
        {
            var buttons = frameButtons ?? PadButtons(p);
            if (buttons == null) return null;
            if (acceptedButtons != null && acceptedSource == buttons && acceptedPad == p)
                return acceptedButtons;
            var accepted = (bool[])buttons.Clone();
            for (int i = 0; i < accepted.Length; i++)
                accepted[i] &= releaseGate.PadAllowed(i, buttons[i]);
            acceptedSource = buttons;
            acceptedPad = p;
            acceptedButtons = accepted;
            return accepted;
        }

        // On a pad removal do NOT reset the cursor: browser pollPad clears pad activity,
        // but preserves G.cur. The NativeApp separately resets its throttle on removal.
        // Input options are local and applied to the same ordinary flight sampler.
        public FreeFlightCommandAxes Poll(
            bool flying,
            bool overlay,
            bool focused,
            int width,
            int height,
            bool relativePointer = false
        )
        {
            NativeFlightFrame f = new NativeFlightFrame
            {
                Flying = flying,
                Overlay = overlay,
                Focused = focused,
                Width = width,
                Height = height,
                RelativePointer = relativePointer,
                PointerLockLost = ObservePointerLock(relativePointer),
            };
            Keyboard k = Keyboard.current;
            ObservePhysicalRelease(k, Mouse.current, Gamepad.current);
            if (k != null)
            {
                f.AnyKeyDown = FreshKeyEdge(k, Mouse.current);
                f.Keyboard = new KeyboardFlightInput
                {
                    W = Held("thrUp", k, Mouse.current),
                    S = Held("thrDown", k, Mouse.current),
                    WPressed = Pressed("thrUp", k, Mouse.current),
                    SPressed = Pressed("thrDown", k, Mouse.current),
                    Q = Held("rollL", k, Mouse.current),
                    E = Held("rollR", k, Mouse.current),
                    A = Held("strafeL", k, Mouse.current),
                    D = Held("strafeR", k, Mouse.current),
                    Space = Held("up", k, Mouse.current),
                    Ctrl = Held("down", k, Mouse.current),
                    Shift = Held("boost", k, Mouse.current),
                    X = Held("brake", k, Mouse.current),
                    // Browser arrow keys are UI/navigation, not flight steering.
                };
            }
            Gamepad p = Gamepad.current;
            if (padAwaitRelease) {
                bool physicalHeld = false;
                var buttons = PadButtons(p);
                if (buttons != null) foreach (bool pressed in buttons) physicalHeld |= pressed;
                if (p != null) {
                    var lx = p.leftStick.ReadUnprocessedValue(); var rx = p.rightStick.ReadUnprocessedValue();
                    physicalHeld |= Math.Abs(lx.x) > .05f || Math.Abs(lx.y) > .05f || Math.Abs(rx.x) > .05f || Math.Abs(rx.y) > .05f;
                }
                if (!physicalHeld) padAwaitRelease = false;
            }
            if (p != null && !padAwaitRelease)
            {
                var flightButtons = FlightPadButtons(p);
                // Browser axes are raw; avoid Unity stickDeadzone BEFORE the two source stages.
                var left = p.leftStick.ReadUnprocessedValue();
                var right = p.rightStick.ReadUnprocessedValue();
                f.HasPad = true;
                f.Pad = new GamepadFlightInput
                {
                    LeftX = releaseGate.StickAllowed(0, left.x) ? left.x : 0,
                    LeftY = releaseGate.StickAllowed(1, left.y) ? -left.y : 0,
                    RightX = releaseGate.StickAllowed(2, right.x) ? right.x : 0,
                    RightY = releaseGate.StickAllowed(3, right.y) ? -right.y : 0,
                    South = Options.PadHeld(Options.Index("up"), flightButtons),
                    East = Options.PadHeld(Options.Index("down"), flightButtons),
                    West = Options.PadHeld(Options.Index("brake"), flightButtons),
                    LeftShoulder = Options.PadHeld(Options.Index("rollL"), flightButtons),
                    RightShoulder = Options.PadHeld(Options.Index("rollR"), flightButtons),
                    LeftStickClick = Options.PadHeld(Options.Index("boost"), flightButtons),
                };
                // Browser act(action) includes custom pad buttons even for digital
                // throttle and strafe; analog stick contribution stays in f.Pad.
                var keys = f.Keyboard;
                keys.W |= Options.PadHeld(Options.Index("thrUp"), flightButtons);
                keys.S |= Options.PadHeld(Options.Index("thrDown"), flightButtons);
                keys.WPressed |= PadPressed("thrUp", p);
                keys.SPressed |= PadPressed("thrDown", p);
                keys.A |= Options.PadHeld(Options.Index("strafeL"), flightButtons);
                keys.D |= Options.PadHeld(Options.Index("strafeR"), flightButtons);
                f.Keyboard = keys;
                // Browser PAD.active is earned by ANY reported physical button,
                // including unbound/remapped A/B/X/LB/RB/L3; presence alone is not activity.
                var physicalButtons = flightButtons;
                if (physicalButtons != null)
                    foreach (bool down in physicalButtons) f.AnyPadButton |= down;
            }
            // Never synthesize an absolute (0,0) mousemove on the first poll.
            // The first device sample establishes a baseline; later position changes
            // provide evidence of movement. Explicit Step frames can represent a
            // zero-movement real event that InputSystem polling cannot recover.
            Mouse m = Mouse.current;
            if (m != null)
            {
                var pos = m.position.ReadValue(); // InputSystem screen origin: bottom-left.
                var delta = m.delta.ReadValue();
                f.MouseX = pos.x;
                f.MouseY = ScreenYToClient(pos.y, height);
                f.DeltaX = delta.x;
                f.DeltaY = -delta.y;
                // Use low-level event signs where present, otherwise the polling fallback.
                f.WheelDelta = wheelBurst.HasEvents
                    ? wheelBurst.FirstSign
                    : ScrollYToBrowserDelta(m.scroll.ReadValue().y);
                f.WheelEvent = wheelBurst.HasEvents || f.WheelDelta != 0;
                f.WheelOwnership = wheelActivity;
                f.MouseButtonDown =
                    FreshKeyEdge(null, m);
                f.MouseMoved = ObservePointer(m, pos.x, pos.y, delta.x, delta.y);
            }
            else
            {
                lastMouse = null;
                mousePositionKnown = false;
            }
            var axes = Step(f);
            PointerLockReleased = f.PointerLockLost;
            return axes;
        }

        static readonly UnityEngine.InputSystem.Key[] Letters = {
            UnityEngine.InputSystem.Key.A, UnityEngine.InputSystem.Key.B, UnityEngine.InputSystem.Key.C,
            UnityEngine.InputSystem.Key.D, UnityEngine.InputSystem.Key.E, UnityEngine.InputSystem.Key.F,
            UnityEngine.InputSystem.Key.G, UnityEngine.InputSystem.Key.H, UnityEngine.InputSystem.Key.I,
            UnityEngine.InputSystem.Key.J, UnityEngine.InputSystem.Key.K, UnityEngine.InputSystem.Key.L,
            UnityEngine.InputSystem.Key.M, UnityEngine.InputSystem.Key.N, UnityEngine.InputSystem.Key.O,
            UnityEngine.InputSystem.Key.P, UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.R,
            UnityEngine.InputSystem.Key.S, UnityEngine.InputSystem.Key.T, UnityEngine.InputSystem.Key.U,
            UnityEngine.InputSystem.Key.V, UnityEngine.InputSystem.Key.W, UnityEngine.InputSystem.Key.X,
            UnityEngine.InputSystem.Key.Y, UnityEngine.InputSystem.Key.Z
        };
        public static bool ReadKey(string code, Keyboard k, Mouse m, bool edge = false)
        {
            if (code.StartsWith("Mouse", StringComparison.Ordinal))
            {
                if (m == null) return false;
                var button = int.Parse(code.Substring(5)) == 0 ? m.leftButton :
                    int.Parse(code.Substring(5)) == 1 ? m.middleButton :
                    int.Parse(code.Substring(5)) == 2 ? m.rightButton :
                    int.Parse(code.Substring(5)) == 3 ? m.backButton : m.forwardButton;
                return edge ? button.wasPressedThisFrame : button.isPressed;
            }
            if (k == null) return false;
            UnityEngine.InputSystem.Key key;
            if (code.Length == 4 && code.StartsWith("Key", StringComparison.Ordinal)) key = Letters[code[3] - 'A'];
            else if (code.Length == 6 && code.StartsWith("Digit", StringComparison.Ordinal)) key =
                code[5] == '0' ? UnityEngine.InputSystem.Key.Digit0 :
                (UnityEngine.InputSystem.Key)((int)UnityEngine.InputSystem.Key.Digit1 + code[5] - '1');
            else key = code == "Space" ? UnityEngine.InputSystem.Key.Space :
                code == "ControlLeft" ? UnityEngine.InputSystem.Key.LeftCtrl :
                code == "ControlRight" ? UnityEngine.InputSystem.Key.RightCtrl :
                code == "ShiftLeft" ? UnityEngine.InputSystem.Key.LeftShift :
                code == "ShiftRight" ? UnityEngine.InputSystem.Key.RightShift :
                code == "AltLeft" ? UnityEngine.InputSystem.Key.LeftAlt :
                code == "AltRight" ? UnityEngine.InputSystem.Key.RightAlt :
                code == "Enter" ? UnityEngine.InputSystem.Key.Enter :
                code == "Escape" ? UnityEngine.InputSystem.Key.Escape :
                code == "Tab" ? UnityEngine.InputSystem.Key.Tab :
                code == "Backquote" ? UnityEngine.InputSystem.Key.Backquote :
                code == "Backquote" ? UnityEngine.InputSystem.Key.Backquote :
                code == "ArrowUp" ? UnityEngine.InputSystem.Key.UpArrow :
                code == "ArrowDown" ? UnityEngine.InputSystem.Key.DownArrow :
                code == "ArrowLeft" ? UnityEngine.InputSystem.Key.LeftArrow :
                UnityEngine.InputSystem.Key.RightArrow;
            var control = k[key];
            return edge ? control.wasPressedThisFrame : control.isPressed;
        }
        public bool Held(string action, Keyboard k, Mouse m) => KeyAction(action, k, m, false);
        public bool Pressed(string action, Keyboard k, Mouse m) => KeyAction(action, k, m, true);
        bool KeyAction(string action, Keyboard keyboard, Mouse mouse, bool edge)
        {
            int i = Options.Index(action);
            if (i < 0) return false;
            string code = Options.Key(i);
            return code.Length > 0 && releaseGate.KeyAllowed(code, ReadKey(code, keyboard, mouse))
                && ReadKey(code, keyboard, mouse, edge);
        }
        public static bool[] PadButtons(Gamepad p)
        {
            if (p == null) return null;
            return new[] { p.buttonSouth.isPressed, p.buttonEast.isPressed, p.buttonWest.isPressed,
                p.buttonNorth.isPressed, p.leftShoulder.isPressed, p.rightShoulder.isPressed,
                p.leftTrigger.ReadValue() > .35f, p.rightTrigger.ReadValue() > .35f,
                p.selectButton.isPressed, p.startButton.isPressed, p.leftStickButton.isPressed,
                p.rightStickButton.isPressed, p.dpad.up.isPressed, p.dpad.down.isPressed,
                p.dpad.left.isPressed, p.dpad.right.isPressed, false };
        }
        bool[] previousButtons;
        bool[] frameButtons;
        bool[] acceptedButtons, acceptedSource;
        Gamepad acceptedPad;
        int buttonsFrame = -1;
        // New/current physical devices are neutral until all held buttons/sticks
        // release; no inferred controller label is treated as input evidence.
        public void PadChanged() {
            padAwaitRelease = true;
            releaseGate.ClearPad();
            capturedPad = Gamepad.current;
            acceptedButtons = acceptedSource = null;
            acceptedPad = null;
        }
        public void ObserveActionFrame(Gamepad pad, int frame)
        {
            if (buttonsFrame == frame) return;
            ObservePhysicalRelease(Keyboard.current, Mouse.current, pad);
            previousButtons = frameButtons;
            frameButtons = PadButtons(pad);
            acceptedButtons = acceptedSource = null;
            acceptedPad = null;
            Options.UpdatePadButtons(frameButtons);
            buttonsFrame = frame;
        }
        public bool PadHeld(string action, Gamepad p) => !padAwaitRelease && Options.PadHeld(Options.Index(action), p == null ? null : FlightPadButtons(p));
        public bool PadPressed(string action, Gamepad p) =>
            !padAwaitRelease && p != null && Options.PadHeld(Options.Index(action), FlightPadButtons(p)) &&
            !Options.PadHeld(Options.Index(action), previousButtons);

        // Track an already-held native lock; we never acquire one. A formerly
        // locked exit is a release/menu action, not merely a cursor recenter.
        public bool ObservePointerLock(bool locked)
        {
            bool lost = lockKnown && wasLocked && !locked;
            lockKnown = true;
            wasLocked = locked;
            return lost;
        }

        // Polling cannot detect a same-coordinate mousemove DOM event. This observer
        // rejects the initial (0,0) position and a newly-current device's stale state;
        // later changed positions OR nonzero deltas are native movement evidence.
        public bool ObservePointer(Mouse device, float x, float y, float dx, float dy)
        {
            bool moved =
                lastMouse == device
                && mousePositionKnown
                && (x != lastX || y != lastY || dx != 0 || dy != 0);
            lastMouse = device;
            lastX = x;
            lastY = y;
            mousePositionKnown = true;
            return moved;
        }

        // Browser client coordinates are top-left; Unity pointer coordinates are bottom-left.
        public static double ScreenYToClient(double unityY, int height) => height - unityY;

        // InputSystem scroll positive is wheel up; DOM WheelEvent.deltaY is down-positive.
        public static double ScrollYToBrowserDelta(double unityScrollY) => -unityScrollY;

        // Explicit frame seam: standalone checks exercise the *actual* runtime mapper
        // with real imported Unity references and no fabricated Unity runtime.
        public FreeFlightCommandAxes Step(NativeFlightFrame f)
        {
            if (!f.Focused || !f.Flying || f.Overlay || f.Width <= 0 || f.Height <= 0)
            {
                Reset();
                return map.Step(
                    default(GamepadFlightInput),
                    false,
                    false,
                    Options.Controller,
                    Options.InvertY
                );
            }
            map.SetViewport(f.Width, f.Height);
            WheelEvent = f.WheelEvent;
            WheelDelta = f.WheelDelta;
            if (
                f.AnyKeyDown
                || f.MouseButtonDown
                || f.WheelOwnership
                || (f.WheelEvent && f.WheelDelta != 0 && !double.IsNaN(f.WheelDelta))
            )
                map.KeyboardActivity(); // browser keydown/mousedown/wheel clears PAD.active
            if (f.PointerLockLost)
                map.PointerLockLost();
            if (f.MouseMoved)
                map.MouseMove(
                    f.MouseX,
                    f.MouseY,
                    f.DeltaX,
                    f.DeltaY,
                    f.Width,
                    f.Height,
                    Options.MouseSensitivity,
                    f.RelativePointer
                );
            return map.Step(
                f.Pad,
                f.HasPad,
                true,
                Options.Controller,
                Options.InvertY,
                f.Keyboard,
                f.AnyPadButton
            );
        }
    }

    // Defaults only: global inversion, pad-only inversion, mouse sensitivity,
    // remapping and target assist must not masquerade as implemented settings.
    public struct NativeFlightFrame
    {
        public bool Flying,
            Overlay,
            Focused,
            HasPad,
            AnyPadButton,
            AnyKeyDown;
        public bool MouseMoved,
            MouseButtonDown,
            WheelEvent,
            WheelOwnership,
            RelativePointer,
            PointerLockLost;
        public int Width,
            Height;
        public double MouseX,
            MouseY,
            DeltaX,
            DeltaY,
            WheelDelta;
        public KeyboardFlightInput Keyboard;
        public GamepadFlightInput Pad;
    }
}
