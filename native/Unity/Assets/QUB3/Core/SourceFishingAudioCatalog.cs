using Qub3.Native.AudioPreview;

namespace Qub3.Native
{
    // public/_partB.js fishMsg/fishCatch cue names. The three fishing-only sounds
    // are local dry previews; common sounds belong to the reviewed shared buses.
    public enum FishingAudioCue { Cast, Bite, Snap, Locked, Ui, Cap, Kill }
    public enum FishingSharedSound { Locked, Ui, Cap, Kill }

    public static class SourceFishingAudioCatalog
    {
        // Original SFX.cast, bite, snap parameters. CombatSfxDsp.RenderParts is
        // the reviewed *dry approximation* (no WebAudio convolver/compressor).
        public static readonly SoundPart[][] LocalParts =
        {
            new[]
            {
                new SoundPart(SoundWave.Noise, SoundFilter.Bandpass, 900, 2600, .3, .12, q: 2, send: .3),
                new SoundPart(SoundWave.Sine, SoundFilter.None, 500, 1100, .2, .03),
            },
            new[]
            {
                new SoundPart(SoundWave.Sine, SoundFilter.None, 1320, 1320, .06, .07),
                new SoundPart(SoundWave.Sine, SoundFilter.None, 1760, 1760, .09, .07, delay: .09),
            },
            new[]
            {
                new SoundPart(SoundWave.Noise, SoundFilter.Highpass, 2500, 6000, .12, .3, send: .3),
                new SoundPart(SoundWave.Triangle, SoundFilter.None, 900, 200, .2, .05),
            },
        };

        public static bool TryLocal(FishingAudioCue cue, out int clipIndex)
        {
            clipIndex = (int)cue;
            return clipIndex >= 0 && clipIndex < LocalParts.Length;
        }

        // Leave existing notice/combat owners in charge of these actual voices;
        // *do not* mislabel fishing as unrelated NoticeCue.RaceEnd/AcceptedLevel.
        public static bool TryShared(FishingAudioCue cue, out FishingSharedSound sound)
        {
            switch (cue)
            {
                case FishingAudioCue.Locked: sound = FishingSharedSound.Locked; return true;
                case FishingAudioCue.Ui: sound = FishingSharedSound.Ui; return true;
                case FishingAudioCue.Cap: sound = FishingSharedSound.Cap; return true;
                case FishingAudioCue.Kill: sound = FishingSharedSound.Kill; return true;
                default: sound = default; return false;
            }
        }
    }
}
