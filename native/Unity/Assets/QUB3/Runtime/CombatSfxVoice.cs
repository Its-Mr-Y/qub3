using Qub3.Native.AudioPreview;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Game-thread only; clips and sources are created once per audio configuration.
    // No JSON parsing, PCM synthesis or managed allocations in audio callbacks.
    public sealed class CombatSfxVoice : MonoBehaviour
    {
        const int Pool = 16;
        const string Pref = "qub3.native.soundtrack.";
        readonly AudioSource[] voices = new AudioSource[Pool];
        readonly AudioClip[] clips = new AudioClip[5];
        readonly double[] last = new double[5];
        readonly float[] proximity = new float[Pool];
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        readonly CombatVoicePcmTap[] taps = new CombatVoicePcmTap[Pool];
#endif

        // Main-thread diagnostics only; Play() returning does not prove audible output.
        public long AcceptedPlays { get; private set; }
        public CombatSound? LastSound { get; private set; }
        public int ActiveVoices
        {
            get
            {
                int count = 0;
                foreach (var source in voices)
                    if (source != null && source.isPlaying)
                        count++;
                return count;
            }
        }
        int cursor;
        volatile bool ready;
        bool muted;

        // Configuration-change notifications can arrive outside the main update;
        // only flag work there. Unity clip/source operations remain in Update.
        volatile bool rebuildPending;
        float master = .8f,
            effects = 1f;

        void Awake()
        {
            for (int i = 0; i < Pool; i++)
            {
                var child = new GameObject("QUB3 combat voice");
                child.transform.SetParent(transform, false);
                voices[i] = child.AddComponent<AudioSource>();
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                taps[i] = child.AddComponent<CombatVoicePcmTap>(); // same combat-only source
#endif
                voices[i].playOnAwake = false;
                voices[i].spatialBlend = 0; // browser's camera attenuation is manual, not panned.
            }
            Rebuild();
            AudioSettings.OnAudioConfigurationChanged += Changed;
        }

        void Changed(bool deviceChanged)
        {
            ready = false;
            rebuildPending = true;
        }

        void Update()
        {
            if (!rebuildPending)
                return;
            rebuildPending = false;
            Rebuild();
        }

        void Rebuild()
        {
            ready = false;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            foreach (var tap in taps)
                if (tap != null)
                    tap.Disarm();
#endif
            foreach (var source in voices)
                if (source != null)
                {
                    source.Stop();
                    source.clip = null;
                }
            int rate = AudioSettings.outputSampleRate;
            if (rate < 8000 || rate > 384000)
                rate = 48000;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null)
                    Destroy(clips[i]);
                var pcm = CombatSfxDsp.RenderDry((CombatSound)i, rate);
                var clip = AudioClip.Create("QUB3 combat " + i, pcm.Length, 1, rate, false);
                clip.SetData(pcm, 0);
                clips[i] = clip;
                last[i] = double.NegativeInfinity;
            }
            cursor = 0;
            ready = true;
        }

        public void ResetVoices()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            foreach (var tap in taps)
                if (tap != null)
                    tap.Disarm();
#endif
            foreach (var source in voices)
                if (source != null)
                    source.Stop();
            for (int i = 0; i < last.Length; i++)
                last[i] = double.NegativeInfinity;
            cursor = 0;
            AcceptedPlays = 0;
            LastSound = null;
        }

        // Mirror FXB * BUS on active voices as well as new sounds. Music/engine
        // have separate sources and are never paused or attenuated here.
        public void SetBus(bool busMuted)
        {
            float m = PlayerPrefs.GetFloat(Pref + "master", .8f);
            float fx = PlayerPrefs.GetFloat(Pref + "sfx", 1f);
            m = float.IsNaN(m) || float.IsInfinity(m) ? .8f : Mathf.Clamp01(m);
            fx = float.IsNaN(fx) || float.IsInfinity(fx) ? 1f : Mathf.Clamp01(fx);
            if (m == master && fx == effects && muted == busMuted)
                return;
            master = m;
            effects = fx;
            muted = busMuted;
            for (int i = 0; i < voices.Length; i++)
                if (voices[i] != null)
                    voices[i].volume = muted ? 0 : master * effects * proximity[i];
        }

        public void Play(
            CombatSound sound,
            Vector3? position,
            Vector3 camera,
            double time,
            bool busMuted,
            bool ownAccepted
        )
        {
            int index = (int)sound;
            if (
                !ready
                || index < 0
                || index >= clips.Length
                || busMuted
                || time - last[index] < .035
            )
                return;
            float proximity = position.HasValue
                ? Mathf.Clamp01(1 - Vector3.Distance(position.Value, camera) / 700f)
                : 1;
            if (proximity <= .02f)
                return;
            last[index] = time; // browser lastS is per key, even if no source is available
            int voiceIndex = cursor;
            cursor = (cursor + 1) % Pool;
            var source = voices[voiceIndex];
            source.Stop(); // bounded oldest-voice eviction, not browser's unbounded WebAudio graph
            source.clip = clips[index];
            this.proximity[voiceIndex] = proximity;
            source.volume = master * effects * proximity;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            taps[voiceIndex].Arm(sound, ownAccepted); // validated receive identity, NOT position inference
#endif
            source.Play();
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            taps[voiceIndex].MarkStarted();
#endif
            AcceptedPlays++;
            LastSound = sound;
        }

        void OnDisable() => ResetVoices();

        void OnDestroy()
        {
            AudioSettings.OnAudioConfigurationChanged -= Changed;
            ResetVoices();
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null)
                    Destroy(clips[i]);
        }
    }
}
