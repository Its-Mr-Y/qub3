using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // _partB.js CTLMAP/controlsHUD. Only local presentation: never supplies a command
    // or changes input capture. The host passes witnessed, current-frame input facts.
    public static class ContextControlLegend
    {
        public sealed class State
        {
            public bool Alive, Released, Overlay, Cockpit, TutorialActive, Sector, PadActive;
            public int TutorialStep;
            // The browser's K[code] versus padHeld(action) are deliberately separate.
            public Func<string, bool> KeyDown, PadDown;
            // Post-deadzone, post-stick-swap values, in the browser's left(move)/right(aim) convention.
            public double MoveX, MoveY, AimX, AimY;
        }

        public sealed class Row
        {
            public readonly string Label;
            public readonly string[] Actions, ShortNames, FullNames;
            public readonly bool[] Held;
            public Row(string label, string[] actions, string[] shortNames, string[] fullNames, bool[] held)
            { Label = label; Actions = actions; ShortNames = shortNames; FullNames = fullNames; Held = held; }
        }

        // Preserve CTLMAP order, not the semantic selection order inside controlsHUD.
        static readonly string[][] Map = {
            new[] { "Steer", "steer" }, new[] { "Throttle", "thrUp", "thrDown" },
            new[] { "Boost", "boost" }, new[] { "Strafe", "strafeL", "strafeR" },
            new[] { "Roll", "rollL", "rollR" }, new[] { "Up/down", "up", "down" },
            new[] { "Fire", "fire1", "fire2" }, new[] { "Flares", "flare" },
            new[] { "Repair", "repair" }, new[] { "Ship skill", "skill" },
            new[] { "Air brake", "brake" }, new[] { "Tool", "mode" },
            new[] { "View", "pov" }, new[] { "Engines", "engine" },
            new[] { "Landing gear", "gear" }
        };
        static readonly string[] SectorRows = { "Throttle", "Air brake", "Fire", "Tool", "Boost", "View", "Engines", "Landing gear" };
        static readonly string[] ArenaRows = { "Throttle", "Air brake", "Fire", "Boost", "Flares", "Repair" };
        static readonly string[][] TutorialRows = {
            new[] { "Throttle" }, new[] { "Air brake" }, new[] { "Fire" },
            new[] { "Ship skill" }, Array.Empty<string>()
        };
        static readonly string[] PadExtras = { "Steer", "Strafe", "Roll", "Up/down" };

        public static Row[] Build(NativeInputOptions options, State state)
        {
            if (options == null || state == null || !options.ShowControls || !state.Alive
                || state.Released || state.Overlay || state.Cockpit
                || (state.TutorialActive && state.TutorialStep == 4)) return Array.Empty<Row>();
            string[] visible = state.TutorialActive
                ? state.TutorialStep >= 0 && state.TutorialStep < TutorialRows.Length
                    ? TutorialRows[state.TutorialStep] : Array.Empty<string>()
                : state.Sector ? SectorRows : ArenaRows;
            var rows = new List<Row>(state.PadActive ? 12 : 8);
            foreach (var entry in Map)
            {
                if (Array.IndexOf(visible, entry[0]) < 0
                    && (!state.PadActive || Array.IndexOf(PadExtras, entry[0]) < 0)) continue;
                var ids = new string[entry.Length - 1];
                var shortNames = new string[ids.Length];
                var fullNames = new string[ids.Length];
                var held = new bool[ids.Length];
                for (int i = 0; i < ids.Length; i++)
                {
                    string action = ids[i] = entry[i + 1];
                    int index = options.Index(action);
                    string code = index < 0 ? null : options.Key(index);
                    shortNames[i] = action == "steer"
                        ? state.PadActive ? options.PadSwap ? "LS" : "RS" : "—"
                        : SourceControlLabels.Hud(options, action, state.PadActive);
                    fullNames[i] = action == "steer"
                        ? state.PadActive ? options.PadSwap ? "Left stick" : "Right stick" : "—"
                        : state.PadActive ? SourceControlLabels.PadAction(options, action)
                            : SourceControlLabels.Key(code);
                    held[i] = state.PadActive
                        ? (state.PadDown?.Invoke(action) ?? false) || AxisHeld(action, state)
                        : code != null && code.Length > 0 && (state.KeyDown?.Invoke(code) ?? false);
                }
                rows.Add(new Row(entry[0], ids, shortNames, fullNames, held));
            }
            return rows.ToArray();
        }

        static bool AxisHeld(string action, State state) => action == "thrUp" ? state.MoveY < 0
            : action == "thrDown" ? state.MoveY > 0 : action == "strafeL" ? state.MoveX < 0
            : action == "strafeR" ? state.MoveX > 0 : action == "steer" && (state.AimX != 0 || state.AimY != 0);
    }
}
