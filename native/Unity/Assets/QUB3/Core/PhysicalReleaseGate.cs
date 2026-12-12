using System.Collections.Generic;

namespace Qub3.Native
{
    // A captured PHYSICAL control, not an action or a global keyboard latch.
    // An unrelated new key/button is never made to wait for the captured one.
    public sealed class PhysicalReleaseGate
    {
        readonly HashSet<string> keys = new HashSet<string>();
        readonly bool[] pad = new bool[17];
        readonly bool[] sticks = new bool[4];

        public void ClearKeyboard()
        {
            keys.RemoveWhere(code => !code.StartsWith("Mouse", System.StringComparison.Ordinal));
        }
        public void ClearMouse()
        {
            keys.RemoveWhere(code => code.StartsWith("Mouse", System.StringComparison.Ordinal));
        }
        public void ClearPad()
        {
            System.Array.Clear(pad, 0, pad.Length);
            System.Array.Clear(sticks, 0, sticks.Length);
        }
        public void CaptureStick(int axis, float value) => sticks[axis] = System.Math.Abs(value) > .05f;
        public bool StickAllowed(int axis, float value)
        {
            if (System.Math.Abs(value) <= .05f) sticks[axis] = false;
            return !sticks[axis];
        }
        public void CaptureKey(string code, bool down) { if (down) keys.Add(code); else keys.Remove(code); }
        public bool KeyAllowed(string code, bool down)
        {
            if (!down) keys.Remove(code);
            return !keys.Contains(code);
        }
        public void CapturePad(bool[] buttons)
        {
            for (int i = 0; i < pad.Length; i++)
                pad[i] = buttons != null && i < buttons.Length && buttons[i];
        }
        public bool PadAllowed(int index, bool down)
        {
            if (index < 0 || index >= pad.Length) return false;
            if (!down) pad[index] = false;
            return !pad[index];
        }
    }
}
