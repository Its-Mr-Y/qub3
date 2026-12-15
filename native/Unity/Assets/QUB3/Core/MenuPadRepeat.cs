namespace Qub3.Native
{
    public readonly struct MenuPadPulse
    {
        public readonly bool Up, Down, Left, Right;
        public MenuPadPulse(bool up, bool down, bool left, bool right)
        {
            Up = up;
            Down = down;
            Left = left;
            Right = right;
        }
    }

    // Live pollPad menu navigation: d-pad or left stick past 0.6 steps at once, repeats every 0.2 s
    // while held and re-arms on neutral. Call once per frame with unscaled time.
    public sealed class MenuPadRepeat
    {
        public const double Threshold = .6, Interval = .2;
        double next;
        bool awaitNeutral;

        // Ignore whatever is held now (binding capture) until everything is released.
        public void AwaitNeutral() => awaitNeutral = true;

        public MenuPadPulse Step(bool up, bool down, bool left, bool right,
            double stickX, double stickY, double now)
        {
            up |= stickY > Threshold;
            down |= stickY < -Threshold;
            right |= stickX > Threshold;
            left |= stickX < -Threshold;
            if (!(up || down || left || right))
            {
                next = 0;
                awaitNeutral = false;
                return default;
            }
            if (awaitNeutral || now < next)
                return default;
            next = now + Interval;
            // One axis per step: a diagonal moves the selection without also changing a value.
            bool vertical = up || down;
            return new MenuPadPulse(up, down, left && !vertical, right && !vertical);
        }
    }
}
