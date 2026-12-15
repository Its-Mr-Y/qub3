using System;

namespace Qub3.Native
{
    // Browser free-flight lane only. These values are the pre-quantization playerCtl
    // axes, not camera angles, a target lock, or a wire/physics implementation.
    public struct FreeFlightCommandAxes
    {
        public double Yaw,
            Pitch,
            Roll,
            Strafe,
            Lift,
            PadThrottleY;
        public bool Boost,
            Brake,
            ThrottleUp,
            ThrottleDown,
            UpPress,
            DownPress;
        public double CursorX,
            CursorY; // G.cur / cursorR(), positive right/down
        public bool PadActive,
            PadSteer;
    }

    // G.cur, PAD.active and PAD.steer persist across frames. Use a new instance on
    // spawn/reset; do not treat a neutral controller as a mouse-pointer reset.
    public sealed class ControllerCommandMap
    {
        double cursorX,
            cursorY;
        double radius = 216; // viewport is supplied explicitly; initial default is 1280x720
        bool active,
            steer;
        public double CursorX => cursorX;
        public double CursorY => cursorY;
        public bool PadActive => active;
        public bool PadSteer => steer;

        public void Reset()
        {
            cursorX = cursorY = 0;
            active = steer = false;
        }

        // Call after the host's actual mouse cursor event; pointer movement clears
        // PAD.active and PAD.steer, but keyboard events clear only PAD.active.
        public void PointerCursor(double normalizedX, double normalizedY)
        {
            active = steer = false;
            cursorX = normalizedX;
            cursorY = normalizedY;
            Cap(ref cursorX, ref cursorY);
        }

        public void KeyboardActivity()
        {
            active = false;
        }

        // Original G.cur stores pixels, not normalized displacement. Updating the
        // viewport changes the denominator of playerCtl without moving those pixels.
        public void SetViewport(double width, double height)
        {
            if (width <= 0 || height <= 0 || double.IsNaN(width) || double.IsNaN(height))
                throw new ArgumentOutOfRangeException(nameof(width));
            double newRadius = Math.Min(width, height) * .3;
            cursorX *= radius / newRadius;
            cursorY *= radius / newRadius;
            radius = newRadius;
        }

        // Browser mousemove event (not just an already-normalized cursor target).
        // Host should call this only while match && !released && !freecam;
        // pointer lock uses accumulated movement, unlocked uses absolute client pixels.
        public void MouseMove(
            double clientX,
            double clientY,
            double movementX,
            double movementY,
            double width,
            double height,
            double sensitivity,
            bool locked
        )
        {
            SetViewport(width, height);
            if (movementX != 0 || movementY != 0)
                active = false;
            steer = false;
            double x = locked
                ? cursorX * radius + movementX * sensitivity
                : (clientX - width / 2) * sensitivity;
            double y = locked
                ? cursorY * radius + movementY * sensitivity
                : (clientY - height / 2) * sensitivity;
            double magnitude = Math.Sqrt(x * x + y * y);
            if (magnitude > radius)
            {
                x *= radius / magnitude;
                y *= radius / magnitude;
            }
            cursorX = x / radius;
            cursorY = y / radius;
        }

        // Source pointerlockchange zeros G.cur, but does not clear PAD state.
        // Host separately gates released commands after a formerly locked exit.
        public void PointerLockLost()
        {
            cursorX = cursorY = 0;
        }

        public void TakeStick()
        {
            cursorX = cursorY = 0;
        }

        // The raw Y axes must be browser-positive-down (Unity stick.y is negated).
        // hasDevice=false mimics pollPad removal: PAD axes/activity are cleared,
        // but G.cur persists. flying=false means no playerCtl call (release/menu).
        // GlobalInvert is me.set.inv, distinct from controller-only padInv.
        public FreeFlightCommandAxes Step(
            GamepadFlightInput pad,
            bool hasDevice,
            bool flying,
            ControllerPreferences preferences,
            bool globalInvert,
            KeyboardFlightInput keyboard = default(KeyboardFlightInput),
            bool anyButtonPressed = false
        )
        {
            FlightAxes p = hasDevice ? FlightInputMap.Gamepad(pad, preferences) : new FlightAxes();
            // The previous proposal's Yaw/Pitch ARE -normalized cursor targets,
            // not playerCtl's final command. Reuse its actual swap/dead/sens/cap.
            double rx = -p.Yaw,
                ry = -p.Pitch;
            if (!hasDevice)
            {
                active = steer = false;
            }
            else if (
                rx != 0
                || ry != 0
                || p.Strafe != 0
                || p.PadThrottleY != 0
                || pad.South
                || pad.East
                || pad.West
                || pad.LeftShoulder
                || pad.RightShoulder
                || pad.LeftStickClick
                || anyButtonPressed
            )
                active = true;
            // Browser frame cursor assignment happens only in match with P,
            // PAD.active and !released; previous nonzero steer triggers one zero
            // write after a stick returns to center.
            if (flying && active && (rx != 0 || ry != 0 || steer))
            {
                steer = rx != 0 || ry != 0;
                cursorX = rx;
                cursorY = ry;
            }
            if (!flying)
                return new FreeFlightCommandAxes
                {
                    CursorX = cursorX,
                    CursorY = cursorY,
                    PadActive = active,
                    PadSteer = steer,
                };
            double nx = cursorX,
                ny = cursorY;
            double m = Math.Sqrt(nx * nx + ny * ny);
            if (m < .05)
                nx = ny = 0;
            else
            {
                double scale = Math.Min(1, (m - .05) / .95) / m;
                nx *= scale;
                ny *= scale;
            }
            // playerCtl uses act(k) OR padHeld(binding): opposing keyboard/pad
            // roll/lift buttons cancel; strafe alone adds digital to PAD.lx.
            return new FreeFlightCommandAxes
            {
                Yaw = -nx,
                Pitch = -ny * (globalInvert ? -1 : 1),
                Roll =
                    (keyboard.Q || (hasDevice && pad.LeftShoulder) ? 1 : 0)
                    - (keyboard.E || (hasDevice && pad.RightShoulder) ? 1 : 0),
                Lift =
                    (keyboard.Space || (hasDevice && pad.South) ? 1 : 0)
                    - (keyboard.Ctrl || (hasDevice && pad.East) ? 1 : 0),
                Strafe = Clamp((keyboard.D ? 1 : 0) - (keyboard.A ? 1 : 0) + p.Strafe),
                PadThrottleY = p.PadThrottleY,
                ThrottleUp = keyboard.W,
                ThrottleDown = keyboard.S,
                UpPress = keyboard.WPressed,
                DownPress = keyboard.SPressed,
                // Live v26.1: held boost and air brake are both reported (the server times the
                // engine overload); the shared flight step gives no boost thrust while braking.
                Boost = keyboard.Shift || (hasDevice && pad.LeftStickClick),
                Brake = keyboard.X || (hasDevice && pad.West),
                CursorX = cursorX,
                CursorY = cursorY,
                PadActive = active,
                PadSteer = steer,
            };
        }

        private static double Clamp(double v) => Math.Max(-1, Math.Min(1, v));

        private static void Cap(ref double x, ref double y)
        {
            double m = Math.Sqrt(x * x + y * y);
            if (m > 1)
            {
                x /= m;
                y /= m;
            }
        }
    }
}
