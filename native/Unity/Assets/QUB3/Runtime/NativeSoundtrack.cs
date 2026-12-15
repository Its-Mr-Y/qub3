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
        bool pausedByPolicy,
            playedOnClip,
            stoppedUnexpectedly;
        bool shuffle,
            selectorShuffle,
            backgroundMute,
            applicationPaused,
            focusKnown,
            focused;
        double master,
            music,
            lastPlayingTime,
            playBeginTime,
            startDeadline,
            lastSync;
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
            bool hasFocus = focusKnown ? focused : Application.isFocused;
            return new Context(
                connected,
                playing,
                playing && game.World != null && game.World.Ready && game.Sector == "hub",
                alive,
                confirmed,
                confirmed && game.Predictor.State.GearDown,
                shuffle,
                master,
                music,
                backgroundMute,
                applicationPaused || !hasFocus,
                hasFocus
            );
        }

        // Browser music pauses on document.hidden OR !document.hasFocus(). Unity can
        // pause without losing focus (mobile suspend); unlike the engine/SFX bus,
        // music has a separate AudioSource and must receive this policy itself.
        void OnApplicationPause(bool paused)
        {
            applicationPaused = paused;
            if (selector != null && source != null)
                Tick();
        }

        void OnApplicationFocus(bool hasFocus)
        {
            focusKnown = true;
            focused = hasFocus;
            if (selector != null && source != null)
                Tick();
        }

        Context CurrentContext()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (contextOverride != null)
                return contextOverride;
#endif
            return LiveContext();
        }

        // Wall-clock seconds since the selector last ran, matching the browser's lastMusicSync.
        double Elapsed()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            double elapsed = now - lastSync;
            lastSync = now;
            return elapsed;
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
            bool padGesture = false;
            var pad = Gamepad.current;
            if (pad != null)
            {
                padGesture =
                    pad.buttonSouth.wasPressedThisFrame
                    || pad.buttonEast.wasPressedThisFrame
                    || pad.buttonWest.wasPressedThisFrame
                    || pad.buttonNorth.wasPressedThisFrame
                    || pad.startButton.wasPressedThisFrame
                    || pad.selectButton.wasPressedThisFrame
                    || pad.leftShoulder.wasPressedThisFrame
                    || pad.rightShoulder.wasPressedThisFrame;
            }
            bool gesture =
                padGesture
                || (Keyboard.current?.anyKey.wasPressedThisFrame ?? false)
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
                    Apply(selector.Ended(context, CurrentMedia(), Elapsed()), context);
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
            Apply(selector.Sync(context, CurrentMedia(), Elapsed()), context);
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
            // A silent fade midpoint must keep playing; only muting or a zero setting pauses.
            if (actions.Pause || context.Muted || !(context.Master * context.Music > 0))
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
            ActionSet action = selector.Gesture(context, CurrentMedia(), Elapsed());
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
            Apply(selector.Sync(context, CurrentMedia(), Elapsed()), context);
            if (selector.NextDisabled || context.DockedAtHub)
                return;
            stoppedUnexpectedly = false;
            error = null;
            Apply(selector.Next(context, CurrentMedia(), Elapsed()), context);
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
            Apply(selector.Sync(context, CurrentMedia(), Elapsed()), context);
            if (!selector.NextDisabled)
                Apply(selector.Ended(context, CurrentMedia(), Elapsed()), context);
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

        // Settings > Audio drives these (browser renderSettings audio branch).
        public bool Shuffle => shuffle;
        public bool NextAllowed =>
            selector != null && !selector.NextDisabled && !CurrentContext().DockedAtHub;
        public string Readout =>
            selector == null || source == null
                ? ""
                : selector.ReadoutState(CurrentMedia()) + " · " + selector.SelectedTitle;

        public void SetShuffle(bool value)
        {
            if (selector == null || source == null || value == shuffle)
                return;
            shuffle = value;
            PlayerPrefs.SetInt(Pref + "shuffle", shuffle ? 1 : 0);
            PlayerPrefs.Save();
            selector.SetShuffle(shuffle);
            selectorShuffle = shuffle;
            RequestGesture();
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || selector == null || source == null || app == null)
                return;
            if (app.SettingsOpen || (app.Services != null && app.Services.Open))
                return;
            DrawNowPlaying();
        }

        // Browser #hud-music: a small "note title Shuffle/Loop" strip, visible only while music plays.
        // Cockpit view: just under the Flight Systems panel. Chase view: just above the radar.
        CockpitView cockpitView;
        Transform flightScreen;
        GUIStyle nowTitle, nowMode, nowNote;
        int nowThemeRevision = -1;
        static Texture2D nowFill;

        // Screen-space y (IMGUI, top-down) of the lowest edge of the Flight Systems panel, and its centre x.
        bool FlightPanelBottom(out float x, out float y)
        {
            x = y = 0;
            var camera = app.View != null ? app.View.FlightCamera : null;
            if (camera == null)
                return false;
            if (flightScreen == null)
            {
                if (cockpitView == null)
                    cockpitView = FindFirstObjectByType<CockpitView>();
                if (cockpitView == null || cockpitView.Deck == null)
                    return false;
                flightScreen = cockpitView.Deck.Find("Cockpit flight");
                if (flightScreen == null)
                    return false;
            }
            var filter = flightScreen.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null)
                return false;
            Bounds b = filter.sharedMesh.bounds;
            float low = float.MinValue, sum = 0;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = flightScreen.TransformPoint(
                    b.center + Vector3.Scale(b.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                Vector3 sp = camera.WorldToScreenPoint(corner);
                if (sp.z <= 0)
                    return false;
                low = Mathf.Max(low, Screen.height - sp.y);
                sum += sp.x;
            }
            x = sum / 8;
            y = low;
            return true;
        }

        void DrawNowPlaying()
        {
            var game = app.CurrentGame;
            if (game == null || !game.Playing || app.IsOverlayOpen
                || selector.ReadoutState(CurrentMedia()) != "Now playing")
                return;
            float scale = NativeHUD.HudScale;
            if (scale <= 0)
                return;
            bool cockpit = app.View != null && app.View.Cockpit;
            float cx = Screen.width / 2f, top, bottom = 0;
            if (cockpit)
            {
                if (!FlightPanelBottom(out float px, out float py))
                    return;
                cx = px;
                top = Mathf.Min(py + 5 * scale, Screen.height - 24 * scale);
            }
            else
            {
                float virtualW = Screen.width / scale, virtualH = Screen.height / scale;
                float r0 = Mathf.Min(78, virtualW * .09f);
                bool safe = game.Sector == "hub" || SectorNotices.IsSafe(game.Sector);
                float radarY = virtualH - r0 * .62f - 22;
                if (virtualW < 740)
                {
                    radarY -= Mathf.Min(virtualW <= 600 && safe ? 340 : 180, virtualH * .55f);
                    if (radarY - r0 * .6f - 28 < virtualH / 2 + 8)
                        radarY = Mathf.Min(radarY, virtualH / 2 - r0 * .6f - 12);
                }
                bottom = (radarY - r0 * .6f - 5) * scale;
                top = 0;
            }
            if (nowTitle == null || nowThemeRevision != NativeUiTheme.Revision)
            {
                if (nowTitle == null)
                {
                    nowTitle = NativeFonts.Apply(new GUIStyle(GUI.skin.label), NativeFonts.Face.ChakraSemiBold);
                    nowMode = NativeFonts.Apply(new GUIStyle(GUI.skin.label), NativeFonts.Face.ChakraRegular);
                    nowNote = new GUIStyle(nowMode);
                    nowTitle.wordWrap = nowMode.wordWrap = nowNote.wordWrap = false;
                    nowTitle.padding = nowMode.padding = nowNote.padding = new RectOffset(0, 0, 0, 0);
                }
                nowTitle.normal.textColor = NativeUiTheme.Ink;
                nowNote.normal.textColor = NativeUiTheme.AccentHover;
                nowMode.normal.textColor = NativeUiTheme.InkDim;
                nowThemeRevision = NativeUiTheme.Revision;
            }
            int size = Mathf.Max(10, Mathf.RoundToInt(12 * scale));
            nowTitle.fontSize = nowNote.fontSize = size;
            nowMode.fontSize = Mathf.Max(9, Mathf.RoundToInt(10 * scale));
            string mode = selector.DisplayMode, title = selector.SelectedTitle ?? "";
            float pad = 7 * scale, gap = 5 * scale;
            float maxWidth = Mathf.Min(Screen.width * .36f, 180 * scale);
            GUIStyle noteStyle = FontStyleFor(nowNote, "♫");
            GUIStyle modeStyle = FontStyleFor(nowMode, mode);
            float noteW = noteStyle.CalcSize(new GUIContent("♫")).x,
                modeW = modeStyle.CalcSize(new GUIContent(mode)).x;
            float titleRoom = maxWidth - pad * 2 - noteW - modeW - gap * 2;
            string shown = title;
            GUIStyle titleStyle = FontStyleFor(nowTitle, shown);
            if (titleStyle.CalcSize(new GUIContent(shown)).x > titleRoom)
            {
                // Like CSS text-overflow: ellipsis, the title plus "…" must fit the room.
                if (titleRoom <= 0)
                    shown = shown.Length > 0 ? "…" : "";
                else
                {
                    while (shown.Length > 0 && FontStyleFor(nowTitle, shown + "…").CalcSize(new GUIContent(shown + "…")).x > titleRoom)
                        shown = shown.Substring(0, shown.Length - 1);
                    shown += "…";
                }
                titleStyle = FontStyleFor(nowTitle, shown);
            }
            float titleW = titleStyle.CalcSize(new GUIContent(shown)).x;
            float width = pad * 2 + noteW + titleW + modeW + gap * 2;
            float height = size * 1.2f + 6 * scale;
            if (!cockpit)
                top = bottom - height;
            var box = new Rect(Mathf.Round(cx - width / 2), Mathf.Round(top), width, height);
            if (nowFill == null)
            {
                nowFill = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                nowFill.SetPixel(0, 0, Color.white);
                nowFill.Apply();
            }
            GUI.DrawTexture(box, nowFill, ScaleMode.StretchToFill, true, 0,
                NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceMid, 0.90f), 0, 4 * scale);
            GUI.DrawTexture(box, nowFill, ScaleMode.StretchToFill, true, 0,
                NativeUiTheme.WithAlpha(NativeUiTheme.AccentSoft, 0.33f), 1f, 4 * scale);
            float x = box.x + pad, ty = box.y + 3 * scale;
            GUI.Label(new Rect(x, ty, noteW + 2, height), "♫", noteStyle);
            x += noteW + gap;
            GUI.Label(new Rect(x, ty, titleW + 2, height), shown, titleStyle);
            x += titleW + gap;
            GUI.Label(new Rect(x, ty + 1 * scale, modeW + 2, height), mode, modeStyle);
        }

        static GUIStyle FontStyleFor(GUIStyle style, string text)
        {
            GUIStyle actual = NativeFonts.ForText(style, text);
            if (actual != style)
                actual.fontSize = style.fontSize;
            return actual;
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
