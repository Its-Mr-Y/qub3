#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Opt-in fixture-session test. The probe changes only the local engine presentation,
    // never Game/Predictor, the server, the soundtrack, or persisted settings.
    public sealed class NativeEngineAudioSmoke : MonoBehaviour
    {
        NativeApp app;
        EngineAudio engine;
        NativeSoundtrack soundtrack;
        readonly JArray checks = new JArray();
        string phase = "boot";
        bool finished;
        int unityErrors;
        double started;
        string directory;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--native-engine-audio-smoke") < 0)
                return;
            var root = new GameObject("QUB3 Engine Audio Smoke");
            DontDestroyOnLoad(root);
            root.AddComponent<NativeEngineAudioSmoke>();
        }

        void Awake()
        {
            started = Time.realtimeSinceStartupAsDouble;
            directory = Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR");
            if (string.IsNullOrEmpty(directory))
                directory = Path.Combine(
                    Application.persistentDataPath,
                    "native-engine-audio-smoke"
                );
            Application.runInBackground = true;
            Application.logMessageReceived += Log;
        }

        void Log(string message, string stack, LogType type)
        {
            // Never copy authentication or exception text into the output artifact.
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                unityErrors++;
        }

        static void Require(bool value, string failure)
        {
            if (!value)
                throw new InvalidOperationException(failure);
        }

        async Task Until(Func<bool> condition, double timeout, string label)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + timeout;
            while (!condition())
            {
                Require(Time.realtimeSinceStartupAsDouble < deadline, "timeout: " + label);
                if (app != null && app.CurrentGame != null)
                    Require(!app.CurrentGame.Fatal, "fixture session fatal");
                await Task.Yield();
            }
        }

        async Task<EngineVoiceProbe> Window(
            string name,
            int milliseconds = 380,
            bool silent = false
        )
        {
            phase = name;
            // Allow the callback to consume the newly published immutable state first.
            await Task.Delay(120);
            EngineVoiceProbe probe = engine.DebugVoice.BeginProbe();
            await Task.Delay(milliseconds);
            Require(engine.DebugSource.isPlaying, name + ": engine carrier stopped");
            Require(
                probe.Callbacks >= 2 && probe.Frames > 1024,
                name + ": no real voice callbacks"
            );
            Require(probe.Nonfinite == 0, name + ": nonfinite callback PCM");
            if (silent)
                Require(probe.Nonzero == 0 && probe.MeanAbsolute == 0, name + ": PCM not silent");
            else
                Require(
                    probe.Nonzero > 100 && probe.MeanAbsolute > .0000001,
                    name + ": no nonzero PCM"
                );
            checks.Add(
                new JObject
                {
                    ["phase"] = name,
                    ["callbacks"] = probe.Callbacks,
                    ["frames"] = probe.Frames,
                    ["nonzero"] = probe.Nonzero,
                    ["nonfinite"] = probe.Nonfinite,
                    ["meanAbsolute"] = probe.MeanAbsolute,
                    ["presentationOnly"] = name != "live-flight",
                }
            );
            return probe;
        }

        async void Start()
        {
            bool passed = false;
            string reason = "not completed";
            try
            {
                await Execute();
                Require(unityErrors == 0, "Unity error/assertion count: " + unityErrors);
                passed = true;
                reason = "native callback PCM and independent soundtrack checks passed";
            }
            catch (Exception ex)
            {
                // Controlled assertion strings contain no credentials; unexpected exception messages are withheld.
                reason =
                    ex is InvalidOperationException
                        ? ex.Message
                        : "exception: " + ex.GetType().Name;
            }
            finally
            {
                if (engine != null)
                    engine.EndPresentationProbe();
            }
            Finish(passed, reason);
        }

        async Task Execute()
        {
            phase = "fixture-session";
            await Until(() => FindFirstObjectByType<NativeApp>() != null, 8, "NativeApp boot");
            app = FindFirstObjectByType<NativeApp>();
            await Until(() => app.SmokeMode, 3, "fixture login flag missing from NativeApp.Start");
            engine = app.GetComponent<EngineAudio>();
            Require(
                engine != null && engine.DebugSource != null && engine.DebugVoice != null,
                "real EngineAudio voice missing on NativeApp"
            );
            Require(AudioSettings.outputSampleRate > 0, "no audio sample rate");
            Require(FindFirstObjectByType<AudioListener>() != null, "no audio listener");
            await Until(
                () =>
                    app.CurrentGame != null
                    && app.CurrentGame.Session != null
                    && app.CurrentGame.Session.Connected
                    && app.CurrentGame.Playing,
                65,
                "fixture session/play"
            );
            await Until(
                () =>
                    app.CurrentGame.Hp > 0
                    && engine.DebugParameters != null
                    && engine.DebugParameters.Alive
                    && engine.DebugParameters.Match
                    && !engine.DebugParameters.EngineOff
                    && engine.DebugParameters.BusGain > 0,
                12,
                "actual live-flight enabled state"
            );
            var game = app.CurrentGame;
            var live = engine.DebugParameters;
            Require(
                Math.Abs(live.Speed - game.Predictor.State.Velocity.Length) < 3,
                "flight event did not publish predicted velocity"
            );
            Require(
                live.Boosting == game.Predictor.State.Boosting,
                "flight event did not publish predicted boost state"
            );
            Require(
                engine.DebugSource.loop && engine.DebugSource.clip != null,
                "engine one-second carrier is not looping"
            );
            var livePcm = await Window("live-flight");
            long firstCallbacks = livePcm.Callbacks;
            phase = "carrier-over-two-seconds";
            await Task.Delay(2300);
            Require(
                engine.DebugSource.isPlaying && livePcm.Callbacks > firstCallbacks + 4,
                "one-second carrier stopped or callback stalled after 2.3 seconds"
            );
            checks.Add(
                new JObject
                {
                    ["phase"] = phase,
                    ["callbacksAfter"] = livePcm.Callbacks,
                    ["clipLength"] = engine.DebugSource.clip.length,
                    ["isPlaying"] = engine.DebugSource.isPlaying,
                }
            );

            // Independent real soundtrack. RequestGesture is an allowed startup action,
            // not a context override, seek, destroy, pause, resume, or track change.
            phase = "soundtrack-start";
            await Until(
                () => app.GetComponent<NativeSoundtrack>() != null,
                8,
                "NativeSoundtrack attached"
            );
            soundtrack = app.GetComponent<NativeSoundtrack>();
            Require(
                soundtrack.DebugSource != null
                    && soundtrack.DebugSource.gameObject != engine.DebugSource.gameObject,
                "engine and soundtrack do not have isolated sources"
            );
            if (!soundtrack.DebugSource.isPlaying)
                soundtrack.RequestGesture();
            await Until(
                () => soundtrack.DebugSource.isPlaying && soundtrack.DebugSource.clip != null,
                12,
                "real soundtrack playback"
            );
            string title = soundtrack.Snapshot.SelectedTitle;
            double musicStart = soundtrack.DebugSource.time;

            // From here through EndPresentationProbe all forced states are PRESENTATION ONLY.
            // NativeApp still predicts normally; no Node state or server action is forged.
            phase = "presentation-probe";
            engine.BeginPresentationProbe(80, false);
            var on = await Window("presentation-on");
            var normal = engine.DebugParameters;
            Require(
                Math.Abs(normal.OscillatorAHz - 68) < .001
                    && Math.Abs(normal.FilterHz - 620) < .001,
                "nonboost predicted-speed presentation target incorrect"
            );
            engine.SetBackgroundMuted(true);
            // A callback carrying BusMuted must output exactly zero, even if an older
            // in-flight block (with the previous immutable state) completes first.
            var immediate = engine.DebugVoice.BeginProbe();
            await Until(() => immediate.MutedCallbacks >= 2, 2, "next muted audio callbacks");
            Require(
                immediate.MutedNonzero == 0 && immediate.Nonfinite == 0,
                "immediate bus mute leaked PCM in a muted callback"
            );
            checks.Add(
                new JObject
                {
                    ["phase"] = "first-muted-callbacks",
                    ["mutedCallbacks"] = immediate.MutedCallbacks,
                    ["mutedNonzero"] = immediate.MutedNonzero,
                }
            );
            await Window("immediate-bus-mute", 250, true);
            Require(
                engine.DebugParameters.Gain > 0 && engine.DebugParameters.BusGain == 0,
                "background mute incorrectly replaced oscillator state"
            );
            engine.SetBackgroundMuted(false);
            await Window("unmuted");

            // Envelope off is NOT an immediate mute: compare near-off and settled-off output.
            engine.ProbeState(80, true, true, true, false);
            var early = engine.DebugVoice.BeginProbe();
            await Task.Delay(85);
            Require(
                early.Callbacks > 0 && early.MeanAbsolute > .0000001,
                "engine-off skipped the oscillator gain tail"
            );
            EngineVoiceProbe late;
            await Task.Delay(800);
            late = engine.DebugVoice.BeginProbe();
            await Task.Delay(300);
            Require(
                late.Callbacks > 2
                    && late.Nonfinite == 0
                    && late.MeanAbsolute < on.MeanAbsolute * .12,
                "engine-off gain envelope did not decay"
            );
            checks.Add(
                new JObject
                {
                    ["phase"] = "engine-off-envelope",
                    ["earlyMean"] = early.MeanAbsolute,
                    ["lateMean"] = late.MeanAbsolute,
                    ["onMean"] = on.MeanAbsolute,
                }
            );
            engine.ProbeState(80, true, false, true, false);
            await Window("engine-on-return");
            engine.ProbeState(80, true, false, true, true);
            Require(
                Math.Abs(engine.DebugParameters.OscillatorAHz - 93) < .001
                    && Math.Abs(engine.DebugParameters.FilterHz - 1120) < .001,
                "boost presentation targets must use predicted boosting, not boost key"
            );
            await Window("boost-target-pcm");
            engine.SetEngineMix(0, 1);
            await Window("master-zero", 260, true);
            engine.SetEngineMix(1, 0);
            await Window("engine-bus-zero", 260, true);
            engine.SetEngineMix(1, 1);
            await Window("mix-restored");
            engine.EndPresentationProbe();

            phase = "soundtrack-independent";
            Require(
                soundtrack.DebugSource.isPlaying
                    && soundtrack.Snapshot.SelectedTitle == title
                    && soundtrack.DebugSource.time > musicStart + .5,
                "soundtrack stopped, changed or playhead did not progress during engine test"
            );
            checks.Add(
                new JObject
                {
                    ["phase"] = phase,
                    ["title"] = title,
                    ["playheadBefore"] = musicStart,
                    ["playheadAfter"] = soundtrack.DebugSource.time,
                    ["isPlaying"] = soundtrack.DebugSource.isPlaying,
                }
            );
        }

        void Finish(bool passed, string reason)
        {
            if (finished)
                return;
            finished = true;
            bool ok = passed && unityErrors == 0;
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(
                    Path.Combine(directory, "native-engine-audio-smoke.json"),
                    new JObject
                    {
                        ["passed"] = ok,
                        ["reason"] = reason,
                        ["phase"] = phase,
                        ["unityErrors"] = unityErrors,
                        ["elapsedSeconds"] = Time.realtimeSinceStartupAsDouble - started,
                        ["unity"] = Application.unityVersion,
                        ["platform"] = Application.platform.ToString(),
                        ["sampleRateHz"] = AudioSettings.outputSampleRate,
                        ["physicalSpeakerOutputMeasured"] = false,
                        ["nullSinkIsNotPhysicalAudio"] = true,
                        ["fixtureSessionRequired"] = true,
                        ["presentationProbeDoesNotTestFlightEvents"] = true,
                        ["checks"] = checks,
                    }.ToString()
                );
            }
            catch (Exception)
            {
                ok = false;
                Debug.LogError("QUB3 engine audio smoke: report write failed");
            }
            Debug.Log("QUB3 engine audio smoke " + (ok ? "PASS" : "FAIL") + " phase " + phase);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(ok ? 0 : 1);
#else
            Application.Quit(ok ? 0 : 1);
#endif
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= Log;
            if (engine != null)
                engine.EndPresentationProbe();
        }
    }
}
#endif
