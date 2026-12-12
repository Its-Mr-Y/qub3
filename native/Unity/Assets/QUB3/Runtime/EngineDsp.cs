using System;

namespace Qub3.UnityClient
{
    // Local player's two sawtooth oscillators -> WebAudio-style lowpass -> gain -> ENGB -> BUS.
    // Instances are owned exclusively by the audio thread. Parameters are immutable snapshots.
    public sealed class EngineParameters
    {
        public readonly double Speed,
            Master,
            EngineVolume;
        public readonly bool Alive,
            EngineOff,
            Match,
            Boosting,
            BusMuted;
        public readonly int Generation;

        public EngineParameters(
            double speed,
            bool alive,
            bool engineOff,
            bool match,
            bool boosting,
            double master,
            double engineVolume,
            int generation,
            bool busMuted = false
        )
        {
            Speed = Safe(speed, 0, 10000);
            Alive = alive;
            EngineOff = engineOff;
            Match = match;
            Boosting = boosting;
            BusMuted = busMuted;
            Master = Safe(master, 0, 1);
            EngineVolume = Safe(engineVolume, 0, 1);
            Generation = generation;
        }

        static double Safe(double value, double lo, double hi)
        {
            return double.IsNaN(value) || double.IsInfinity(value)
                ? lo
                : Math.Max(lo, Math.Min(hi, value));
        }

        // Unsmoothed source setTargetAtTime targets. Source: public/_partB.js engineUpd().
        public double OscillatorAHz
        {
            get { return 40 + (Alive ? Speed : 0) * .35 + (Boosting ? 25 : 0); }
        }
        public double OscillatorBHz
        {
            get { return OscillatorAHz + .7; }
        }
        public double FilterHz
        {
            get { return 220 + (Alive ? Speed : 0) * 5 + (Boosting ? 500 : 0); }
        }
        public double Gain
        {
            get { return Alive && !EngineOff && Match ? .045 : 0; }
        }
        public double BusGain
        {
            get { return BusMuted ? 0 : Master * EngineVolume; }
        }
    }

    public sealed class EngineDsp
    {
        readonly int rate;
        double phaseA,
            phaseB,
            freqA,
            freqB,
            cutoff,
            gain;
        double b0,
            b1,
            b2,
            a1,
            a2,
            z1,
            z2;
        int generation = int.MinValue;

        // One-pole AudioParam setTargetAtTime: y[n] = target + (y[n-1]-target)*exp(-1/(tau*rate)).
        readonly double pitchDecay,
            gainDecay;

        public EngineDsp(int sampleRate)
        {
            if (sampleRate < 8000 || sampleRate > 384000)
                throw new ArgumentOutOfRangeException(nameof(sampleRate));
            rate = sampleRate;
            pitchDecay = Math.Exp(-1.0 / (.1 * rate));
            gainDecay = Math.Exp(-1.0 / (.15 * rate));
            Reset();
        }

        // Only call from the audio thread. No buffers, noise generators or allocations are retained.
        public void Reset()
        {
            phaseA = phaseB = 0;
            freqA = 48;
            freqB = 48.7;
            cutoff = 300;
            gain = 0;
            z1 = z2 = 0;
            Coefficients();
        }

        void Coefficients()
        {
            // WebAudio lowpass BiquadFilterNode, default Q=1. RBJ bilinear coefficients.
            // Bound frequencies to Nyquist for device formats below the browser's sample rate.
            double w = 2 * Math.PI * Math.Min(cutoff, rate * .49) / rate;
            // Web Audio 1.1 BiquadFilterNode lowpass/highpass Q uses dB, not linear Q.
            // alpha_QdB = sin(w0) / (2 * 10^(Q/20)); the node default is Q=1 dB.
            double cos = Math.Cos(w),
                alpha = Math.Sin(w) / (2 * 1.1220184543019633);
            double norm = 1 / (1 + alpha);
            b0 = (1 - cos) * .5 * norm;
            b1 = (1 - cos) * norm;
            b2 = b0;
            a1 = -2 * cos * norm;
            a2 = (1 - alpha) * norm;
        }

        // PolyBLEP limits aliasing relative to a naive saw; WebAudio's bandlimited saw differs.
        static double Saw(double phase, double step)
        {
            double v = 2 * phase - 1;
            if (phase < step)
            {
                double t = phase / step;
                v -= t + t - t * t - 1;
            }
            else if (phase > 1 - step)
            {
                double t = (phase - 1) / step;
                v -= t * t + t + t + 1;
            }
            return v;
        }

        public void Render(float[] data, int channels, EngineParameters p)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            if (p == null)
                throw new ArgumentNullException(nameof(p));
            if (channels < 1 || data.Length % channels != 0)
                throw new ArgumentOutOfRangeException(nameof(channels));
            if (generation != p.Generation)
            {
                Reset();
                generation = p.Generation;
            }
            double targetA = p.OscillatorAHz,
                targetB = p.OscillatorBHz;
            double targetCutoff = p.FilterHz,
                targetGain = p.Gain;
            double bus = p.BusGain;
            for (int i = 0; i < data.Length; i += channels)
            {
                freqA = targetA + (freqA - targetA) * pitchDecay;
                freqB = targetB + (freqB - targetB) * pitchDecay;
                cutoff = targetCutoff + (cutoff - targetCutoff) * pitchDecay;
                gain = targetGain + (gain - targetGain) * gainDecay;
                Coefficients();
                double stepA = Math.Min(freqA / rate, .49),
                    stepB = Math.Min(freqB / rate, .49);
                double x = Saw(phaseA, stepA) + Saw(phaseB, stepB);
                phaseA += stepA;
                if (phaseA >= 1)
                    phaseA -= 1;
                phaseB += stepB;
                if (phaseB >= 1)
                    phaseB -= 1;
                double y = b0 * x + z1;
                z1 = b1 * x - a1 * y + z2;
                z2 = b2 * x - a2 * y;
                // Hard cap is a safety measure on this engine bus only, not WebAudio's shared
                // threshold -14 dB / ratio 4 dynamics compressor (which also receives SFX).
                double sample = Math.Max(-1, Math.Min(1, y * gain * bus));
                for (int c = 0; c < channels; c++)
                    data[i + c] = (float)sample;
            }
        }
    }
}
