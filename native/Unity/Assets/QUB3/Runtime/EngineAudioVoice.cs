using System;
using System.Threading;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Must be a top-level MonoBehaviour for Unity script import; hosted only on the
    // dedicated engine child, never on NativeSoundtrack's separate AudioSource.
    public sealed class EngineAudioVoice : MonoBehaviour
    {
        internal EngineAudio Owner;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        EngineVoiceProbe probe;

        // Replacing a probe window is main-thread-only; the audio callback reads one stable reference.
        public EngineVoiceProbe BeginProbe()
        {
            var next = new EngineVoiceProbe();
            Volatile.Write(ref probe, next);
            return next;
        }
#endif

        void OnAudioFilterRead(float[] data, int channels)
        {
            // Audio thread: no Unity API or managed allocations. ReferenceEquals avoids
            // UnityEngine.Object's native-backed == operator on the audio thread.
            EngineAudio owner = Volatile.Read(ref Owner);
            EngineAudio.Playback state = ReferenceEquals(owner, null)
                ? null
                : Volatile.Read(ref owner.playback);
            EngineDsp synth = state?.Dsp;
            EngineParameters p = state?.Parameters;
            if (synth == null || p == null)
            {
                Array.Clear(data, 0, data.Length);
                return;
            }
            synth.Render(data, channels, p);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            EngineVoiceProbe window = Volatile.Read(ref probe);
            if (window != null)
                window.Record(data, channels, p);
#endif
        }
    }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
    // Read-only, bounded callback measurements. Never copies PCM or invokes Unity on the audio thread.
    public sealed class EngineVoiceProbe
    {
        long callbacks,
            frames,
            nonzero,
            nonfinite,
            sumAbsMicro,
            mutedCallbacks,
            mutedNonzero;
        public long Callbacks => Interlocked.Read(ref callbacks);
        public long Frames => Interlocked.Read(ref frames);
        public long Nonzero => Interlocked.Read(ref nonzero);
        public long Nonfinite => Interlocked.Read(ref nonfinite);
        public long MutedCallbacks => Interlocked.Read(ref mutedCallbacks);
        public long MutedNonzero => Interlocked.Read(ref mutedNonzero);
        public double MeanAbsolute =>
            Frames == 0 ? 0 : Interlocked.Read(ref sumAbsMicro) / (1000000.0 * Frames);

        internal void Record(float[] data, int channels, EngineParameters state)
        {
            long live = 0,
                invalid = 0,
                sum = 0;
            // One channel per frame; mono engine output is duplicated to other channels.
            for (int i = 0; i < data.Length; i += channels)
            {
                float sample = data[i];
                if (float.IsNaN(sample) || float.IsInfinity(sample))
                {
                    invalid++;
                    continue;
                }
                double absolute = Math.Abs((double)sample);
                if (absolute > 0.0000001)
                    live++;
                sum += (long)(Math.Min(1, absolute) * 1000000);
            }
            Interlocked.Add(ref frames, data.Length / channels);
            Interlocked.Add(ref nonzero, live);
            Interlocked.Add(ref nonfinite, invalid);
            Interlocked.Add(ref sumAbsMicro, sum);
            if (state.BusMuted)
            {
                Interlocked.Add(ref mutedNonzero, live);
                Interlocked.Increment(ref mutedCallbacks);
            }
            Interlocked.Increment(ref callbacks);
        }
    }
#endif
}
