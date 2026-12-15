using System;
using System.Threading;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Drop-in replacement for the EngineAudio component on NativeApp; child AudioSource
    // isolates this filter from the soundtrack's separate child AudioSource.
    public sealed class EngineAudio : MonoBehaviour
    {
        const string Pref = "qub3.native.soundtrack.";

        internal sealed class Playback
        {
            public readonly EngineDsp Dsp;
            public readonly EngineParameters Parameters;

            public Playback(EngineDsp dsp, EngineParameters parameters)
            {
                Dsp = dsp;
                Parameters = parameters;
            }
        }

        // Main thread owns replacement; callbacks receive one atomic immutable pair.
        EngineDsp dsp;
        EngineParameters parameters;
        internal Playback playback;
        GameObject voiceObject;
        AudioSource source;
        EngineAudioVoice voice;
        AudioClip clip;
        int generation;
        double master,
            engineVolume;
        bool backgroundMuted;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        bool presentationProbe;
        double savedEngineVolume;

        // Main-thread development probe only. Normal NativeApp updates resume on EndPresentationProbe.
        public AudioSource DebugSource => source;
        public EngineParameters DebugParameters => Volatile.Read(ref parameters);
        public EngineAudioVoice DebugVoice => voice;

        public void BeginPresentationProbe(float speed, bool boosting)
        {
            if (presentationProbe)
                throw new InvalidOperationException("Engine presentation probe already active");
            savedEngineVolume = engineVolume;
            presentationProbe = true;
            master = 1;
            engineVolume = 1;
            backgroundMuted = false;
            Publish(speed, true, false, true, boosting);
        }

        public void ProbeState(float speed, bool alive, bool off, bool match, bool boosting)
        {
            if (!presentationProbe)
                throw new InvalidOperationException("Engine presentation probe is not active");
            Publish(speed, alive, off, match, boosting);
        }

        public void EndPresentationProbe()
        {
            if (!presentationProbe)
                return;
            presentationProbe = false;
            master = ReadVolume("master", .8f);
            engineVolume = savedEngineVolume;
            backgroundMuted = false;
            Publish(0, false, true, false, false);
        }
#endif

        void Awake()
        {
            master = ReadVolume("master", .8f);
            engineVolume = ReadVolume("eng", 1);
            voiceObject = new GameObject("QUB3 Engine Voice");
            voiceObject.transform.SetParent(transform, false);
            voice = voiceObject.AddComponent<EngineAudioVoice>();
            voice.Owner = this;
            source = voiceObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true; // AudioClip.Create is only one second; otherwise voice stops.
            source.spatialBlend = 0;
            source.volume = 1;
            Rebuild();
            AudioSettings.OnAudioConfigurationChanged += OnAudioConfigurationChanged;
        }

        static double ReadVolume(string key, float fallback)
        {
            float v = PlayerPrefs.GetFloat(Pref + key, fallback);
            return float.IsNaN(v) || float.IsInfinity(v) ? fallback : Mathf.Clamp01(v);
        }

        void Rebuild()
        {
            if (source == null)
                return;
            // Silence the previous voice before swapping the DSP; old callbacks keep their
            // managed DSP reference until they finish, never a disposed native handle.
            generation++;
            Publish(0, false, true, false, false);
            source.Stop();
            int rate = AudioSettings.outputSampleRate;
            if (rate < 8000 || rate > 384000)
                rate = 48000;
            var next = new EngineDsp(rate);
            AudioClip old = clip;
            clip = AudioClip.Create("QUB3 engine carrier", rate, 1, rate, false);
            source.clip = clip;
            dsp = next;
            Publish(0, false, true, false, false);
            if (old != null)
                Destroy(old);
            if (isActiveAndEnabled)
                source.Play();
        }

        void OnAudioConfigurationChanged(bool deviceWasChanged)
        {
            Rebuild();
        }

        void OnEnable()
        {
            if (source != null)
            {
                Publish(0, false, true, false, false);
                if (!source.isPlaying)
                    source.Play();
            }
        }

        void OnDisable()
        {
            generation++; // discard a pre-stop envelope on the next audio callback
            Publish(0, false, true, false, false);
            if (source != null)
                source.Stop();
        }

        void Publish(double speed, bool alive, bool engineOff, bool match, bool boosting)
        {
            parameters = new EngineParameters(
                speed,
                alive,
                engineOff,
                match,
                boosting,
                master,
                engineVolume,
                generation,
                backgroundMuted
            );
            Volatile.Write(ref playback, new Playback(dsp, parameters));
        }

        // Legacy fallback for unpatched NativeApp: its normalized speed and enabled
        // flag cannot reconstruct real m/s, alive or boost. Use SetEngineState instead.
        public void SetFlight(float speed, bool enabled)
        {
            Publish(speed, enabled, !enabled, enabled, false);
        }

        public void SetEngineState(
            float speedMetresPerSecond,
            bool alive,
            bool engineOff,
            bool inMatch,
            bool boosting,
            bool busMuted = false
        )
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            // Only presentation is held; prediction, input and authority still run normally.
            if (presentationProbe)
                return;
#endif
            // The soundtrack master preference may change while the engine is active.
            master = ReadVolume("master", .8f);
            backgroundMuted = busMuted;
            Publish(speedMetresPerSecond, alive, engineOff, inMatch, boosting);
        }

        // Apply the browser's immediate BUS mute on focus/pause events, not the 150 ms
        // oscillator gain fade. This never touches NativeSoundtrack's AudioSource.
        public void ApplyBackgroundPolicy(bool muted)
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (presentationProbe)
                return;
#endif
            SetBackgroundMuted(muted);
        }

        public void SetBackgroundMuted(bool muted)
        {
            if (backgroundMuted == muted)
                return;
            backgroundMuted = muted;
            EngineParameters p = Volatile.Read(ref parameters);
            if (p != null)
                Publish(p.Speed, p.Alive, p.EngineOff, p.Match, p.Boosting);
        }

        public void SetEngineMix(float masterVolume, float engineBusVolume)
        {
            master = ClampVolume(masterVolume);
            engineVolume = ClampVolume(engineBusVolume);
            EngineParameters p = Volatile.Read(ref parameters);
            if (p != null)
                Publish(p.Speed, p.Alive, p.EngineOff, p.Match, p.Boosting);
        }

        static double ClampVolume(float v)
        {
            return float.IsNaN(v) || float.IsInfinity(v) ? 0 : Mathf.Clamp01(v);
        }

        void OnDestroy()
        {
            AudioSettings.OnAudioConfigurationChanged -= OnAudioConfigurationChanged;
            Volatile.Write(ref playback, (Playback)null);
            parameters = null;
            dsp = null;
            if (voice != null)
                Volatile.Write(ref voice.Owner, (EngineAudio)null);
            if (source != null)
            {
                source.Stop();
                source.clip = null;
            }
            if (clip != null)
                Destroy(clip);
            if (voiceObject != null)
                Destroy(voiceObject);
        }
    }
}
