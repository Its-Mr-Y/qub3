namespace Qub3.UnityClient
{
    // Source _partA.js PRESETS: low/medium enable dynRes, high/ultra disable dynRes.
    public static class NativeGraphicsPresets
    {
        public static void Apply(NativeSettings settings, NativeGraphicsPreset preset)
        {
            switch (preset)
            {
                case NativeGraphicsPreset.Low:
                case NativeGraphicsPreset.Medium:
                case NativeGraphicsPreset.High:
                case NativeGraphicsPreset.Ultra:
                case NativeGraphicsPreset.Cinematic:
                    settings.FrameCap = preset == NativeGraphicsPreset.Low ? 60 : 0;
                    settings.RenderScale = preset == NativeGraphicsPreset.Low ? .7f
                        : preset == NativeGraphicsPreset.Medium ? .9f : 1f;
                    settings.VisualQuality = (NativeVisualQuality)((int)preset - 1);
                    settings.VisualAntiAliasing = preset >= NativeGraphicsPreset.High;
                    settings.DynamicResolution = preset < NativeGraphicsPreset.High;
                    settings.VisualSsr = preset >= NativeGraphicsPreset.Ultra;
                    settings.VisualSsao = preset >= NativeGraphicsPreset.High;
                    settings.VisualGodRays = preset >= NativeGraphicsPreset.Ultra;
                    settings.VisualLensFx = preset >= NativeGraphicsPreset.Ultra;
                    if (preset >= NativeGraphicsPreset.Ultra)
                    {
                        settings.EnhancedGraphics = true;
                        settings.VisualBloom = true;
                        settings.VisualShadows = true;
                        settings.VisualAtmosphere = true;
                        settings.VisualMaterials = true;
                        settings.VisualDetail = true;
                        settings.VisualCombat = true;
                    }
                    settings.GraphicsPreset = preset;
                    settings.PresetChoiceMade = true;
                    break;
                default:
                    // Custom is a label, not an action that silently changes graphics.
                    settings.GraphicsPreset = NativeGraphicsPreset.Custom;
                    break;
            }
        }

        public static NativeGraphicsPreset Next(NativeGraphicsPreset current, int direction)
        {
            if (current == NativeGraphicsPreset.Custom)
                return direction < 0 ? NativeGraphicsPreset.Cinematic : NativeGraphicsPreset.Low;
            int tier = (int)current + (direction < 0 ? -1 : 1);
            return (NativeGraphicsPreset)(tier < 1 ? 5 : tier > 5 ? 1 : tier);
        }
    }
}
