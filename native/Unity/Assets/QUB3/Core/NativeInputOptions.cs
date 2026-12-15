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
            "8+15", "3+8", "0+8", "2", "8+12", "8+13", "11", "8+14", "8", "9"
        };
        readonly string[] keys = (string[])DefaultKeys.Clone();
        readonly string[] pads = (string[])DefaultPads.Clone();
        readonly bool[] consumed = new bool[17];
        // User sensitivity multiplier stays 1.00 by default (matching browser settings & unlocked cursor 1:1 tracking);
        // NativeFlightInput.RelativeMouseDeltaScale scales raw locked-pointer mouse hardware deltas for precision flight.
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
        // The finite, case-sensitive DOM physical-code vocabulary. These are NOT
        // localized characters. Unity key names are data here: Core stays Unity-free.
        // The runtime resolves each name against the installed InputSystem Key enum.
        public readonly struct PhysicalKeyCode
        {
            public readonly string Code, UnityKey;
            public PhysicalKeyCode(string code, string unityKey) { Code = code; UnityKey = unityKey; }
        }
        static readonly System.Collections.Generic.IReadOnlyList<PhysicalKeyCode> keyboardCodes = MakeKeyboardCodes();
        static readonly System.Collections.Generic.IReadOnlyList<string> physicalCodes = MakePhysicalCodes();
        public static System.Collections.Generic.IReadOnlyList<PhysicalKeyCode> KeyboardCodes => keyboardCodes;
        public static System.Collections.Generic.IReadOnlyList<string> PhysicalCodes => physicalCodes;
        static System.Collections.Generic.IReadOnlyList<PhysicalKeyCode> MakeKeyboardCodes()
        {
            var keys = new System.Collections.Generic.List<PhysicalKeyCode>();
            for (char c = 'A'; c <= 'Z'; c++) keys.Add(new PhysicalKeyCode("Key" + c, "" + c));
            for (char c = '0'; c <= '9'; c++) keys.Add(new PhysicalKeyCode("Digit" + c, "Digit" + c));
            // Ordinary US-position punctuation, navigation, numpad and function keys.
            // Do not infer unsupported OEM, Intl, IME, media or layout-specific codes.
            var extra = new[] {
                new PhysicalKeyCode("Space", "Space"), new PhysicalKeyCode("ControlLeft", "LeftCtrl"),
                new PhysicalKeyCode("ControlRight", "RightCtrl"), new PhysicalKeyCode("ShiftLeft", "LeftShift"),
                new PhysicalKeyCode("ShiftRight", "RightShift"), new PhysicalKeyCode("AltLeft", "LeftAlt"),
                new PhysicalKeyCode("AltRight", "RightAlt"), new PhysicalKeyCode("MetaLeft", "LeftMeta"),
                new PhysicalKeyCode("MetaRight", "RightMeta"), new PhysicalKeyCode("Enter", "Enter"),
                new PhysicalKeyCode("Escape", "Escape"), new PhysicalKeyCode("Tab", "Tab"),
                new PhysicalKeyCode("Backquote", "Backquote"), new PhysicalKeyCode("ArrowUp", "UpArrow"),
                new PhysicalKeyCode("ArrowDown", "DownArrow"), new PhysicalKeyCode("ArrowLeft", "LeftArrow"),
                new PhysicalKeyCode("ArrowRight", "RightArrow"), new PhysicalKeyCode("Minus", "Minus"),
                new PhysicalKeyCode("Equal", "Equals"), new PhysicalKeyCode("BracketLeft", "LeftBracket"),
                new PhysicalKeyCode("BracketRight", "RightBracket"), new PhysicalKeyCode("Backslash", "Backslash"),
                new PhysicalKeyCode("Semicolon", "Semicolon"), new PhysicalKeyCode("Quote", "Quote"),
                new PhysicalKeyCode("Comma", "Comma"), new PhysicalKeyCode("Period", "Period"),
                new PhysicalKeyCode("Slash", "Slash"), new PhysicalKeyCode("Backspace", "Backspace"),
                new PhysicalKeyCode("Delete", "Delete"), new PhysicalKeyCode("Insert", "Insert"),
                new PhysicalKeyCode("Home", "Home"), new PhysicalKeyCode("End", "End"),
                new PhysicalKeyCode("PageUp", "PageUp"), new PhysicalKeyCode("PageDown", "PageDown"),
                new PhysicalKeyCode("CapsLock", "CapsLock"), new PhysicalKeyCode("NumLock", "NumLock"),
                new PhysicalKeyCode("ScrollLock", "ScrollLock"), new PhysicalKeyCode("PrintScreen", "PrintScreen"),
                new PhysicalKeyCode("Pause", "Pause"), new PhysicalKeyCode("ContextMenu", "ContextMenu"),
                new PhysicalKeyCode("NumpadEnter", "NumpadEnter"), new PhysicalKeyCode("NumpadDivide", "NumpadDivide"),
                new PhysicalKeyCode("NumpadMultiply", "NumpadMultiply"), new PhysicalKeyCode("NumpadAdd", "NumpadPlus"),
                new PhysicalKeyCode("NumpadSubtract", "NumpadMinus"), new PhysicalKeyCode("NumpadDecimal", "NumpadPeriod"),
                new PhysicalKeyCode("NumpadEqual", "NumpadEquals")
            };
            keys.AddRange(extra);
            for (int i = 0; i <= 9; i++) keys.Add(new PhysicalKeyCode("Numpad" + i, "Numpad" + i));
            for (int i = 1; i <= 12; i++) keys.Add(new PhysicalKeyCode("F" + i, "F" + i));
            return keys.AsReadOnly();
        }
        static System.Collections.Generic.IReadOnlyList<string> MakePhysicalCodes()
        {
            var codes = new System.Collections.Generic.List<string>(keyboardCodes.Count + 5);
            foreach (var key in keyboardCodes) codes.Add(key.Code);
            for (int i = 0; i <= 4; i++) codes.Add("Mouse" + i);
            return codes.AsReadOnly();
        }
        public static bool ValidKey(string code)
        {
            if (code == "") return true;
            if (code == null) return false;
            foreach (string supported in physicalCodes)
                if (code == supported) return true;
            return false;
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
        public static string KeyLabel(string code) => code == "" ? "Unbound" : !ValidKey(code) ? "Unknown key" :
            code.StartsWith("Mouse", StringComparison.Ordinal) ?
            new[] { "Left mouse", "Middle mouse", "Right mouse", "Mouse 4", "Mouse 5" }[code[5] - '0'] :
            code.StartsWith("Key", StringComparison.Ordinal) ? code.Substring(3) : code.StartsWith("Digit", StringComparison.Ordinal) ? code.Substring(5) :
            code == "ShiftLeft" ? "Left Shift" : code == "ShiftRight" ? "Right Shift" :
            code == "ControlLeft" ? "Left Ctrl" : code == "ControlRight" ? "Right Ctrl" :
            code == "AltLeft" ? "Left Alt" : code == "AltRight" ? "Right Alt" :
            code == "MetaLeft" ? "Left Meta" : code == "MetaRight" ? "Right Meta" :
            code == "Escape" ? "Esc" : code == "Backquote" ? "`" :
            code.StartsWith("Arrow", StringComparison.Ordinal) ? "Arrow " + code.Substring(5) :
            code.StartsWith("Numpad", StringComparison.Ordinal) ? "Numpad " + code.Substring(6) : code;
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
            if (parts.Length > 1)
            {
                int viewIndex = Array.IndexOf(parts, "8");
                if (viewIndex > 0)
                {
                    for (int i = viewIndex; i > 0; i--) parts[i] = parts[i - 1];
                    parts[0] = "8";
                }
            }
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
