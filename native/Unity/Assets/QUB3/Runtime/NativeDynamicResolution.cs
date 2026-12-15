using System;

namespace Qub3.UnityClient
{
    // Port of browser _partC.js dynRes. Pure policy (no Unity types): feed it the raw
    // UNSCALED frame time in ms once per real-flight frame. It accumulates for one
    // second, then steps factor K down by .1 when the average frame time exceeds 1.2x
    // target, or up by .05 when below 1.05x, clamped to [.6, 1]. target =
    // max(1000/fpsCap if capped, best); best decays 2% + .01 ms after every window.
    // Effective scale = configured fixed scale x K (can reach .5 x .6 = .3).
    public sealed class NativeDynamicResolution
    {
        public const float MinFactor = .6f, DownStep = .1f, UpStep = .05f, WindowMs = 1000f;
        public float K { get; private set; } = 1f;
        double acc, windowMs, best = 1e9;
        int n;
        bool wasRunning;

        public static float Effective(float fixedScale, float k) => fixedScale * k;

        public void Reset()
        {
            K = 1f; acc = windowMs = 0; n = 0; best = 1e9; wasRunning = false;
        }

        // Returns true when K changed (caller must re-size the render target).
        public bool Update(bool enabled, bool inFlight, float rawMs, int fpsCap)
        {
            if (!enabled || !inFlight)
            {
                bool changed = K != 1f;
                Reset();
                return changed;
            }
            if (!wasRunning) { wasRunning = true; return false; } // first flight frame is load/resume noise
            if (float.IsNaN(rawMs) || float.IsInfinity(rawMs) || rawMs <= 0f) return false;
            acc += rawMs; n++;
            best = Math.Min(best, rawMs);
            windowMs += rawMs;
            if (windowMs < WindowMs) return false;
            double avg = acc / n,
                target = Math.Max(fpsCap > 0 ? 1000.0 / fpsCap : 0, best);
            float k = K;
            if (avg > target * 1.2 && k > MinFactor) k = Math.Max(MinFactor, k - DownStep);
            else if (avg < target * 1.05 && k < 1f) k = Math.Min(1f, k + UpStep);
            acc = windowMs = 0; n = 0;
            best = Math.Min(1e9, best * 1.02 + .01);
            if (k == K) return false;
            K = k;
            return true;
        }
    }
}
