#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Qub3.Native.AudioPreview;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Passive audio-thread tap: it does not generate or alter samples, and must sit on the
    // dedicated GameObject containing ONLY the real soundtrack AudioSource.
    public sealed class SoundtrackOutputTap : MonoBehaviour
    {
        long frames,
            nonzero,
            energy;
        public long Frames
        {
            get { return Interlocked.Read(ref frames); }
        }
        public long Nonzero
        {
            get { return Interlocked.Read(ref nonzero); }
        }
        public double Energy
        {
            get { return Interlocked.Read(ref energy) / 1000000000.0; }
        }

        public void Clear()
        {
            Interlocked.Exchange(ref frames, 0);
            Interlocked.Exchange(ref nonzero, 0);
            Interlocked.Exchange(ref energy, 0);
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            long count = 0,
                sum = 0;
            for (int i = 0; i < data.Length; i++)
            {
                double x = data[i];
                if (Math.Abs(x) > .00001)
                    count++;
                // Bounded integer accumulation per block, no Unity API on audio thread.
                sum += (long)(Math.Min(1, x * x) * 1000000000.0);
            }
            Interlocked.Add(ref frames, data.Length / Math.Max(1, channels));
            Interlocked.Add(ref nonzero, count);
            Interlocked.Add(ref energy, sum);
        }
    }

    // Audio-only smoke: no login, server, account, virtual controls, fake media or physical lock.
    public sealed class NativeSoundtrackSmoke : MonoBehaviour
    {
        NativeSoundtrack soundtrack;
        SoundtrackOutputTap tap;
        AudioListener createdListener;
        bool finished;
        int errors;
        readonly JArray checkpoints = new JArray();
        readonly JArray loggedErrors = new JArray();
        double start;
        string phase = "boot";
        string directory;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--native-audio-smoke") < 0)
                return;
            var root = new GameObject("QUB3 audio-only smoke");
            DontDestroyOnLoad(root);
            root.AddComponent<NativeSoundtrackSmoke>();
        }

        static Context Flight(
            double master = .8,
            double music = .65,
            bool backgroundMute = true,
            bool focused = true,
            bool confirmed = false,
            bool gear = false,
            bool hub = true,
            bool alive = true,
            bool hidden = false
        )
        {
            return new Context(
                true,
                true,
                hub,
                alive,
                confirmed,
                gear,
                false,
                master,
                music,
                backgroundMute,
                hidden,
                focused
            );
        }

        void Awake()
        {
            directory = Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR");
            if (string.IsNullOrEmpty(directory))
                directory = Path.Combine(Application.persistentDataPath, "native-audio-smoke");
            start = Time.realtimeSinceStartupAsDouble;
            Application.runInBackground = true;
            Application.logMessageReceived += Log;
        }

        void Log(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                errors++;
                if (loggedErrors.Count < 8)
                    loggedErrors.Add(
                        new JObject
                        {
                            ["type"] = type.ToString(),
                            ["message"] = message,
                            ["stack"] = stack,
                        }
                    );
            }
        }

        async void Start()
        {
            try
            {
                Directory.CreateDirectory(directory);
                await Execute();
                Check(errors == 0, "Unity errors/assertions logged: " + errors);
                Finish(true, "All imported-media and real AudioSource checks passed");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("QUB3 audio smoke failure: " + ex);
                Finish(false, ex.ToString());
            }
        }

        static void Check(bool pass, string message)
        {
            if (!pass)
                throw new Exception(message);
        }

        async Task Until(Func<bool> predicate, double seconds, string condition)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + seconds;
            while (!predicate())
            {
                Check(Time.realtimeSinceStartupAsDouble < deadline, "Timed out: " + condition);
                await Task.Yield();
            }
        }

        async Task Frame()
        {
            await Task.Yield();
            await Task.Yield();
        }

        async Task Measure(string title, string route)
        {
            phase = "playing-" + title;
            Check(soundtrack != null, "Soundtrack destroyed before " + title);
            tap.Clear();
            await Until(
                () =>
                {
                    var state = soundtrack.Snapshot;
                    return state.SelectedTitle == title
                        && state.SelectedSource == route
                        && !state.Paused
                        && soundtrack.DebugSource.clip != null
                        && soundtrack.DebugSource.isPlaying;
                },
                10,
                title + " real clip started"
            );
            var source = soundtrack.DebugSource;
            Check(
                source.clip.name == Path.GetFileNameWithoutExtension(route),
                title + " loaded the wrong actual AudioClip: " + source.clip.name
            );
            Check(source.clip.loadType == AudioClipLoadType.Streaming, title + " is not streaming");
            Check(
                source.clip.samples > 0 && source.clip.frequency > 0 && source.clip.channels > 0,
                title + " has no decoded clip metadata"
            );
            // Clear any old clip's output buffers after this new real clip has started.
            await Task.Delay(150);
            tap.Clear();
            double before = source.time;
            await Until(
                () =>
                    tap.Nonzero > 512
                    && tap.Energy > .0001
                    && source.isPlaying
                    && source.time >= before + .12,
                10,
                title
                    + " real filter samples / advancing playhead (missing audio backend or decode?)"
            );
            Check(soundtrack.Snapshot.Error == null, title + ": " + soundtrack.Snapshot.Error);
            checkpoints.Add(
                new JObject
                {
                    ["title"] = title,
                    ["route"] = route,
                    ["clip"] = source.clip.name,
                    ["frequencyHz"] = source.clip.frequency,
                    ["channels"] = source.clip.channels,
                    ["durationSeconds"] = source.clip.length,
                    ["timeBefore"] = before,
                    ["timeAfter"] = source.time,
                    ["outputFrames"] = tap.Frames,
                    ["nonzeroOutputSamples"] = tap.Nonzero,
                    ["sumSquaredOutputSamples"] = tap.Energy,
                }
            );
        }

        async Task Execute()
        {
            phase = "waiting-for-real-native-app";
            await Until(
                () => FindFirstObjectByType<NativeSoundtrack>() != null,
                8,
                "NativeSoundtrack attached to native app"
            );
            soundtrack = FindFirstObjectByType<NativeSoundtrack>();
            Check(
                soundtrack.GetComponent<NativeApp>() != null,
                "Soundtrack not attached to real native app"
            );
            if (FindFirstObjectByType<AudioListener>() == null)
                createdListener = gameObject.AddComponent<AudioListener>();
            // A backend with no output callbacks is a blocker; no fake PCM fallback.
            Check(AudioSettings.outputSampleRate > 0, "No output sample rate/audio backend");
            var audio = soundtrack.DebugSource;
            Check(audio != null, "No real soundtrack AudioSource");
            Check(
                audio.gameObject != soundtrack.gameObject,
                "AudioSource shares NativeApp root/EngineAudio: sample tap would not isolate the music"
            );
            Check(
                audio.GetComponents<AudioSource>().Length == 1,
                "Audio output tap cannot distinguish multiple sources on soundtrack object"
            );
            tap = audio.gameObject.AddComponent<SoundtrackOutputTap>();
            soundtrack.SetContextOverride(Flight());
            soundtrack.RequestGesture();
            await Measure("Enigma", "/music/enigma.wav");

            phase = "docking-authority-and-seek";
            audio.time = 4.0f;
            await Frame();
            double saved = soundtrack.Snapshot.TimeSeconds;
            Check(saved >= 3.5 && saved <= 4.7, "WAV flight seek before docking failed");
            soundtrack.SetContextOverride(Flight(confirmed: true, gear: false));
            await Task.Delay(1500); // beyond the 1.2s berth fade, so a wrong switch would be seen
            Check(
                soundtrack.Snapshot.SelectedTitle == "Enigma",
                "Confirmed dock without gear incorrectly switched"
            );
            soundtrack.SetContextOverride(Flight(confirmed: false, gear: true));
            await Task.Delay(1500); // beyond the 1.2s berth fade, so a wrong switch would be seen
            Check(
                soundtrack.Snapshot.SelectedTitle == "Enigma",
                "Gear without server-confirmed dock incorrectly switched"
            );
            soundtrack.SetContextOverride(Flight(confirmed: true, gear: true, hub: false));
            await Task.Delay(1500); // beyond the 1.2s berth fade, so a wrong switch would be seen
            Check(
                soundtrack.Snapshot.SelectedTitle == "Enigma",
                "Dock outside Hub incorrectly switched"
            );
            soundtrack.SetContextOverride(Flight(confirmed: true, gear: true));
            saved = soundtrack.Snapshot.TimeSeconds;
            double fadeStarted = Time.realtimeSinceStartupAsDouble;
            while (soundtrack.Snapshot.SelectedTitle == "Enigma")
            {
                Check(Time.realtimeSinceStartupAsDouble - fadeStarted < 5, "Berth fade never switched track");
                if (!soundtrack.Snapshot.Paused)
                    saved = soundtrack.Snapshot.TimeSeconds; // flight keeps playing until silence
                await Frame();
            }
            await Measure("Docked", "/music/docked.mp3");
            Check(soundtrack.Snapshot.Loop && audio.loop, "Docked must loop");
            Check(soundtrack.Snapshot.TimeSeconds < 3, "Docked did not start at zero");
            soundtrack.RequestNext();
            await Frame();
            Check(soundtrack.Snapshot.SelectedTitle == "Docked", "Next consumed docked playlist");
            soundtrack.SetContextOverride(Flight());
            await Until(
                () => soundtrack.Snapshot.SelectedTitle == "Enigma" && audio.isPlaying,
                10,
                "return to interrupted flight track"
            );
            Check(
                !soundtrack.Snapshot.Loop && !audio.loop,
                "Undocked must not loop the flight song"
            );
            Check(
                Math.Abs(soundtrack.Snapshot.TimeSeconds - saved) < 1.0,
                "Flight music did not resume saved time: "
                    + saved
                    + " -> "
                    + soundtrack.Snapshot.TimeSeconds
            );
            checkpoints.Add(
                new JObject
                {
                    ["check"] = "confirmed docking / next disabled / exact track + seek restore",
                    ["flightSavedSeconds"] = saved,
                    ["flightResumedSeconds"] = soundtrack.Snapshot.TimeSeconds,
                }
            );

            phase = "volume-background-mute";
            soundtrack.SetContextOverride(Flight(master: .3, music: .4));
            await Until(
                () => Math.Abs(audio.volume - .12f) < .002,
                4,
                "Volume must reach master * music after the berth fade"
            );
            await Frame();
            Check(Math.Abs(audio.volume - .12f) < .002, "Volume must equal master * music");
            soundtrack.SetContextOverride(Flight(master: .3, music: .4, focused: false));
            await Until(
                () => !audio.isPlaying && soundtrack.Snapshot.Paused,
                3,
                "focus-loss pause"
            );
            double paused = audio.time;
            await Task.Delay(300);
            Check(Math.Abs(audio.time - paused) < .1, "Muted music playhead advanced");
            soundtrack.SetContextOverride(Flight(master: .3, music: .4));
            await Until(() => audio.isPlaying, 5, "focus-restored resume");
            soundtrack.SetContextOverride(Flight(hidden: true));
            await Until(() => !audio.isPlaying, 3, "hidden-app background pause");
            soundtrack.SetContextOverride(Flight());
            await Until(() => audio.isPlaying, 5, "visible-app resume");
            soundtrack.SetContextOverride(Flight(master: 0));
            await Until(() => !audio.isPlaying, 3, "zero-volume pause");
            soundtrack.SetContextOverride(Flight());
            await Until(() => audio.isPlaying, 5, "zero-volume restore");
            checkpoints.Add(
                new JObject
                {
                    ["check"] =
                        "volume multiply / lost-focus and hidden background mute / zero-volume pause and resume",
                    ["mutedTimeSeconds"] = paused,
                }
            );

            string[] titles = { "Stalled", "Fling", "Adrift", "Enigma" };
            string[] routes =
            {
                "/music/stalled.wav",
                "/music/fling.mp3",
                "/music/adrift.mp3",
                "/music/enigma.wav",
            };
            for (int i = 0; i < titles.Length; i++)
            {
                soundtrack.RequestNext();
                await Measure(titles[i], routes[i]);
            }

            phase = "real-clip-ended-event";
            Check(
                soundtrack.Snapshot.SelectedTitle == "Enigma",
                "Expected to finish circular playlist on Enigma"
            );
            double nearEnd = Math.Max(0, audio.clip.length - 1.25);
            audio.time = (float)nearEnd; // Real WAV playback must finish, not call DebugEndTrack().
            await Until(
                () => soundtrack.Snapshot.SelectedTitle == "Stalled" && audio.isPlaying,
                8,
                "real AudioSource clip ended and advanced to Stalled"
            );
            checkpoints.Add(
                new JObject
                {
                    ["check"] = "real WAV AudioSource end advances playlist",
                    ["seekNearEndSeconds"] = nearEnd,
                    ["advancedTo"] = soundtrack.Snapshot.SelectedTitle,
                }
            );
            await Measure("Stalled", "/music/stalled.wav");

            phase = "real-clip-load-failure-and-recovery";
            soundtrack.DebugFailNextLoad();
            soundtrack.RequestNext(); // Stalled -> Fling, deliberately fail the real route load once.
            await Frame();
            var failed = soundtrack.Snapshot;
            Check(
                failed.SelectedTitle == "Fling"
                    && failed.SelectedSource == null
                    && failed.Paused
                    && failed.Blocked
                    && failed.Error != null
                    && failed.Error.Contains("Injected clip load failure")
                    && audio.clip == null,
                "Injected route failure did not stop output/report a blocked real source"
            );
            checkpoints.Add(
                new JObject
                {
                    ["check"] = "development-injected clip load failure (no mock PCM)",
                    ["title"] = failed.SelectedTitle,
                    ["error"] = failed.Error,
                    ["paused"] = failed.Paused,
                    ["blocked"] = failed.Blocked,
                }
            );
            soundtrack.RequestGesture(); // Same selected Fling: user gesture must unblock and reload it.
            await Measure("Fling", "/music/fling.mp3");
            Check(
                !soundtrack.Snapshot.Blocked && soundtrack.Snapshot.Error == null,
                "Same-track gesture failed to clear load error"
            );
            checkpoints.Add(
                new JObject
                {
                    ["check"] = "same-track gesture retries failed real Fling load",
                    ["selectedTitle"] = soundtrack.Snapshot.SelectedTitle,
                    ["selectedSource"] = soundtrack.Snapshot.SelectedSource,
                }
            );
            soundtrack.RequestNext(); // Successful retry must preserve ordinary Fling -> Adrift order.
            await Measure("Adrift", "/music/adrift.mp3");

            phase = "synthetic-stale-play-start-token";
            // The real loader is synchronous. Test the selector's late play-start completion,
            // not a fictional late asynchronous AudioClip load.
            var model = new MusicSelector(
                new Track[]
                {
                    new Track("Enigma", "/music/enigma.wav"),
                    new Track("Stalled", "/music/stalled.wav"),
                    new Track("Fling", "/music/fling.mp3"),
                    new Track("Adrift", "/music/adrift.mp3"),
                    new Track("Docked", "/music/docked.mp3", true),
                },
                () => .5
            );
            Context plain = Flight();
            Media pausedMedia = new Media(true, 0);
            var initial = model.Gesture(plain, pausedMedia);
            Check(initial.PlayRequest.HasValue, "Selector start should issue a play request");
            var next = model.Next(plain, pausedMedia);
            Check(
                next.PlayRequest.HasValue && next.PlayRequest != initial.PlayRequest,
                "Track switch should invalidate the pending play token"
            );
            model.PlaySettled(initial.PlayRequest.Value, "UnityAudioError");
            Check(
                !model.Blocked && model.Pending == next.PlayRequest,
                "Late old-track play failure incorrectly blocked the new track"
            );
            model.PlaySettled(next.PlayRequest.Value, "UnityAudioError");
            Check(
                model.Blocked && !model.Pending.HasValue,
                "Current-track play error must block until gesture"
            );
            model.Gesture(plain, pausedMedia);
            Check(!model.Blocked, "User gesture did not clear play failure");
            checkpoints.Add(
                new JObject
                {
                    ["check"] =
                        "pure selector rejects stale play-start failure and recovers on gesture",
                    ["oldToken"] = initial.PlayRequest.Value,
                    ["currentToken"] = next.PlayRequest.Value,
                    ["notAnAsyncUnityLoadTest"] = true,
                }
            );

            phase = "reset-and-cleanup";
            soundtrack.SetContextOverride(null);
            UnityEngine.Object.Destroy(tap);
            UnityEngine.Object.Destroy(soundtrack);
            await Frame();
            Check(
                audio == null || audio.clip == null,
                "Destroying soundtrack retained an active clip after OnDestroy"
            );
            checkpoints.Add(
                new JObject
                {
                    ["check"] = "context restored, soundtrack removed and active clip released",
                }
            );
        }

        void Finish(bool passed, string reason)
        {
            if (finished)
                return;
            finished = true;
            bool ok = passed && errors == 0;
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(
                    Path.Combine(directory, "native-audio-smoke.json"),
                    new JObject
                    {
                        ["passed"] = ok,
                        ["reason"] = reason,
                        ["phase"] = phase,
                        ["elapsedSeconds"] = Time.realtimeSinceStartupAsDouble - start,
                        ["unity"] = Application.unityVersion,
                        ["platform"] = Application.platform.ToString(),
                        ["audioSampleRateHz"] = AudioSettings.outputSampleRate,
                        ["audioDriverCapabilities"] = AudioSettings.driverCapabilities.ToString(),
                        ["audioDiagnostics"] = new JObject
                        {
                            ["listenerPaused"] = AudioListener.pause,
                            ["listenerVolume"] = AudioListener.volume,
                            ["listeners"] = FindObjectsByType<AudioListener>(
                                FindObjectsSortMode.None
                            ).Length,
                            ["focused"] = Application.isFocused,
                            ["frames"] = tap != null ? tap.Frames : 0,
                            ["nonzero"] = tap != null ? tap.Nonzero : 0,
                            ["energy"] = tap != null ? tap.Energy : 0,
                            ["playing"] =
                                soundtrack != null
                                && soundtrack.DebugSource != null
                                && soundtrack.DebugSource.isPlaying,
                            ["time"] =
                                soundtrack != null && soundtrack.DebugSource != null
                                    ? soundtrack.DebugSource.time
                                    : 0,
                            ["sourceVolume"] =
                                soundtrack != null && soundtrack.DebugSource != null
                                    ? soundtrack.DebugSource.volume
                                    : 0,
                            ["virtualSource"] =
                                soundtrack != null
                                && soundtrack.DebugSource != null
                                && soundtrack.DebugSource.isVirtual,
                            ["loadState"] =
                                soundtrack != null
                                && soundtrack.DebugSource != null
                                && soundtrack.DebugSource.clip != null
                                    ? soundtrack.DebugSource.clip.loadState.ToString()
                                    : "NoClip",
                        },
                        ["unityErrors"] = errors,
                        ["errorMessages"] = loggedErrors,
                        ["syntheticServerStateOnly"] = true,
                        ["serverOrAuthRequired"] = false,
                        ["physicalSpeakerOutputMeasured"] = false,
                        ["checks"] = checkpoints,
                    }.ToString()
                );
            }
            catch (Exception e)
            {
                Debug.LogError("QUB3 audio smoke report could not be written: " + e);
                ok = false;
            }
            Debug.Log("QUB3 audio smoke " + (ok ? "PASS" : "FAIL") + ": " + reason);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(ok ? 0 : 1);
#else
            Application.Quit(ok ? 0 : 1);
#endif
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= Log;
            if (soundtrack != null)
                soundtrack.SetContextOverride(null);
            if (createdListener != null)
                Destroy(createdListener);
        }
    }
}
#endif
