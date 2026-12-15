using System;

namespace Qub3.Native
{
    // Presentation only. _partC.js ACTIONS labels and keyName/padActionName;
    // the native options remain the authority for current physical assignments.
    public static class SourceControlLabels
    {
        public static readonly string[] Actions = {
            "Fire primary", "Fire secondary", "Throttle up", "Throttle down",
            "Strafe left", "Strafe right", "Thrust up", "Thrust down",
            "Roll left", "Roll right", "Boost", "Flares", "Repair kit",
            "Ship skill", "Combat / tool mode", "Hack wreck or container",
            "Chat (sector)", "Invite aimed pilot to party", "Accept party invite",
            "Air brake (hold to slow to a stop)", "Engines on / off",
            "Landing gear up / down", "Switch view (cockpit / chase)",
            "Toggle freecam", "Scoreboard (hold)", "Release controls"
        };

        public static string Action(int index) => index >= 0 && index < Actions.Length ? Actions[index] : "";

        // The browser's keyName uses an em dash for an absent keyboard binding.
        // NativeInputOptions already implements its physical-code names; do not
        // duplicate the key/mouse mapping or change the stored codes.
        public static string Key(string code) => string.IsNullOrEmpty(code) ? "—" : NativeInputOptions.KeyLabel(code);
        public static string Pad(string code) => string.IsNullOrEmpty(code) ? "Unbound" : NativeInputOptions.PadLabel(code);

        public static string PadAction(NativeInputOptions options, string action, bool compact = false)
        {
            int index = options.Index(action);
            if (index < 0) return "Unbound";
            string code = options.Pad(index);
            string name = Pad(code);
            if (compact)
                name = name.Replace("Left stick press", "L3").Replace("Right stick press", "R3")
                    .Replace(" + ", "+").Replace("D-pad up", "D↑").Replace("D-pad down", "D↓")
                    .Replace("D-pad left", "D←").Replace("D-pad right", "D→");
            string direction = action == "thrUp" ? "↑" : action == "thrDown" ? "↓" :
                action == "strafeL" ? "←" : action == "strafeR" ? "→" : null;
            if (direction == null) return name;
            string stick = compact ? (options.PadSwap ? "RS" : "LS") :
                (options.PadSwap ? "Right stick" : "Left stick");
            return stick + " " + direction + (code == "" ? "" : " / " + name);
        }

        // _partB.js controlsHUD compact keyboard names; title/full settings use Key().
        public static string Hud(NativeInputOptions options, string action, bool pad)
        {
            int index = options.Index(action);
            if (index < 0) return pad ? "Unbound" : "—";
            if (pad) return PadAction(options, action, true);
            string code = options.Key(index);
            if (code == "Mouse0") return "LMB";
            if (code == "Mouse2") return "RMB";
            if (code == "ShiftLeft" || code == "ShiftRight") return "Shift";
            if (code == "ControlLeft" || code == "ControlRight") return "Ctrl";
            return Key(code);
        }
    }
}
