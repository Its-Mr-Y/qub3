using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // One local draft. No transport or profile mutation; selecting an option (including an
    // unlocked collectible) only changes the portrait. Save is a separate, explicit action.
    public sealed class NativePilotStudio : IDisposable
    {
        public enum Intent { None, Save, Back }
        static readonly string[] Figures = { "crumbpod", "whale", "hub", "hula", "none" };
        static readonly string[] Names = { "Crumbpod", "Hub Whale", "QUB3 Hub", "Hula Dancer", "None" };
        static readonly string[] Details = {
            "Four paddle fins and two button eyes.", "A little tribute to the old Hub whale.",
            "Six docks. One hollow cube.", "A lei and a swaying grass skirt.", "A clear dashboard."
        };
        static readonly string[,] Slots = {
            { "Species", "Face", "Hair", "Skin", "Suit", "Accent" },
            { "Species", "Eyes", "Feature", "Skin", "Suit", "Accent" },
            { "Species", "Visor", "Feature", "Shell", "Chassis", "Accent" }
        };
        readonly NativePilotPreview preview = new NativePilotPreview();
        readonly bool[] owned = new bool[Figures.Length];
        readonly string scope;
        public readonly string Hull;
        public string Look { get; private set; }
        public string Figure => Figures[figure];
        public bool Dashboard => Hull != null;
        public bool Saving, Blocked;
        public string Message, Callsign;
        public bool CanSave => !Saving && !Blocked
            && (Dashboard ? owned[figure] && Figure != equipped : !confirmed || Look != saved);
        int Rows => Dashboard ? Figures.Length : 6;
        int figure, focus, turn;
        bool confirmed;
        string saved, equipped;
        GUIStyle nameStyle, hintStyle, tagStyle;
        int theme = -1;

        public NativePilotStudio(JObject profile, string hull = null, string shipName = null)
        {
            Hull = hull;
            scope = Dashboard ? "For " + (shipName ?? hull) + " only" : "One pilot for all your ships";
            Refresh(profile);
            Look = saved;
            if (Dashboard) focus = figure = Math.Max(0, Array.IndexOf(Figures, equipped));
        }

        public void Refresh(JObject profile)
        {
            saved = PilotStyle.Look(profile);
            confirmed = PilotStyle.Confirmed(profile);
            if (!Dashboard) return;
            equipped = PilotStyle.Equipped(profile, Hull);
            for (int i = 0; i < Figures.Length; i++)
                owned[i] = Figures[i] == "none" || PilotStyle.Owns(profile, Figures[i]);
        }

        static int Wrap(int value, int length) => (value + length) % length;
        void Rotate(int step) => turn = Wrap(turn + step, 24);
        void Select(int row, int index)
        {
            if (Saving) return;
            focus = row;
            if (Dashboard) figure = index;
            else
            {
                var next = Look.ToCharArray();
                next[row] = (char)('0' + index);
                Look = new string(next);
            }
        }

        void Change(int direction)
        {
            if (focus >= Rows) focus = focus == Rows ? Rows + 1 : Rows;
            else if (Dashboard) NavigateFigure(direction);
            else Select(focus, Wrap(Look[focus] - '0' + direction, focus < 3 ? 3 : 6));
        }

        void NavigateFigure(int direction)
        {
            int next = Wrap(figure + direction, Rows);
            Select(next, next);
        }

        public static bool BackPressed(Keyboard k, Gamepad pad) => k?.escapeKey.wasPressedThisFrame == true
            || pad?.buttonEast.wasPressedThisFrame == true || pad?.startButton.wasPressedThisFrame == true;

        public Intent Navigate(Keyboard k, Gamepad pad, MenuPadPulse nav)
        {
            var directions = new MenuPadPulse(nav.Up || k?.upArrowKey.wasPressedThisFrame == true,
                nav.Down || k?.downArrowKey.wasPressedThisFrame == true,
                nav.Left || k?.leftArrowKey.wasPressedThisFrame == true,
                nav.Right || k?.rightArrowKey.wasPressedThisFrame == true);
            return Navigate(directions, BackPressed(k, pad),
                k?.enterKey.wasPressedThisFrame == true || k?.numpadEnterKey.wasPressedThisFrame == true
                    || pad?.buttonSouth.wasPressedThisFrame == true,
                k?.qKey.wasPressedThisFrame == true || pad?.leftShoulder.wasPressedThisFrame == true,
                k?.eKey.wasPressedThisFrame == true || pad?.rightShoulder.wasPressedThisFrame == true);
        }

        public Intent Navigate(MenuPadPulse nav, bool back, bool submit, bool rotateLeft = false, bool rotateRight = false)
        {
            if (back) return Intent.Back;
            if (GUIUtility.hotControl != 0) return Intent.None;
            if (nav.Up || nav.Down)
            {
                focus = Wrap(focus + (nav.Up ? -1 : 1), Rows + 2);
                if (Dashboard && focus < Rows && !Saving) figure = focus;
            }
            else if (nav.Left) Change(-1);
            else if (nav.Right) Change(1);
            else if (rotateLeft) Rotate(-1);
            else if (rotateRight) Rotate(1);
            else if (submit)
            {
                if (focus == Rows + 1) return Intent.Back;
                if (focus == Rows) return CanSave ? Intent.Save : Intent.None;
                if (!Dashboard) Change(1);
                else if (CanSave) focus = Rows;
            }
            return Intent.None;
        }

        static void Fill(Rect area, Color colour, float radius = 0, float edge = 0) =>
            GUI.DrawTexture(area, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, colour, edge, radius);
        static void Text(Rect area, string caption, GUIStyle style) =>
            GUI.Label(area, caption, NativeFonts.ForText(style, caption));
        static bool Hit(Rect area) => GUI.Button(area, GUIContent.none, GUIStyle.none);
        void Styles()
        {
            if (theme == NativeUiTheme.Revision) return;
            theme = NativeUiTheme.Revision;
            nameStyle = new GUIStyle(NativeMenuSkin.Note) { fontSize = 15, richText = false, wordWrap = false,
                alignment = TextAnchor.MiddleCenter, padding = new RectOffset(), clipping = TextClipping.Clip };
            NativeFonts.Apply(nameStyle, NativeFonts.Face.ChakraSemiBold);
            nameStyle.normal.textColor = NativeUiTheme.InkBright;
            hintStyle = new GUIStyle(nameStyle) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
            hintStyle.normal.textColor = NativeUiTheme.Ink;
            tagStyle = new GUIStyle(hintStyle) { fontSize = 12, alignment = TextAnchor.MiddleRight };
            tagStyle.normal.textColor = NativeUiTheme.Secondary;
        }

        // Size the real controls, not a tall scrolling form. The footer is always on screen,
        // even at 150% UI, and a tall/narrow window gets the portrait above the controls.
        public Intent Draw()
        {
            Styles();
            bool stack = Screen.width < Screen.height * .94f;
            float scale = Mathf.Min(NativeUiTheme.UiScale, Screen.width / (stack ? 364f : 584f),
                Screen.height / (stack ? 602f : 354f));
            if (scale <= 0) return Intent.None;
            var prior = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1)) * prior;
            try
            {
                float sw = Screen.width / scale, sh = Screen.height / scale;
                float width = Mathf.Min(stack ? 502 : 880, sw - 16);
                float height = Mathf.Min(stack ? 820 : 542, sh - 16);
                var frame = new Rect((sw - width) * .5f, (sh - height) * .5f, width, height);
                Fill(new Rect(0, 0, sw, sh), NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, .92f));
                NativeMenuSkin.Panel(frame);
                float pad = width >= 700 ? 22 : 12;
                float x = frame.x + pad, y = frame.y, w = width - pad * 2;
                float bar = height < 426 ? 40 : 56;
                Text(new Rect(x, y + 4, 176, bar - 4), Dashboard ? "Dashboard" : "Your pilot", NativeMenuSkin.Heading);
                string identity = !Dashboard && !string.IsNullOrEmpty(Callsign) && w >= 480
                    ? Callsign + "   /   All ships" : scope;
                Text(new Rect(x + 137, y + 4, w - 137, bar - 4), identity, tagStyle);
                float bottom = frame.yMax - bar - (stack ? 40 : 22);
                float gap = width >= 700 ? 20 : 10;
                float body = bottom - (y + bar);
                float pw = stack ? w : Mathf.Floor(w * .4f);
                float ph = stack ? Mathf.Floor((body - gap) * .43f) : body;
                var plate = new Rect(x, y + bar, pw, ph);
                var options = stack ? new Rect(x, plate.yMax + gap, w, body - ph - gap)
                    : new Rect(plate.xMax + gap, plate.y, w - pw - gap, body);
                Portrait(plate);
                float step = (options.height + 4) / Rows;
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && !Saving;
                for (int i = 0; i < Rows; i++)
                {
                    var row = new Rect(options.x, options.y + step * i, options.width, step - 4);
                    Fill(row, focus == i ? NativeUiTheme.SurfaceSelected
                        : row.Contains(Event.current.mousePosition) ? NativeUiTheme.SurfaceHover : NativeUiTheme.SurfaceHi, 5);
                    if (focus == i) Fill(row, NativeUiTheme.Accent, 5, 2);
                    if (Dashboard) FigureRow(i, row);
                    else PilotRow(i, row);
                }
                GUI.enabled = enabled;
                string hint = Saving ? "Saving… Closing won’t cancel." : Message;
                if (string.IsNullOrEmpty(hint)) hint = Dashboard ? Details[figure] : "Edit free in Hangar / Cosmetics";
                Text(new Rect(x, bottom + 1, w, 21), hint, hintStyle);
                float by = frame.yMax - bar, bh = bar - 8;
                float bw = Mathf.Min(152, (w - 8) * .5f);
                var cancel = new Rect(x + w - 2 * bw - 8, by, bw, bh);
                var save = new Rect(x + w - bw, by, bw, bh);
                if (stack)
                    Text(new Rect(x, by - 20, w, 18), "Arrows / D-pad · Enter/A · Q/E or LB/RB turn · Esc/B", hintStyle);
                else
                {
                    string controls = w >= 718 ? "Arrows / D-pad   ·   Enter / A   ·   Q E / LB RB turn   ·   Esc / B back"
                        : "Arrows · Enter · Q/E turn · Esc back\nD-pad · A · LB/RB turn · B back";
                    Text(new Rect(x, by, cancel.x - x - 4, bh), controls, hintStyle);
                }
                string close = !Dashboard && !confirmed && !Saving ? "Later" : "Back";
                if (GUI.Button(cancel, close, NativeMenuSkin.Button(focus == Rows + 1))) return Intent.Back;
                string caption = Saving ? "Saving..." : !Dashboard ? (confirmed ? "Save pilot" : "Confirm pilot")
                    : Figure == equipped ? "Equipped" : !owned[figure] ? "Locked" : Figure == "none" ? "Remove" : "Equip";
                GUI.enabled = enabled && CanSave;
                bool clicked = GUI.Button(save, caption, NativeMenuSkin.Primary(focus == Rows));
                GUI.enabled = enabled;
                if (focus >= Rows) Fill(focus == Rows ? save : cancel, NativeUiTheme.InkBright, 6, 2);
                return clicked ? Intent.Save : Intent.None;
            }
            finally { GUI.matrix = prior; }
        }

        void Portrait(Rect area)
        {
            Fill(area, NativeUiTheme.PreviewBg, 6);
            bool empty = Dashboard && Figure == "none";
            if (Event.current.type == EventType.Repaint)
            {
                var image = empty ? null : preview.Show(Dashboard ? Figure : Look, Dashboard, turn);
                if (image) GUI.DrawTexture(area, image, ScaleMode.ScaleToFit, false);
                else Text(area, empty ? "Clear dashboard" : "Preview unavailable", nameStyle);
            }
            Fill(area, NativeUiTheme.BorderStrong, 6, 1);
            if (empty) return;
            float side = Mathf.Min(38, area.width * .16f);
            var left = new Rect(area.x + 6, area.yMax - side - 6, side, side);
            var right = new Rect(area.xMax - side - 6, left.y, side, side);
            if (GUI.Button(left, "<", NativeMenuSkin.Button(false))) Rotate(-1);
            if (GUI.Button(right, ">", NativeMenuSkin.Button(false))) Rotate(1);
        }

        void FigureRow(int index, Rect row)
        {
            bool selected = index == figure;
            if (selected) Fill(new Rect(row.x + 6, row.y + 6, 3, row.height - 12), NativeUiTheme.Secondary);
            Text(new Rect(row.x + 14, row.y, row.width - 120, row.height), Names[index], hintStyle);
            var state = new Rect(row.xMax - 100, row.y, 88, row.height);
            string status = Figures[index] == equipped ? "EQUIPPED" : !owned[index] ? "LOCKED" : index == 4 ? "REMOVE" : "OWNED";
            Text(state, status, tagStyle);
            if (Hit(row)) Select(index, index);
        }

        void PilotRow(int slot, Rect row)
        {
            int species = Look[0] - '0', choice = Look[slot] - '0';
            float x = row.x + 10, w = row.width - 20;
            float nameWidth = Mathf.Clamp(w * .24f, 64, 90);
            if (slot == 0)
            {
                float width = (w - 8) / 3;
                for (int i = 0; i < 3; i++)
                {
                    var button = new Rect(x + (width + 4) * i, row.y + 4, width, row.height - 8);
                    if (i == choice)
                    {
                        Fill(button, NativeUiTheme.SurfaceSelected, 4);
                        Fill(new Rect(button.x + 4, button.yMax - 2, button.width - 8, 2), NativeUiTheme.Secondary);
                    }
                    Text(button, PilotArt.Label(slot, i, species), nameStyle);
                    if (Hit(button)) Select(slot, i);
                }
                return;
            }
            var title = new Rect(x, row.y, nameWidth, row.height);
            var value = new Rect(title.xMax, row.y, w - nameWidth, row.height);
            string label = PilotArt.Label(slot, choice, species);
            if (slot < 3)
            {
                Text(title, Slots[species, slot], hintStyle);
                var prev = new Rect(value.x, value.y, 36, value.height);
                var next = new Rect(value.xMax - 36, value.y, 36, value.height);
                Text(prev, "<", nameStyle);
                Text(next, ">", nameStyle);
                Text(new Rect(prev.xMax, row.y, next.x - prev.xMax, row.height), label, nameStyle);
                if (Hit(prev)) Select(slot, Wrap(choice - 1, 3));
                if (Hit(new Rect(prev.xMax, row.y, value.width - 36, row.height))) Select(slot, Wrap(choice + 1, 3));
                return;
            }
            float step = Mathf.Min(42, (w - 124) / 6);
            float start = x + w - step * 6;
            Text(new Rect(x, row.y, start - x, row.height), Slots[species, slot] + " · " + label, hintStyle);
            for (int i = 0; i < 6; i++)
            {
                var cell = new Rect(start + step * i, row.y, step, row.height);
                float size = Mathf.Min(step - 5, row.height - 10);
                var chip = new Rect(cell.center.x - size * .5f, cell.center.y - size * .5f, size, size);
                var color = PilotArt.ColorFor(slot, i, species);
                Fill(chip, color, 3);
                if (i == choice)
                {
                    Fill(chip, NativeUiTheme.InkBright, 3, 2);
                    Fill(new Rect(chip.center.x - 3, chip.center.y - 3, 6, 6), NativeUiTheme.PickContrastInk(color));
                }
                else if (cell.Contains(Event.current.mousePosition)) Fill(chip, NativeUiTheme.InkBright, 3, 1);
                if (Hit(cell)) Select(slot, i);
            }
        }

        public void Dispose() => preview.Dispose();
    }
}
