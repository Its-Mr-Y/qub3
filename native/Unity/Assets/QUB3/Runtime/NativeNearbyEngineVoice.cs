using System;
using System.Threading;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // One dedicated child per voice. Unity invokes this on its audio thread; no Unity
    // object access, PCM allocations, random generators, lock or source API here.
    public sealed class NativeNearbyEngineVoice : MonoBehaviour
    {
        NearbyEngineDsp dsp;
        NearbyEngineVoiceState state;

        public void SetSampleRate(int rate)
        {
            // Called on game thread only; callback may finish on its prior managed DSP.
            Volatile.Write(ref dsp, new NearbyEngineDsp(rate));
        }

        public void Publish(NearbyEngineVoiceState next) => Volatile.Write(ref state, next);

        public void Silence()
        {
            Volatile.Write(ref state, (NearbyEngineVoiceState)null);
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            var synth = Volatile.Read(ref dsp);
            var snapshot = Volatile.Read(ref state);
            if (synth == null || snapshot == null)
            {
                Array.Clear(data, 0, data.Length);
                return;
            }
            synth.Render(data, channels, snapshot);
        }
    }
}
