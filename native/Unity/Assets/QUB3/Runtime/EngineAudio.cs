using System;
using System.Threading;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Procedural native AudioSource. Original licensed music/assets are not redistributed by the slice.
    public sealed class EngineAudio : MonoBehaviour
    {
        AudioSource source;
        float gain,
            pitch = .5f;
        double phase;
        int sampleRate;

        void Awake()
        {
            sampleRate = AudioSettings.outputSampleRate;
            source = gameObject.AddComponent<AudioSource>();
            source.clip = AudioClip.Create("QUB3 native engine", sampleRate, 1, sampleRate, false);
            source.loop = true;
            source.spatialBlend = 0;
            source.volume = .15f;
            source.Play();
        }

        public void SetFlight(float speed, bool enabled)
        {
            Volatile.Write(ref gain, enabled ? Mathf.Clamp01(.15f + speed * .5f) : 0);
            Volatile.Write(ref pitch, .5f + Mathf.Clamp(speed, 0, 2));
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            float g = Volatile.Read(ref gain),
                p = Volatile.Read(ref pitch);
            double increment = 2 * Math.PI * 70 * p / Math.Max(1, sampleRate);
            for (int i = 0; i < data.Length; i += channels)
            {
                phase = (phase + increment) % (2 * Math.PI);
                float value = (float)(Math.Sin(phase) + .2 * Math.Sin(phase * 2)) * g * .15f;
                for (int ch = 0; ch < channels; ch++)
                    data[i + ch] = value;
            }
        }

        void OnDestroy()
        {
            if (source && source.clip)
                Destroy(source.clip);
        }
    }
}
