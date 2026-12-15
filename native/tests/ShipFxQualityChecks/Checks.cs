using System;
using Qub3.UnityClient;

static class Checks
{
    static void Need(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Main()
    {
        foreach (NativeVisualQuality quality in new[] { NativeVisualQuality.Low,
            NativeVisualQuality.Medium, NativeVisualQuality.High, NativeVisualQuality.Ultra })
        foreach (bool engineOff in new[] { false, true })
        foreach (bool cloaked in new[] { false, true })
        foreach (bool typedThrottle in new[] { false, true })
        {
            bool emission = ShipFxRules.EmissionVisible(engineOff, cloaked);
            bool trail = emission && ShipFxRules.TrailVisible(quality);
            bool flame = emission && typedThrottle;
            Need(trail == (quality != NativeVisualQuality.Low && !engineOff && !cloaked),
                "source historical trail policy");
            Need(flame == (!engineOff && !cloaked && typedThrottle),
                "source engine stays quality-independent; unknown remote throttle never inferred");
            Need(ShipFxRules.EngineQualityScale(quality) == (quality == NativeVisualQuality.Low ? .7 : 1),
                "source 0.7 low engine scale, 1 otherwise");
        }
        NativeVisualQuality last = default;
        bool valid = false;
        Need(ShipFxRules.QualityChanged(ref last, ref valid, NativeVisualQuality.Ultra), "first slot primes");
        Need(!ShipFxRules.QualityChanged(ref last, ref valid, NativeVisualQuality.Ultra), "steady ultra retains wake");
        Need(ShipFxRules.QualityChanged(ref last, ref valid, NativeVisualQuality.High), "ultra to high clears wake");
        Need(!ShipFxRules.QualityChanged(ref last, ref valid, NativeVisualQuality.High), "steady high retains wake");
        Need(ShipFxRules.QualityChanged(ref last, ref valid, NativeVisualQuality.Low), "high to low clears wake");
        Need(!ShipFxRules.TrailVisible(last), "low keeps trail hidden while engine still emits");
        Need(!ShipFxRules.QualityChanged(ref last, ref valid, NativeVisualQuality.Low), "steady low does not reset");
        Need(ShipFxRules.QualityChanged(ref last, ref valid, NativeVisualQuality.Medium), "low to medium reprimes wake");
        Need(ShipFxRules.TrailVisible(last), "medium restores historical trail");
        Need(ShipFxRules.QualityChanged(ref last, ref valid, NativeVisualQuality.Ultra), "medium to ultra reprimes wake");
        Need(ShipFxRules.TrailVisible(last), "ultra keeps trail visible");
        valid = false; // actor/spawn/geometry replacement
        Need(ShipFxRules.QualityChanged(ref last, ref valid, NativeVisualQuality.Ultra), "recycled slot reprimes");
        Console.WriteLine("PASS ship FX quality 4x2x2x2 matrix, transitions and scope reset");
    }
}
