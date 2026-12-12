#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Threading;
using Qub3.Native.AudioPreview;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Attach to EACH combat-only AudioSource child, not to the app, listener, engine or music.
    // Developer probe only; Unity invokes this filter on the audio thread for actual source blocks.
    // OnAudioFilterRead does not establish post-volume/mixer gain or speaker PCM.
    public sealed class CombatVoicePcmTap : MonoBehaviour
    {
        sealed class Meter
        {
            internal long arms,
                starts,
                blocks,
                samples,
                live,
                invalid,
                sumAbsMicro;
        }

        readonly Meter ownLaser = new Meter(),
            ownKinetic = new Meter();
        Meter active; // immutable reference publication; only main thread arms/disarms
        long totalArms;

        // Call from validated *successful* combat Play after Stop/clip/volume setup,
        // before source.Play(). Do not infer own from an unknown positional sample.
        public void Arm(CombatSound kind, bool ownAccepted)
        {
            Meter next =
                ownAccepted && kind == CombatSound.Laser ? ownLaser
                : ownAccepted && kind == CombatSound.Kinetic ? ownKinetic
                : null;
            Interlocked.Increment(ref totalArms);
            if (next != null)
                Interlocked.Increment(ref next.arms);
            Volatile.Write(ref active, next);
        }

        // Call immediately AFTER AudioSource.Play() on the game thread. A start is not
        // a callback: acceptance additionally requires nonzero real callback blocks.
        public void MarkStarted()
        {
            Meter m = Volatile.Read(ref active);
            if (m != null)
                Interlocked.Increment(ref m.starts);
        }

        public void Disarm() => Volatile.Write(ref active, null);

        void OnAudioFilterRead(float[] data, int channels)
        {
            Meter m = Volatile.Read(ref active);
            if (m == null || data == null || channels <= 0)
                return;
            long live = 0,
                invalid = 0,
                sum = 0;
            // One channel per frame; count real, interleaved input without changing data.
            for (int i = 0; i < data.Length; i += channels)
            {
                float value = data[i];
                if (float.IsNaN(value) || float.IsInfinity(value))
                {
                    invalid++;
                    continue;
                }
                double a = Math.Abs((double)value);
                if (a > .0000001)
                    live++;
                sum += (long)(Math.Min(a, 1.0) * 1000000.0);
            }
            Interlocked.Add(ref m.samples, data.Length / channels);
            Interlocked.Add(ref m.live, live);
            Interlocked.Add(ref m.invalid, invalid);
            Interlocked.Add(ref m.sumAbsMicro, sum);
            Interlocked.Increment(ref m.blocks); // publish completed callback last
        }

        // An own recording is attributable only when it is this source's FIRST Play
        // since probe attachment. No old reused voice can bleed into its tag.
        public long TotalArms => Interlocked.Read(ref totalArms);

        public CombatPcmReading ReadLaser() => Read(ownLaser);

        public CombatPcmReading ReadKinetic() => Read(ownKinetic);

        static CombatPcmReading Read(Meter m) =>
            new CombatPcmReading(
                Interlocked.Read(ref m.arms),
                Interlocked.Read(ref m.starts),
                Interlocked.Read(ref m.blocks),
                Interlocked.Read(ref m.samples),
                Interlocked.Read(ref m.live),
                Interlocked.Read(ref m.invalid),
                Interlocked.Read(ref m.sumAbsMicro)
            );
    }

    public readonly struct CombatPcmReading
    {
        public readonly long Arms,
            Starts,
            Blocks,
            Samples,
            Live,
            Invalid,
            AbsMicro;

        public CombatPcmReading(
            long arms,
            long starts,
            long blocks,
            long samples,
            long live,
            long invalid,
            long absMicro
        )
        {
            Arms = arms;
            Starts = starts;
            Blocks = blocks;
            Samples = samples;
            Live = live;
            Invalid = invalid;
            AbsMicro = absMicro;
        }

        public static CombatPcmReading operator +(CombatPcmReading a, CombatPcmReading b) =>
            new CombatPcmReading(
                a.Arms + b.Arms,
                a.Starts + b.Starts,
                a.Blocks + b.Blocks,
                a.Samples + b.Samples,
                a.Live + b.Live,
                a.Invalid + b.Invalid,
                a.AbsMicro + b.AbsMicro
            );

        public double MeanAbsolute => Samples == 0 ? 0 : AbsMicro / (1000000.0 * Samples);
    }
}
#endif
