using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // Source: public/_partB.js nearbyEngineUpd. Only explicit current snapshot flags and
    // known scoped render poses are admitted. All sorting/allocation happens on the main thread.
    public readonly struct NearbyEngineCandidate
    {
        public readonly int Id;
        public readonly V3 Position, Velocity;
        public readonly int? Flags;
        public readonly bool MotionKnown;

        public NearbyEngineCandidate(int id, V3 position, V3 velocity, int? flags, bool motionKnown)
        {
            Id = id;
            Position = position;
            Velocity = velocity;
            Flags = flags;
            MotionKnown = motionKnown;
        }
    }

    public readonly struct NearbyEngineTarget
    {
        public readonly int Id;
        public readonly double DistanceSquared, FrequencyHz, FilterHz, Gain, Pan;

        public NearbyEngineTarget(int id, double distanceSquared, double frequencyHz,
            double filterHz, double gain, double pan)
        {
            Id = id;
            DistanceSquared = distanceSquared;
            FrequencyHz = frequencyHz;
            FilterHz = filterHz;
            Gain = gain;
            Pan = pan;
        }
    }

    public static class NearbyEngineAudioPolicy
    {
        public const int VoiceLimit = 8;
        public const double Range = 220;
        const double RangeSquared = Range * Range;

        static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);
        static bool Finite(V3 v) => Finite(v.X) && Finite(v.Y) && Finite(v.Z);

        // Out array has exactly eight positions; return count. Strict <220 as original.
        // Equal-distance ties use id to make selection deterministic across dictionary order.
        public static int Select(IReadOnlyList<NearbyEngineCandidate> candidates, int localId,
            V3 localPosition, Q4 localRotation, NearbyEngineTarget[] outTargets)
        {
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            if (outTargets == null || outTargets.Length < VoiceLimit)
                throw new ArgumentException("Eight output slots required", nameof(outTargets));
            if (!Finite(localPosition) || !Finite(localRotation.X) || !Finite(localRotation.Y)
                || !Finite(localRotation.Z) || !Finite(localRotation.W)) return 0;
            double norm2 = localRotation.X * localRotation.X + localRotation.Y * localRotation.Y
                + localRotation.Z * localRotation.Z + localRotation.W * localRotation.W;
            if (!Finite(norm2) || norm2 < 1e-12) return 0;
            double inv = 1 / Math.Sqrt(norm2);
            // Rotate into the *local ship's* right-handed frame (same inverse as browser P.q).
            var inverse = new Q4(-localRotation.X * inv, -localRotation.Y * inv,
                -localRotation.Z * inv, localRotation.W * inv);
            int count = 0;
            foreach (var c in candidates)
            {
                int flags = c.Flags.GetValueOrDefault();
                if (!c.MotionKnown || !c.Flags.HasValue || c.Id < 0 || c.Id == localId
                    || (flags & 1) == 0 || (flags & (128 | 4096)) != 0
                    || !Finite(c.Position) || !Finite(c.Velocity)) continue;
                V3 delta = c.Position - localPosition;
                double squared = delta.Dot(delta);
                if (!Finite(squared) || squared >= RangeSquared) continue;
                double speed = c.Velocity.Length;
                if (!Finite(speed)) continue;
                double distance = Math.Sqrt(squared);
                bool boost = (flags & 2) != 0;
                V3 relative = inverse.Rotate(delta);
                double pan = Math.Max(-1, Math.Min(1, relative.X / Math.Max(1, distance)));
                double attenuation = 1 - distance / Range;
                var target = new NearbyEngineTarget(c.Id, squared, 42 + speed * .28 + (boost ? 30 : 0),
                    200 + (boost ? 500 : 100), .028 * attenuation * attenuation, pan);
                int insert = 0;
                while (insert < count && (outTargets[insert].DistanceSquared < squared
                    || outTargets[insert].DistanceSquared == squared && outTargets[insert].Id < c.Id)) insert++;
                if (insert >= VoiceLimit) continue;
                if (count < VoiceLimit) count++;
                for (int i = count - 1; i > insert; i--) outTargets[i] = outTargets[i - 1];
                outTargets[insert] = target;
            }
            return count;
        }
    }

    // Immutable, atomically published to the audio callback. Gain includes the original
    // per-target .028 factor; bus settings are separate so focus mute is instantaneous.
    public sealed class NearbyEngineVoiceState
    {
        public readonly double FrequencyHz, FilterHz, Gain, Pan, BusGain;
        public readonly int Generation;
        public readonly bool Retiring;

        public NearbyEngineVoiceState(double frequencyHz, double filterHz, double gain, double pan,
            double busGain, int generation, bool retiring = false)
        {
            FrequencyHz = frequencyHz;
            FilterHz = filterHz;
            Gain = gain;
            Pan = pan;
            BusGain = busGain;
            Generation = generation;
            Retiring = retiring;
        }
    }

    // Independent mono saw -> lowpass -> gain -> equal-power pan, never the local engine's
    // oscillator. Audio-thread-owned state, no Unity calls, locks, delegates or allocations.
    // PolyBLEP/one-pole are dry approximations of WebAudio saw/BiquadFilterNode.
    public sealed class NearbyEngineDsp
    {
        readonly int rate;
        readonly double pitchDecay, panDecay, activeDecay, retireDecay;
        double phase, pitch = 42, filter = 300, gain, pan, low;
        int generation = int.MinValue;

        public NearbyEngineDsp(int sampleRate)
        {
            if (sampleRate < 8000 || sampleRate > 384000)
                throw new ArgumentOutOfRangeException(nameof(sampleRate));
            rate = sampleRate;
            pitchDecay = Math.Exp(-1.0 / (.1 * rate));
            panDecay = pitchDecay;
            activeDecay = Math.Exp(-1.0 / (.08 * rate));
            retireDecay = Math.Exp(-1.0 / (.025 * rate));
        }

        static double Saw(double phase, double step)
        {
            double sample = 2 * phase - 1;
            if (phase < step)
            {
                double t = phase / step;
                sample -= t + t - t * t - 1;
            }
            else if (phase > 1 - step)
            {
                double t = (phase - 1) / step;
                sample -= t * t + t + t + 1;
            }
            return sample;
        }

        public void Render(float[] data, int channels, NearbyEngineVoiceState state)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (channels <= 0) throw new ArgumentOutOfRangeException(nameof(channels));
            if (state == null) { Array.Clear(data, 0, data.Length); return; }
            if (generation != state.Generation)
            {
                phase = low = gain = pan = 0;
                pitch = 42;
                filter = 300;
                generation = state.Generation;
            }
            double hz = Math.Max(20, Math.Min(rate * .45, state.FrequencyHz));
            double cutoff = Math.Max(20, Math.Min(rate * .45, state.FilterHz));
            double targetGain = Math.Max(0, Math.Min(1, state.Gain));
            double targetPan = Math.Max(-1, Math.Min(1, state.Pan));
            double bus = Math.Max(0, Math.Min(1, state.BusGain));
            double decay = state.Retiring ? retireDecay : activeDecay;
            double alpha = 1 - Math.Exp(-2 * Math.PI * filter / rate);
            double left = Math.Cos((pan + 1) * Math.PI * .25);
            double right = Math.Sin((pan + 1) * Math.PI * .25);
            for (int frame = 0; frame < data.Length / channels; frame++)
            {
                pitch = hz + (pitch - hz) * pitchDecay;
                filter = cutoff + (filter - cutoff) * pitchDecay;
                gain = targetGain + (gain - targetGain) * decay;
                pan = targetPan + (pan - targetPan) * panDecay;
                double step = pitch / rate;
                double wave = Saw(phase, step);
                phase += step;
                if (phase >= 1) phase -= 1; // pitch is clamped below Nyquist
                // Recompute smooth filter/pan coefficients per small block, not trig/exp
                // for every sample on eight audio-thread voices.
                if ((frame & 63) == 0)
                {
                    alpha = 1 - Math.Exp(-2 * Math.PI * filter / rate);
                    double angle = (pan + 1) * Math.PI * .25;
                    left = Math.Cos(angle);
                    right = Math.Sin(angle);
                }
                // One-pole lowpass; the WebAudio Q=1dB biquad is not claimed equivalent.
                low += (wave - low) * alpha;
                double sample = low * gain * bus;
                if (channels == 1) data[frame] = (float)sample;
                else
                {
                    int i = frame * channels;
                    data[i] = (float)(sample * left);
                    data[i + 1] = (float)(sample * right);
                    for (int ch = 2; ch < channels; ch++) data[i + ch] = 0;
                }
            }
            // Invalid channel tails must not retain recycled buffer contents.
            for (int i = data.Length / channels * channels; i < data.Length; i++) data[i] = 0;
        }
    }
}
