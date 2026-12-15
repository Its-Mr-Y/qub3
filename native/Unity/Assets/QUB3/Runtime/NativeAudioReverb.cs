using UnityEngine;

namespace Qub3.UnityClient
{
    // Approximates the browser REV send (random-noise impulse, ~1.8 s cubic decay, send gain 0.35 into FXB).
    // Shortcut: a per-voice AudioReverbFilter with a short user preset instead of a convolution bus.
    public static class NativeAudioReverb
    {
        public static void Add(GameObject voice)
        {
            if (voice == null || voice.GetComponent<AudioReverbFilter>() != null) return;
            var f = voice.AddComponent<AudioReverbFilter>();
            f.reverbPreset = AudioReverbPreset.User;
            f.dryLevel = 0f;          // keep the dry signal at unity
            f.room = -1400f;          // wet send around 0.35 of dry on a mB scale
            f.roomHF = -1200f;
            f.decayTime = 1.1f;       // cubic-decay noise tail reads shorter than its 1.8 s buffer
            f.decayHFRatio = .6f;
            f.reflectionsLevel = -2500f;
            f.reflectionsDelay = .01f;
            f.reverbLevel = -600f;
            f.reverbDelay = .02f;
            f.diffusion = 100f;
            f.density = 100f;
            f.hfReference = 5000f;
            f.roomLF = -600f;
            f.lfReference = 250f;
        }
    }
}
