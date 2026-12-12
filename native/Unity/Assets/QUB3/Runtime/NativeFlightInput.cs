using System;
using Qub3.Native;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Qub3.UnityClient
{
    // InputSystem host for the no-target browser free-flight command map. The caller owns
    // gameplay authority, throttle integration, menu state and fixed-step scheduling.
    // Construct once per NativeApp; Poll reads devices without allocating per frame.
    public sealed class NativeFlightInput
    {
        readonly ControllerCommandMap map = new ControllerCommandMap();
        Mouse lastMouse;
        float lastX,
            lastY;
        bool mousePositionKnown;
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
            mousePositionKnown = false;
            lastMouse = null;
            WheelEvent = false;
            WheelDelta = 0;
            lockKnown = wasLocked = false;
            PointerLockReleased = false;
            wheelBurst.Reset();
            wheelActivity = false;
        }

        // On a pad removal do NOT reset the cursor: browser pollPad clears pad activity,
        // but preserves G.cur. The NativeApp separately resets its throttle on removal.
        // Browser settings for mouse/controller are not implemented in native settings;
        // only the actual source defaults are exposed here.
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
            if (k != null)
            {
                f.AnyKeyDown = k.anyKey.wasPressedThisFrame;
                f.Keyboard = new KeyboardFlightInput
                {
                    W = k.wKey.isPressed,
                    S = k.sKey.isPressed,
                    WPressed = k.wKey.wasPressedThisFrame,
                    SPressed = k.sKey.wasPressedThisFrame,
                    Q = k.qKey.isPressed,
                    E = k.eKey.isPressed,
                    A = k.aKey.isPressed,
                    D = k.dKey.isPressed,
                    Space = k.spaceKey.isPressed,
                    Ctrl = k.leftCtrlKey.isPressed,
                    Shift = k.leftShiftKey.isPressed,
                    X = k.xKey.isPressed,
                    // Browser arrow keys are UI/navigation, not flight steering.
                };
            }
            Gamepad p = Gamepad.current;
            if (p != null)
            {
                // Browser axes are raw; avoid Unity stickDeadzone BEFORE the two source stages.
                var left = p.leftStick.ReadUnprocessedValue();
                var right = p.rightStick.ReadUnprocessedValue();
                f.HasPad = true;
                f.Pad = new GamepadFlightInput
                {
                    LeftX = left.x,
                    LeftY = -left.y,
                    RightX = right.x,
                    RightY = -right.y,
                    South = p.buttonSouth.isPressed,
                    East = p.buttonEast.isPressed,
                    West = p.buttonWest.isPressed,
                    LeftShoulder = p.leftShoulder.isPressed,
                    RightShoulder = p.rightShoulder.isPressed,
                    LeftStickClick = p.leftStickButton.isPressed,
                };
                // pollPad considers every pressed button, not just flight bindings.
                f.AnyPadButton =
                    p.buttonNorth.isPressed
                    || p.startButton.isPressed
                    || p.selectButton.isPressed
                    || p.rightStickButton.isPressed
                    || p.dpad.up.isPressed
                    || p.dpad.down.isPressed
                    || p.dpad.left.isPressed
                    || p.dpad.right.isPressed
                    || p.leftTrigger.ReadValue() > .35f
                    || p.rightTrigger.ReadValue() > .35f;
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
                    m.leftButton.wasPressedThisFrame
                    || m.rightButton.wasPressedThisFrame
                    || m.middleButton.wasPressedThisFrame
                    || m.forwardButton.wasPressedThisFrame
                    || m.backButton.wasPressedThisFrame;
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
                    ControllerPreferences.BrowserDefaults,
                    false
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
                    1,
                    f.RelativePointer
                );
            return map.Step(
                f.Pad,
                f.HasPad,
                true,
                ControllerPreferences.BrowserDefaults,
                false,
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
