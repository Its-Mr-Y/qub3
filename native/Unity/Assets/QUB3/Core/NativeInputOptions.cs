using System;
using System.Globalization;

namespace Qub3.Native
{
    // Local input configuration; never a wire request or an authority for game outcomes.
    // Physical codes and standard gamepad button indices mirror _partC.js ACTIONS.
    public sealed class NativeInputOptions
    {
        public const string Prefix = "qub3.native.input.";
        public static readonly string[] Actions = {
            "fire1", "fire2", "thrUp", "thrDown", "strafeL", "strafeR", "up", "down",
            "rollL", "rollR", "boost", "flare", "repair", "skill", "mode", "hack",
            "chat", "invite", "accept", "brake", "engine", "gear", "pov", "freecam", "board", "menu"
        };
        public static readonly string[] DefaultKeys = {
            "Mouse0", "Mouse2", "KeyW", "KeyS", "KeyA", "KeyD", "Space", "ControlLeft",
            "KeyQ", "KeyE", "ShiftLeft", "KeyF", "KeyR", "KeyC", "KeyT", "KeyH",
            "Enter", "KeyG", "KeyU", "KeyX", "KeyY", "KeyN", "KeyV", "KeyB", "Tab", "Escape"
        };
        public static readonly string[] DefaultPads = {
            "7", "6", "", "", "", "", "0", "1", "4", "5", "10", "3", "12", "14", "15", "13",
            "", "", "", "2", "8+12", "8+13", "11", "", "8", "9"
        };
        readonly string[] keys = (string[])DefaultKeys.Clone();
        readonly string[] pads = (string[])DefaultPads.Clone();
        readonly bool[] consumed = new bool[17];
        public double MouseSensitivity = 1, PadSensitivity = 1, PadDeadzone = .15;
        public bool InvertY, PadInvert, PadSwap, ShowControls = true;
        public ControllerPreferences Controller => new ControllerPreferences(PadDeadzone, PadSensitivity, PadInvert, PadSwap);
        public string Key(int i) => keys[i];
        public string Pad(int i) => pads[i];
        public int Index(string action) => Array.IndexOf(Actions, action);
        // A native-only fallback must never steal an explicitly mapped gameplay key.
        // The default repair key can still request reconnect when skills are unavailable.
        public bool KeyOwnedByOtherAction(string code, string ignoredAction = null)
        {
            for (int i = 0; i < keys.Length; i++)
                if (Actions[i] != ignoredAction && keys[i] == code) return true;
            return false;
        }
        public void Reset()
        {
            Array.Copy(DefaultKeys, keys, keys.Length);
            Array.Copy(DefaultPads, pads, pads.Length);
            Array.Clear(consumed, 0, consumed.Length);
            MouseSensitivity = PadSensitivity = 1;
            PadDeadzone = .15;
            InvertY = PadInvert = PadSwap = false;
            ShowControls = true;
        }
        public void SetKey(int action, string code)
        {
            if (action < 0 || action >= keys.Length || !ValidKey(code)) return;
            for (int i = 0; i < keys.Length; ++i) if (i != action && keys[i] == code && code != "") keys[i] = "";
            keys[action] = code;
        }
        // Native-only controller safety reservation: move Menu to another button
        // *first*, then its old button can be assigned elsewhere. The browser
        // permits an unbound Menu; this explicit exception keeps pad-only pilots
        // able to reopen Settings after closing it. Physical Escape is also safe.
        public bool PadMenuReserved(int action, string binding) =>
            action >= 0 && action < pads.Length && action != Index("menu") &&
            binding != "" && binding == pads[Index("menu")];
        public void SetPad(int action, string binding)
        {
            if (action < 0 || action >= pads.Length || !ValidPad(binding) ||
                PadMenuReserved(action, binding) || (action == Index("menu") && binding == "")) return;
            for (int i = 0; i < pads.Length; ++i) if (i != action && pads[i] == binding && binding != "") pads[i] = "";
            pads[action] = binding;
        }
        public static bool ValidKey(string code)
        {
            if (code == "") return true;
            if (code == null || code.Length > 24) return false;
            if (code.StartsWith("Mouse", StringComparison.Ordinal))
                return int.TryParse(code.Substring(5), out int n) && n >= 0 && n <= 4;
            if (code.StartsWith("Key", StringComparison.Ordinal))
                return code.Length == 4 && code[3] >= 'A' && code[3] <= 'Z';
            if (code.StartsWith("Digit", StringComparison.Ordinal))
                return code.Length == 6 && code[5] >= '0' && code[5] <= '9';
            return Array.IndexOf(new[] { "Space", "ControlLeft", "ControlRight", "ShiftLeft", "ShiftRight", "AltLeft", "AltRight", "Enter", "Escape", "Tab", "Backquote", "ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight" }, code) >= 0;
        }
        public static bool ValidPad(string binding)
        {
            if (binding == "") return true;
            if (binding == null || binding.Length > 45) return false;
            var parts = binding.Split('+');
            int last = -1;
            foreach (string part in parts)
            {
                if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int index) || index < 0 || index > 15 || index <= last || index.ToString(CultureInfo.InvariantCulture) != part) return false;
                last = index;
            }
            return true;
        }
        public static double Bound(double v, double lo, double hi, double fallback) =>
            double.IsNaN(v) || double.IsInfinity(v) ? fallback : Math.Max(lo, Math.Min(hi, v));
        public void Clamp()
        {
            MouseSensitivity = Bound(MouseSensitivity, .2, 3, 1);
            PadSensitivity = Bound(PadSensitivity, .4, 2, 1);
            PadDeadzone = Bound(PadDeadzone, .05, .35, .15);
        }
        // A chord consumes its constituent buttons while down and until release. The
        // caller supplies real current standard gamepad state, not paired-device labels.
        public void UpdatePadButtons(bool[] buttons)
        {
            for (int i = 0; i < consumed.Length; i++) if (buttons == null || i >= buttons.Length || !buttons[i]) consumed[i] = false;
            if (buttons == null) return;
            foreach (string binding in pads) if (binding.IndexOf('+') >= 0)
            {
                bool chord = true;
                foreach (string part in binding.Split('+')) {
                    int b = int.Parse(part, CultureInfo.InvariantCulture);
                    if (b >= buttons.Length || !buttons[b]) chord = false;
                }
                if (chord) foreach (string part in binding.Split('+')) consumed[int.Parse(part, CultureInfo.InvariantCulture)] = true;
            }
        }
        public bool PadHeld(int action, bool[] buttons)
        {
            if (buttons == null || action < 0 || action >= pads.Length || pads[action] == "") return false;
            foreach (string part in pads[action].Split('+'))
            {
                int index = int.Parse(part, CultureInfo.InvariantCulture);
                if (index >= buttons.Length || !buttons[index]) return false;
            }
            if (pads[action].IndexOf('+') < 0)
            {
                int single = int.Parse(pads[action], CultureInfo.InvariantCulture);
                if (consumed[single]) return false;
                foreach (string other in pads)
                    if (other.IndexOf('+') >= 0)
                    {
                        bool chord = true, contains = false;
                        foreach (string p in other.Split('+'))
                        {
                            int b = int.Parse(p, CultureInfo.InvariantCulture);
                            if (b == single) contains = true;
                            if (b >= buttons.Length || !buttons[b]) chord = false;
                        }
                        if (contains && chord) return false;
                    }
            }
            return true;
        }
        public bool KeyHeld(int action, Func<string, bool> pressed) => action >= 0 && action < keys.Length && keys[action] != "" && pressed(keys[action]);
        public static string KeyLabel(string code) => code == "" ? "Unbound" : code.StartsWith("Mouse", StringComparison.Ordinal) ?
            new[] { "Left mouse", "Middle mouse", "Right mouse", "Mouse 4", "Mouse 5" }[int.Parse(code.Substring(5), CultureInfo.InvariantCulture)] :
            code.StartsWith("Key", StringComparison.Ordinal) ? code.Substring(3) : code.StartsWith("Digit", StringComparison.Ordinal) ? code.Substring(5) :
            code == "ShiftLeft" ? "Left Shift" : code == "ShiftRight" ? "Right Shift" :
            code == "ControlLeft" ? "Left Ctrl" : code == "ControlRight" ? "Right Ctrl" :
            code == "AltLeft" ? "Left Alt" : code == "AltRight" ? "Right Alt" :
            code == "Escape" ? "Esc" : code == "Backquote" ? "`" :
            code.StartsWith("Arrow", StringComparison.Ordinal) ? "Arrow " + code.Substring(5) : code;
        // Source binding names, condensed to the original small HUD cards. A missing
        // binding is visible, never silently replaced with a misleading default.
        public string BindingHint(string action, bool witnessedPad)
        {
            int index = Index(action);
            if (index < 0) return "UNBOUND";
            string code = witnessedPad ? Pad(index) : Key(index);
            if (code == "") return "UNBOUND";
            string label = witnessedPad ? PadLabel(code) : KeyLabel(code);
            return label.Replace("D-pad ", "").Replace("Left mouse", "LMB")
                .Replace("Middle mouse", "MMB").Replace("Right mouse", "RMB")
                .Replace("Left stick press", "L3").Replace("Right stick press", "R3")
                .Replace(" + ", "+").ToUpperInvariant();
        }
        public static string PadLabel(string code) {
            if (code == "") return "Unbound";
            string[] names = { "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "View", "Menu", "Left stick press", "Right stick press", "D-pad up", "D-pad down", "D-pad left", "D-pad right", "Guide" };
            var parts = code.Split('+');
            for (int i = 0; i < parts.Length; i++) parts[i] = names[int.Parse(parts[i], CultureInfo.InvariantCulture)];
            return string.Join(" + ", parts);
        }
        public void Load(Func<string, string> read)
        {
            // Saved Menu must move before loading a valid reassignment of Start.
            // Old/partial preferences cannot silently remove the controller exit.
            string savedMenu = read(Prefix + "menu.p");
            if (savedMenu != null && ValidPad(savedMenu)) SetPad(Index("menu"), savedMenu);
            for (int i = 0; i < Actions.Length; i++) {
                string k = read(Prefix + Actions[i] + ".k"), p = read(Prefix + Actions[i] + ".p");
                if (k != null && ValidKey(k)) SetKey(i, k);
                if (p != null && ValidPad(p)) SetPad(i, p);
            }
            double d;
            if (double.TryParse(read(Prefix + "sens"), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) MouseSensitivity = d;
            if (double.TryParse(read(Prefix + "padSens"), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) PadSensitivity = d;
            if (double.TryParse(read(Prefix + "padDead"), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) PadDeadzone = d;
            InvertY = read(Prefix + "inv") == "1";
            PadInvert = read(Prefix + "padInv") == "1";
            PadSwap = read(Prefix + "padSwap") == "1";
            ShowControls = read(Prefix + "showControls") != "0";
            Clamp();
        }
        public void Save(Action<string, string> write)
        {
            Clamp();
            for (int i = 0; i < Actions.Length; i++) {
                write(Prefix + Actions[i] + ".k", keys[i]);
                write(Prefix + Actions[i] + ".p", pads[i]);
            }
            write(Prefix + "sens", MouseSensitivity.ToString("R", CultureInfo.InvariantCulture));
            write(Prefix + "padSens", PadSensitivity.ToString("R", CultureInfo.InvariantCulture));
            write(Prefix + "padDead", PadDeadzone.ToString("R", CultureInfo.InvariantCulture));
            write(Prefix + "inv", InvertY ? "1" : "0");
            write(Prefix + "padInv", PadInvert ? "1" : "0");
            write(Prefix + "padSwap", PadSwap ? "1" : "0");
            write(Prefix + "showControls", ShowControls ? "1" : "0");
        }
    }
}
