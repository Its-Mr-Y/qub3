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
            NativeSettings.AudioPrefix + "bgMute",
            NativeSettings.Prefix + "enhancedGraphics",
        };

        sealed class Prefs : ISettingsStore
        {
            public string Read(string key)
            {
                if (Array.IndexOf(Keys, key) < 0)
                    throw new InvalidOperationException("unexpected settings read: " + key);
                if (!PlayerPrefs.HasKey(key))
                    return null;
                if (key == Keys[8])
                    return PlayerPrefs.GetInt(key, -1).ToString();
                if (key == Keys[5] || key == Keys[6] || key == Keys[7])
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
                Text =
                    (Array.IndexOf(Keys, key) < 5 || key == Keys[9]) && Exists ? PlayerPrefs.GetString(key, "") : null;
                Float =
                    Array.IndexOf(Keys, key) >= 5 && Array.IndexOf(Keys, key) < 8 && Exists
                        ? PlayerPrefs.GetFloat(key)
                        : 0;
                Int = key == Keys[8] && Exists ? PlayerPrefs.GetInt(key) : 0;
            }

            public void Restore(string key)
            {
                if (!Exists)
                    PlayerPrefs.DeleteKey(key);
                else if (key == Keys[8])
                    PlayerPrefs.SetInt(key, Int);
                else if (key == Keys[9])
                    PlayerPrefs.SetString(key, Text);
                else if (Array.IndexOf(Keys, key) >= 5)
                    PlayerPrefs.SetFloat(key, Float);
                else
                    PlayerPrefs.SetString(key, Text);
            }
        }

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
        const int Actions = 33;
        const double Timeout = 100;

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
                Verify();
                queued = false;
                // Release navigation keys for a full InputSystem frame before the next action.
                Queue();
                held = false;
                step++;
                actionAt = now;
                return;
            }
            if (!held)
            {
                if (now - actionAt < .2)
                    return; // real layout/focus/window change settling
                // The release event was consumed by NativeApp in this frame.
                if (step > 0 && step <= 32)
                    AssertNeutral();
                if (step >= 4 && step <= 31 && step != 29 && step != 30 && step != 31)
                {
                    Check(app.SettingsOpen, "settings stayed open until explicit Back/East");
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
                    step == 25
                    && !CaptureReady(
                        "native-settings-reset.png",
                        ref requestedReset,
                        ref capturedReset,
                        now
                    )
                )
                    return;
                if (
                    step == 26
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
                before = Copy(panel.Model);
                Queue(ActionKey(step), ActionPad(step));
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
            bool stress = step <= 32 && ready >= 0;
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
                : m.EnhancedGraphics;
            return left ? Key.LeftArrow : Key.RightArrow;
        }

        Key ActionKey(int n)
        {
            if (n == 0 || n == 32)
                return Key.Escape;
            if (n == 1 || n == 2 || n == 22 || n == 24 || n == 25 || n == 28)
                return Key.DownArrow;
            if (n == 3 || n == 27 || n == 29 || n == 30)
                return Key.Enter;
            if (n == 5)
                return before.Fullscreen ? Key.LeftArrow : Key.RightArrow; // restore CLI window mode
            if (n == 4)
                return Direction(0);
            if (n >= 7 && n <= 21 && n % 2 == 1)
                return Direction((n - 5) / 2);
            if (n == 23)
                return Direction(9);
            if (n == 26)
                return Key.UpArrow;
            return Key.None;
        }

        static GamepadButton? ActionPad(int n)
        {
            if (n >= 6 && n <= 20 && n % 2 == 0)
                return GamepadButton.DpadDown;
            if (n == 31)
                return GamepadButton.East;
            return null;
        }

        void AssertNeutral()
        {
            var cmd = app.LastCommand;
            Check(
                !cmd.Stop
                    && cmd.Brake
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

        void Verify()
        {
            AssertNeutral();
            if (step == 0)
                Check(!app.SettingsOpen, "pause menu opened");
            if (step == 3)
                Check(app.SettingsOpen && panel.SelectedIndex == 0, "settings opened from menu");
            if (step == 4 || (step >= 6 && step <= 21) || step == 23)
            {
                int row = step == 4 ? 0 : step == 23 ? 9 : (step - 4) / 2;
                Check(
                    app.SettingsOpen && panel.SelectedIndex == row,
                    "navigated to preference row " + row
                );
                if (step == 4 || step % 2 == 1)
                {
                    var actual = NativeSettings.Load(prefs);
                    Check(
                        SamePersisted(panel.Model, actual),
                        "preference persisted and reloaded at row " + row
                    );
                    Check(Changed(row, before, actual), "preference changed at row " + row);
                }
            }
            if (step == 5)
                Check(
                    app.SettingsOpen
                        && panel.SelectedIndex == 0
                        && panel.Model.Fullscreen == initialWindow
                        && panel.Model.Fullscreen != before.Fullscreen,
                    $"window mode restored after fullscreen adjustment (actual={panel.Model.Fullscreen}, initial={initialWindow}, before={before.Fullscreen}, focused={Application.isFocused})"
                );
            if (step == 22)
                Check(app.SettingsOpen && panel.SelectedIndex == 9, "Video selected");
            if (step == 24)
                Check(app.SettingsOpen && panel.SelectedIndex == 10, "Reset selected");
            if (step == 25)
                Check(app.SettingsOpen && panel.SelectedIndex == 11, "Back selected");
            if (step == 26)
                Check(app.SettingsOpen && panel.SelectedIndex == 10, "returned to Reset");
            if (step == 27)
            {
                var defaults = new NativeSettings();
                Check(
                    Same(defaults, panel.Model) && Same(defaults, NativeSettings.Load(prefs)),
                    "Reset persisted all ten defaults; pure model reload from actual PlayerPrefs"
                );
                foreach (string key in Keys)
                    Check(PlayerPrefs.HasKey(key), "reset wrote allowlisted key " + key);
            }
            if (step == 29)
                Check(!app.SettingsOpen, "Back closed settings without resuming flight");
            if (step == 30)
                Check(
                    app.SettingsOpen && panel.SelectedIndex == 0,
                    "reopened settings from flight menu"
                );
            if (step == 31)
                Check(!app.SettingsOpen, "pad East closed settings without resuming flight");
            if (step == 32)
                Check(!app.SettingsOpen, "resume did not reopen settings");
        }

        static NativeSettings Copy(NativeSettings x) =>
            new NativeSettings
            {
                Fullscreen = x.Fullscreen,
                Vsync = x.Vsync,
                FrameCap = x.FrameCap,
                Fov = x.Fov,
                Cockpit = x.Cockpit,
                Master = x.Master,
                Music = x.Music,
                Engine = x.Engine,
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
            && a.Cockpit == b.Cockpit
            && Math.Abs(a.Master - b.Master) < .00001f
            && Math.Abs(a.Music - b.Music) < .00001f
            && Math.Abs(a.Engine - b.Engine) < .00001f
            && a.BackgroundMute == b.BackgroundMute
            && a.EnhancedGraphics == b.EnhancedGraphics;

        static bool Same(NativeSettings a, NativeSettings b) =>
            a.Fullscreen == b.Fullscreen
            && a.Vsync == b.Vsync
            && a.FrameCap == b.FrameCap
            && a.Fov == b.Fov
            && a.Cockpit == b.Cockpit
            && Math.Abs(a.Master - b.Master) < .00001f
            && Math.Abs(a.Music - b.Music) < .00001f
            && Math.Abs(a.Engine - b.Engine) < .00001f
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
