#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Opt-in observer of the existing disposable-server docking smoke. No context override, auth,
    // command injection, teleport, or predicted docking substitution. Audio settings alone are scoped.
    public sealed class NativeSoundtrackDockingCheck : MonoBehaviour
    {
        const string Prefix = "qub3.native.soundtrack.";
        static readonly string[] Keys = { "master", "music", "bgMute", "shuffle" };
        static readonly bool[] Had = new bool[4];
        static readonly float[] Values = new float[4];
        static bool settingsScoped;
        NativeApp app;
        NativeSoundtrack music;
        SoundtrackOutputTap tap;
        double began,
            dockAt,
            lastFlightTime,
            savedFlightTime;
        int phase;
        bool complete,
            gesture;
        readonly JArray checks = new JArray();
        static bool Requested =>
            Array.IndexOf(Environment.GetCommandLineArgs(), "--native-audio-live-check") >= 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ScopeSettings()
        {
            if (!Requested)
                return;
            for (int i = 0; i < Keys.Length; i++)
            {
                string key = Prefix + Keys[i];
                Had[i] = PlayerPrefs.HasKey(key);
                Values[i] = i < 2 ? PlayerPrefs.GetFloat(key) : PlayerPrefs.GetInt(key);
            }
            settingsScoped = true;
            PlayerPrefs.SetFloat(Prefix + "master", .8f);
            PlayerPrefs.SetFloat(Prefix + "music", .65f);
            PlayerPrefs.SetInt(Prefix + "bgMute", 0); // Xvfb need not own OS focus; real LiveContext remains in use.
            PlayerPrefs.SetInt(Prefix + "shuffle", 0);
        }

        static void RestoreSettings()
        {
            if (!settingsScoped)
                return;
            settingsScoped = false;
            for (int i = 0; i < Keys.Length; i++)
            {
                string key = Prefix + Keys[i];
                if (!Had[i])
                    PlayerPrefs.DeleteKey(key);
                else if (i < 2)
                    PlayerPrefs.SetFloat(key, Values[i]);
                else
                    PlayerPrefs.SetInt(key, (int)Values[i]);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested)
                return;
            var root = FindFirstObjectByType<NativeApp>();
            if (root != null)
                root.gameObject.AddComponent<NativeSoundtrackDockingCheck>();
        }

        void Awake()
        {
            app = GetComponent<NativeApp>();
            began = Time.realtimeSinceStartupAsDouble;
        }

        void LateUpdate()
        {
            if (complete)
                return;
            try
            {
                if (Time.realtimeSinceStartupAsDouble - began > 70)
                    throw new Exception("Live audio docking check timed out, phase " + phase);
                if (music == null)
                    music = GetComponent<NativeSoundtrack>();
                var game = app.CurrentGame;
                if (music == null || game == null || !game.Playing)
                    return;
                if (game.Fatal)
                    throw new Exception("Native Game entered fatal state");
                if (tap == null)
                    tap = music.DebugSource.gameObject.AddComponent<SoundtrackOutputTap>();
                if (!gesture)
                {
                    gesture = true;
                    music.RequestGesture();
                }
                var state = music.Snapshot;
                if (state.Error != null)
                    throw new Exception("Real-context soundtrack error: " + state.Error);
                if (phase == 0)
                {
                    if (!game.Docked && state.SelectedTitle == "Enigma" && !state.Paused)
                        lastFlightTime = state.TimeSeconds;
                    if (game.Docked)
                    {
                        if (lastFlightTime < .1 || tap.Nonzero < 512)
                            throw new Exception("No actual flight music before server docking");
                        savedFlightTime = lastFlightTime;
                        dockAt = Time.realtimeSinceStartupAsDouble;
                        phase = 1;
                    }
                }
                if (phase == 1)
                {
                    if (!game.Docked)
                        throw new Exception("Server undocked before music switched");
                    if (state.SelectedTitle == "Enigma" && !state.Paused)
                        savedFlightTime = state.TimeSeconds; // flight keeps playing until silence
                    if (state.SelectedTitle == "Docked" && state.Loop && !state.Paused)
                    {
                        music.RequestNext();
                        if (music.Snapshot.SelectedTitle != "Docked")
                            throw new Exception("Next advanced while authoritatively docked");
                        checks.Add(
                            new JObject
                            {
                                ["check"] =
                                    "real server-confirmed dock selects looping Docked and disables Next",
                                ["generation"] = game.Session.Generation,
                                ["flightPositionBeforeDock"] = savedFlightTime,
                                ["dockedMusicTime"] = state.TimeSeconds,
                                ["nonzeroMusicSamples"] = tap.Nonzero,
                            }
                        );
                        phase = 2;
                    }
                    else if (Time.realtimeSinceStartupAsDouble - dockAt > 1.25 + Qub3.Native.AudioPreview.MusicSelector.FadeSeconds)
                        throw new Exception("Docked music did not start promptly");
                }
                if (phase == 2 && !game.Docked && state.SelectedTitle == "Enigma" && !state.Paused)
                {
                    if (state.Loop || Math.Abs(state.TimeSeconds - savedFlightTime) > 1.25)
                        throw new Exception(
                            "Real takeoff did not restore interrupted flight track/playhead"
                        );
                    checks.Add(
                        new JObject
                        {
                            ["check"] =
                                "real takeoff restores interrupted flight playlist and seek",
                            ["savedSeconds"] = savedFlightTime,
                            ["resumedSeconds"] = state.TimeSeconds,
                            ["confirmedDock"] = game.Docked,
                            ["source"] = state.SelectedSource,
                        }
                    );
                    Finish(true, "Actual Game.LiveContext flight/dock/takeoff music passed");
                }
            }
            catch (Exception e)
            {
                Finish(false, e.ToString());
                Application.Quit(1);
            }
        }

        void Finish(bool passed, string reason)
        {
            if (complete)
                return;
            complete = true;
            RestoreSettings();
            string dir =
                Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR")
                ?? Path.Combine(Application.persistentDataPath, "native-audio-live-check");
            Directory.CreateDirectory(dir);
            File.WriteAllText(
                Path.Combine(dir, "native-audio-live-check.json"),
                new JObject
                {
                    ["passed"] = passed,
                    ["reason"] = reason,
                    ["elapsedSeconds"] = Time.realtimeSinceStartupAsDouble - began,
                    ["syntheticContextOverride"] = false,
                    ["server"] = "disposable loopback fixture",
                    ["gesture"] = "explicit development virtual music gesture",
                    ["audioSettingsTemporarilyScoped"] = true,
                    ["physicalSpeakersMeasured"] = false,
                    ["checks"] = checks,
                }.ToString()
            );
            if (passed)
                Debug.Log("QUB3 real-context soundtrack docking PASS");
            else
                Debug.LogError("QUB3 real-context soundtrack docking FAIL: " + reason);
        }

        void OnApplicationQuit()
        {
            if (!complete)
                Finish(false, "Player exited before authoritative audio transitions completed");
            RestoreSettings();
        }

        void OnDestroy()
        {
            RestoreSettings();
            if (tap != null)
                Destroy(tap);
        }
    }
}
#endif
