using UnityEngine;
using UnityEngine.InputSystem;
using Qub3.Native;
using System;

namespace Qub3.UnityClient
{
    // Drawn only inside NativeApp's existing pause menu; never captures flight while closed.
    public sealed class NativeSettingsPanel
    {
        sealed class PrefStore : ISettingsStore
        {
            public string Read(string key)
            {
                if (!PlayerPrefs.HasKey(key))
                    return null;
                if (key == NativeSettings.AudioPrefix + "bgMute")
                    return PlayerPrefs.GetInt(key, -1).ToString();
                if (key.StartsWith(NativeSettings.AudioPrefix, System.StringComparison.Ordinal))
                    return PlayerPrefs
                        .GetFloat(key, float.NaN)
                        .ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                return PlayerPrefs.GetString(key, "");
            }

            public void Write(string key, string value)
            {
                if (key == NativeSettings.AudioPrefix + "bgMute")
                    PlayerPrefs.SetInt(key, value == "1" ? 1 : 0);
                else if (
                    key.StartsWith(NativeSettings.AudioPrefix, System.StringComparison.Ordinal)
                )
                    PlayerPrefs.SetFloat(
                        key,
                        float.Parse(value, System.Globalization.CultureInfo.InvariantCulture)
                    );
                else
                    PlayerPrefs.SetString(key, value);
            }
        }

        readonly PrefStore store = new PrefStore();
        readonly WorldView view;
        NativeSoundtrack audio;
        EngineAudio engine;
        public readonly NativeSettings Model;
        public readonly NativeInputOptions Input = new NativeInputOptions();
        public Action OnInputChanged;
        static readonly int[] Bindable = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25 };
        int binding = -1;
        string bindingMessage;
        bool bindingPad, waitRelease;
        bool[] initialButtons, capturedButtons;
        GUIStyle text,
            heading,
            control;
        Vector2 scroll;
        int selected;
        Rect selectedRect,
            contentOrigin,
            viewport;
        bool measuredSelection,
            measuredViewport;
        public int SelectedIndex => selected;

        // Last completed Repaint, not an assertion about physical display or input.
        public bool SelectedVisible { get; private set; }
        bool windowChoiceMade,
            frameChoiceMade;
        public bool Open { get; private set; }

        public NativeSettingsPanel(WorldView world, NativeSoundtrack soundtrack)
        {
            view = world;
            audio = soundtrack;
            Model = NativeSettings.Load(store);
            Input.Load(store.Read);
            // Leave command-line -screen-fullscreen and test window mode untouched on first run.
            string window = store.Read(NativeSettings.Prefix + "fullscreen");
            windowChoiceMade = window == "0" || window == "1";
            if (!windowChoiceMade)
                Model.Fullscreen = Screen.fullScreenMode != FullScreenMode.Windowed;
            frameChoiceMade = store.Read(NativeSettings.Prefix + "frameCap") != null;
            if (!frameChoiceMade)
                Model.FrameCap = NativeSettings.SafeCap(Application.targetFrameRate);
            Apply();
        }

        public void AttachAudio(NativeSoundtrack soundtrack)
        {
            audio = soundtrack;
            Apply();
        }

        public void AttachEngine(EngineAudio engineAudio)
        {
            engine = engineAudio;
            Apply();
        }

        void Apply()
        {
            Model.Clamp();
            QualitySettings.vSyncCount = Model.Vsync ? 1 : 0;
            if (frameChoiceMade)
                Application.targetFrameRate = Model.FrameCap == 0 ? -1 : Model.FrameCap;
            if (windowChoiceMade)
            {
                var mode = Model.Fullscreen
                    ? FullScreenMode.FullScreenWindow
                    : FullScreenMode.Windowed;
                if (Screen.fullScreenMode != mode)
                    Screen.fullScreenMode = mode;
            }
            view.BaseFov = Model.Fov;
            view.Cockpit = Model.Cockpit;
            view.EnhancedGraphics = Model.EnhancedGraphics;
            if (audio != null)
                audio.SetPreferences(Model.Master, Model.Music, Model.BackgroundMute);
            if (engine != null)
            {
                engine.SetEngineMix(Model.Master, Model.Engine);
                engine.GetComponent<NativeApp>()?.ApplyAudioPolicy();
            }
        }

        void Changed(bool windowChanged = false, bool frameChanged = false)
        {
            if (windowChanged)
                windowChoiceMade = true;
            if (frameChanged)
                frameChoiceMade = true;
            Model.Save(store);
            // Do not turn launch arguments into a persisted window/frame preference
            // just because a pilot changed music or camera settings.
            if (!windowChoiceMade)
                PlayerPrefs.DeleteKey(NativeSettings.Prefix + "fullscreen");
            if (!frameChoiceMade)
                PlayerPrefs.DeleteKey(NativeSettings.Prefix + "frameCap");
            PlayerPrefs.Save();
            Apply();
        }

        public void OpenPanel()
        {
            // The existing soundtrack widget can change the same three preferences while closed.
            var fresh = NativeSettings.Load(store);
            Model.Master = fresh.Master;
            Model.Music = fresh.Music;
            Model.Engine = fresh.Engine;
            Model.BackgroundMute = fresh.BackgroundMute;
            Open = true;
            CancelCapture();
            bindingMessage = null;
            selected = 0;
            scroll = Vector2.zero;
            selectedRect = contentOrigin = viewport = default;
            measuredSelection = measuredViewport = SelectedVisible = false;
        }

        public void ClosePanel()
        {
            Open = false;
            CancelCapture();
            measuredSelection = measuredViewport = SelectedVisible = false;
        }

        // Called before NativeApp flight sampling, including the frame settings closes.
        public void Navigate(Keyboard keyboard, Gamepad pad)
        {
            if (!Open)
                return;
            if (binding >= 0) { Capture(keyboard, pad); return; }
            bool up =
                (keyboard?.upArrowKey.wasPressedThisFrame ?? false)
                || (pad?.dpad.up.wasPressedThisFrame ?? false);
            bool down =
                (keyboard?.downArrowKey.wasPressedThisFrame ?? false)
                || (pad?.dpad.down.wasPressedThisFrame ?? false);
            int count = 12 + 7 + Bindable.Length * 2 + 1;
            if (up) { selected = (selected + count - 1) % count; if (selected == 14) selected = 13; }
            if (down) { selected = (selected + 1) % count; if (selected == 14) selected = 15; }
            int direction =
                (
                    (keyboard?.rightArrowKey.wasPressedThisFrame ?? false)
                    || (pad?.dpad.right.wasPressedThisFrame ?? false)
                        ? 1
                        : 0
                )
                - (
                    (keyboard?.leftArrowKey.wasPressedThisFrame ?? false)
                    || (pad?.dpad.left.wasPressedThisFrame ?? false)
                        ? 1
                        : 0
                );
            if (direction != 0 && selected >= 12 && selected < 19) { AdjustInput(selected - 12, direction); return; }
            if (direction != 0 && selected < 10)
            {
                Model.Adjust(selected, direction);
                Changed(selected == 0, selected == 2);
            }
            if (
                (keyboard?.enterKey.wasPressedThisFrame ?? false)
                || (pad?.buttonSouth.wasPressedThisFrame ?? false)
            )
            {
                if (selected < 10)
                {
                    Model.Adjust(selected, ModelValue(selected) ? -1 : 1);
                    Changed(selected == 0, selected == 2);
                }
                else if (selected == 10)
                {
                    Model.Reset();
                    Changed(true, true);
                }
                else if (selected == 11) ClosePanel();
                else if (selected < 19) AdjustInput(selected - 12, 1);
                else if (selected < 19 + Bindable.Length * 2) StartCapture(Bindable[(selected - 19) / 2], (selected - 19) % 2 != 0, keyboard, pad);
                else { Input.Reset(); bindingMessage = null; SaveInput(); }
            }
            if (
                (keyboard?.escapeKey.wasPressedThisFrame ?? false)
                || (pad?.buttonEast.wasPressedThisFrame ?? false)
            )
                ClosePanel();
        }

        bool ModelValue(int i) =>
            i == 0 ? Model.Fullscreen
            : i == 1 ? Model.Vsync
            : i == 4 ? Model.Cockpit
            : i == 8 ? Model.BackgroundMute
            : i == 9 && Model.EnhancedGraphics;

        void SaveInput()
        {
            Input.Save(store.Write);
            PlayerPrefs.Save();
            OnInputChanged?.Invoke();
        }

        void AdjustInput(int row, int direction)
        {
            switch (row) {
                case 0: Input.MouseSensitivity += direction * .05; break;
                case 1: Input.InvertY = direction > 0; break;
                case 2: Input.ShowControls = direction > 0; break;
                case 3: Input.PadSensitivity += direction * .1; break;
                case 4: Input.PadDeadzone += direction * .01; break;
                case 5: Input.PadInvert = direction > 0; break;
                case 6: Input.PadSwap = direction > 0; break;
            }
            Input.Clamp(); SaveInput();
        }

        void CancelCapture() { binding = -1; initialButtons = capturedButtons = null; waitRelease = false; }
        void StartCapture(int row, bool pad, Keyboard keyboard, Gamepad gamepad)
        {
            if (pad && gamepad == null) { CancelCapture(); return; }
            bindingMessage = null;
            binding = row; bindingPad = pad; waitRelease = true;
            initialButtons = NativeFlightInput.PadButtons(gamepad);
            capturedButtons = new bool[17];
            // A button used to enter capture cannot be rebound until it is released.

        }
        void Capture(Keyboard keyboard, Gamepad pad)
        {
            if (keyboard?.escapeKey.wasPressedThisFrame == true || (pad?.selectButton.isPressed == true && pad?.buttonEast.wasPressedThisFrame == true)) { CancelCapture(); return; }
            if (bindingPad) {
                var buttons = NativeFlightInput.PadButtons(pad);
                if (buttons == null) { CancelCapture(); return; }
                if (waitRelease) {
                    bool held = false;
                    for (int i = 0; i < buttons.Length; i++) held |= buttons[i] && (initialButtons?[i] ?? false);
                    if (held) return;
                    waitRelease = false;
                }
                bool any = false, now = false;
                for (int i = 0; i < buttons.Length; i++) { if (buttons[i]) { capturedButtons[i] = true; now = true; } any |= capturedButtons[i]; }
                if (any && !now) {
                    string value = "";
                    for (int i = 0; i < capturedButtons.Length; i++) if (capturedButtons[i]) value += (value.Length > 0 ? "+" : "") + i;
                    if (Input.PadMenuReserved(binding, value)) {
                        bindingMessage = "Move the Menu controller binding first, then reassign its former button.";
                        CancelCapture(); return;
                    }
                    Input.SetPad(binding, value); bindingMessage = null; CancelCapture(); SaveInput();
                }
                return;
            }
            if (waitRelease) {
                if (keyboard?.anyKey.isPressed == true || Mouse.current?.leftButton.isPressed == true || Mouse.current?.rightButton.isPressed == true) return;
                waitRelease = false; return;
            }
            // Physical key codes (not localized character labels). Escape or View+B cancels.
            if (keyboard != null) {
                foreach (var key in keyboard.allKeys) {
                    if (!key.wasPressedThisFrame) continue;
                    string code = key.keyCode >= Key.A && key.keyCode <= Key.Z ? "Key" + key.keyCode :
                        key.keyCode >= Key.Digit0 && key.keyCode <= Key.Digit9 ? "Digit" + ((int)key.keyCode - (int)Key.Digit0) :
                        key.keyCode == Key.Space ? "Space" : key.keyCode == Key.LeftCtrl ? "ControlLeft" :
                        key.keyCode == Key.RightCtrl ? "ControlRight" : key.keyCode == Key.LeftShift ? "ShiftLeft" :
                        key.keyCode == Key.RightShift ? "ShiftRight" : key.keyCode == Key.LeftAlt ? "AltLeft" :
                        key.keyCode == Key.RightAlt ? "AltRight" : key.keyCode == Key.Enter ? "Enter" :
                        key.keyCode == Key.Tab ? "Tab" : key.keyCode == Key.Backquote ? "Backquote" :
                        key.keyCode == Key.UpArrow ? "ArrowUp" : key.keyCode == Key.DownArrow ? "ArrowDown" :
                        key.keyCode == Key.LeftArrow ? "ArrowLeft" : key.keyCode == Key.RightArrow ? "ArrowRight" : "";
                    if (!NativeInputOptions.ValidKey(code) || code == "") continue;
                    Input.SetKey(binding, code); CancelCapture(); SaveInput(); return;
                }
            }
            var mouse = Mouse.current;
            if (mouse != null) {
                var buttons = new[] { mouse.leftButton, mouse.middleButton, mouse.rightButton, mouse.backButton, mouse.forwardButton };
                for (int i = 0; i < buttons.Length; i++) if (buttons[i].wasPressedThisFrame) {
                    Input.SetKey(binding, "Mouse" + i); CancelCapture(); SaveInput(); return;
                }
            }
        }

        public void SetCockpit(bool cockpit)
        {
            Model.Cockpit = cockpit;
            Changed();
        }

        public void Draw()
        {
            if (!Open)
                return;
            if (text == null)
            {
                text = NativeFonts.Apply(
                    new GUIStyle(GUI.skin.label) { fontSize = 15 },
                    NativeFonts.Face.ChakraRegular
                );
                text.wordWrap = true;
                text.normal.textColor = new Color(.88f, .94f, .94f);
                heading = NativeFonts.Apply(
                    new GUIStyle(text) { fontSize = 27 },
                    NativeFonts.Face.OxaniumExtraBold
                );
                control = NativeFonts.Apply(
                    new GUIStyle(GUI.skin.button) { fontSize = 16, fixedHeight = 32 },
                    NativeFonts.Face.ChakraSemiBold
                );
            }
            var bounds = NativePanelLayout.Settings(Screen.width, Screen.height);
            var rect = new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
            // Original _head.html .overlay/.panel colors. No native backdrop blur yet.
            Fill(
                new Rect(0, 0, Screen.width, Screen.height),
                new Color(4 / 255f, 6 / 255f, 10 / 255f, .6f)
            );
            Fill(rect, new Color(10 / 255f, 14 / 255f, 22 / 255f, .86f));
            Outline(rect, new Color(43 / 255f, 53 / 255f, 64 / 255f), 1);
            GUILayout.BeginArea(
                new Rect(rect.x + 14, rect.y + 12, rect.width - 28, rect.height - 24)
            );
            GUILayout.Label("SETTINGS", heading);
            scroll = GUILayout.BeginScrollView(scroll);
            // These are measured by GUILayout, inside the actual scroll content.
            GUILayoutUtility.GetRect(0, 0, GUILayout.Height(0));
            if (Event.current.type == EventType.Repaint)
            {
                contentOrigin = GUILayoutUtility.GetLastRect();
                measuredSelection = false;
            }
            GUILayout.Label("Client-only preferences; flight input is neutral while paused", text);
            GUILayout.Space(10);
            Row(0, "Fullscreen window", Model.Fullscreen ? "On" : "Windowed");
            Row(1, "VSync", Model.Vsync ? "On" : "Off");
            Row(2, "Frame rate cap", Model.FrameCap == 0 ? "Unlimited" : Model.FrameCap.ToString());
            GUILayout.Label(
                "On desktop, frame cap applies with VSync Off; VSync On follows the display.",
                text
            );
            GUILayout.Label(
                "Enhanced-on shows known shield drops; livery, cloak and basic engine FX stay visible when Off. Bloom, atmosphere, advanced lighting and individual effect controls remain unavailable.",
                text
            );
            GUILayout.Space(8);
            Row(3, "Field of view", Model.Fov + " degrees");
            Row(4, "Cockpit camera", Model.Cockpit ? "On" : "Chase");
            GUILayout.Label("Camera switching still works with V / right stick press.", text);
            GUILayout.Space(8);
            Row(5, "Master (engine and music)", (int)(Model.Master * 100 + .5f) + "%");
            Row(6, "Music", (int)(Model.Music * 100 + .5f) + "%");
            Row(7, "Engine hum", (int)(Model.Engine * 100 + .5f) + "%");
            Row(8, "Mute when unfocused", Model.BackgroundMute ? "On" : "Off");
            Row(9, "Enhanced graphics (shield impacts)", Model.EnhancedGraphics ? "On" : "Off");
            GUILayout.Label(
                "Mixer: local engine hum and music. Combat effects are partially implemented; remote ship audio and speaker fidelity are unverified.",
                text
            );
            GUILayout.Space(8);
            GUILayout.Label("Mouse, keyboard and controller input (local only; no account sync). Only actions wired to the native client are shown.", text);
            var currentPad = Gamepad.current;
            GUILayout.Label(currentPad != null && currentPad.added ? "InputSystem current controller: " + currentPad.displayName : "No active controller reported by InputSystem; connect one to rebind controller buttons.", text);
            InputRow(12, "Mouse sensitivity", Input.MouseSensitivity.ToString("F2"));
            InputRow(13, "Invert Y", Input.InvertY ? "On" : "Off");
            GUILayout.Label("Control-hint visibility: not supported in native HUD.", text);
            InputRow(15, "Stick sensitivity", Input.PadSensitivity.ToString("F1"));
            InputRow(16, "Stick deadzone", Input.PadDeadzone.ToString("F2"));
            InputRow(17, "Invert controller pitch", Input.PadInvert ? "On" : "Off");
            InputRow(18, "Swap sticks", Input.PadSwap ? "On" : "Off");
            GUILayout.Label("Steer with mouse or aim stick; wheel changes throttle. Freecam B/mapped control opens a local camera in a ready match (not tutorial); drag mouse or use aim stick to look, mapped flight movement translates, boost accelerates, mapped freecam returns to the ship; Menu opens the flight deck. Chat opens in flight, Invite is Hub-only and requires current accepted pilot presence and aim, Accept requires a current invitation; Board is held for a read-only roster or accepted match score. Social panel is a separate Flight Menu + LB shortcut. Rebinding waits for release; Escape or View+B cancels. Move Menu first before reassigning its pad button; controller Menu always stays reachable; physical Escape remains a safety exit. Docked F/Y services remain reserved.", text);
            if (bindingMessage != null) GUILayout.Label(bindingMessage, text);
            for (int row = 0; row < Bindable.Length; row++) {
                int i = Bindable[row];
                GUILayout.BeginHorizontal();
                string actionLabel = i == Input.Index("menu") ? "Menu (Esc safe)"
                    : i == Input.Index("invite") ? "Invite (Hub aim)"
                    : i == Input.Index("board") ? "Board (hold)"
                    : i == Input.Index("freecam") ? "Freecam (local)"
                    : NativeInputOptions.Actions[i];
                GUILayout.Label(actionLabel, text, GUILayout.Width(110));
                int kIndex = 19 + row * 2, pIndex = kIndex + 1;
                if (GUILayout.Button((selected == kIndex ? "> " : "") + (binding == i && !bindingPad ? "Press key..." : NativeInputOptions.KeyLabel(Input.Key(i))), control)) {
                    selected = kIndex; StartCapture(i, false, Keyboard.current, Gamepad.current);
                }
                MeasureSelection(kIndex);
                if (GUILayout.Button((selected == pIndex ? "> " : "") + (binding == i && bindingPad ? "Press, release..." : NativeInputOptions.PadLabel(Input.Pad(i))), control)) {
                    selected = pIndex; StartCapture(i, true, Keyboard.current, Gamepad.current);
                }
                MeasureSelection(pIndex);
                GUILayout.EndHorizontal();
            }
            int resetInputIndex = 19 + Bindable.Length * 2;
            if (GUILayout.Button((selected == resetInputIndex ? "> " : "") + "RESET INPUT BINDINGS AND OPTIONS", control)) { Input.Reset(); bindingMessage = null; SaveInput(); }
            MeasureSelection(resetInputIndex);
            if (GUILayout.Button((selected == 10 ? "> " : "") + "RESET DISPLAY/AUDIO DEFAULTS", control))
            {
                Model.Reset();
                Changed(true, true);
            }
            MeasureSelection(10);
            if (GUILayout.Button((selected == 11 ? "> " : "") + "BACK TO FLIGHT MENU", control))
                ClosePanel();
            MeasureSelection(11);
            GUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint)
            {
                viewport = GUILayoutUtility.GetLastRect(); // actual allocated scroll viewport
                measuredViewport = true;
                KeepSelectionVisible();
            }
            GUILayout.EndArea();
        }

        void InputRow(int index, string label, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label((selected == index ? "> " : "") + label + ": " + value, text, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("-", control, GUILayout.Width(34))) { selected = index; AdjustInput(index - 12, -1); }
            if (GUILayout.Button("+", control, GUILayout.Width(34))) { selected = index; AdjustInput(index - 12, 1); }
            GUILayout.EndHorizontal(); MeasureSelection(index);
        }

        void Row(int index, string label, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(
                (selected == index ? "> " : "") + label + ": " + value,
                text,
                GUILayout.ExpandWidth(true)
            );
            if (GUILayout.Button("-", control, GUILayout.Width(34)))
            {
                selected = index;
                Model.Adjust(index, -1);
                Changed(index == 0, index == 2);
            }
            if (GUILayout.Button("+", control, GUILayout.Width(34)))
            {
                selected = index;
                Model.Adjust(index, 1);
                Changed(index == 0, index == 2);
            }
            GUILayout.EndHorizontal();
            MeasureSelection(index);
        }

        void MeasureSelection(int index)
        {
            if (selected != index || Event.current.type != EventType.Repaint)
                return;
            selectedRect = GUILayoutUtility.GetLastRect();
            measuredSelection = true;
            Outline(selectedRect, new Color(62 / 255f, 232 / 255f, 210 / 255f), 2);
        }

        // Texture2D.whiteTexture is Unity-owned; this panel owns no texture/material/RT.
        static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        static void Outline(Rect r, Color color, float width)
        {
            Fill(new Rect(r.x, r.y, r.width, width), color);
            Fill(new Rect(r.x, r.yMax - width, r.width, width), color);
            Fill(new Rect(r.x, r.y, width, r.height), color);
            Fill(new Rect(r.xMax - width, r.y, width, r.height), color);
        }

        void KeepSelectionVisible()
        {
            SelectedVisible = false;
            if (!Open || !measuredSelection || !measuredViewport)
                return;
            // Rects inside a scroll view are content coordinates. Normalize against an
            // actual layout anchor, then compare with the measured scroll-view height.
            float top = selectedRect.yMin - contentOrigin.yMin;
            float bottom = selectedRect.yMax - contentOrigin.yMin;
            float height = viewport.height;
            if (height <= 0)
                return;
            SelectedVisible = top >= scroll.y - .5f && bottom <= scroll.y + height + .5f;
            if (top < scroll.y)
                scroll.y = Mathf.Max(0, top);
            else if (bottom > scroll.y + height)
                scroll.y = Mathf.Max(0, bottom - height);
        }
    }
}
