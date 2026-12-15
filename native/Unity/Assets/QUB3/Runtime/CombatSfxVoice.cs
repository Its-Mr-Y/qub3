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
        static int SoundCount => CombatSfxDsp.Parts.Length;
        readonly AudioSource[] voices = new AudioSource[Pool];
        readonly AudioClip[] clips = new AudioClip[CombatSfxDsp.Parts.Length];
        readonly double[] last = new double[CombatSfxDsp.Parts.Length];
        readonly float[] proximity = new float[Pool];
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        readonly CombatVoicePcmTap[] taps = new CombatVoicePcmTap[Pool];
        // Lifetime totals, not reset on reconnect: a failed receipt can distinguish
        // upstream admission from voice rejection without changing sound selection.
        readonly long[] ownAttempts = new long[CombatSfxDsp.Parts.Length], ownStarts = new long[CombatSfxDsp.Parts.Length];
        readonly long[] ownNotReady = new long[CombatSfxDsp.Parts.Length], ownMuted = new long[CombatSfxDsp.Parts.Length];
        readonly long[] ownDebounced = new long[CombatSfxDsp.Parts.Length], ownDistant = new long[CombatSfxDsp.Parts.Length];
        long notReady, mutedRejects, debounceRejects, distanceRejects, invalidRejects;
        long resets, rebuilds;

        public CombatVoiceDispatchDiagnostics ReadDiagnostics() =>
            new CombatVoiceDispatchDiagnostics(
                (long[])ownAttempts.Clone(), (long[])ownStarts.Clone(),
                (long[])ownNotReady.Clone(), (long[])ownMuted.Clone(),
                (long[])ownDebounced.Clone(), (long[])ownDistant.Clone(),
                notReady, mutedRejects, debounceRejects, distanceRejects,
                invalidRejects, resets, rebuilds, ready, rebuildPending
            );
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
                NativeAudioReverb.Add(child);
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
            rebuilds++;
#endif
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
            resets++;
#endif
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

        public bool PlayWeapon(
            string weaponKey,
            Vector3? position,
            Vector3 camera,
            double time,
            bool busMuted,
            bool ownAccepted
        )
        {
            if (!CombatSfxDsp.TryWeaponSound(weaponKey, out var sound))
                return false;
            Play(sound, position, camera, time, busMuted, ownAccepted);
            return true;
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
            busMuted |= NativeAudioBus.BackgroundMuted;
            int index = (int)sound;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (ownAccepted && index >= 0 && index < ownAttempts.Length)
                ownAttempts[index]++;
            if (index < 0 || index >= clips.Length) { invalidRejects++; return; }
            if (!ready)
            {
                notReady++;
                if (ownAccepted) ownNotReady[index]++;
                return;
            }
            if (busMuted)
            {
                mutedRejects++;
                if (ownAccepted) ownMuted[index]++;
                return;
            }
            if (time - last[index] < .035)
            {
                debounceRejects++;
                if (ownAccepted) ownDebounced[index]++;
                return;
            }
#else
            if (!ready || index < 0 || index >= clips.Length || busMuted
                || time - last[index] < .035) return;
#endif
            float proximity = position.HasValue
                ? Mathf.Clamp01(1 - Vector3.Distance(position.Value, camera) / 700f)
                : 1;
            if (proximity <= .02f)
            {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                distanceRejects++;
                if (ownAccepted) ownDistant[index]++;
#endif
                return;
            }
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
            if (ownAccepted) ownStarts[index]++;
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

#if DEVELOPMENT_BUILD || UNITY_EDITOR
namespace Qub3.UnityClient
{
    // A main-thread snapshot; no Unity API, locks or allocations in the PCM callback.
    public readonly struct CombatVoiceDispatchDiagnostics
    {
        public readonly long[] OwnAttempts, OwnStarts;
        public readonly long[] OwnNotReady, OwnMuted, OwnDebounced, OwnDistant;
        public readonly long NotReady, Muted, Debounced, Distant, Invalid, Resets, Rebuilds;
        public readonly bool Ready, RebuildPending;

        public CombatVoiceDispatchDiagnostics(long[] attempts, long[] starts,
            long[] ownNotReady, long[] ownMuted, long[] ownDebounced, long[] ownDistant,
            long notReady, long muted, long debounced, long distant, long invalid,
            long resets, long rebuilds, bool ready, bool rebuildPending)
        {
            OwnAttempts = attempts;
            OwnStarts = starts;
            OwnNotReady = ownNotReady;
            OwnMuted = ownMuted;
            OwnDebounced = ownDebounced;
            OwnDistant = ownDistant;
            NotReady = notReady;
            Muted = muted;
            Debounced = debounced;
            Distant = distant;
            Invalid = invalid;
            Resets = resets;
            Rebuilds = rebuilds;
            Ready = ready;
            RebuildPending = rebuildPending;
        }
    }
}
#endif
