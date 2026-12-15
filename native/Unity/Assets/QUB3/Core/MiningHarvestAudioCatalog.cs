using Qub3.Native.AudioPreview;

namespace Qub3.Native
{
    public enum MiningHarvestSound { Mine, MineL }

    public static class MiningHarvestAudioCatalog
    {
        // Exact SFX.mine/mineL source parameters from public/_partB.js; rendered by
        // reviewed dry CombatSfxDsp approximation, not WebAudio convolution.
        public static readonly SoundPart[][] Parts =
        {
            new[]
            {
                new SoundPart(SoundWave.Noise, SoundFilter.Bandpass, 1400, 700, .07, .16,
                    q: 4, send: .3),
                new SoundPart(SoundWave.Triangle, SoundFilter.None, 520, 380, .07, .03),
            },
            new[]
            {
                new SoundPart(SoundWave.Noise, SoundFilter.Bandpass, 1800, 900, .07, .16,
                    q: 4, send: .3),
                new SoundPart(SoundWave.Sine, SoundFilter.None, 880, 1320, .12, .05),
            },
        };
        public static MiningHarvestSound ForMaterial(int material) =>
            material == 0 ? MiningHarvestSound.Mine : MiningHarvestSound.MineL;
    }
}
