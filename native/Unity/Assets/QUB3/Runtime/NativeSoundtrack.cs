using System;
using Qub3.Native;
using Qub3.Native.AudioPreview;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // Soundtrack only: never drives flight, account state, or the server's docking confirmation.
    public sealed class NativeSoundtrack : MonoBehaviour
    {
        const string Pref = "qub3.native.soundtrack.";
        const double StartTimeout = 4;
        static readonly Track[] Catalog =
        {
            new Track("Enigma", "/music/enigma.wav"),
            new Track("Stalled", "/music/stalled.wav"),
            new Track("Fling", "/music/fling.mp3"),
            new Track("Adrift", "/music/adrift.mp3"),
            new Track("Docked", "/music/docked.mp3", true),
        };

        NativeApp app;
        AudioSource source;
        GameObject sourceObject;
        AudioClip ownedClip;
        MusicSelector selector;
        System.Random random;
        string loadedRoute;
        string error;
        bool expanded,
            pausedByPolicy,
            playedOnClip,
            stoppedUnexpectedly;
        bool shuffle,
            selectorShuffle,
            backgroundMute;
        double master,
            music,
            lastPlayingTime,
            playBeginTime,
            startDeadline;
        int? awaiting;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        bool debugFailNextLoad;
        Context contextOverride;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var root = FindFirstObjectByType<NativeApp>();
            if (root != null && root.GetComponent<NativeSoundtrack>() == null)
                root.gameObject.AddComponent<NativeSoundtrack>();
        }

        void Awake()
        {
            app = GetComponent<NativeApp>();
            if (app == null)
            {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                // Standalone audio-only smoke has no account, network, or flight client.
                bool audioSmoke =
                    Array.IndexOf(Environment.GetCommandLineArgs(), "--native-audio-smoke") >= 0;
                if (!audioSmoke)
#endif
                {
                    Debug.LogError("QUB3 soundtrack must share the NativeApp root.");
                    enabled = false;
                    return;
                }
            }
            random = new System.Random();
            selector = new MusicSelector(Catalog, () => random.NextDouble());
            master = ReadVolume("master", .8f);
            music = ReadVolume("music", .65f);
            shuffle = PlayerPrefs.GetInt(Pref + "shuffle", 0) != 0;
            backgroundMute = PlayerPrefs.GetInt(Pref + "bgMute", 1) != 0;
            if (shuffle)
                selector.SetShuffle(true);
            selectorShuffle = shuffle;
            sourceObject = new GameObject("QUB3 Soundtrack Source");
            sourceObject.transform.SetParent(transform, false);
            source = sourceObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            source.loop = false;
            source.volume = (float)(master * music);
        }

        static double ReadVolume(string key, float fallback)
        {
            float n = PlayerPrefs.GetFloat(Pref + key, fallback);
            return float.IsNaN(n) || float.IsInfinity(n) ? fallback : Mathf.Clamp01(n);
        }

        Context LiveContext()
        {
            Game game = app != null ? app.CurrentGame : null;
            bool connected = game != null && game.Session != null && game.Session.Connected;
            bool playing = connected && game.Playing;
            bool alive = playing && game.Ships.TryGetValue(game.You, out var local) && local.Hp > 0;
            // The current native client is Hub-only. Never substitute predicted parking for Game.Docked.
            bool confirmed = alive && game.Docked;
            return new Context(
                connected,
                playing,
                playing && game.World != null && game.World.Ready,
                alive,
                confirmed,
                confirmed && game.Predictor.State.GearDown,
                shuffle,
                master,
                music,
                backgroundMute,
                !Application.isFocused,
                Application.isFocused
            );
        }

        Context CurrentContext()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (contextOverride != null)
                return contextOverride;
#endif
            return LiveContext();
        }

        Media CurrentMedia()
        {
            return new Media(
                source == null || !source.isPlaying,
                source != null && source.clip != null ? source.time : 0
            );
        }

        // A browser pointer/key interaction starts music. Reading a button does not consume native flight input.
        void Update()
        {
            if (selector == null || source == null)
                return;
            bool gesture =
                (Keyboard.current?.anyKey.wasPressedThisFrame ?? false)
                || (Mouse.current?.leftButton.wasPressedThisFrame ?? false)
                || (Mouse.current?.rightButton.wasPressedThisFrame ?? false)
                || (Mouse.current?.middleButton.wasPressedThisFrame ?? false)
                || (Touchscreen.current?.primaryTouch.press.wasPressedThisFrame ?? false);
            if (gesture && Application.isFocused && !(app != null && app.SmokeMode))
                RequestGesture();
            Tick();
        }

        void Tick()
        {
            Context context = CurrentContext();
            bool muted = context.Muted || !(context.Master * context.Music > 0);
            if (
                !stoppedUnexpectedly
                && ownedClip != null
                && ownedClip.loadState == AudioDataLoadState.Failed
            )
            {
                FailStart("Unity reported audio data decode/load failure: " + loadedRoute);
                return;
            }
            if (awaiting.HasValue)
            {
                if (source.isPlaying && !muted)
                {
                    selector.PlaySettled(awaiting.Value); // Unity actually started the requested clip.
                    awaiting = null;
                    playedOnClip = true;
                    playBeginTime = Time.realtimeSinceStartupAsDouble - source.time;
                }
                else if (muted)
                {
                    if (source.isPlaying)
                        playedOnClip = true;
                    source.Pause();
                    pausedByPolicy = true;
                    CancelStart();
                }
                else if (Time.realtimeSinceStartupAsDouble >= startDeadline)
                    FailStart("AudioSource did not start playback (stream/decode/clip error)");
            }
            if (source.isPlaying)
                lastPlayingTime = source.time;
            else if (
                playedOnClip
                && !pausedByPolicy
                && !awaiting.HasValue
                && !muted
                && !stoppedUnexpectedly
            )
            {
                double elapsed = Time.realtimeSinceStartupAsDouble - playBeginTime;
                bool atEnd =
                    ownedClip != null
                    && (
                        lastPlayingTime >= ownedClip.length - .25
                        || elapsed >= ownedClip.length - .15
                    );
                if (atEnd && !source.loop)
                {
                    playedOnClip = false;
                    Apply(selector.Ended(context, CurrentMedia()), context);
                    return;
                }
                if (atEnd && source.loop)
                {
                    // Streaming AudioSource loop should restart itself; a stopped source is not a successful loop.
                    FailUnexpected("Docked audio loop stopped unexpectedly");
                }
                else
                    FailUnexpected("AudioSource stopped before the clip ended");
            }
            Apply(selector.Sync(context, CurrentMedia()), context);
        }

        void CancelStart()
        {
            if (!awaiting.HasValue)
                return;
            selector.PlaySettled(awaiting.Value, "AbortError");
            awaiting = null;
        }

        void FailStart(string message)
        {
            if (awaiting.HasValue)
            {
                selector.PlaySettled(awaiting.Value, "UnityAudioError");
                awaiting = null;
            }
            // A synchronous load/seek can fail before AudioSource.Play is ever called.
            if (selector != null && selector.Pending.HasValue)
                selector.PlaySettled(selector.Pending.Value, "UnityAudioError");
            if (source != null)
                source.Stop();
            pausedByPolicy = false;
            playedOnClip = false;
            stoppedUnexpectedly = true;
            error = message;
            Debug.LogWarning("QUB3 soundtrack: " + message);
        }

        void FailUnexpected(string message)
        {
            stoppedUnexpectedly = true;
            playedOnClip = false;
            error = message;
            Debug.LogWarning("QUB3 soundtrack: " + message);
        }

        static string ResourceFor(string route)
        {
            switch (route)
            {
                case "/music/enigma.wav":
                    return "OriginalAudio/enigma";
                case "/music/stalled.wav":
                    return "OriginalAudio/stalled";
                case "/music/fling.mp3":
                    return "OriginalAudio/fling";
                case "/music/adrift.mp3":
                    return "OriginalAudio/adrift";
                case "/music/docked.mp3":
                    return "OriginalAudio/docked";
                default:
                    return null;
            }
        }

        void ReleaseClip()
        {
            CancelStart();
            source.Stop();
            source.clip = null;
            if (ownedClip != null)
                Resources.UnloadAsset(ownedClip);
            ownedClip = null;
            loadedRoute = null;
            playedOnClip = false;
            pausedByPolicy = false;
            lastPlayingTime = 0;
        }

        bool LoadRoute(string route)
        {
            if (loadedRoute == route && ownedClip != null)
                return true;
            ReleaseClip();
            string path = ResourceFor(route);
            if (path == null)
            {
                FailStart("Unknown soundtrack route: " + route);
                return false;
            }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (debugFailNextLoad)
            {
                debugFailNextLoad = false;
                FailStart("Injected clip load failure (development-only)");
                return false;
            }
#endif
            AudioClip clip;
            try
            {
                clip = Resources.Load<AudioClip>(path);
            }
            catch (Exception exception)
            {
                FailStart("Audio load failed: " + path + " · " + exception.Message);
                return false;
            }
            if (clip == null)
            {
                FailStart("Missing or unreadable streaming clip: " + path);
                return false;
            }
            // Refuse DecompressOnLoad/CompressedInMemory: only one streaming header is retained.
            if (
                clip.loadType != AudioClipLoadType.Streaming
                || clip.length <= 0
                || clip.frequency <= 0
            )
            {
                Resources.UnloadAsset(clip);
                FailStart("Audio must be imported as a valid streaming clip: " + path);
                return false;
            }
            ownedClip = clip;
            loadedRoute = route;
            source.clip = clip;
            source.loop = selector.DockLoop;
            error = null;
            stoppedUnexpectedly = false;
            return true;
        }

        void Seek(double requested)
        {
            if (ownedClip == null)
                return;
            if (double.IsNaN(requested) || double.IsInfinity(requested))
                requested = 0;
            // Never wrap a seek into the beginning of a looping track or pass negative time to Unity.
            double max = Math.Max(0, ownedClip.length - 1.0 / ownedClip.frequency);
            source.time = (float)Math.Max(0, Math.Min(requested, max));
            lastPlayingTime = source.time;
        }

        void Apply(ActionSet actions, Context context)
        {
            if (actions.Loop.HasValue)
                source.loop = actions.Loop.Value;
            if (actions.Source != null && !LoadRoute(actions.Source))
                return;
            if (actions.Seek.HasValue)
            {
                try
                {
                    Seek(actions.Seek.Value);
                }
                catch (Exception exception)
                {
                    FailStart("Audio seek failed: " + exception.Message);
                    return;
                }
            }
            if (actions.Volume.HasValue)
                source.volume = (float)actions.Volume.Value;
            if (actions.Pause || context.Muted || source.volume <= 0)
            {
                bool wasStarting = awaiting.HasValue;
                CancelStart();
                if (source.isPlaying || (wasStarting && source.clip != null))
                {
                    if (source.isPlaying)
                        playedOnClip = true;
                    source.Pause();
                    pausedByPolicy = true;
                }
                return;
            }
            if (actions.PlayRequest.HasValue && stoppedUnexpectedly)
            {
                // A failed load/decoder may have stopped a previously playing clip, so the
                // selector had no pending token when it failed. Settle later requests as errors.
                selector.PlaySettled(actions.PlayRequest.Value, "UnityAudioError");
                return;
            }
            if (actions.PlayRequest.HasValue)
            {
                if (ownedClip == null)
                {
                    FailStart("No audio clip available for playback");
                    return;
                }
                try
                {
                    if (pausedByPolicy && playedOnClip)
                        source.UnPause();
                    else
                        source.Play();
                    pausedByPolicy = false;
                    awaiting = actions.PlayRequest.Value;
                    startDeadline = Time.realtimeSinceStartupAsDouble + StartTimeout;
                    // Play() returns void: success is reported only after a subsequent isPlaying check.
                }
                catch (Exception exception)
                {
                    FailStart("AudioSource.Play failed: " + exception.Message);
                }
            }
        }

        // Shared soundtrack-only settings; no global mixer/effects claims.
        public void SetPreferences(float masterVolume, float musicVolume, bool muteUnfocused)
        {
            master =
                float.IsNaN(masterVolume) || float.IsInfinity(masterVolume)
                    ? .8
                    : Mathf.Clamp01(masterVolume);
            music =
                float.IsNaN(musicVolume) || float.IsInfinity(musicVolume)
                    ? .65
                    : Mathf.Clamp01(musicVolume);
            backgroundMute = muteUnfocused;
        }

        public void RequestGesture()
        {
            if (selector == null || source == null)
                return;
            stoppedUnexpectedly = false;
            error = null;
            Context context = CurrentContext();
            ActionSet action = selector.Gesture(context, CurrentMedia());
            // A synchronous missing/failed load leaves the selector initialized but no clip.
            // Only an explicit gesture retries the SAME selected route; Sync never busy-reloads.
            if (ownedClip == null && action.Source == null)
                action = action.WithSource(
                    selector.DockLoop ? Catalog[4].Source : Catalog[selector.FlightIndex].Source
                );
            Apply(action, context);
        }

        public void RequestNext()
        {
            if (selector == null || source == null)
                return;
            var context = CurrentContext();
            // Reconcile confirmed docking before testing NextDisabled (no docked queue consumption).
            Apply(selector.Sync(context, CurrentMedia()), context);
            if (selector.NextDisabled)
                return;
            stoppedUnexpectedly = false;
            error = null;
            Apply(selector.Next(context, CurrentMedia()), context);
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // Explicit synthetic-only seam; production compiles out overrides and always uses LiveContext.
        public void SetContextOverride(Context context)
        {
            contextOverride = context;
            bool enabledShuffle = context != null ? context.Shuffle : shuffle;
            if (selector != null && enabledShuffle != selectorShuffle)
            {
                selector.SetShuffle(enabledShuffle);
                selectorShuffle = enabledShuffle;
            }
        }

        public AudioSource DebugSource
        {
            get { return source; }
        }

        public void DebugFailNextLoad()
        {
            debugFailNextLoad = true;
        }

        // Synthetic ended event for selector checks; actual end must still be probed via the AudioSource.
        public void DebugEndTrack()
        {
            if (selector == null || source == null)
                return;
            Context context = CurrentContext();
            Apply(selector.Sync(context, CurrentMedia()), context);
            if (!selector.NextDisabled)
                Apply(selector.Ended(context, CurrentMedia()), context);
        }
#endif

        public SoundtrackSnapshot Snapshot
        {
            get
            {
                if (selector == null || source == null)
                    return new SoundtrackSnapshot(
                        "",
                        null,
                        0,
                        false,
                        true,
                        null,
                        false,
                        "Not initialized"
                    );
                return new SoundtrackSnapshot(
                    selector.SelectedTitle,
                    loadedRoute,
                    ownedClip != null ? source.time : 0,
                    source.loop,
                    !source.isPlaying,
                    selector.Pending,
                    selector.Blocked || stoppedUnexpectedly,
                    error
                );
            }
        }

        void OnGUI()
        {
            if (selector == null || source == null || app == null)
                return;
            if (app.SettingsOpen || (app.Services != null && app.Services.Open))
                return;
            float width = Mathf.Min(340, Screen.width - 20);
            float x = Screen.width - width - 12;
            if (
                GUI.Button(
                    new Rect(x, 12, width, 28),
                    expanded ? "MUSIC  ▲" : "MUSIC  ▼  " + selector.SelectedTitle
                )
            )
            {
                expanded = !expanded;
                RequestGesture();
            }
            if (!expanded)
                return;
            GUILayout.BeginArea(new Rect(x, 46, width, 235), GUI.skin.box);
            GUILayout.Label(
                selector.ReadoutState(CurrentMedia())
                    + " · "
                    + selector.SelectedTitle
                    + " · "
                    + selector.DisplayMode
            );
            GUI.enabled = !selector.NextDisabled;
            if (GUILayout.Button("NEXT TRACK"))
                RequestNext();
            GUI.enabled = true;
            bool newShuffle = GUILayout.Toggle(shuffle, "Shuffle flight tracks");
            if (newShuffle != shuffle)
            {
                shuffle = newShuffle;
                PlayerPrefs.SetInt(Pref + "shuffle", shuffle ? 1 : 0);
                selector.SetShuffle(shuffle);
                selectorShuffle = shuffle;
                RequestGesture();
            }
            GUILayout.Label("Soundtrack master   " + master.ToString("0.00"));
            double newMaster = GUILayout.HorizontalSlider((float)master, 0, 1);
            if (Math.Abs(newMaster - master) > .0001)
            {
                master = newMaster;
                PlayerPrefs.SetFloat(Pref + "master", (float)master);
            }
            GUILayout.Label("Music   " + music.ToString("0.00"));
            double newMusic = GUILayout.HorizontalSlider((float)music, 0, 1);
            if (Math.Abs(newMusic - music) > .0001)
            {
                music = newMusic;
                PlayerPrefs.SetFloat(Pref + "music", (float)music);
            }
            bool newMute = GUILayout.Toggle(backgroundMute, "Pause music when unfocused");
            if (newMute != backgroundMute)
            {
                backgroundMute = newMute;
                PlayerPrefs.SetInt(Pref + "bgMute", backgroundMute ? 1 : 0);
                app?.ApplyAudioPolicy();
            }
            if (error != null)
                GUILayout.Label(error);
            GUILayout.EndArea();
        }

        void OnDestroy()
        {
            if (source != null)
                ReleaseClip();
            if (sourceObject != null)
                Destroy(sourceObject);
        }
    }

    public sealed class SoundtrackSnapshot
    {
        public readonly string SelectedTitle,
            SelectedSource,
            Error;
        public readonly double TimeSeconds;
        public readonly bool Loop,
            Paused,
            Blocked;
        public readonly int? Pending;

        public SoundtrackSnapshot(
            string title,
            string route,
            double time,
            bool loop,
            bool paused,
            int? pending,
            bool blocked,
            string error
        )
        {
            SelectedTitle = title;
            SelectedSource = route;
            TimeSeconds = time;
            Loop = loop;
            Paused = paused;
            Pending = pending;
            Blocked = blocked;
            Error = error;
        }
    }
}
