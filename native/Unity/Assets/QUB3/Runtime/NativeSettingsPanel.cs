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
        NativeFlightRenderScale renderScale;
        public readonly NativeSettings Model;
        public readonly NativeInputOptions Input = new NativeInputOptions();
        public Action OnInputChanged;
        static readonly int[] Bindable = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25 };
        int binding = -1;
        string bindingMessage;
        string[] controllerReference;
        string bindingQuery = "";
        // Filter in force for the current IMGUI frame: it may only change on Layout, or the row count
        // differs between the Layout and key passes and GUILayout throws.
        string appliedQuery = "";
        bool searchFocused, focusSearch, clearFocus;
        int capturedMouseFrame = -1;
        bool bindingPad, waitRelease;
        bool[] initialButtons, capturedButtons;
        GUIStyle text,
            noteStyle,
            subhead,
            heading,
            control,
            waitControl,
            presetActiveControl,
            cardBox,
            sliderTrack,
            sliderThumb,
            searchField,
            tabIdle,
            tabOn;
        int themeRevision = -1;
        readonly System.Collections.Generic.List<Texture2D> themeTextures =
            new System.Collections.Generic.List<Texture2D>();
        static readonly NativeUiThemePreset[] QuickThemePresets =
        {
            NativeUiThemePreset.CyberCyan,
            NativeUiThemePreset.Synthwave,
            NativeUiThemePreset.SolarSunset,
            NativeUiThemePreset.EmeraldGrid,
            NativeUiThemePreset.CrimsonVoid,
            NativeUiThemePreset.ArcticFrost,
            NativeUiThemePreset.RoyalGold,
            NativeUiThemePreset.NebulaViolet,
            NativeUiThemePreset.StealthCarbon,
        };
        Vector2 scroll;
        int selected;
        Rect selectedRect,
            contentOrigin,
            viewport;
        bool measuredSelection,
            measuredViewport,
            scrolledAway,
            revealSelection;
        public int SelectedIndex => selected;
        int tab; // live setTab: 0 Controls, 1 Audio, 2 Video, 3 Theme
        int pendingTab = -1;
        public int Tab => tab;
        // Smoke-only: restores the pre-tab flat row order the scripted smoke steps were written against.
        public static bool FlatSmokeLayout;

        int[] Order()
        {
            int resetInput = 27 + Bindable.Length * 2;
            var l = new System.Collections.Generic.List<int>();
            if (tab == 0)
            {
                l.AddRange(new[] { 20, 21, 22, 23, 24, 25, 26, 11 });
                // Rows hidden by the bindings search are skipped by pad and keyboard navigation.
                for (int row = 0; row < Bindable.Length; row++)
                    if (BindingVisible(Bindable[row])) { l.Add(27 + row * 2); l.Add(28 + row * 2); }
                l.Add(resetInput);
            }
            else if (tab == 1)
            {
                if (audio != null) l.AddRange(new[] { 84, 85 });
                l.AddRange(new[] { 5, 6, 10, 7, 8 });
            }
            else if (tab == 3)
            {
                l.AddRange(new[] { 90, 91, 92, 93, 94, 95, 96, 97 });
            }
            else l.AddRange(new[] { 9, 12, 13, 89, 15, 16, 17, 100, 101, 102, 103, 0, 98, 99, 1, 86, 80, 2, 81, 83, 14, 3, 4, 82, 87, 88 });
            l.Add(18); l.Add(19);
            return l.ToArray();
        }

        public void SetTab(int value)
        {
            pendingTab = -1;
            tab = (value % 4 + 4) % 4;
            searchFocused = focusSearch = false; // the search box is only drawn (and re-reports focus) on Controls
            clearFocus = true;
            selected = Order()[0];
            bindingMessage = null;
            scroll = Vector2.zero;
            revealSelection = true;
            CancelCapture();
            measuredSelection = false;
        }

        // Last completed Repaint, not an assertion about physical display or input.
        public bool SelectedVisible { get; private set; }
        bool windowChoiceMade,
            frameChoiceMade;
        int initialWindowWidth,
            initialWindowHeight;
        public bool Open { get; private set; }

        public NativeSettingsPanel(WorldView world, NativeSoundtrack soundtrack)
        {
            view = world;
            audio = soundtrack;
            Model = NativeSettings.Load(store);
            renderScale = world.gameObject.AddComponent<NativeFlightRenderScale>();
            renderScale.Bind(world);
            Input.Load(store.Read);
            if (Screen.fullScreenMode == FullScreenMode.Windowed && Screen.width >= 640 && Screen.height >= 480)
            {
                initialWindowWidth = Screen.width;
                initialWindowHeight = Screen.height;
            }
            // Leave command-line -screen-fullscreen and test window mode untouched on first run
            // (and whenever an explicit -screen-width/-screen-height/-screen-fullscreen CLI override is supplied).
            bool cliWindowOverride = HasCliWindowOverride();
            string window = store.Read(NativeSettings.Prefix + "fullscreen");
            string wmPref = store.Read(NativeSettings.Prefix + "windowMode");
            windowChoiceMade = !cliWindowOverride && (window == "0" || window == "1" || wmPref != null);
            if (!windowChoiceMade)
            {
                Model.WindowMode = Screen.fullScreenMode == FullScreenMode.Windowed ? 0
                    : Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen ? 2 : 1;
                Model.Fullscreen = Model.WindowMode != 0;
            }
            if (cliWindowOverride)
                Model.ResolutionChoiceMade = false;
            frameChoiceMade = store.Read(NativeSettings.Prefix + "frameCap") != null;
            if (!frameChoiceMade)
                Model.FrameCap = NativeSettings.SafeCap(Application.targetFrameRate);
            // If launched directly in fullscreen without explicit -screen-width/-screen-height CLI args,
            // auto-detect the monitor's native resolution so ultrawide displays never pillarbox.
            if (!windowChoiceMade && !Model.ResolutionChoiceMade && Model.Fullscreen && !cliWindowOverride)
            {
                NativeDisplaySize(out int nw, out int nh);
                if (Screen.width != nw || Screen.height != nh || Screen.fullScreenMode != FullScreenMode.FullScreenWindow)
                    Screen.SetResolution(nw, nh, FullScreenMode.FullScreenWindow);
            }
            Apply();
        }

        static bool HasCliWindowOverride()
        {
            var args = Environment.GetCommandLineArgs();
            return Array.IndexOf(args, "-screen-width") >= 0
                || Array.IndexOf(args, "-screen-height") >= 0
                || Array.IndexOf(args, "-screen-fullscreen") >= 0;
        }

        static void NativeDisplaySize(out int width, out int height)
        {
            if (Display.main != null && Display.main.systemWidth >= 640 && Display.main.systemHeight >= 480)
            {
                width = Display.main.systemWidth;
                height = Display.main.systemHeight;
                return;
            }
            var cur = Screen.currentResolution;
            if (cur.width >= 640 && cur.height >= 480)
            {
                width = cur.width;
                height = cur.height;
                return;
            }
            width = 1920;
            height = 1080;
        }

        System.Collections.Generic.List<(int width, int height)> BuildResolutionChoices()
        {
            NativeDisplaySize(out int nw, out int nh);
            var unique = new System.Collections.Generic.List<(int width, int height)>();
            void AddUnique(int w, int h)
            {
                if (w < 1024 || h < 600 || w > 16384 || h > 16384) return;
                for (int i = 0; i < unique.Count; i++)
                    if (unique[i].width == w && unique[i].height == h) return;
                unique.Add((w, h));
            }
            AddUnique(nw, nh);
            var modes = Screen.resolutions;
            if (modes != null)
            {
                for (int i = 0; i < modes.Length; i++)
                    AddUnique(modes[i].width, modes[i].height);
            }
            if (Model.ResolutionWidth >= 640 && Model.ResolutionHeight >= 480)
                AddUnique(Model.ResolutionWidth, Model.ResolutionHeight);
            // Ensure sensible fallbacks exist if the OS reports an empty mode list.
            if (unique.Count <= 1)
            {
                AddUnique(2560, 1440);
                AddUnique(1920, 1080);
                AddUnique(1600, 900);
                AddUnique(1280, 720);
            }
            unique.Sort((a, b) =>
            {
                int cmp = b.width.CompareTo(a.width);
                return cmp != 0 ? cmp : b.height.CompareTo(a.height);
            });
            unique.Insert(0, (0, 0)); // 0x0 = Auto (Native)
            return unique;
        }

        string ResolutionLabel()
        {
            NativeDisplaySize(out int nw, out int nh);
            if (Model.ResolutionWidth <= 0 || Model.ResolutionHeight <= 0)
                return Model.Fullscreen
                    ? "Auto (" + nw + " x " + nh + ")"
                    : "Auto (" + Screen.width + " x " + Screen.height + ")";
            bool isNative = Model.ResolutionWidth == nw && Model.ResolutionHeight == nh;
            return Model.ResolutionWidth + " x " + Model.ResolutionHeight + (isNative ? " (Native)" : "");
        }

        void StepResolution(int direction)
        {
            var choices = BuildResolutionChoices();
            int current = 0;
            for (int i = 0; i < choices.Count; i++)
            {
                if (choices[i].width == Model.ResolutionWidth && choices[i].height == Model.ResolutionHeight)
                {
                    current = i;
                    break;
                }
            }
            int next = (current + direction % choices.Count + choices.Count) % choices.Count;
            Model.ResolutionWidth = choices[next].width;
            Model.ResolutionHeight = choices[next].height;
            Model.ResolutionChoiceMade = true;
            Changed(windowChanged: true);
        }

        void ApplyDisplayMode()
        {
            NativeDisplaySize(out int nw, out int nh);
            if (Model.WindowMode == 1)
            {
                // Borderless Fullscreen: always native desktop resolution for instant Alt+Tab & zero pillarbox.
                if (Screen.width != nw || Screen.height != nh || Screen.fullScreenMode != FullScreenMode.FullScreenWindow)
                    Screen.SetResolution(nw, nh, FullScreenMode.FullScreenWindow);
            }
            else if (Model.WindowMode == 2)
            {
                // Exclusive Fullscreen: uses selected resolution (or native if Auto).
                int targetW = Model.ResolutionWidth > 0 ? Model.ResolutionWidth : nw;
                int targetH = Model.ResolutionHeight > 0 ? Model.ResolutionHeight : nh;
                if (Screen.width != targetW || Screen.height != targetH || Screen.fullScreenMode != FullScreenMode.ExclusiveFullScreen)
                    Screen.SetResolution(targetW, targetH, FullScreenMode.ExclusiveFullScreen);
            }
            else
            {
                int defaultW = initialWindowWidth >= 640 && initialWindowWidth < nw
                    ? initialWindowWidth
                    : Mathf.Min(1600, Math.Max(1280, nw - 120));
                int defaultH = initialWindowHeight >= 480 && initialWindowHeight < nh
                    ? initialWindowHeight
                    : Mathf.Min(900, Math.Max(720, nh - 120));
                int targetW = Model.ResolutionWidth > 0 ? Mathf.Min(Model.ResolutionWidth, nw) : defaultW;
                int targetH = Model.ResolutionHeight > 0 ? Mathf.Min(Model.ResolutionHeight, nh) : defaultH;
                if (Screen.width != targetW || Screen.height != targetH || Screen.fullScreenMode != FullScreenMode.Windowed)
                    Screen.SetResolution(targetW, targetH, FullScreenMode.Windowed);
            }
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
            NativeUiTheme.Apply(Model);
            QualitySettings.vSyncCount = Model.Vsync ? 1 : 0;
            // Unity built-in forward MSAA, not the browser's post-process AA algorithm.
            QualitySettings.antiAliasing = Model.VisualAntiAliasing && Model.EnhancedGraphics && SystemInfo.supportsMultisampledTextures != 0
                ? (Model.VisualQuality >= NativeVisualQuality.Ultra ? 8 : 4)
                : 0;
            if (view.FlightCamera != null)
                view.FlightCamera.allowMSAA = Model.VisualAntiAliasing && Model.EnhancedGraphics
                    && Mathf.Abs(Model.RenderScale - 1f) < 0.0001f;
            QualitySettings.anisotropicFiltering = Model.VisualQuality >= NativeVisualQuality.Ultra
                ? AnisotropicFiltering.ForceEnable
                : AnisotropicFiltering.Enable;
            QualitySettings.lodBias = Model.VisualQuality == NativeVisualQuality.Cinematic
                ? 2.0f
                : Model.VisualQuality == NativeVisualQuality.Ultra ? 1.5f : 1.0f;
            QualitySettings.pixelLightCount = Model.VisualQuality == NativeVisualQuality.Cinematic
                ? 12
                : Model.VisualQuality == NativeVisualQuality.Ultra
                    ? 8
                    : Model.VisualQuality == NativeVisualQuality.High ? 4 : 1;
            if (frameChoiceMade)
                Application.targetFrameRate = Model.FrameCap == 0 ? -1 : Model.FrameCap;
            if (windowChoiceMade || Model.ResolutionChoiceMade)
                ApplyDisplayMode();
            view.BaseFov = Model.Fov;
            view.Cockpit = Model.Cockpit;
            // Only original accepted-own-damage camera jitter is affected. A menu
            // already retires the previous pulse via WorldView.LateUpdate.
            view.ReducedMotion = Model.ReducedCameraMotion;
            view.EnhancedGraphics = Model.EnhancedGraphics;
            view.VisualBloom = Model.VisualBloom;
            view.VisualQuality = Model.VisualQuality;
            view.VisualMaterials = Model.VisualMaterials;
            view.VisualDetail = Model.VisualDetail;
            view.VisualCombat = Model.VisualCombat;
            view.VisualShadows = Model.VisualShadows;
            view.VisualAtmosphere = Model.VisualAtmosphere;
            view.VisualAtmosphereActive = Model.EnhancedGraphics;
            view.VisualSsr = Model.VisualSsr;
            view.VisualSsao = Model.VisualSsao;
            view.VisualGodRays = Model.VisualGodRays;
            view.VisualLensFx = Model.VisualLensFx;
            renderScale.SetRequested(Model.RenderScale);
            renderScale.SetDynamic(Model.DynamicResolution, Model.FrameCap);
            if (audio != null)
                audio.SetPreferences(Model.Master, Model.Music, Model.BackgroundMute);
            if (engine != null)
            {
                engine.SetEngineMix(Model.Master, Model.Engine);
                var app = engine.GetComponent<NativeApp>();
                app?.ApplyAudioPolicy();
                app?.ApplyHapticPolicy();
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

        // F11: exactly what the Fullscreen row does, so the choice is kept by later Settings changes.
        public void ToggleFullscreen()
        {
            Model.WindowMode = Model.WindowMode == 0 ? 1 : 0;
            Model.Fullscreen = Model.WindowMode != 0;
            if (Model.Fullscreen)
            {
                Model.ResolutionWidth = 0;
                Model.ResolutionHeight = 0;
            }
            Changed(windowChanged: true);
        }

        public void OpenPanel()
        {
            // The existing soundtrack widget can change the same three preferences while closed.
            var fresh = NativeSettings.Load(store);
            Model.Master = fresh.Master;
            Model.Music = fresh.Music;
            Model.Engine = fresh.Engine;
            Model.Sfx = fresh.Sfx;
            Model.Vibration = fresh.Vibration;
            Model.VisualBloom = fresh.VisualBloom;
            Model.ReducedCameraMotion = fresh.ReducedCameraMotion;
            Model.VisualQuality = fresh.VisualQuality;
            Model.VisualAntiAliasing = fresh.VisualAntiAliasing;
            Model.RenderScale = fresh.RenderScale;
            Model.DynamicResolution = fresh.DynamicResolution;
            Model.GraphicsPreset = fresh.GraphicsPreset;
            Model.PresetChoiceMade = fresh.PresetChoiceMade;
            Model.VisualShadows = fresh.VisualShadows;
            Model.VisualAtmosphere = fresh.VisualAtmosphere;
            Model.VisualMaterials = fresh.VisualMaterials;
            Model.VisualDetail = fresh.VisualDetail;
            Model.VisualCombat = fresh.VisualCombat;
            Model.VisualSsr = fresh.VisualSsr;
            Model.VisualSsao = fresh.VisualSsao;
            Model.VisualGodRays = fresh.VisualGodRays;
            Model.VisualLensFx = fresh.VisualLensFx;
            Model.BackgroundMute = fresh.BackgroundMute;
            Model.ThemeChoiceMade = fresh.ThemeChoiceMade;
            Model.ResolutionChoiceMade = fresh.ResolutionChoiceMade;
            Model.ResolutionWidth = fresh.ResolutionWidth;
            Model.ResolutionHeight = fresh.ResolutionHeight;
            Model.UiScaleChoiceMade = fresh.UiScaleChoiceMade;
            Model.UiScalePercent = fresh.UiScalePercent;
            Model.ThemePreset = fresh.ThemePreset;
            Model.ThemeAccentHue = fresh.ThemeAccentHue;
            Model.ThemeAccentSat = fresh.ThemeAccentSat;
            Model.ThemeSecondaryHue = fresh.ThemeSecondaryHue;
            Model.ThemeSurfaceHue = fresh.ThemeSurfaceHue;
            Model.ThemeSurfaceTone = fresh.ThemeSurfaceTone;
            Model.ThemeDangerHue = fresh.ThemeDangerHue;
            NativeUiTheme.Apply(Model);
            Open = true;
            searchFocused = focusSearch = false;
            clearFocus = true;
            bindingQuery = appliedQuery = "";
            controllerReference = null;
            CancelCapture();
            bindingMessage = null;
            tab = 0;
            pendingTab = -1;
            selected = FlatSmokeLayout ? 0 : 20;
            scroll = Vector2.zero;
            revealSelection = true;
            selectedRect = contentOrigin = viewport = default;
            measuredSelection = measuredViewport = SelectedVisible = false;
        }

        public void ClosePanel()
        {
            Open = false;
            pendingTab = -1;
            searchFocused = focusSearch = false;
            clearFocus = true;
            revealSelection = false;
            CancelCapture();
            measuredSelection = measuredViewport = SelectedVisible = false;
        }

        // Clears stale IMGUI search focus even when ClosePanel/SetTab/Navigate ran in Update().
        public void FlushFocus()
        {
            if (!clearFocus)
                return;
            GUIUtility.keyboardControl = 0;
            clearFocus = false;
        }

        // Set by NativeApp each frame: d-pad / left stick navigation with hold-repeat.
        public MenuPadPulse MenuPad;
        public bool Capturing => binding >= 0;

        // Called before NativeApp flight sampling, including the frame settings closes.
        public void Navigate(Keyboard keyboard, Gamepad pad)
        {
            if (!Open)
                return;
            if (binding >= 0) { Capture(keyboard, pad); return; }
            // Back owns the frame, even if a held stick repeats or Confirm arrives with it.
            if (keyboard?.escapeKey.wasPressedThisFrame == true || pad?.buttonEast.wasPressedThisFrame == true)
            {
                ClosePanel();
                return;
            }
            bool up =
                (keyboard?.upArrowKey.wasPressedThisFrame ?? false)
                || MenuPad.Up;
            bool down =
                (keyboard?.downArrowKey.wasPressedThisFrame ?? false)
                || MenuPad.Down;
            int tabStep = ((!searchFocused && (keyboard?.eKey.wasPressedThisFrame ?? false)) || (pad?.rightShoulder.wasPressedThisFrame ?? false) ? 1 : 0)
                - ((!searchFocused && (keyboard?.qKey.wasPressedThisFrame ?? false)) || (pad?.leftShoulder.wasPressedThisFrame ?? false) ? 1 : 0);
            // While the bindings search has focus, typed letters (E, Q) must not switch tabs.
            if (tabStep != 0 && !FlatSmokeLayout) { SetTab(tab + tabStep); return; }
            bool confirm = keyboard?.enterKey.wasPressedThisFrame == true
                || keyboard?.numpadEnterKey.wasPressedThisFrame == true || pad?.buttonSouth.wasPressedThisFrame == true;
            if (!FlatSmokeLayout && tab == 0)
            {
                if (keyboard?.ctrlKey.isPressed == true && keyboard.fKey.wasPressedThisFrame)
                {
                    focusSearch = revealSelection = true;
                    return;
                }
                if (searchFocused)
                {
                    // The text field owns both devices. Never adjust or activate the old row.
                    if (!up && !down && !confirm) return;
                    int first = Array.FindIndex(Bindable, BindingVisible);
                    if (!up && first < 0) return; // no match: don't fall through to Reset
                    selected = up ? 11 : 27 + first * 2;
                    searchFocused = false;
                    clearFocus = revealSelection = true;
                    return;
                }
            }
            if (FlatSmokeLayout)
            {
                if (up || down) { searchFocused = false; clearFocus = true; revealSelection = true; }
                int count = 22 + 7 + Bindable.Length * 2 + 3;
                // Video additions precede FOV; all prior row numbers remain stable.
                int visualPosition = selected < 3 ? selected : selected == 80 ? 3
                    : selected == 81 ? 4 : selected == 82 ? 5 : selected == 83 ? 6 : selected + 4;
                if (up) visualPosition = (visualPosition + count - 1) % count;
                if (down) visualPosition = (visualPosition + 1) % count;
                selected = visualPosition < 3 ? visualPosition : visualPosition == 3 ? 80
                    : visualPosition == 4 ? 81 : visualPosition == 5 ? 82 : visualPosition == 6 ? 83 : visualPosition - 4;
            }
            else if (up || down)
            {
                bindingMessage = null;
                searchFocused = false;
                clearFocus = true;
                var order = Order();
                int at = Array.IndexOf(order, selected);
                if (at < 0) at = 0;
                at = (at + (down ? 1 : 0) - (up ? 1 : 0) + order.Length) % order.Length;
                selected = order[at];
                revealSelection = true;
                return; // a stick repeat must not move onto Reset and activate it in one frame
            }
            int direction =
                (
                    (!searchFocused && (keyboard?.rightArrowKey.wasPressedThisFrame ?? false))
                    || MenuPad.Right
                        ? 1
                        : 0
                )
                - (
                    (!searchFocused && (keyboard?.leftArrowKey.wasPressedThisFrame ?? false))
                    || MenuPad.Left
                        ? 1
                        : 0
                );
            if (!FlatSmokeLayout && (direction != 0 || confirm))
            {
                // After manual scrolling, show the target before changing a hidden preference.
                bool revealOnly = scrolledAway && !revealSelection;
                revealSelection = true;
                if (revealOnly) return;
            }
            if (direction != 0 && selected >= 100 && selected <= 103) { if (!EnhancedChildLocked(selected)) { Model.Adjust(selected, direction); Changed(); } return; }
            if (direction != 0 && selected == 98) { StepResolution(direction); return; }
            if (direction != 0 && selected == 99) { Model.Adjust(99, direction); Changed(false, false); return; }
            if (direction != 0 && selected >= 90 && selected <= 96) { Model.Adjust(selected, direction); Changed(false, false); return; }
            if (direction != 0 && selected == 89) { if (!EnhancedChildLocked(89)) { Model.Adjust(89, direction); Changed(); } return; }
            if (direction != 0 && selected == 88) { CockpitInstruments.HighContrast = direction > 0; return; }
            if (direction != 0 && selected == 87) { NativeHUD.ShowFps = direction > 0; return; }
            if (direction != 0 && selected == 86) { Model.Adjust(86, direction); Changed(); return; }
            if (direction != 0 && selected == 83) { Model.Adjust(83, direction); Changed(); return; }
            if (direction != 0 && selected == 82) { Model.Adjust(82, direction); Changed(); return; }
            if (direction != 0 && selected == 81) { Model.Adjust(81, direction); Changed(); return; }
            if (direction != 0 && selected == 80)
            {
                NativeGraphicsPresets.Apply(Model, NativeGraphicsPresets.Next(Model.GraphicsPreset, direction));
                Changed(frameChanged: true);
                return;
            }
            if (direction != 0 && selected == 85) { audio?.SetShuffle(direction > 0); return; }
            if (direction != 0 && selected >= 20 && selected < 27) { AdjustInput(selected - 20, direction); return; }
            else if (direction != 0 && EnhancedChildLocked(selected)) { }
            else if (direction != 0 && selected < 18)
            {
                bool wasFs = Model.Fullscreen;
                Model.Adjust(selected, direction);
                if (selected == 0 && !wasFs && Model.Fullscreen)
                {
                    Model.ResolutionWidth = 0;
                    Model.ResolutionHeight = 0;
                }
                Changed(selected == 0, selected == 2);
            }
            if (confirm && (!searchFocused || pad?.buttonSouth.wasPressedThisFrame == true))
            {
                bool wasFs = Model.Fullscreen;
                if (selected >= 100 && selected <= 103) { if (!EnhancedChildLocked(selected)) { Model.Adjust(selected, ModelValue(selected) ? -1 : 1); Changed(); } }
                else if (selected == 98) StepResolution(1);
                else if (selected == 99) { Model.Adjust(99, 1); Changed(false, false); }
                else if (selected >= 90 && selected <= 96) { Model.Adjust(selected, 1); Changed(false, false); }
                else if (selected == 97) { Model.ResetTheme(); Changed(false, false); }
                else if (selected == 89) { if (!EnhancedChildLocked(89)) { Model.Adjust(89, Model.VisualCombat ? -1 : 1); Changed(); } }
                else if (selected == 88) CockpitInstruments.HighContrast = !CockpitInstruments.HighContrast;
                else if (selected == 87) NativeHUD.ShowFps = !NativeHUD.ShowFps;
                else if (selected == 86) { Model.Adjust(86, Model.VisualAntiAliasing ? -1 : 1); Changed(); }
                else if (selected == 83) { Model.Adjust(83, Model.DynamicResolution ? -1 : 1); Changed(); }
                else if (selected == 82) { Model.Adjust(82, Model.ReducedCameraMotion ? -1 : 1); Changed(); }
                else if (selected == 81) { Model.Adjust(81, 1); Changed(); }
                else if (selected == 80)
                {
                    NativeGraphicsPresets.Apply(Model, NativeGraphicsPresets.Next(Model.GraphicsPreset, 1));
                    Changed(frameChanged: true);
                }
                else if (selected == 84) audio?.RequestNext();
                else if (selected == 85) audio?.SetShuffle(!audio.Shuffle);
                else if (EnhancedChildLocked(selected)) { }
                else if (selected < 18)
                {
                    Model.Adjust(selected, selected == 14 ? (Model.VisualQuality == NativeVisualQuality.Cinematic ? -1 : 1) : ModelValue(selected) ? -1 : 1);
                    if (selected == 0 && !wasFs && Model.Fullscreen)
                    {
                        Model.ResolutionWidth = 0;
                        Model.ResolutionHeight = 0;
                    }
                    Changed(selected == 0, selected == 2);
                }
                else if (selected == 18)
                {
                    Model.Reset(); NativeHUD.ShowFps = false; CockpitInstruments.HighContrast = true;
                    Model.ThemeChoiceMade = true;
                    Model.ResolutionChoiceMade = true;
                    Model.UiScaleChoiceMade = true;
                    audio?.SetShuffle(false);
                    Changed(true, true);
                }
                else if (selected == 19) ClosePanel();
                else if (selected < 27) AdjustInput(selected - 20, 1);
                else if (selected < 27 + Bindable.Length * 2) StartCapture(Bindable[(selected - 27) / 2], (selected - 27) % 2 != 0, keyboard, pad);
                else { Input.Reset(); bindingMessage = null; SaveInput(); }
            }
        }

        // Filters by action label, keyboard key name or controller button name (case-insensitive).
        bool BindingVisible(int i)
        {
            string q = appliedQuery == null ? "" : appliedQuery.Trim();
            if (q.Length == 0) return true;
            var cmp = System.StringComparison.OrdinalIgnoreCase;
            return SourceControlLabels.Action(i).IndexOf(q, cmp) >= 0
                || SourceControlLabels.Key(Input.Key(i)).IndexOf(q, cmp) >= 0
                || SourceControlLabels.PadAction(Input, NativeInputOptions.Actions[i]).IndexOf(q, cmp) >= 0;
        }

        bool ModelValue(int i) =>
            i == 0 ? Model.Fullscreen
            : i == 1 ? Model.Vsync
            : i == 4 ? Model.Cockpit
            : i == 8 ? Model.BackgroundMute
            : i == 9 && Model.EnhancedGraphics || i == 11 && Model.Vibration
            || i == 12 && Model.VisualBloom || i == 13 && Model.VisualShadows
            || i == 15 && Model.VisualAtmosphere
            || i == 16 && Model.VisualMaterials || i == 17 && Model.VisualDetail
            || i == 89 && Model.VisualCombat
            || i == 100 && Model.VisualSsr || i == 101 && Model.VisualSsao
            || i == 102 && Model.VisualGodRays || i == 103 && Model.VisualLensFx;

        bool EnhancedChildLocked(int id) =>
            !Model.EnhancedGraphics && (id == 12 || id == 15 || id == 16 || id == 17 || id == 89
                || id == 100 || id == 101 || id == 102 || id == 103);

        void SaveInput()
        {
            controllerReference = null;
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
            searchFocused = focusSearch = false;
            clearFocus = true;
            revealSelection = true;
            bindingMessage = null;
            if (pad && gamepad == null) { CancelCapture(); return; }
            binding = row; bindingPad = pad; waitRelease = pad;
            if (pad)
            {
                // Pad capture samples held state. Don't bind the button that opened it.
                initialButtons = NativeFlightInput.PadButtons(gamepad);
                capturedButtons = new bool[17];
            }
        }

        void CommitBinding()
        {
            // Searching by an old key can hide the very row just rebound. Keep it in view
            // and drop only a now-incompatible filter, at the next Layout as usual.
            if (!FlatSmokeLayout && !BindingVisible(binding)) bindingQuery = "";
            revealSelection = true;
            CancelCapture();
            SaveInput();
        }

        void Capture(Keyboard keyboard, Gamepad pad)
        {
            if (keyboard?.escapeKey.wasPressedThisFrame == true
                || (!bindingPad && pad?.buttonEast.wasPressedThisFrame == true)
                || (pad?.selectButton.isPressed == true && pad?.buttonEast.wasPressedThisFrame == true))
            {
                CancelCapture();
                return;
            }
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
                        revealSelection = true;
                        CancelCapture(); return;
                    }
                    Input.SetPad(binding, value); CommitBinding();
                }
                return;
            }
            // Keyboard and mouse use fresh edges in a later Update, not held state.
            // Waiting for a blank frame here swallows the first quick key press.
            if (keyboard != null) {
                foreach (var key in keyboard.allKeys) {
                    if (!key.wasPressedThisFrame) continue;
                    string code = NativeFlightInput.CaptureCode(key.keyCode);
                    if (code == null) continue;
                    Input.SetKey(binding, code); CommitBinding(); return;
                }
            }
            var mouse = Mouse.current;
            if (mouse != null) {
                var buttons = new[] { mouse.leftButton, mouse.middleButton, mouse.rightButton, mouse.backButton, mouse.forwardButton };
                for (int i = 0; i < buttons.Length; i++) if (buttons[i].wasPressedThisFrame) {
                    capturedMouseFrame = Time.frameCount;
                    Input.SetKey(binding, "Mouse" + i); CommitBinding(); return;
                }
            }
        }

        public void SetCockpit(bool cockpit)
        {
            Model.Cockpit = cockpit;
            Changed();
        }

        public void AdjustFov(int delta)
        {
            if (delta == 0)
                return;
            int prev = Model.Fov;
            Model.Adjust(3, delta);
            if (Model.Fov != prev)
                Changed(false, false);
        }

        public void Draw()
        {
            if (!Open)
                return;
            var priorSkin = GUI.skin;
            var priorMatrix = GUI.matrix;
            float uiScale = NativeUiTheme.UiScale;
            GUI.skin = NativeMenuSkin.Skin;
            GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1f)) * priorMatrix;
            try
            {
                DrawContents(uiScale);
            }
            finally
            {
                GUI.matrix = priorMatrix;
                GUI.skin = priorSkin;
            }
        }

        void DrawContents(float uiScale)
        {
            FlushFocus();
            if (Event.current.type == EventType.Layout && pendingTab >= 0) { int next = pendingTab; pendingTab = -1; SetTab(next); }
            bool mouseDown = Event.current.type == EventType.MouseDown;
            // A mouse button just bound in Update must not also click the control underneath.
            if (mouseDown && capturedMouseFrame == Time.frameCount) { Event.current.Use(); return; }
            if (mouseDown && Capturing) CancelCapture();
            if (text == null || (themeRevision != NativeUiTheme.Revision && Event.current.type == EventType.Layout))
            {
                themeRevision = NativeUiTheme.Revision;
                ReleaseThemeTextures();
                text = NativeFonts.Apply(
                    new GUIStyle(GUI.skin.label) { fontSize = 15 },
                    NativeFonts.Face.ChakraRegular
                );
                text.wordWrap = true;
                text.normal.textColor = NativeUiTheme.Ink;
                noteStyle = NativeFonts.Apply(new GUIStyle(text) { fontSize = 14 }, NativeFonts.Face.ChakraRegular);
                noteStyle.normal.textColor = NativeUiTheme.InkDim;
                subhead = NativeFonts.Apply(new GUIStyle(text) { fontSize = 16 }, NativeFonts.Face.OxaniumSemiBold);
                subhead.normal.textColor = NativeUiTheme.AccentSoft;
                heading = NativeFonts.Apply(
                    new GUIStyle(text) { fontSize = 30 },
                    NativeFonts.Face.OxaniumExtraBold
                );
                heading.normal.textColor = NativeUiTheme.InkBright;

                var btnIdle = FrameTexture(NativeUiTheme.SurfaceHi, NativeUiTheme.Border);
                var btnHot = FrameTexture(NativeUiTheme.SurfaceHover, NativeUiTheme.BorderStrong);
                var btnSelected = FrameTexture(NativeUiTheme.SurfaceSelected, NativeUiTheme.Accent, 2);
                control = NativeFonts.Apply(
                    new GUIStyle(NativeMenuSkin.Button(false))
                    {
                        fontSize = 14,
                        fixedHeight = 0,
                        padding = new RectOffset(10, 10, 6, 6),
                        border = new RectOffset(3, 3, 3, 3)
                    },
                    NativeFonts.Face.ChakraSemiBold
                );
                PaintControlStyle(control, btnIdle, NativeUiTheme.Ink, btnHot, NativeUiTheme.InkBright, btnSelected);

                waitControl = NativeFonts.Apply(
                    new GUIStyle(NativeMenuSkin.Button(true))
                    {
                        fontSize = 14,
                        fixedHeight = 0,
                        padding = new RectOffset(10, 10, 6, 6),
                        border = new RectOffset(3, 3, 3, 3)
                    },
                    NativeFonts.Face.ChakraSemiBold
                );
                PaintControlStyle(waitControl, btnSelected, NativeUiTheme.AccentHover, btnSelected, NativeUiTheme.AccentHover, btnSelected);

                var presetIdle = FrameTexture(NativeUiTheme.Accent, NativeUiTheme.AccentHover, 2);
                var presetHot = FrameTexture(NativeUiTheme.AccentHover, NativeUiTheme.InkBright, 2);
                presetActiveControl = new GUIStyle(control);
                PaintControlStyle(presetActiveControl, presetIdle, NativeUiTheme.AccentInk, presetHot, NativeUiTheme.AccentInk, presetIdle);

                cardBox = new GUIStyle(GUI.skin.box)
                {
                    padding = new RectOffset(12, 12, 8, 10),
                    margin = new RectOffset(0, 0, 4, 8),
                    border = new RectOffset(1, 1, 1, 1)
                };
                var cardFill = FrameTexture(NativeUiTheme.SurfaceCard, NativeUiTheme.BorderSubtle);
                cardBox.normal.background = cardBox.hover.background = cardFill;
                cardBox.normal.textColor = NativeUiTheme.Ink;

                var trackFill = FrameTexture(NativeUiTheme.InputBg, NativeUiTheme.Border);
                sliderTrack = new GUIStyle
                {
                    fixedHeight = 8,
                    stretchWidth = true,
                    border = new RectOffset(1, 1, 1, 1),
                    margin = new RectOffset(0, 0, 10, 10)
                };
                sliderTrack.normal.background = trackFill;

                var thumbIdle = FrameTexture(NativeUiTheme.Accent, NativeUiTheme.InkBright);
                var thumbHot = FrameTexture(NativeUiTheme.AccentHover, NativeUiTheme.InkBright);
                sliderThumb = new GUIStyle
                {
                    fixedWidth = 14,
                    fixedHeight = 16,
                    border = new RectOffset(1, 1, 1, 1)
                };
                sliderThumb.normal.background = thumbIdle;
                sliderThumb.hover.background = sliderThumb.active.background = thumbHot;

                // Live _head.html input[type=text]: min-height 44px, padding 8px 12px, bg #0c121a, border #2b3540, 16px #e9eff1.
                searchField = NativeFonts.Apply(
                    new GUIStyle(GUI.skin.textField)
                    {
                        fontSize = 16,
                        fixedHeight = 44,
                        alignment = TextAnchor.MiddleLeft,
                        wordWrap = false,
                        richText = false,
                        border = new RectOffset(0, 0, 0, 0),
                        padding = new RectOffset(12, 12, 8, 8)
                    },
                    NativeFonts.Face.ChakraRegular
                );
                searchField.normal.background = searchField.hover.background = searchField.active.background =
                    searchField.focused.background = searchField.onNormal.background = searchField.onHover.background =
                    searchField.onActive.background = searchField.onFocused.background = Texture2D.whiteTexture;
                searchField.normal.textColor = searchField.hover.textColor = searchField.active.textColor =
                    searchField.focused.textColor = searchField.onNormal.textColor = searchField.onHover.textColor =
                    searchField.onActive.textColor = searchField.onFocused.textColor = NativeUiTheme.Ink;
                // Underlined tab: transparent button, the accent rule is drawn by Draw.
                tabIdle = NativeFonts.Apply(
                    new GUIStyle(control)
                    {
                        fontSize = 14,
                        fixedHeight = 42,
                        wordWrap = false,
                        padding = new RectOffset(18, 18, 6, 6),
                        margin = new RectOffset(0, 0, 0, 0)
                    },
                    NativeFonts.Face.ChakraSemiBold
                );
                tabOn = new GUIStyle(tabIdle);
                foreach (var style in new[] { tabIdle, tabOn })
                {
                    style.normal.background = style.hover.background = style.active.background = null;
                    style.focused.background = style.onNormal.background = style.onHover.background = null;
                }
                tabIdle.normal.textColor = NativeUiTheme.InkDim;
                tabIdle.hover.textColor = tabIdle.active.textColor = NativeUiTheme.InkBright;
                tabOn.normal.textColor = tabOn.hover.textColor = tabOn.active.textColor = NativeUiTheme.InkBright;
            }
            // Live #setov .panel: width min(820px,100%), max-height 92vh / calc(100dvh - 48px), centred over the flight view.
            float sw = Screen.width / uiScale;
            float sh = Screen.height / uiScale;
            bool narrow = sw <= 760;
            float width = Mathf.Min(820f, sw - 24f);
            float height = Mathf.Max(200f, Mathf.Min(sh * .92f, sh - (narrow ? 24f : 48f)));
            var rect = new Rect((sw - width) * .5f, (sh - height) * .5f, width, height);
            // Original _head.html #setov/.panel colors. No native backdrop blur yet.
            Fill(
                new Rect(0, 0, sw, sh),
                NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, .72f)
            );
            // Live gradient is 125deg; approximated here as a vertical band stack.
            Gradient(rect, NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceHi, .97f), NativeUiTheme.WithAlpha(NativeUiTheme.Surface, .99f));
            Outline(rect, NativeUiTheme.Border, 1);
            Fill(new Rect(rect.x, rect.y, rect.width, 3), NativeUiTheme.Accent);
            float pad = !FlatSmokeLayout && sh < 400f ? 10f : narrow ? 18f : 28f;
            GUILayout.BeginArea(
                new Rect(rect.x + pad, rect.y + pad, rect.width - pad * 2, rect.height - pad * 2)
            );
            GUILayout.BeginHorizontal();
            GUILayout.Label("Settings", heading);
            GUILayout.FlexibleSpace();
            // Close sits outside the scroll view, so it is outlined directly rather than measured.
            if (GUILayout.Button("Close", control, GUILayout.Width(96), GUILayout.Height(40))) ClosePanel();
            if (selected == 19 && Event.current.type == EventType.Repaint)
                Outline(GUILayoutUtility.GetLastRect(), NativeUiTheme.Accent, 2);
            GUILayout.EndHorizontal();
            // Keep the tab strip reachable even at the bottom of a long list.
            if (FlatSmokeLayout) BeginSettingsScroll();
            GUILayout.Space(10);
            {
                GUILayout.BeginHorizontal();
                string[] tabNames = { "Controls", "Audio", "Video", "Theme" };
                for (int t = 0; t < 4; t++)
                {
                    if (t > 0) GUILayout.Space(10);
                    if (GUILayout.Button(tabNames[t], tab == t ? tabOn : tabIdle, GUILayout.ExpandWidth(false))) pendingTab = t;
                    if (tab == t && Event.current.type == EventType.Repaint)
                    {
                        var tabRect = GUILayoutUtility.GetLastRect();
                        Fill(new Rect(tabRect.x, tabRect.yMax - 2, tabRect.width, 2), NativeUiTheme.Accent);
                    }
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                if (Event.current.type == EventType.Repaint)
                {
                    var rule = GUILayoutUtility.GetLastRect();
                    Fill(new Rect(rule.x, rule.yMax - 1, rule.width, 1), NativeUiTheme.BorderSubtle);
                }
            }
            if (!FlatSmokeLayout) BeginSettingsScroll();
            GUILayout.Label(!FlatSmokeLayout && tab == 0
                ? "Q / E or LB / RB switch tabs  ·  Ctrl+F searches bindings"
                : "Q / E or LB / RB switch tabs", noteStyle);
            if (FlatSmokeLayout || tab == 2)
            {
            if (!FlatSmokeLayout) GUILayout.Label("Graphics effects", subhead);
            Row(9, "Enhanced graphics (shield impacts)", Model.EnhancedGraphics ? "On" : "Off");
            bool prevEnabled = GUI.enabled;
            try
            {
                GUI.enabled = prevEnabled && Model.EnhancedGraphics;
                Row(12, "Bloom (graphics)", Model.VisualBloom ? "On" : "Off");
                GUI.enabled = prevEnabled;
                Row(13, "Flight shadows", Model.VisualShadows ? "On" : "Off");
                GUI.enabled = prevEnabled && Model.EnhancedGraphics;
                if (!FlatSmokeLayout) Row(89, "Engine exhaust + shield impacts", Model.VisualCombat ? "On" : "Off");
                Row(15, "Cloud atmosphere", Model.VisualAtmosphere ? "On" : "Off");
                Row(16, "Ship finishes", Model.VisualMaterials ? "On" : "Off");
                Row(17, "Surface detail", Model.VisualDetail ? "On" : "Off");
                if (!FlatSmokeLayout)
                {
                    Row(100, "Screen-Space Reflections (Ray-Marched)", Model.VisualSsr ? "On" : "Off");
                    Row(101, "Screen-Space Ambient Occlusion (SSAO)", Model.VisualSsao ? "On" : "Off");
                    Row(102, "Volumetric Light Shafts", Model.VisualGodRays ? "On" : "Off");
                    Row(103, "Anamorphic Flare & Chromatic Lens", Model.VisualLensFx ? "On" : "Off");
                }
            }
            finally
            {
                GUI.enabled = prevEnabled;
            }
            Row(0, "Display mode", NativeSettings.WindowModeLabel(Model.WindowMode));
            if (!FlatSmokeLayout)
            {
                string resLine = "Resolution: " + ResolutionLabel();
                GUILayout.BeginHorizontal();
                GUILayout.Label(resLine, NativeFonts.ForText(text, resLine), GUILayout.ExpandWidth(true));
                if (GUILayout.Button("-", control, GUILayout.Width(34), GUILayout.MinHeight(34)))
                {
                    selected = 98;
                    StepResolution(-1);
                }
                if (GUILayout.Button("+", control, GUILayout.Width(34), GUILayout.MinHeight(34)))
                {
                    selected = 98;
                    StepResolution(1);
                }
                GUILayout.EndHorizontal();
                MeasureSelection(98);
                Row(99, "UI Scale", Model.UiScalePercent + "%");
            }
            Row(1, "VSync", Model.Vsync ? "On" : "Off");
            if (!FlatSmokeLayout) Row(86, "Anti-aliasing", Model.VisualAntiAliasing ? "On" : "Off");
            string presetLabel = Model.GraphicsPreset == NativeGraphicsPreset.Cinematic
                ? "Cinematic / Ultra+" : Model.GraphicsPreset.ToString();
            if (GUILayout.Button("Graphics preset: " + presetLabel, control, GUILayout.MinHeight(36)))
            {
                selected = 80;
                NativeGraphicsPresets.Apply(Model, NativeGraphicsPresets.Next(Model.GraphicsPreset, 1));
                Changed(frameChanged: true);
            }
            MeasureSelection(80);
            Row(2, "Frame rate cap", Model.FrameCap == 0 ? "Unlimited" : Model.FrameCap.ToString());
            int rsPct = (int)(Model.RenderScale * 100f + .5f);
            string rsLabel = "Render scale: " + rsPct + "%" + (rsPct > 100 ? " (SSAA)" : "");
            if (GUILayout.Button(rsLabel, control, GUILayout.MinHeight(36)))
            { selected = 81; Model.Adjust(81, 1); Changed(); }
            MeasureSelection(81);
            if (GUILayout.Button("Dynamic resolution: " + (Model.DynamicResolution ? "On" : "Off"), control, GUILayout.MinHeight(36)))
            { selected = 83; Model.Adjust(83, Model.DynamicResolution ? -1 : 1); Changed(); }
            MeasureSelection(83);
            string qualityLabel = Model.VisualQuality == NativeVisualQuality.Cinematic
                ? "Cinematic / Ultra+" : Model.VisualQuality.ToString();
            Row(14, "Effects quality", qualityLabel);
            if (!FlatSmokeLayout && (Model.GraphicsPreset == NativeGraphicsPreset.Cinematic || Model.VisualQuality == NativeVisualQuality.Cinematic))
                GUILayout.Label("Cinematic / Ultra+ (RTX 4070+): 8x MSAA, 4K 4-cascade shadows (1200 m), LOD bias 2.0, 12 dynamic lights, ray-marched SSR, SSAO, volumetric god rays, and anamorphic lens FX.", noteStyle);
            else if (!FlatSmokeLayout && (Model.GraphicsPreset == NativeGraphicsPreset.Ultra || Model.VisualQuality == NativeVisualQuality.Ultra))
                GUILayout.Label("Ultra (RTX / dedicated GPU): 8x MSAA, 4K 4-cascade shadows (360 m), forced anisotropic filtering, 8 pixel lights, and full shader FX.", noteStyle);
            Row(3, "Field of view", Model.Fov + "°");
            Row(4, "Cockpit view (first person)", Model.Cockpit ? "On" : "Chase");
            if (GUILayout.Button("Reduced damage camera motion: "
                + (Model.ReducedCameraMotion ? "On" : "Off"), control, GUILayout.MinHeight(36)))
            { selected = 82; Model.Adjust(82, Model.ReducedCameraMotion ? -1 : 1); Changed(); }
            MeasureSelection(82);
            if (GUILayout.Button("Show frame rate: " + (NativeHUD.ShowFps ? "On" : "Off"), control, GUILayout.MinHeight(36)))
            { selected = 87; NativeHUD.ShowFps = !NativeHUD.ShowFps; }
            MeasureSelection(87);
            if (GUILayout.Button("High-contrast cockpit panels: " + (CockpitInstruments.HighContrast ? "On" : "Off"), control, GUILayout.MinHeight(36)))
            { selected = 88; CockpitInstruments.HighContrast = !CockpitInstruments.HighContrast; }
            MeasureSelection(88);
            }
            if (FlatSmokeLayout || tab == 1)
            {
            if (!FlatSmokeLayout && audio != null)
                MusicRows();
            Row(5, "Master volume", (int)(Model.Master * 100 + .5f) + "%");
            Row(6, "Music", (int)(Model.Music * 100 + .5f) + "%");
            Row(10, "Effects", (int)(Model.Sfx * 100 + .5f) + "%");
            Row(7, "Engine hum", (int)(Model.Engine * 100 + .5f) + "%");
            Row(8, "Mute when the game is in the background", Model.BackgroundMute ? "On" : "Off");
            }
            if (FlatSmokeLayout || tab == 0)
            {
            if (!FlatSmokeLayout) GUILayout.Label("Mouse", subhead);
            InputRow(20, "Mouse sensitivity", Input.MouseSensitivity.ToString("F2"));
            InputRow(21, "Invert Y", Input.InvertY ? "On" : "Off");
            InputRow(22, "Show controls", Input.ShowControls ? "On" : "Off");
            if (!FlatSmokeLayout) GUILayout.Label("Controller", subhead);
            var currentPad = Gamepad.current;
            string padText = currentPad != null && currentPad.added ? "Connected: " + currentPad.displayName : "No controller detected. Press any button on it to connect.";
            GUILayout.Label(padText, NativeFonts.ForText(noteStyle, padText));
            InputRow(23, "Stick sensitivity", Input.PadSensitivity.ToString("F1"));
            InputRow(24, "Stick deadzone", Input.PadDeadzone.ToString("F2"));
            InputRow(25, "Invert controller pitch", Input.PadInvert ? "On" : "Off");
            InputRow(26, "Swap sticks", Input.PadSwap ? "On" : "Off");
            Row(11, "Vibration", Model.Vibration ? "On" : "Off");
            if (!FlatSmokeLayout) GUILayout.Label("Bindings", subhead);
            if (!FlatSmokeLayout) DrawControllerQuickReference();
            if (FlatSmokeLayout && bindingMessage != null) GUILayout.Label(bindingMessage, NativeFonts.ForText(text, bindingMessage));
            if (Event.current.type == EventType.Layout && appliedQuery != bindingQuery)
            {
                appliedQuery = bindingQuery;
                if (!FlatSmokeLayout && searchFocused) revealSelection = true;
                else if (Array.IndexOf(Order(), selected) < 0)
                {
                    selected = Order()[0];
                    revealSelection = true;
                }
            }
            GUILayout.Label("Search bindings", noteStyle);
            Color priorBg = GUI.backgroundColor;
            GUI.backgroundColor = NativeUiTheme.InputBg;
            GUI.SetNextControlName("binding-search");
            bindingQuery = GUILayout.TextField(bindingQuery, NativeFonts.ForText(searchField, bindingQuery));
            GUI.backgroundColor = priorBg;
            if (focusSearch && Event.current.type == EventType.Repaint)
            {
                GUI.FocusControl("binding-search");
                focusSearch = false;
            }
            bool wasFocused = searchFocused;
            searchFocused = GUI.GetNameOfFocusedControl() == "binding-search";
            if (!FlatSmokeLayout && searchFocused && !wasFocused)
            {
                selected = 11; // anchor just above the results, never retain a stale Reset or Close
                bindingMessage = null;
                revealSelection = true;
            }
            if (Event.current.type == EventType.Repaint)
            {
                var searchRect = GUILayoutUtility.GetLastRect();
                if (searchFocused && !FlatSmokeLayout)
                {
                    selectedRect = searchRect;
                    measuredSelection = true;
                }
                Outline(searchRect, searchFocused ? NativeUiTheme.Accent : NativeUiTheme.Border, searchFocused ? 2 : 1);
            }
            bool anyBindingVisible = false;
            for (int row = 0; row < Bindable.Length; row++) {
                int i = Bindable[row];
                if (!BindingVisible(i)) continue;
                anyBindingVisible = true;
                // Full browser action and physical names need their own line at the
                // native 520px panel width; a single three-column row clips chords.
                string actionLabel = SourceControlLabels.Action(i);
                GUILayout.Label(actionLabel, NativeFonts.ForText(text, actionLabel));
                float actionTop = Event.current.type == EventType.Repaint ? GUILayoutUtility.GetLastRect().yMin : 0;
                GUILayout.BeginHorizontal();
                int kIndex = 27 + row * 2, pIndex = kIndex + 1;
                bool waitKey = binding == i && !bindingPad;
                string keyCap = waitKey ? "Press key or mouse button · Esc or pad B cancels" : SourceControlLabels.Key(Input.Key(i));
                if (GUILayout.Button(keyCap, NativeFonts.ForText(waitKey ? waitControl : control, keyCap), GUILayout.MinHeight(36))) {
                    selected = kIndex; StartCapture(i, false, Keyboard.current, Gamepad.current);
                }
                MeasureSelection(kIndex);
                bool waitPad = binding == i && bindingPad;
                string padCap = waitPad ? "Hold buttons, then release · Esc or View+B cancels" : SourceControlLabels.PadAction(Input, NativeInputOptions.Actions[i]);
                if (!FlatSmokeLayout && !waitPad && selected == pIndex)
                {
                    if (currentPad == null) padCap += " · Connect a controller";
                    else if (bindingMessage != null) padCap += " · " + bindingMessage;
                }
                if (GUILayout.Button(padCap, NativeFonts.ForText(waitPad ? waitControl : control, padCap), GUILayout.MinHeight(36))) {
                    selected = pIndex; StartCapture(i, true, Keyboard.current, Gamepad.current);
                }
                MeasureSelection(pIndex);
                GUILayout.EndHorizontal();
                // Scroll the action name with its key/button, not just an anonymous keycap.
                if (!FlatSmokeLayout && !searchFocused && Event.current.type == EventType.Repaint
                    && (selected == kIndex || selected == pIndex)) selectedRect.yMin = actionTop;
            }
            if (!anyBindingVisible) GUILayout.Label("No matching bindings.", noteStyle);
            GUILayout.Label("Steering is always the mouse or the " + (Input.PadSwap ? "left" : "right") + " stick. Mouse wheel also changes throttle. To rebind, press a button or combination together, then release all buttons.", noteStyle);
            int resetInputIndex = 27 + Bindable.Length * 2;
            if (GUILayout.Button("Reset bindings to defaults", control, GUILayout.MinHeight(36))) { Input.Reset(); bindingMessage = null; SaveInput(); }
            MeasureSelection(resetInputIndex);
            }
            if (!FlatSmokeLayout && tab == 3)
            {
                DrawThemeTab(narrow);
            }
            if (GUILayout.Button("Reset display and audio defaults", control, GUILayout.MinHeight(36)))
            {
                Model.Reset(); NativeHUD.ShowFps = false; CockpitInstruments.HighContrast = true;
                Model.ThemeChoiceMade = true;
                Model.ResolutionChoiceMade = true;
                Model.UiScaleChoiceMade = true;
                audio?.SetShuffle(false);
                Changed(true, true);
            }
            MeasureSelection(18);
            GUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint)
            {
                MeasureViewport(GUILayoutUtility.GetLastRect());
            }
            GUILayout.EndArea();
            // Clicking outside the search box (buttons, tabs, or background) releases text focus.
            if (Event.current.type == EventType.MouseDown
                || (mouseDown && GUIUtility.hotControl != GUIUtility.keyboardControl))
            {
                GUIUtility.keyboardControl = 0;
                searchFocused = false;
            }
        }

        void BeginSettingsScroll()
        {
            scroll = GUILayout.BeginScrollView(scroll);
            // These are measured by GUILayout, inside the actual scroll content.
            GUILayoutUtility.GetRect(0, 0, GUILayout.Height(0));
            if (Event.current.type == EventType.Repaint)
            {
                contentOrigin = GUILayoutUtility.GetLastRect();
                measuredSelection = false;
            }
        }

        // Browser audio tab: state and track title, Next track, Shuffle playlist.
        void MusicRows()
        {
            GUILayout.BeginHorizontal();
            string readout = audio.Readout;
            GUILayout.Label(readout, NativeFonts.ForText(text, readout), GUILayout.ExpandWidth(true));
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && audio.NextAllowed;
            if (GUILayout.Button("Next track", control, GUILayout.Width(120), GUILayout.MinHeight(36))) { selected = 84; audio.RequestNext(); }
            GUI.enabled = enabled;
            GUILayout.EndHorizontal(); MeasureSelection(84);
            if (GUILayout.Button("Shuffle playlist: " + (audio.Shuffle ? "On" : "Off"), control, GUILayout.MinHeight(36)))
            { selected = 85; audio.SetShuffle(!audio.Shuffle); }
            MeasureSelection(85);
        }

        void InputRow(int index, string label, string value)
        {
            string line = label + ": " + value;
            GUILayout.BeginHorizontal();
            GUILayout.Label(line, NativeFonts.ForText(text, line), GUILayout.ExpandWidth(true));
            if (GUILayout.Button("-", control, GUILayout.Width(34), GUILayout.MinHeight(34))) { selected = index; AdjustInput(index - 20, -1); }
            if (GUILayout.Button("+", control, GUILayout.Width(34), GUILayout.MinHeight(34))) { selected = index; AdjustInput(index - 20, 1); }
            GUILayout.EndHorizontal(); MeasureSelection(index);
        }

        void Row(int index, string label, string value)
        {
            string line = label + ": " + value;
            GUILayout.BeginHorizontal();
            GUILayout.Label(
                line,
                NativeFonts.ForText(text, line),
                GUILayout.ExpandWidth(true)
            );
            if (GUILayout.Button("-", control, GUILayout.Width(34), GUILayout.MinHeight(34)))
            {
                selected = index;
                bool wasFs = Model.Fullscreen;
                Model.Adjust(index, -1);
                if (index == 0 && !wasFs && Model.Fullscreen)
                {
                    Model.ResolutionWidth = 0;
                    Model.ResolutionHeight = 0;
                }
                Changed(index == 0, index == 2);
            }
            if (GUILayout.Button("+", control, GUILayout.Width(34), GUILayout.MinHeight(34)))
            {
                selected = index;
                bool wasFs = Model.Fullscreen;
                Model.Adjust(index, 1);
                if (index == 0 && !wasFs && Model.Fullscreen)
                {
                    Model.ResolutionWidth = 0;
                    Model.ResolutionHeight = 0;
                }
                Changed(index == 0, index == 2);
            }
            GUILayout.EndHorizontal();
            MeasureSelection(index);
        }

        void MeasureSelection(int index)
        {
            if (selected != index || Event.current.type != EventType.Repaint || (searchFocused && !FlatSmokeLayout))
                return;
            selectedRect = GUILayoutUtility.GetLastRect();
            measuredSelection = true;
            Outline(selectedRect, NativeUiTheme.Accent, 2);
        }

        string[] ControllerReference()
        {
            string Pad(string action) => SourceControlLabels.PadAction(Input, action, true);
            return new[]
            {
                Input.PadSwap ? "Sticks: Right = Throttle/Strafe · Left = Steer" : "Sticks: Left = Throttle/Strafe · Right = Steer",
                $"Fire: {Pad("fire1")} / {Pad("fire2")} · Roll: {Pad("rollL")} / {Pad("rollR")} · Boost: {Pad("boost")} · View: {Pad("pov")} · Pause: {Pad("menu")}",
                $"Up/Down: {Pad("up")} / {Pad("down")} · Brake: {Pad("brake")} · Flares: {Pad("flare")} · Station when docked: Y",
                $"Repair: {Pad("repair")} · Skill: {Pad("skill")} · Tools: {Pad("mode")} · Hack: {Pad("hack")} · Invite: {Pad("invite")} · Accept: {Pad("accept")}",
                $"Engines: {Pad("engine")} · Gear: {Pad("gear")} · Freecam: {Pad("freecam")} · Chat: {Pad("chat")}",
            };
        }

        void DrawControllerQuickReference()
        {
            GUILayout.BeginVertical(cardBox);
            var hdr = new GUIStyle(noteStyle) { fontStyle = FontStyle.Bold };
            hdr.normal.textColor = NativeUiTheme.Secondary;
            GUILayout.Label("Controller Quick-Reference", hdr);
            var lines = controllerReference ??= ControllerReference();
            for (int i = 0; i < lines.Length; i++)
                GUILayout.Label(lines[i], NativeFonts.ForText(noteStyle, lines[i]));
            GUILayout.EndVertical();
        }

        void DrawThemeTab(bool narrow)
        {
            GUILayout.Label("UI color theme", subhead);
            DrawThemeSwatchBar(narrow);
            Row(90, "UI theme preset", NativeSettings.ThemePresetLabel(Model.ThemePreset));
            DrawThemePresetButtons(narrow);
            ThemeSliderRow(
                91,
                "Primary accent hue",
                Model.ThemeAccentHue + "°",
                Model.ThemeAccentHue,
                0,
                359,
                true,
                NativeUiTheme.Accent,
                narrow,
                v => { Model.ThemeChoiceMade = true; Model.ThemePreset = NativeUiThemePreset.Custom; Model.ThemeAccentHue = v; }
            );
            ThemeSliderRow(
                92,
                "Primary vividness",
                Model.ThemeAccentSat + "%",
                Model.ThemeAccentSat,
                40,
                100,
                false,
                default,
                narrow,
                v => { Model.ThemeChoiceMade = true; Model.ThemePreset = NativeUiThemePreset.Custom; Model.ThemeAccentSat = v; }
            );
            ThemeSliderRow(
                93,
                "Secondary / telemetry hue",
                Model.ThemeSecondaryHue + "°",
                Model.ThemeSecondaryHue,
                0,
                359,
                true,
                NativeUiTheme.Secondary,
                narrow,
                v => { Model.ThemeChoiceMade = true; Model.ThemePreset = NativeUiThemePreset.Custom; Model.ThemeSecondaryHue = v; }
            );
            ThemeSliderRow(
                94,
                "Panel surface tint",
                Model.ThemeSurfaceHue + "°",
                Model.ThemeSurfaceHue,
                0,
                359,
                true,
                NativeUiTheme.SurfaceHi,
                narrow,
                v => { Model.ThemeChoiceMade = true; Model.ThemePreset = NativeUiThemePreset.Custom; Model.ThemeSurfaceHue = v; }
            );
            Row(95, "Panel brightness", NativeSettings.ThemeSurfaceToneLabel(Model.ThemeSurfaceTone));
            ThemeSliderRow(
                96,
                "Warning / danger hue",
                Model.ThemeDangerHue + "°",
                Model.ThemeDangerHue,
                0,
                359,
                true,
                NativeUiTheme.Danger,
                narrow,
                v => { Model.ThemeChoiceMade = true; Model.ThemePreset = NativeUiThemePreset.Custom; Model.ThemeDangerHue = v; }
            );
            if (GUILayout.Button("Reset UI colors to Cyber Cyan", control, GUILayout.MinHeight(36)))
            {
                selected = 97;
                Model.ResetTheme();
                Changed(false, false);
            }
            MeasureSelection(97);
            GUILayout.Label("Applies live to all menus, Station, HUD, and first-person cockpit screens.", noteStyle);
        }

        void DrawThemeSwatchBar(bool narrow)
        {
            GUILayout.BeginVertical(cardBox);
            GUILayout.Label("Live palette preview", noteStyle);
            var items = new (string label, Color color)[]
            {
                ("Accent", NativeUiTheme.Accent),
                ("Secondary", NativeUiTheme.Secondary),
                ("Surface", NativeUiTheme.SurfaceCard),
                ("Border", NativeUiTheme.Border),
                ("Ink", NativeUiTheme.Ink),
                ("Danger", NativeUiTheme.Danger),
            };
            int cols = narrow ? 3 : 6;
            for (int start = 0; start < items.Length; start += cols)
            {
                GUILayout.BeginHorizontal();
                int end = Math.Min(items.Length, start + cols);
                for (int i = start; i < end; i++)
                {
                    var chip = GUILayoutUtility.GetRect(18, 20, GUILayout.Width(18), GUILayout.Height(20));
                    if (Event.current.type == EventType.Repaint)
                    {
                        var box = new Rect(chip.x, chip.y + 3, 16, 14);
                        Fill(box, items[i].color);
                        Outline(box, NativeUiTheme.BorderStrong, 1);
                    }
                    GUILayout.Space(4);
                    GUILayout.Label(items[i].label, noteStyle, GUILayout.ExpandWidth(true));
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
        }

        void DrawThemePresetButtons(bool narrow)
        {
            const int perRow = 3;
            for (int start = 0; start < QuickThemePresets.Length; start += perRow)
            {
                GUILayout.BeginHorizontal();
                int end = Math.Min(QuickThemePresets.Length, start + perRow);
                for (int i = start; i < end; i++)
                {
                    var preset = QuickThemePresets[i];
                    var style = Model.ThemePreset == preset ? presetActiveControl : control;
                    string caption = NativeSettings.ThemePresetLabel(preset);
                    if (GUILayout.Button(caption, NativeFonts.ForText(style, caption), GUILayout.MinHeight(34), GUILayout.ExpandWidth(true)))
                    {
                        selected = 90;
                        Model.ApplyThemePreset(preset);
                        Changed(false, false);
                    }
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(4);
        }

        void ThemeSliderRow(int index, string label, string valueText, int current, int min, int max,
            bool hasSwatch, Color swatch, bool narrow, Action<int> applyValue)
        {
            string line = label + ": " + valueText;
            GUILayout.BeginHorizontal();
            GUILayout.Label(line, NativeFonts.ForText(text, line), GUILayout.ExpandWidth(true));
            if (hasSwatch)
            {
                var chip = GUILayoutUtility.GetRect(22, 24, GUILayout.Width(22), GUILayout.Height(24));
                if (Event.current.type == EventType.Repaint)
                {
                    var box = new Rect(chip.x, chip.y + 5, 20, 14);
                    Fill(box, swatch);
                    Outline(box, NativeUiTheme.BorderStrong, 1);
                }
                GUILayout.Space(6);
            }
            float sliderW = narrow ? 96f : 150f;
            GUILayout.BeginVertical(GUILayout.Width(sliderW), GUILayout.Height(32));
            GUILayout.Space(10);
            int next = Mathf.RoundToInt(GUILayout.HorizontalSlider(
                current, min, max, sliderTrack, sliderThumb, GUILayout.Width(sliderW)));
            GUILayout.EndVertical();
            if (next != current)
            {
                selected = index;
                applyValue(next);
                Changed(false, false);
            }
            GUILayout.Space(6);
            if (GUILayout.Button("-", control, GUILayout.Width(34), GUILayout.MinHeight(34)))
            {
                selected = index;
                Model.Adjust(index, -1);
                Changed(false, false);
            }
            if (GUILayout.Button("+", control, GUILayout.Width(34), GUILayout.MinHeight(34)))
            {
                selected = index;
                Model.Adjust(index, 1);
                Changed(false, false);
            }
            GUILayout.EndHorizontal();
            MeasureSelection(index);
        }

        Texture2D FrameTexture(Color fill, Color border, int thickness = 1)
        {
            const int size = 8;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    texture.SetPixel(x, y,
                        x < thickness || x >= size - thickness || y < thickness || y >= size - thickness ? border : fill);
            texture.Apply();
            themeTextures.Add(texture);
            return texture;
        }

        static void PaintControlStyle(GUIStyle style, Texture2D normal, Color text,
            Texture2D hot, Color hotText, Texture2D focused)
        {
            style.normal.background = normal; style.normal.textColor = text;
            style.hover.background = hot; style.hover.textColor = hotText;
            style.active.background = hot; style.active.textColor = hotText;
            style.focused.background = focused; style.focused.textColor = hotText;
            style.onNormal.background = focused; style.onNormal.textColor = hotText;
            style.onHover.background = hot; style.onHover.textColor = hotText;
            style.onActive.background = hot; style.onActive.textColor = hotText;
            style.onFocused.background = focused; style.onFocused.textColor = hotText;
        }

        void ReleaseThemeTextures()
        {
            for (int i = 0; i < themeTextures.Count; i++)
            {
                if (themeTextures[i] == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(themeTextures[i]);
                else UnityEngine.Object.DestroyImmediate(themeTextures[i]);
            }
            themeTextures.Clear();
        }

        // Texture2D.whiteTexture is Unity-owned; this panel owns no texture/material/RT.
        static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        static void Gradient(Rect rect, Color top, Color bottom, int steps = 24)
        {
            for (int i = 0; i < steps; i++)
                Fill(
                    new Rect(rect.x, rect.y + rect.height * i / steps, rect.width, rect.height / steps + 1),
                    Color.Lerp(top, bottom, (i + .5f) / steps)
                );
        }

        static Color Hex(int rgb) =>
            new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);

        static void Outline(Rect r, Color color, float width)
        {
            Fill(new Rect(r.x, r.y, r.width, width), color);
            Fill(new Rect(r.x, r.yMax - width, r.width, width), color);
            Fill(new Rect(r.x, r.y, width, r.height), color);
            Fill(new Rect(r.xMax - width, r.y, width, r.height), color);
        }

        void MeasureViewport(Rect next)
        {
            // UI scale, display mode or window size may change without another navigation step.
            if (!FlatSmokeLayout && measuredViewport && next.size != viewport.size) revealSelection = true;
            viewport = next;
            measuredViewport = true;
            KeepSelectionVisible();
        }

        void KeepSelectionVisible()
        {
            SelectedVisible = scrolledAway = false;
            if (!Open)
                return;
            // Close (row 19) is rendered in the fixed top header outside the scroll view.
            if (selected == 19 && !searchFocused)
            {
                SelectedVisible = true;
                revealSelection = false;
                return;
            }
            if (!measuredSelection || !measuredViewport)
                return;
            // Rects inside a scroll view are content coordinates. Normalize against an
            // actual layout anchor, then compare with the measured scroll-view height.
            float top = selectedRect.yMin - contentOrigin.yMin;
            float bottom = selectedRect.yMax - contentOrigin.yMin;
            float height = viewport.height;
            if (height <= 0)
                return;
            // This repaint used the previous offset. A requested scroll takes effect next pass.
            SelectedVisible = top >= scroll.y - .5f && bottom <= scroll.y + height + .5f;
            scrolledAway = !SelectedVisible && !revealSelection && bottom - top <= height;
            if (revealSelection)
            {
                // Leave room for a result below the search field. If a wrapped binding is
                // taller than this window, prioritize its button over the action label.
                if (searchFocused && !FlatSmokeLayout) bottom = Mathf.Min(top + height, bottom + 80f);
                if (bottom > scroll.y + height || bottom - top > height)
                    scroll.y = Mathf.Max(0, bottom - height);
                else if (top < scroll.y)
                    scroll.y = Mathf.Max(0, top);
                revealSelection = false;
            }
        }
    }
}
