using System;

namespace Qub3.Native.AudioPreview
{
    // Parameters from public/_partB.js SFX + voice/noise/env. PCM is a dry native
    // approximation: WebAudio oscillator/filter/compressor/random IR are not bit-identical.
    public enum CombatSound
    {
        Laser,
        Kinetic,
        Rocket,
        Mag,
        Overheat,
        Pop,
        Boom,
        Kill,
    }

    public enum SoundWave
    {
        Sine,
        Sawtooth,
        Square,
        Noise,
        Triangle,
    }

    public enum SoundFilter
    {
        None,
        Lowpass,
        Highpass,
        Bandpass,
    }

    public struct SoundPart
    {
        public SoundWave Wave;
        public SoundFilter Filter;
        public double From,
            To,
            Seconds,
            Volume,
            Delay,
            Cutoff,
            CutoffEnd,
            Q,
            Send;

        public SoundPart(
            SoundWave wave,
            SoundFilter filter,
            double from,
            double to,
            double seconds,
            double volume,
            double delay = 0,
            double cutoff = 0,
            double cutoffEnd = 0,
            double q = .8,
            double send = .25
        )
        {
            Wave = wave;
            Filter = filter;
            From = from;
            To = to;
            Seconds = seconds;
            Volume = volume;
            Delay = delay;
            Cutoff = cutoff;
            CutoffEnd = cutoffEnd;
            Q = q;
            Send = send;
        }
    }

    public static class CombatSfxDsp
    {
        public static readonly SoundPart[][] Parts =
        {
            // Oscillator lowpass is fixed at ff; noise filter sweeps from f0 to f1.
            new[]
            {
                new SoundPart(
                    SoundWave.Sawtooth,
                    SoundFilter.Lowpass,
                    1900,
                    260,
                    .13,
                    .05,
                    cutoff: 5000
                ),
                new SoundPart(SoundWave.Sine, SoundFilter.None, 3800, 1200, .08, .03),
            },
            new[]
            {
                new SoundPart(SoundWave.Noise, SoundFilter.Lowpass, 2600, 300, .1, .32, send: .3),
                new SoundPart(SoundWave.Sine, SoundFilter.None, 150, 45, .14, .22, send: .15),
            },
            new[]
            {
                new SoundPart(
                    SoundWave.Noise,
                    SoundFilter.Bandpass,
                    500,
                    2200,
                    .45,
                    .2,
                    q: 2,
                    send: .3
                ),
                new SoundPart(SoundWave.Sine, SoundFilter.None, 110, 40, .2, .22),
            },
            new[]
            {
                new SoundPart(SoundWave.Square, SoundFilter.Lowpass, 90, 40, .28, .11, cutoff: 900),
                new SoundPart(SoundWave.Sawtooth, SoundFilter.None, 5200, 700, .16, .05),
                new SoundPart(
                    SoundWave.Noise,
                    SoundFilter.Highpass,
                    4000,
                    2000,
                    .05,
                    .22,
                    send: .3
                ),
            },
            new[] { new SoundPart(SoundWave.Square, SoundFilter.None, 300, 120, .3, .05) },
            // Received projectile/obstacle burst, source SFX.pop.
            new[]
            {
                new SoundPart(SoundWave.Noise, SoundFilter.Lowpass, 1800, 120, .5, .32, send: .3),
                new SoundPart(SoundWave.Sine, SoundFilter.None, 100, 35, .4, .22),
            },
            // Source boom has four Math.random() delays in [base,base+.05).
            // Fixed midpoint is a documented dry approximation, never source RNG.
            new[]
            {
                new SoundPart(SoundWave.Noise, SoundFilter.Lowpass, 1400, 60, 1.4, .55, send: .5),
                new SoundPart(SoundWave.Sine, SoundFilter.None, 75, 22, 1.1, .42),
                new SoundPart(SoundWave.Noise, SoundFilter.Highpass, 3000, 1500, .05, .15, delay: .125, send: .3),
                new SoundPart(SoundWave.Noise, SoundFilter.Highpass, 3000, 1500, .05, .15, delay: .215, send: .3),
                new SoundPart(SoundWave.Noise, SoundFilter.Highpass, 3000, 1500, .05, .15, delay: .305, send: .3),
                new SoundPart(SoundWave.Noise, SoundFilter.Highpass, 3000, 1500, .05, .15, delay: .395, send: .3),
            },
            new[]
            {
                new SoundPart(SoundWave.Triangle, SoundFilter.None, 660, 660, .1, .1, send: .2),
                new SoundPart(SoundWave.Triangle, SoundFilter.None, 990, 990, .14, .1, delay: .08, send: .2),
            },
        };

        // Deterministic noise is solely for offline repeatability. Browser noise uses
        // a random two-second buffer at random offsets and a separately randomized IR.
        public static float[] RenderDry(CombatSound sound, int rate, uint seed = 0x514233u)
        {
            if (rate < 8000 || rate > 384000)
                throw new ArgumentOutOfRangeException(nameof(rate));
            return RenderParts(Parts[(int)sound], rate, seed);
        }

        public static float[] RenderParts(SoundPart[] parts, int rate, uint seed = 0x514233u)
        {
            if (rate < 8000 || rate > 384000)
                throw new ArgumentOutOfRangeException(nameof(rate));
            double duration = 0;
            foreach (var part in parts)
                duration = Math.Max(duration, part.Delay + part.Seconds);
            var output = new float[(int)Math.Ceiling((duration + .05) * rate)];
            uint rng = seed;
            foreach (var part in parts)
            {
                int begin = (int)Math.Ceiling(part.Delay * rate);
                int length = (int)Math.Ceiling(part.Seconds * rate);
                double phase = 0,
                    low = 0,
                    band = 0;
                for (int i = 0; i < length; i++)
                {
                    double t = i / (double)rate,
                        progress = t / part.Seconds;
                    double f = part.From * Math.Pow(Math.Max(20, part.To) / part.From, progress);
                    double x;
                    if (part.Wave == SoundWave.Noise)
                    {
                        rng ^= rng << 13;
                        rng ^= rng >> 17;
                        rng ^= rng << 5;
                        x = (rng / 4294967295.0) * 2 - 1;
                    }
                    else
                    {
                        // WebAudio phase starts at zero and frequency ramps exponentially.
                        x =
                            part.Wave == SoundWave.Sine ? Math.Sin(phase)
                            : part.Wave == SoundWave.Square ? (phase < Math.PI ? 1 : -1)
                            : part.Wave == SoundWave.Triangle ? 2 / Math.PI * Math.Asin(Math.Sin(phase))
                            : 1 - phase / Math.PI;
                        phase += 2 * Math.PI * f / rate;
                        if (phase >= 2 * Math.PI)
                            phase %= 2 * Math.PI;
                    }
                    if (part.Filter != SoundFilter.None)
                    {
                        double cutoff =
                            part.Wave == SoundWave.Noise
                                ? part.From * Math.Pow(Math.Max(30, part.To) / part.From, progress)
                                : part.Cutoff;
                        // Bounded native filter approximation, not WebAudio's BiquadFilterNode.
                        double a = 1 - Math.Exp(-2 * Math.PI * Math.Min(cutoff, rate * .45) / rate);
                        low += a * (x - low);
                        if (part.Filter == SoundFilter.Lowpass)
                            x = low;
                        else if (part.Filter == SoundFilter.Highpass)
                            x -= low;
                        else
                        {
                            band += a / Math.Max(.1, part.Q) * ((x - low) - band);
                            x = band;
                        }
                    }
                    // WebAudio setValueAtTime(.0001), exp ramp to max(.0002, vol)
                    // in .004s, then exp ramp to .0001 at dur.
                    double peak = Math.Max(.0002, part.Volume);
                    double gain =
                        t < .004
                            ? .0001 * Math.Pow(peak / .0001, t / .004)
                            : peak * Math.Pow(.0001 / peak, (t - .004) / (part.Seconds - .004));
                    output[begin + i] += (float)(x * gain);
                }
            }
            return output;
        }
    }
}
