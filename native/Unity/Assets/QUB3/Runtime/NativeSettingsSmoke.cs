#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Qub3.UnityClient
{
    // Opt-in player acceptance only. NativeApp supplies an already-connected disposable fixture;
    // this component does not authenticate, spawn a server, or change gameplay authority.
    public sealed class NativeSettingsSmoke : MonoBehaviour
    {
        static readonly string[] Keys =
        {
            NativeSettings.Prefix + "fullscreen",
            NativeSettings.Prefix + "vsync",
            NativeSettings.Prefix + "frameCap",
            NativeSettings.Prefix + "fov",
            NativeSettings.Prefix + "cockpit",
            NativeSettings.AudioPrefix + "master",
            NativeSettings.AudioPrefix + "music",
            NativeSettings.AudioPrefix + "eng",
            NativeSettings.AudioPrefix + "sfx",
            NativeSettings.AudioPrefix + "bgMute",
            NativeSettings.Prefix + "enhancedGraphics",
            NativeSettings.Prefix + "vibration",
            NativeSettings.VisualPrefix + "bloom",
            NativeSettings.VisualPrefix + "shadows",
            NativeSettings.Prefix + "quality",
            NativeSettings.VisualPrefix + "atmosphere",
            NativeSettings.VisualPrefix + "materials",
            NativeSettings.VisualPrefix + "detail",
            NativeSettings.VisualPrefix + "msaa",
            NativeSettings.VisualPrefix + "graphicsPreset",
            NativeSettings.VisualPrefix + "renderScale",
            NativeSettings.VisualPrefix + "reducedCameraMotion",
            NativeSettings.VisualPrefix + "dynRes",
            NativeSettings.VisualPrefix + "combat",
            NativeSettings.Prefix + "themePreset",
            NativeSettings.Prefix + "themeAccentHue",
            NativeSettings.Prefix + "themeAccentSat",
            NativeSettings.Prefix + "themeSecondaryHue",
            NativeSettings.Prefix + "themeSurfaceHue",
            NativeSettings.Prefix + "themeSurfaceTone",
            NativeSettings.Prefix + "themeDangerHue",
            NativeSettings.Prefix + "resolution",
            NativeSettings.Prefix + "windowMode",
            NativeSettings.Prefix + "uiScale",
            NativeSettings.VisualPrefix + "ssr",
            NativeSettings.VisualPrefix + "ssao",
            NativeSettings.VisualPrefix + "godRays",
            NativeSettings.VisualPrefix + "lensFx",
        };

        sealed class Prefs : ISettingsStore
        {
            public string Read(string key)
            {
                if (Array.IndexOf(Keys, key) < 0)
                    throw new InvalidOperationException("unexpected settings read: " + key);
                if (!PlayerPrefs.HasKey(key))
                    return null;
                if (key == Keys[9])
                    return PlayerPrefs.GetInt(key, -1).ToString();
                if (key == Keys[5] || key == Keys[6] || key == Keys[7] || key == Keys[8])
                    return PlayerPrefs
                        .GetFloat(key, float.NaN)
                        .ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                return PlayerPrefs.GetString(key, "");
            }

            public void Write(string key, string value) =>
                throw new InvalidOperationException("read-only smoke store");
        }

        readonly struct SavedKey
        {
            public readonly bool Exists;
            public readonly string Text;
            public readonly float Float;
            public readonly int Int;

            public SavedKey(string key)
            {
                Exists = PlayerPrefs.HasKey(key);
                int idx = Array.IndexOf(Keys, key);
                Text = Exists && idx != 9 && (idx < 5 || idx > 8) ? PlayerPrefs.GetString(key, "") : null;
                Float = Exists && idx >= 5 && idx <= 8 ? PlayerPrefs.GetFloat(key) : 0;
                Int = Exists && idx == 9 ? PlayerPrefs.GetInt(key) : 0;
            }

            public void Restore(string key)
            {
                int idx = Array.IndexOf(Keys, key);
                if (!Exists)
                    PlayerPrefs.DeleteKey(key);
                else if (idx == 9)
                    PlayerPrefs.SetInt(key, Int);
                else if (idx >= 5 && idx <= 8)
                    PlayerPrefs.SetFloat(key, Float);
                else
                    PlayerPrefs.SetString(key, Text);
            }
        }

        enum StepKind
        {
            MenuOpen,
            WalkToSettings,
            OpenSettings,
            MoveDown,
            MoveUp,
            WalkToRow,
            TabNextPad,
            TabNextKey,
            Adjust,
            RestoreWindow,
            PressReset,
            PressClose,
            PadEast,
            ResumeFlight,
        }

        readonly struct StepSpec
        {
            public readonly StepKind Kind;
            public readonly int Tab;
            public readonly int Row;
            public readonly string Label;
            public StepSpec(StepKind kind, int tab, int row, string label)
            {
                Kind = kind;
                Tab = tab;
                Row = row;
                Label = label;
            }
        }

        static readonly StepSpec[] Plan =
        {
            new StepSpec(StepKind.MenuOpen, 0, -1, "pause menu opened"),
            new StepSpec(StepKind.WalkToSettings, 0, -1, "settings row reached in flight menu"),
            new StepSpec(StepKind.OpenSettings, 0, 20, "settings opened on Controls tab"),
            // Controls tab (0): walk 20..26 down to Vibration (11)
            new StepSpec(StepKind.MoveDown, 0, 21, "Invert Y selected"),
            new StepSpec(StepKind.MoveDown, 0, 22, "Show controls selected"),
            new StepSpec(StepKind.MoveDown, 0, 23, "Stick sensitivity selected"),
            new StepSpec(StepKind.MoveDown, 0, 24, "Stick deadzone selected"),
            new StepSpec(StepKind.MoveDown, 0, 25, "Invert controller pitch selected"),
            new StepSpec(StepKind.MoveDown, 0, 26, "Swap sticks selected"),
            new StepSpec(StepKind.MoveDown, 0, 11, "Vibration selected"),
            new StepSpec(StepKind.Adjust, 0, 11, "Vibration adjusted"),
            // Switch to Audio tab (1) via pad RB, walk past optional track rows to Master (5)
            new StepSpec(StepKind.TabNextPad, 1, -1, "switched to Audio tab via RB"),
            new StepSpec(StepKind.WalkToRow, 1, 5, "Master volume selected"),
            new StepSpec(StepKind.Adjust, 1, 5, "Master volume adjusted"),
            new StepSpec(StepKind.MoveDown, 1, 6, "Music volume selected"),
            new StepSpec(StepKind.Adjust, 1, 6, "Music volume adjusted"),
            new StepSpec(StepKind.MoveDown, 1, 10, "Effects volume selected"),
            new StepSpec(StepKind.Adjust, 1, 10, "Effects volume adjusted"),
            new StepSpec(StepKind.MoveDown, 1, 7, "Engine hum selected"),
            new StepSpec(StepKind.Adjust, 1, 7, "Engine hum adjusted"),
            new StepSpec(StepKind.MoveDown, 1, 8, "Background mute selected"),
            new StepSpec(StepKind.Adjust, 1, 8, "Background mute adjusted"),
            // Switch to Video tab (2) via E key
            new StepSpec(StepKind.TabNextKey, 2, 9, "switched to Video tab via E"),
            new StepSpec(StepKind.Adjust, 2, 9, "Enhanced graphics adjusted"),
            new StepSpec(StepKind.Adjust, 2, 9, "Enhanced graphics restored for child toggles"),
            new StepSpec(StepKind.MoveDown, 2, 12, "Bloom selected"),
            new StepSpec(StepKind.Adjust, 2, 12, "Bloom adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 13, "Flight shadows selected"),
            new StepSpec(StepKind.Adjust, 2, 13, "Flight shadows adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 89, "Engine exhaust + shield impacts selected"),
            new StepSpec(StepKind.Adjust, 2, 89, "Engine exhaust + shield impacts adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 15, "Cloud atmosphere selected"),
            new StepSpec(StepKind.Adjust, 2, 15, "Cloud atmosphere adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 16, "Ship finishes selected"),
            new StepSpec(StepKind.Adjust, 2, 16, "Ship finishes adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 17, "Surface detail selected"),
            new StepSpec(StepKind.Adjust, 2, 17, "Surface detail adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 100, "Reflections selected"),
            new StepSpec(StepKind.MoveDown, 2, 101, "Ambient occlusion selected"),
            new StepSpec(StepKind.MoveDown, 2, 102, "Light shafts selected"),
            new StepSpec(StepKind.MoveDown, 2, 103, "Lens effects selected"),
            new StepSpec(StepKind.MoveDown, 2, 0, "Fullscreen selected"),
            new StepSpec(StepKind.Adjust, 2, 0, "Fullscreen toggled"),
            new StepSpec(StepKind.RestoreWindow, 2, 0, "Window mode restored"),
            new StepSpec(StepKind.MoveDown, 2, 98, "Resolution selected"),
            new StepSpec(StepKind.MoveDown, 2, 99, "UI Scale selected"),
            new StepSpec(StepKind.MoveDown, 2, 1, "VSync selected"),
            new StepSpec(StepKind.Adjust, 2, 1, "VSync adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 86, "Anti-aliasing selected"),
            new StepSpec(StepKind.Adjust, 2, 86, "Anti-aliasing adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 80, "Graphics preset selected"),
            new StepSpec(StepKind.Adjust, 2, 80, "Graphics preset adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 2, "Frame rate cap selected"),
            new StepSpec(StepKind.Adjust, 2, 2, "Frame rate cap adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 81, "Fixed render scale selected"),
            new StepSpec(StepKind.Adjust, 2, 81, "Fixed render scale adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 83, "Dynamic resolution selected"),
            new StepSpec(StepKind.Adjust, 2, 83, "Dynamic resolution adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 14, "Effects quality selected"),
            new StepSpec(StepKind.Adjust, 2, 14, "Effects quality adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 3, "Field of view selected"),
            new StepSpec(StepKind.Adjust, 2, 3, "Field of view adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 4, "Cockpit view selected"),
            new StepSpec(StepKind.Adjust, 2, 4, "Cockpit view adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 82, "Reduced camera motion selected"),
            new StepSpec(StepKind.Adjust, 2, 82, "Reduced camera motion adjusted"),
            new StepSpec(StepKind.MoveDown, 2, 87, "Show frame rate selected"),
            new StepSpec(StepKind.MoveDown, 2, 88, "High-contrast cockpit panels selected"),
            // Reset & Close screenshots (while still in 720p windowed mode) -> Reset -> Close -> Reopen -> Pad East -> Resume
            new StepSpec(StepKind.MoveDown, 2, 18, "Reset selected"),
            new StepSpec(StepKind.MoveDown, 2, 19, "Close selected"),
            new StepSpec(StepKind.MoveUp, 2, 18, "returned to Reset"),
            new StepSpec(StepKind.PressReset, 2, 18, "Reset persisted defaults"),
            new StepSpec(StepKind.MoveDown, 2, 19, "Close selected after reset"),
            new StepSpec(StepKind.PressClose, 2, -1, "Close closed settings without resuming flight"),
            new StepSpec(StepKind.OpenSettings, 0, 20, "reopened settings from flight menu"),
            new StepSpec(StepKind.PadEast, 0, -1, "pad East closed settings without resuming flight"),
            new StepSpec(StepKind.ResumeFlight, 0, -1, "Esc resumed flight"),
        };

        NativeApp app;
        NativeSettingsPanel panel;
        Keyboard keyboard;
        Gamepad pad;
        readonly Prefs prefs = new Prefs();
        readonly Dictionary<string, SavedKey> original = new Dictionary<string, SavedKey>();
        readonly JArray checks = new JArray();
        bool complete,
            snapshotTaken,
            restoreDone,
            queued,
            held,
            capturedReset,
            capturedBack;
        bool requestedReset,
            requestedBack,
            initialWindow;
        int step,
            walkSteps,
            errors;
        double started,
            ready = -1,
            actionAt;
        int generation,
            spawn;
        bool initialGear,
            initialEngine;
        NativeSettings before;
        string captureDir;

        // Each action has a release frame; verifies the frame that actually consumed the InputSystem event.
        static int Actions => Plan.Length;
        const double Timeout = 120;

        void Awake()
        {
            app = GetComponent<NativeApp>();
            Application.logMessageReceived += Log;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            keyboard = InputSystem.AddDevice<Keyboard>("QUB3SettingsSmokeKeyboard");
            pad = InputSystem.AddDevice<Gamepad>("QUB3SettingsSmokePad");
            captureDir =
                Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR")
                ?? Path.Combine(Application.persistentDataPath, "settings-acceptance");
            started = Time.realtimeSinceStartupAsDouble;
            try
            {
                Directory.CreateDirectory(captureDir);
            }
            catch (Exception e)
            {
                Debug.LogError("Settings smoke capture directory: " + e);
                complete = true;
                Application.Quit(1);
            }
        }

        void Log(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                errors++;
        }

        static void Require(bool ok, string why)
        {
            if (!ok)
                throw new InvalidOperationException(why);
        }

        void Check(bool ok, string why)
        {
            Require(ok, why);
            checks.Add(
                new JObject
                {
                    ["action"] = step,
                    ["check"] = why,
                    ["passed"] = true,
                }
            );
        }

        void Update()
        {
            if (complete)
                return;
            try
            {
                Tick();
            }
            catch (Exception e)
            {
                Finish(false, e.ToString());
            }
        }

        void Tick()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            Require(now - started <= Timeout, "settings smoke timed out");
            keyboard.MakeCurrent();
            pad.MakeCurrent();
            var game = app.CurrentGame;
            if (game != null)
                Require(!game.Fatal, "fixture fatal: " + game.Note);
            if (game == null || !game.Playing)
                return;
            if (ready < 0)
            {
                ready = now;
                panel = app.SettingsForSmoke;
                NativeSettingsPanel.FlatSmokeLayout = false;
                Require(
                    panel != null && !app.SettingsOpen,
                    "settings panel unavailable at flight start"
                );
                Require(
                    Screen.height >= 700 && Screen.height <= 740,
                    "requires 720px short-window capture"
                );
                generation = game.Session.Generation;
                spawn = game.Predictor.Spawn;
                initialGear = app.LastCommand.GearDown;
                initialEngine = app.LastCommand.EngineOff;
                initialWindow = panel.Model.Fullscreen;
                Require(
                    !File.Exists(Path.Combine(captureDir, "native-settings-reset.png"))
                        && !File.Exists(Path.Combine(captureDir, "native-settings-back.png")),
                    "capture directory contains stale settings screenshots; use a fresh directory"
                );
                foreach (string key in Keys)
                    original.Add(key, new SavedKey(key));
                snapshotTaken = true;
            }
            Require(
                game.Session.Generation == generation && game.Predictor.Spawn == spawn,
                "fixture reconnected or respawned during settings acceptance"
            );
            Require(errors == 0, "Unity reported error/exception/assert");
            if (queued)
            {
                queued = false;
                // Release navigation keys for a full InputSystem frame before the next action.
                Queue();
                held = false;
                var cur = Plan[step];
                if (cur.Kind == StepKind.WalkToSettings && app.SelectedMenuRow != "settings")
                    Require(++walkSteps <= 20,
                        "settings row not reached in flight menu (current=" + (app.SelectedMenuRow ?? "none") + ")");
                else if (cur.Kind == StepKind.WalkToRow && panel.SelectedIndex != cur.Row)
                    Require(++walkSteps <= 10,
                        "row " + cur.Row + " not reached in tab " + cur.Tab + " (current=" + panel.SelectedIndex + ")");
                else
                {
                    Verify(cur);
                    walkSteps = 0;
                    step++;
                }
                actionAt = now;
                return;
            }
            if (!held)
            {
                if (now - actionAt < .2)
                    return; // real layout/focus/window change settling
                // The release event was consumed by NativeApp in this frame.
                if (step > 0 && step < Actions)
                    AssertNeutral();
                if (app.SettingsOpen)
                {
                    Check(app.SettingsOpen, "settings stayed open until explicit Close/East");
                    if (!panel.SelectedVisible)
                    {
                        Require(
                            now - actionAt < 3,
                            "selected row never measured visible after scroll/Repaint"
                        );
                        return; // scrolling may need another real IMGUI repaint
                    }
                    Check(panel.SelectedVisible, "measured selection visible after repaint");
                }
                if (
                    step < Actions
                    && Plan[step].Kind == StepKind.MoveDown
                    && Plan[step].Row == 19
                    && !capturedReset
                    && !CaptureReady(
                        "native-settings-reset.png",
                        ref requestedReset,
                        ref capturedReset,
                        now
                    )
                )
                    return;
                if (
                    step < Actions
                    && Plan[step].Kind == StepKind.MoveUp
                    && Plan[step].Row == 18
                    && !capturedBack
                    && !CaptureReady(
                        "native-settings-back.png",
                        ref requestedBack,
                        ref capturedBack,
                        now
                    )
                )
                    return;
                if (step == Actions)
                {
                    Check(
                        !app.SettingsOpen
                            && app.LastCommand.GearDown == initialGear
                            && app.LastCommand.EngineOff == initialEngine,
                        "first resumed flight frame did not toggle gear or engine or reopen settings"
                    );
                    Finish(
                        true,
                        "settings input, persistence, reset, scroll, and closing-frame guards"
                    );
                    return;
                }
                var next = Plan[step];
                if (next.Kind == StepKind.WalkToSettings && app.SelectedMenuRow == "settings")
                {
                    Verify(next);
                    walkSteps = 0;
                    step++;
                    actionAt = now;
                    return;
                }
                if (next.Kind == StepKind.WalkToRow && panel.SelectedIndex == next.Row)
                {
                    Verify(next);
                    walkSteps = 0;
                    step++;
                    actionAt = now;
                    return;
                }
                before = Copy(panel.Model);
                Queue(ActionKey(next), ActionPad(next));
                held = true;
                actionAt = now;
                return;
            }
            // Guard against lost input even if input updates stop progressing.
            Require(now - actionAt < 3, "InputSystem action did not advance");
        }

        // Keys G and O are held on BOTH the opening and closing frames; Y tests engine toggle.
        // Select + D-pad tests the guarded gear/engine combos while settings owns navigation.
        void Queue(Key key = Key.None, GamepadButton? button = null)
        {
            bool stress = step < Actions && ready >= 0;
            var keys = new List<Key>();
            if (stress)
            {
                keys.Add(Key.W);
                keys.Add(Key.G);
                keys.Add(Key.O);
                keys.Add(Key.Y);
                keys.Add(Key.LeftShift);
            }
            if (key != Key.None)
                keys.Add(key);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys.ToArray()));
            var state = new GamepadState();
            if (stress)
            {
                state.leftStick = new Vector2(0, 1);
                state = state.WithButton(GamepadButton.West).WithButton(GamepadButton.Select);
            }
            if (button.HasValue)
                state = state.WithButton(button.Value);
            InputSystem.QueueStateEvent(pad, state);
            queued = key != Key.None || button.HasValue;
        }

        Key Direction(int row)
        {
            var m = panel.Model;
            bool left =
                row == 0 ? m.Fullscreen
                : row == 1 ? m.Vsync
                : row == 2 ? m.FrameCap == 240
                : row == 3 ? m.Fov == 100
                : row == 4 ? m.Cockpit
                : row == 5 ? m.Master >= 1f
                : row == 6 ? m.Music >= 1f
                : row == 7 ? m.Engine >= 1f
                : row == 8 ? m.BackgroundMute
                : row == 9 ? m.EnhancedGraphics
                : row == 10 ? m.Sfx >= 1f
                : row == 11 ? m.Vibration
                : row == 12 ? m.VisualBloom
                : row == 13 ? m.VisualShadows
                : row == 14 ? m.VisualQuality == NativeVisualQuality.Cinematic
                : row == 15 ? m.VisualAtmosphere
                : row == 16 ? m.VisualMaterials
                : row == 17 ? m.VisualDetail
                : row == 86 ? m.VisualAntiAliasing
                : row == 81 ? m.RenderScale >= 1.5f
                : row == 82 ? m.ReducedCameraMotion
                : row == 83 ? m.DynamicResolution
                : row == 89 ? m.VisualCombat
                : false;
            return left ? Key.LeftArrow : Key.RightArrow;
        }

        Key ActionKey(StepSpec s)
        {
            switch (s.Kind)
            {
                case StepKind.MenuOpen:
                case StepKind.ResumeFlight:
                    return Key.Escape;
                case StepKind.WalkToSettings:
                case StepKind.WalkToRow:
                case StepKind.MoveDown:
                    return s.Tab == 1 && s.Kind == StepKind.MoveDown ? Key.None : Key.DownArrow;
                case StepKind.MoveUp:
                    return Key.UpArrow;
                case StepKind.OpenSettings:
                case StepKind.PressReset:
                case StepKind.PressClose:
                    return Key.Enter;
                case StepKind.TabNextKey:
                    return Key.E;
                case StepKind.RestoreWindow:
                    return before.Fullscreen ? Key.LeftArrow : Key.RightArrow;
                case StepKind.Adjust:
                    return Direction(s.Row);
                default:
                    return Key.None;
            }
        }

        static GamepadButton? ActionPad(StepSpec s)
        {
            if (s.Kind == StepKind.TabNextPad) return GamepadButton.RightShoulder;
            if (s.Kind == StepKind.MoveDown && s.Tab == 1) return GamepadButton.DpadDown;
            if (s.Kind == StepKind.PadEast) return GamepadButton.East;
            return null;
        }

        void AssertNeutral()
        {
            var cmd = app.LastCommand;
            Check(
                !cmd.Stop
                    && !cmd.Brake
                    && !cmd.Boost
                    && Math.Abs(cmd.Throttle) < .00001
                    && Math.Abs(cmd.Yaw) < .00001
                    && Math.Abs(cmd.Pitch) < .00001
                    && Math.Abs(cmd.Roll) < .00001
                    && Math.Abs(cmd.Strafe) < .00001
                    && Math.Abs(cmd.Lift) < .00001,
                "actual LastCommand neutral including throttle and boost"
            );
            Check(
                cmd.GearDown == initialGear && cmd.EngineOff == initialEngine,
                "G/O/Y and select+D-pad did not toggle gear or engine"
            );
        }

        void Verify(StepSpec s)
        {
            AssertNeutral();
            switch (s.Kind)
            {
                case StepKind.MenuOpen:
                    Check(!app.SettingsOpen, s.Label);
                    break;
                case StepKind.WalkToSettings:
                    Check(!app.SettingsOpen && app.SelectedMenuRow == "settings", s.Label);
                    break;
                case StepKind.OpenSettings:
                case StepKind.TabNextPad:
                case StepKind.TabNextKey:
                case StepKind.MoveDown:
                case StepKind.MoveUp:
                case StepKind.WalkToRow:
                    Check(
                        app.SettingsOpen
                            && panel.Tab == s.Tab
                            && (s.Row < 0 || panel.SelectedIndex == s.Row),
                        s.Label + " (tab=" + panel.Tab + ", row=" + panel.SelectedIndex + ")"
                    );
                    break;
                case StepKind.Adjust:
                {
                    Check(
                        app.SettingsOpen && panel.Tab == s.Tab && panel.SelectedIndex == s.Row,
                        "navigated to preference row " + s.Row
                    );
                    var actual = NativeSettings.Load(prefs);
                    Check(SamePersisted(panel.Model, actual), "preference persisted and reloaded at row " + s.Row);
                    Check(Changed(s.Row, before, actual), "preference changed at row " + s.Row);
                    break;
                }
                case StepKind.RestoreWindow:
                    Check(
                        app.SettingsOpen
                            && panel.Tab == s.Tab
                            && panel.SelectedIndex == 0
                            && panel.Model.Fullscreen == initialWindow
                            && panel.Model.Fullscreen != before.Fullscreen,
                        $"window mode restored after fullscreen adjustment (actual={panel.Model.Fullscreen}, initial={initialWindow}, before={before.Fullscreen}, focused={Application.isFocused})"
                    );
                    break;
                case StepKind.PressReset:
                {
                    var defaults = new NativeSettings();
                    Check(
                        Same(defaults, panel.Model) && Same(defaults, NativeSettings.Load(prefs)),
                        "Reset persisted display/audio defaults; pure model reload from actual PlayerPrefs"
                    );
                    foreach (string key in Keys)
                        Check(PlayerPrefs.HasKey(key), "reset wrote allowlisted key " + key);
                    break;
                }
                case StepKind.PressClose:
                case StepKind.PadEast:
                case StepKind.ResumeFlight:
                    Check(!app.SettingsOpen, s.Label);
                    break;
            }
        }

        static NativeSettings Copy(NativeSettings x) =>
            new NativeSettings
            {
                Fullscreen = x.Fullscreen,
                Vsync = x.Vsync,
                FrameCap = x.FrameCap,
                Fov = x.Fov,
                RenderScale = x.RenderScale,
                Cockpit = x.Cockpit,
                Master = x.Master,
                Music = x.Music,
                Engine = x.Engine,
                Sfx = x.Sfx,
                Vibration = x.Vibration,
                VisualBloom = x.VisualBloom,
                ReducedCameraMotion = x.ReducedCameraMotion,
                DynamicResolution = x.DynamicResolution,
                VisualShadows = x.VisualShadows,
                VisualQuality = x.VisualQuality,
                VisualAtmosphere = x.VisualAtmosphere,
                VisualMaterials = x.VisualMaterials,
                VisualDetail = x.VisualDetail,
                VisualCombat = x.VisualCombat,
                VisualAntiAliasing = x.VisualAntiAliasing,
                GraphicsPreset = x.GraphicsPreset,
                PresetChoiceMade = x.PresetChoiceMade,
                BackgroundMute = x.BackgroundMute,
                EnhancedGraphics = x.EnhancedGraphics,
            };

        static bool Changed(int row, NativeSettings a, NativeSettings b)
        {
            switch (row)
            {
                case 0:
                    return a.Fullscreen != b.Fullscreen;
                case 1:
                    return a.Vsync != b.Vsync;
                case 2:
                    return a.FrameCap != b.FrameCap;
                case 3:
                    return a.Fov != b.Fov;
                case 4:
                    return a.Cockpit != b.Cockpit;
                case 5:
                    return a.Master != b.Master;
                case 6:
                    return a.Music != b.Music;
                case 7:
                    return a.Engine != b.Engine;
                case 8:
                    return a.BackgroundMute != b.BackgroundMute;
                case 9:
                    return a.EnhancedGraphics != b.EnhancedGraphics;
                case 10:
                    return a.Sfx != b.Sfx;
                case 11:
                    return a.Vibration != b.Vibration;
                case 12:
                    return a.VisualBloom != b.VisualBloom;
                case 13:
                    return a.VisualShadows != b.VisualShadows;
                case 14:
                    return a.VisualQuality != b.VisualQuality;
                case 15:
                    return a.VisualAtmosphere != b.VisualAtmosphere;
                case 16:
                    return a.VisualMaterials != b.VisualMaterials;
                case 17:
                    return a.VisualDetail != b.VisualDetail;
                case 80:
                    return a.GraphicsPreset != b.GraphicsPreset;
                case 81:
                    return Math.Abs(a.RenderScale - b.RenderScale) > .001f;
                case 82:
                    return a.ReducedCameraMotion != b.ReducedCameraMotion;
                case 83:
                    return a.DynamicResolution != b.DynamicResolution;
                case 86:
                    return a.VisualAntiAliasing != b.VisualAntiAliasing;
                case 89:
                    return a.VisualCombat != b.VisualCombat;
                default:
                    return false;
            }
        }

        // The first-run CLI cap/window intentionally remain inherited until those
        // rows are chosen. Every actually persisted key must still round-trip.
        static bool SamePersisted(NativeSettings a, NativeSettings b) =>
            (!PlayerPrefs.HasKey(Keys[0]) || a.Fullscreen == b.Fullscreen)
            && (!PlayerPrefs.HasKey(Keys[2]) || a.FrameCap == b.FrameCap)
            && a.Vsync == b.Vsync
            && a.Fov == b.Fov
            && Math.Abs(a.RenderScale - b.RenderScale) < .00001f
            && a.Cockpit == b.Cockpit
            && Math.Abs(a.Master - b.Master) < .00001f
            && Math.Abs(a.Music - b.Music) < .00001f
            && Math.Abs(a.Engine - b.Engine) < .00001f
            && Math.Abs(a.Sfx - b.Sfx) < .00001f
            && a.Vibration == b.Vibration
            && a.VisualBloom == b.VisualBloom
            && a.ReducedCameraMotion == b.ReducedCameraMotion
            && a.DynamicResolution == b.DynamicResolution
            && a.VisualShadows == b.VisualShadows
            && a.VisualQuality == b.VisualQuality
            && a.VisualAtmosphere == b.VisualAtmosphere
            && a.VisualMaterials == b.VisualMaterials
            && a.VisualDetail == b.VisualDetail
            && a.VisualCombat == b.VisualCombat
            && a.VisualAntiAliasing == b.VisualAntiAliasing
            && a.GraphicsPreset == b.GraphicsPreset
            && a.BackgroundMute == b.BackgroundMute
            && a.EnhancedGraphics == b.EnhancedGraphics;

        static bool Same(NativeSettings a, NativeSettings b) =>
            a.Fullscreen == b.Fullscreen
            && a.Vsync == b.Vsync
            && a.FrameCap == b.FrameCap
            && a.Fov == b.Fov
            && Math.Abs(a.RenderScale - b.RenderScale) < .00001f
            && a.Cockpit == b.Cockpit
            && Math.Abs(a.Master - b.Master) < .00001f
            && Math.Abs(a.Music - b.Music) < .00001f
            && Math.Abs(a.Engine - b.Engine) < .00001f
            && Math.Abs(a.Sfx - b.Sfx) < .00001f
            && a.Vibration == b.Vibration
            && a.VisualBloom == b.VisualBloom
            && a.ReducedCameraMotion == b.ReducedCameraMotion
            && a.DynamicResolution == b.DynamicResolution
            && a.VisualShadows == b.VisualShadows
            && a.VisualQuality == b.VisualQuality
            && a.VisualAtmosphere == b.VisualAtmosphere
            && a.VisualMaterials == b.VisualMaterials
            && a.VisualDetail == b.VisualDetail
            && a.VisualCombat == b.VisualCombat
            && a.VisualAntiAliasing == b.VisualAntiAliasing
            && a.GraphicsPreset == b.GraphicsPreset
            && a.BackgroundMute == b.BackgroundMute
            && a.EnhancedGraphics == b.EnhancedGraphics;

        bool CaptureReady(string filename, ref bool requested, ref bool captured, double now)
        {
            Check(Screen.height >= 700 && Screen.height <= 740, filename + " uses 720px window");
            string path = Path.Combine(captureDir, filename);
            if (!requested)
            {
                ScreenCapture.CaptureScreenshot(path);
                requested = true;
                actionAt = now;
                return false; // let at least one real frame finish before checking the file
            }
            if (!File.Exists(path) || new FileInfo(path).Length < 128)
            {
                Require(now - actionAt < 5, filename + " was not written by ScreenCapture");
                return false;
            }
            captured = true;
            return true;
        }

        void Restore()
        {
            if (!snapshotTaken || restoreDone)
                return;
            restoreDone = true;
            foreach (string key in Keys)
                original[key].Restore(key);
            PlayerPrefs.Save();
        }

        void Finish(bool pass, string reason)
        {
            if (complete)
                return;
            complete = true;
            pass = pass && errors == 0 && capturedReset && capturedBack && step == Actions;
            try
            {
                Restore();
            }
            catch (Exception e)
            {
                pass = false;
                reason += "; fixture key restore failed: " + e.Message;
            }
            try
            {
                File.WriteAllText(
                    Path.Combine(captureDir, "native-settings-smoke.json"),
                    new JObject
                    {
                        ["passed"] = pass,
                        ["reason"] = reason,
                        ["unity"] = Application.unityVersion,
                        ["platform"] = Application.platform.ToString(),
                        ["screen"] = Screen.width + "x" + Screen.height,
                        ["input"] = "virtual InputSystem Keyboard + Gamepad",
                        ["physicalInputTested"] = false,
                        ["persistence"] =
                            "NativeSettings.Load from actual PlayerPrefs, same process (no child restart)",
                        ["fixtureKeysRestored"] = snapshotTaken && restoreDone,
                        ["renderErrors"] = errors,
                        ["elapsedSeconds"] = Time.realtimeSinceStartupAsDouble - started,
                        ["screenshots"] = new JArray(
                            "native-settings-reset.png",
                            "native-settings-back.png"
                        ),
                        ["checks"] = checks,
                    }.ToString()
                );
            }
            catch (Exception e)
            {
                pass = false;
                Debug.LogError("Settings smoke result write failed: " + e);
            }
            Debug.Log("QUB3 native settings smoke " + (pass ? "PASS" : "FAIL") + ": " + reason);
            Application.Quit(pass ? 0 : 1);
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= Log;
            Restore();
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
            if (pad != null)
                InputSystem.RemoveDevice(pad);
        }
    }
}
#endif
