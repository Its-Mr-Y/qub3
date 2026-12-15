using System;

namespace Qub3.UnityClient
{
    // Source _visuals.js: bloom is an independent feature under enhanced WebGL mode;
    // the quality preset affects drawing resolution but not the bloom kernel/strength.
    public static class SelectiveBloomPolicy
    {
        public const float Strength = .32f;
        public const float Center = .227027f;
        public const float Near = .316216f;
        public const float Far = .070270f;
        public const float NearOffset = 1.384615f;
        public const float FarOffset = 3.230769f;

        public static bool Active(bool enhanced, bool bloomFeature, bool supported) =>
            enhanced && bloomFeature && supported;

        // Request a depth prepass only for an enabled, populated candidate. Removing
        // another component's Camera.depthTextureMode flag is not safe; the camera
        // owner releases the bit with the camera at teardown.
        public static bool NeedsSceneDepth(bool enhanced, bool bloomFeature, bool supported, int sources) =>
            Active(enhanced, bloomFeature, supported) && sources > 0;

        public static void MaskSize(int width, int height, out int maskWidth, out int maskHeight)
        {
            if (width < 1 || height < 1)
            {
                maskWidth = maskHeight = 0;
                return;
            }
            double k = Math.Min(.5, Math.Min(960.0 / width, 600.0 / height));
            maskWidth = Math.Max(1, (int)Math.Floor(width * k + .5));
            maskHeight = Math.Max(1, (int)Math.Floor(height * k + .5));
        }
    }
}
