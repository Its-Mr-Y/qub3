using UnityEngine;
using UnityEngine.InputSystem;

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
            selected = 0;
            scroll = Vector2.zero;
            selectedRect = contentOrigin = viewport = default;
            measuredSelection = measuredViewport = SelectedVisible = false;
        }

        public void ClosePanel()
        {
            Open = false;
            measuredSelection = measuredViewport = SelectedVisible = false;
        }

        // Called before NativeApp flight sampling, including the frame settings closes.
        public void Navigate(Keyboard keyboard, Gamepad pad)
        {
            if (!Open)
                return;
            bool up =
                (keyboard?.upArrowKey.wasPressedThisFrame ?? false)
                || (pad?.dpad.up.wasPressedThisFrame ?? false);
            bool down =
                (keyboard?.downArrowKey.wasPressedThisFrame ?? false)
                || (pad?.dpad.down.wasPressedThisFrame ?? false);
            if (up)
                selected = (selected + 10) % 11;
            if (down)
                selected = (selected + 1) % 11;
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
            if (direction != 0 && selected < 9)
            {
                Model.Adjust(selected, direction);
                Changed(selected == 0, selected == 2);
            }
            if (
                (keyboard?.enterKey.wasPressedThisFrame ?? false)
                || (pad?.buttonSouth.wasPressedThisFrame ?? false)
            )
            {
                if (selected < 9)
                {
                    Model.Adjust(selected, ModelValue(selected) ? -1 : 1);
                    Changed(selected == 0, selected == 2);
                }
                else if (selected == 9)
                {
                    Model.Reset();
                    Changed(true, true);
                }
                else
                    ClosePanel();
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
            : i == 8 && Model.BackgroundMute;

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
            var rect = new Rect(
                Mathf.Max(10, Screen.width * .5f - 260),
                20,
                Mathf.Min(520, Screen.width - 20),
                Mathf.Max(100, Screen.height - 40)
            );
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
            GUILayout.Label("Client-only preferences - flight continues while paused", text);
            GUILayout.Space(10);
            Row(0, "Fullscreen window", Model.Fullscreen ? "On" : "Windowed");
            Row(1, "VSync", Model.Vsync ? "On" : "Off");
            Row(2, "Frame rate cap", Model.FrameCap == 0 ? "Unlimited" : Model.FrameCap.ToString());
            GUILayout.Label(
                "On desktop, frame cap applies with VSync Off; VSync On follows the display.",
                text
            );
            GUILayout.Label(
                "Graphics: basic Hub rendering. Enhanced effects, presets, render scale, dynamic resolution and antialiasing controls are unavailable.",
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
            GUILayout.Label(
                "Mixer: local engine hum and music only. Effects and remote ship audio are not implemented.",
                text
            );
            GUILayout.Space(8);
            GUILayout.Label(
                "Controller: default mapping only. Deadzone, sensitivity, invert, remapping and mouse steering are not yet available.",
                text
            );
            if (GUILayout.Button((selected == 9 ? "> " : "") + "RESET DEFAULTS", control))
            {
                Model.Reset();
                Changed(true, true);
            }
            MeasureSelection(9);
            if (GUILayout.Button((selected == 10 ? "> " : "") + "BACK TO FLIGHT MENU", control))
                ClosePanel();
            MeasureSelection(10);
            GUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint)
            {
                viewport = GUILayoutUtility.GetLastRect(); // actual allocated scroll viewport
                measuredViewport = true;
                KeepSelectionVisible();
            }
            GUILayout.EndArea();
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
