using System;

namespace Qub3.Native
{
    // Transcription of public/_partB.js:setFlightThrottle. Supply predicted forward speed
    // along rotation * (0,0,-1), and a monotonic millisecond clock (not wall time).
    public sealed class ThrottleInput
    {
        public double Throttle { get; private set; }
        public int StopDirection { get; private set; }
        public double StopUntilMs { get; private set; }

        public ThrottleInput(double initialThrottle = 0)
        {
            Throttle = initialThrottle;
        }

        // A lifecycle reset is not a browser throttle step: it discards holds on spawn,
        // disconnect, focus loss, menu transition, sign-out, or pad removal.
        public void Reset(double throttle = 0)
        {
            Throttle = throttle;
            StopDirection = 0;
            StopUntilMs = 0;
        }

        // Original _partC wheel listener: one step per delivered wheel event, not
        // proportional to delta magnitude. Host passes match/P/!released eligibility;
        // an overlay alone is not a browser wheel gate. This does not cancel a hold.
        // NaN follows JS Math.sign/clamp and remains NaN until Update or Reset.
        public void AdjustWheel(double deltaY, bool match, bool hasPlayer, bool released)
        {
            if (!match || !hasPlayer || released)
                return;
            double sign =
                double.IsNaN(deltaY) ? double.NaN
                : deltaY > 0 ? 1
                : deltaY < 0 ? -1
                : 0;
            Throttle = Clamp(Throttle - sign * .1, -.45, 1);
        }

        // Only the wheel composer may replace throttle; never touch hold timers or direction.
        internal void ApplyWheelTranslation(
            int steps,
            double lower,
            double upper,
            bool constantMap,
            double value,
            bool isNaN
        )
        {
            Throttle =
                double.IsNaN(Throttle) || isNaN ? double.NaN
                : constantMap ? value
                : Clamp(Throttle + steps * .1, lower, upper);
        }

        public bool Update(
            double dtSeconds,
            double nowMs,
            double forwardSpeed,
            bool throttleUp,
            bool throttleDown,
            ref bool throttleUpPress,
            ref bool throttleDownPress,
            double padLeftStickY,
            bool engineOff,
            bool brake
        )
        {
            bool pressed = throttleUpPress || throttleDownPress;
            double input = Clamp(
                (throttleUp || throttleUpPress ? 1 : 0)
                    - (throttleDown || throttleDownPress ? 1 : 0)
                    - padLeftStickY,
                -1,
                1
            );
            throttleUpPress = throttleDownPress = false;
            int direction = Math.Sign(input);
            if (pressed || direction != StopDirection)
                StopDirection = 0;
            if (engineOff || brake)
            {
                Throttle = 0;
                StopDirection = 0;
                return false;
            }
            if (direction == 0)
                return false;
            double next = Clamp(Throttle + input * dtSeconds * 1.3, -.45, 1);
            if (StopDirection == 0)
            {
                bool opposesThrottle = Throttle * direction < 0;
                bool crossesNeutral = opposesThrottle && next * direction >= 0;
                bool opposesMotion = forwardSpeed * direction < -1e-8;
                if (
                    crossesNeutral
                    || (
                        Math.Abs(forwardSpeed) < 10
                        && (opposesThrottle || (opposesMotion && (pressed || Throttle == 0)))
                    )
                )
                {
                    StopDirection = direction;
                    StopUntilMs = nowMs + 250;
                }
            }
            if (StopDirection != 0 && nowMs < StopUntilMs)
            {
                Throttle = 0;
                return true;
            }
            Throttle = next;
            return false;
        }

        private static double Clamp(double x, double lo, double hi) =>
            Math.Max(lo, Math.Min(hi, x));
    }

    // Source default bindings in public/_partC.js:ACTIONS. These plain records are
    // deliberately independent of Unity so keyboard and gamepad can be tested separately.
    // Peripheral rebinding is not implemented; controller preferences use the overload below.
    public struct KeyboardFlightInput
    {
        public bool W,
            S,
            WPressed,
            SPressed,
            Left,
            Right,
            Up,
            Down,
            Q,
            E,
            A,
            D,
            Space,
            Ctrl,
            Shift,
            X;
    }

    public struct GamepadFlightInput
    {
        // Raw standard gamepad axes (-1..1); controller Y positive is down.
        public double LeftX,
            LeftY,
            RightX,
            RightY;

        // Browser defaults: A=up, B=down, X=brake, LB/RB=roll, L3=boost.
        public bool South,
            East,
            West,
            LeftShoulder,
            RightShoulder,
            LeftStickClick;
    }

    public struct FlightAxes
    {
        public double Yaw,
            Pitch,
            Roll,
            Strafe,
            Lift,
            PadThrottleY;
        public bool ThrottleUp,
            ThrottleDown,
            UpPress,
            DownPress,
            Boost,
            Brake;
    }

    // Optional local controller preferences. Construct at the local input boundary, never
    // from untrusted flight/network payloads. Values match the browser settings sliders.
    public readonly struct ControllerPreferences
    {
        public double Deadzone { get; }
        public double Sensitivity { get; }
        public bool InvertPitch { get; }
        public bool SwapSticks { get; }

        public ControllerPreferences(
            double deadzone,
            double sensitivity,
            bool invertPitch = false,
            bool swapSticks = false
        )
        {
            Deadzone = Bound(deadzone, .05, .35, .15);
            Sensitivity = Bound(sensitivity, .4, 2, 1);
            InvertPitch = invertPitch;
            SwapSticks = swapSticks;
        }

        // default(ControllerPreferences) is intentionally not an opt-in: the original
        // Gamepad(p) remains the default path. Use BrowserDefaults when opting in.
        public static ControllerPreferences BrowserDefaults => new ControllerPreferences(.15, 1);

        private static double Bound(double value, double min, double max, double fallback) =>
            double.IsNaN(value) || double.IsInfinity(value)
                ? fallback
                : Math.Max(min, Math.Min(max, value));
    }

    public static class FlightInputMap
    {
        // Original defaults: Y / View+D-pad up toggles engines;
        // N / View+D-pad down toggles landing gear. View alone is scoreboard,
        // not reconnect; right-stick click switches camera, not engine.
        public static bool EngineToggle(bool keyboardYPress, bool viewHeld, bool padUpPress) =>
            keyboardYPress || (viewHeld && padUpPress);

        public static bool GearToggle(bool keyboardNPress, bool viewHeld, bool padDownPress) =>
            keyboardNPress || (viewHeld && padDownPress);

        public static FlightAxes Keyboard(KeyboardFlightInput k) =>
            new FlightAxes
            {
                Yaw = Axis(k.Left, k.Right),
                Pitch = Axis(k.Up, k.Down),
                Roll = Axis(k.Q, k.E),
                Strafe = Axis(k.D, k.A),
                Lift = Axis(k.Space, k.Ctrl),
                ThrottleUp = k.W,
                ThrottleDown = k.S,
                UpPress = k.WPressed,
                DownPress = k.SPressed,
                Boost = k.Shift,
                Brake = k.X,
            };

        public static FlightAxes Gamepad(GamepadFlightInput p)
        {
            // public/_partC.js:dead uses radial d=.15, exponent 1.5. Left Y
            // directly supplies PAD.ly (not the right/left analog triggers).
            Dead(p.LeftX, p.LeftY, out double lx, out double ly);
            Dead(p.RightX, p.RightY, out double rx, out double ry);
            return new FlightAxes
            {
                Yaw = -rx,
                Pitch = -ry,
                Strafe = lx,
                PadThrottleY = ly,
                Lift = Axis(p.South, p.East),
                Roll = Axis(p.LeftShoulder, p.RightShoulder),
                Boost = p.LeftStickClick,
                Brake = p.West,
            };
        }

        // The gamepad axes must be raw browser-standard order (Unity's positive-up
        // Y axes are negated by the caller). Swap occurs BEFORE both radial deadzones,
        // throttle, and aim, exactly as in pollPad(). Buttons do not swap.
        // Browser G.cur/Rm is relative cursor displacement, not instantaneous camera
        // rotation; this map exposes that normalized target using existing FlightAxes.
        public static FlightAxes Gamepad(GamepadFlightInput p, ControllerPreferences preferences)
        {
            double deadzone = preferences.Deadzone;
            double sensitivity = preferences.Sensitivity;
            // Zero-initialized structs are not valid slider settings: use defaults.
            if (deadzone == 0)
                deadzone = .15;
            if (sensitivity == 0)
                sensitivity = 1;
            // Preserve the original overload bit-for-bit at the browser defaults.
            if (
                deadzone == .15
                && sensitivity == 1
                && !preferences.InvertPitch
                && !preferences.SwapSticks
            )
                return Gamepad(p);
            Dead(
                preferences.SwapSticks ? p.RightX : p.LeftX,
                preferences.SwapSticks ? p.RightY : p.LeftY,
                deadzone,
                out double lx,
                out double ly
            );
            Dead(
                preferences.SwapSticks ? p.LeftX : p.RightX,
                preferences.SwapSticks ? p.LeftY : p.RightY,
                deadzone,
                out double rx,
                out double ry
            );
            double aimX = rx * sensitivity;
            double aimY = ry * sensitivity * (preferences.InvertPitch ? -1 : 1);
            double magnitude = Math.Sqrt(aimX * aimX + aimY * aimY);
            if (magnitude > 1)
            {
                aimX /= magnitude;
                aimY /= magnitude;
            }
            return new FlightAxes
            {
                Yaw = -aimX,
                Pitch = -aimY,
                Strafe = lx,
                PadThrottleY = ly,
                Lift = Axis(p.South, p.East),
                Roll = Axis(p.LeftShoulder, p.RightShoulder),
                Boost = p.LeftStickClick,
                Brake = p.West,
            };
        }

        public static FlightAxes Combine(FlightAxes k, FlightAxes p) =>
            new FlightAxes
            {
                Yaw = Clamp(k.Yaw + p.Yaw),
                Pitch = Clamp(k.Pitch + p.Pitch),
                Roll = Clamp(k.Roll + p.Roll),
                Strafe = Clamp(k.Strafe + p.Strafe),
                Lift = Clamp(k.Lift + p.Lift),
                PadThrottleY = p.PadThrottleY,
                ThrottleUp = k.ThrottleUp,
                ThrottleDown = k.ThrottleDown,
                UpPress = k.UpPress,
                DownPress = k.DownPress,
                Boost = k.Boost || p.Boost,
                Brake = k.Brake || p.Brake,
            };

        private static int Axis(bool positive, bool negative) =>
            (positive ? 1 : 0) - (negative ? 1 : 0);

        private static double Clamp(double n) => Math.Max(-1, Math.Min(1, n));

        private static void Dead(double x, double y, double d, out double dx, out double dy)
        {
            double m = Math.Sqrt(x * x + y * y);
            if (m < d || m == 0)
            {
                dx = dy = 0;
                return;
            }
            double scale = Math.Pow(Math.Min(1, (m - d) / (1 - d)), 1.5) / m;
            dx = x * scale;
            dy = y * scale;
        }

        private static void Dead(double x, double y, out double dx, out double dy)
        {
            double m = Math.Sqrt(x * x + y * y);
            if (m < .15 || m == 0)
            {
                dx = dy = 0;
                return;
            }
            double scale = Math.Pow(Math.Min(1, (m - .15) / .85), 1.5) / m;
            dx = x * scale;
            dy = y * scale;
        }
    }
}
