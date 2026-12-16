using System;

namespace Qub3.UnityClient
{
    // Client-only preferences. No identity, session, gameplay outcomes or network messages.
    // Store implementations must never accept keys outside this allowlist.
    public interface ISettingsStore
    {
        string Read(string key);
        void Write(string key, string value);
    }

    public enum NativeVisualQuality { Low, Medium, High, Ultra, Cinematic }
    public enum NativeGraphicsPreset { Custom, Low, Medium, High, Ultra, Cinematic }
    public enum NativeUiThemePreset
    {
        Synthwave = 0,
        CyberCyan = 1,
        SolarSunset = 2,
        EmeraldGrid = 3,
        CrimsonVoid = 4,
        Custom = 5,
        ArcticFrost = 6,
        RoyalGold = 7,
        NebulaViolet = 8,
        StealthCarbon = 9,
    }

    public sealed class NativeSettings
    {
        public const string Prefix = "qub3.native.settings.";
        public const string AudioPrefix = "qub3.native.soundtrack.";
        public const string VisualPrefix = "qub3.native.visuals.";
        public static readonly int[] FrameCaps = { 0, 30, 60, 120, 144, 165, 240 };
        public static readonly int[] UiScales = { 75, 85, 100, 115, 125, 150 };
        public static readonly float[] RenderScaleSteps = { 0.50f, 0.60f, 0.70f, 0.80f, 0.90f, 1.00f, 1.25f, 1.50f };
        // 0 = Windowed, 1 = Borderless Fullscreen (FullScreenWindow), 2 = Exclusive Fullscreen
        public int WindowMode = 1;
        public static string WindowModeLabel(int mode) =>
            mode <= 0 ? "Windowed" : mode == 1 ? "Borderless Fullscreen" : "Exclusive Fullscreen";

        public bool Fullscreen = true,
            Vsync = true,
            Cockpit,
            BackgroundMute = true,
            Vibration = true,
            VisualBloom = true,
            ReducedCameraMotion = false,
            DynamicResolution = false,
            VisualShadows = true,
            VisualAtmosphere = true,
            VisualMaterials = true,
            VisualDetail = true,
            VisualCombat = true,
            VisualAntiAliasing = true,
            VisualSsr = true,
            VisualSsao = true,
            VisualGodRays = true,
            VisualLensFx = true,
            EnhancedGraphics = true;
        public NativeVisualQuality VisualQuality = NativeVisualQuality.Ultra;
        public NativeGraphicsPreset GraphicsPreset = NativeGraphicsPreset.Custom;
        // Legacy installations do not acquire preset keys when changing unrelated settings.
        public bool PresetChoiceMade;
        public bool ResolutionChoiceMade;
        public int ResolutionWidth = 0,
            ResolutionHeight = 0;
        public bool UiScaleChoiceMade;
        public int UiScalePercent = 100;
        public float UiScale => SafeUiScalePercent(UiScalePercent) / 100f;
        public bool ThemeChoiceMade;
        public NativeUiThemePreset ThemePreset = NativeUiThemePreset.CyberCyan;
        public int ThemeAccentHue = 194,
            ThemeAccentSat = 72,
            ThemeSecondaryHue = 160,
            ThemeSurfaceHue = 212,
            ThemeSurfaceTone = 1,
            ThemeDangerHue = 355;
        public int FrameCap = 0,
            Fov = 70;
        public float RenderScale = 1f,
            Master = .8f,
            Music = .65f,
            Engine = 1f,
            Sfx = 1f;

        static bool ReadBool(ISettingsStore store, string key, bool fallback)
        {
            string raw = store.Read(key);
            if (raw == "1")
                return true;
            if (raw == "0")
                return false;
            return fallback;
        }

        static NativeVisualQuality ReadQuality(ISettingsStore store, string key)
        {
            switch (store.Read(key))
            {
                case "low": return NativeVisualQuality.Low;
                case "medium": return NativeVisualQuality.Medium;
                case "high": return NativeVisualQuality.High;
                case "ultra": return NativeVisualQuality.Ultra;
                case "cinematic": return NativeVisualQuality.Cinematic;
                default: return NativeVisualQuality.Ultra;
            }
        }

        static NativeGraphicsPreset ReadPreset(ISettingsStore store)
        {
            switch (store.Read(VisualPrefix + "graphicsPreset"))
            {
                case "low": return NativeGraphicsPreset.Low;
                case "medium": return NativeGraphicsPreset.Medium;
                case "high": return NativeGraphicsPreset.High;
                case "ultra": return NativeGraphicsPreset.Ultra;
                case "cinematic": return NativeGraphicsPreset.Cinematic;
                default: return NativeGraphicsPreset.Custom;
            }
        }

        static NativeUiThemePreset ReadThemePreset(ISettingsStore store)
        {
            switch (store.Read(Prefix + "themePreset"))
            {
                case "synthwave": return NativeUiThemePreset.Synthwave;
                case "cybercyan": return NativeUiThemePreset.CyberCyan;
                case "solarsunset": return NativeUiThemePreset.SolarSunset;
                case "emeraldgrid": return NativeUiThemePreset.EmeraldGrid;
                case "crimsonvoid": return NativeUiThemePreset.CrimsonVoid;
                case "arcticfrost": return NativeUiThemePreset.ArcticFrost;
                case "royalgold": return NativeUiThemePreset.RoyalGold;
                case "nebulaviolet": return NativeUiThemePreset.NebulaViolet;
                case "stealthcarbon": return NativeUiThemePreset.StealthCarbon;
                case "custom": return NativeUiThemePreset.Custom;
                default: return NativeUiThemePreset.CyberCyan;
            }
        }

        public static string ThemePresetLabel(NativeUiThemePreset preset)
        {
            switch (preset)
            {
                case NativeUiThemePreset.CyberCyan: return "Cyber Cyan";
                case NativeUiThemePreset.Synthwave: return "Dark Synthwave";
                case NativeUiThemePreset.SolarSunset: return "Solar Sunset";
                case NativeUiThemePreset.EmeraldGrid: return "Emerald Grid";
                case NativeUiThemePreset.CrimsonVoid: return "Crimson Void";
                case NativeUiThemePreset.ArcticFrost: return "Arctic Frost";
                case NativeUiThemePreset.RoyalGold: return "Royal Gold";
                case NativeUiThemePreset.NebulaViolet: return "Nebula Violet";
                case NativeUiThemePreset.StealthCarbon: return "Stealth Carbon";
                case NativeUiThemePreset.Custom: return "Custom";
                default: return "Cyber Cyan";
            }
        }

        public static string ThemeSurfaceToneLabel(int tone) =>
            tone <= 0 ? "Deep" : tone == 1 ? "Dark" : "Twilight";

        public void ApplyThemePreset(NativeUiThemePreset preset)
        {
            ThemePreset = preset;
            ThemeChoiceMade = true;
            switch (preset)
            {
                case NativeUiThemePreset.Synthwave:
                    ThemeAccentHue = 324; ThemeAccentSat = 70; ThemeSecondaryHue = 185; ThemeSurfaceHue = 260; ThemeSurfaceTone = 1; ThemeDangerHue = 349;
                    break;
                case NativeUiThemePreset.CyberCyan:
                    ThemeAccentHue = 194; ThemeAccentSat = 72; ThemeSecondaryHue = 160; ThemeSurfaceHue = 212; ThemeSurfaceTone = 1; ThemeDangerHue = 355;
                    break;
                case NativeUiThemePreset.SolarSunset:
                    ThemeAccentHue = 28; ThemeAccentSat = 82; ThemeSecondaryHue = 46; ThemeSurfaceHue = 286; ThemeSurfaceTone = 1; ThemeDangerHue = 352;
                    break;
                case NativeUiThemePreset.EmeraldGrid:
                    ThemeAccentHue = 152; ThemeAccentSat = 72; ThemeSecondaryHue = 188; ThemeSurfaceHue = 196; ThemeSurfaceTone = 1; ThemeDangerHue = 350;
                    break;
                case NativeUiThemePreset.CrimsonVoid:
                    ThemeAccentHue = 348; ThemeAccentSat = 80; ThemeSecondaryHue = 32; ThemeSurfaceHue = 336; ThemeSurfaceTone = 0; ThemeDangerHue = 8;
                    break;
                case NativeUiThemePreset.ArcticFrost:
                    ThemeAccentHue = 204; ThemeAccentSat = 58; ThemeSecondaryHue = 190; ThemeSurfaceHue = 216; ThemeSurfaceTone = 2; ThemeDangerHue = 352;
                    break;
                case NativeUiThemePreset.RoyalGold:
                    ThemeAccentHue = 43; ThemeAccentSat = 78; ThemeSecondaryHue = 198; ThemeSurfaceHue = 240; ThemeSurfaceTone = 0; ThemeDangerHue = 354;
                    break;
                case NativeUiThemePreset.NebulaViolet:
                    ThemeAccentHue = 272; ThemeAccentSat = 74; ThemeSecondaryHue = 212; ThemeSurfaceHue = 258; ThemeSurfaceTone = 1; ThemeDangerHue = 346;
                    break;
                case NativeUiThemePreset.StealthCarbon:
                    ThemeAccentHue = 186; ThemeAccentSat = 42; ThemeSecondaryHue = 200; ThemeSurfaceHue = 215; ThemeSurfaceTone = 0; ThemeDangerHue = 356;
                    break;
            }
            Clamp();
        }

        public void ResetTheme()
        {
            ApplyThemePreset(NativeUiThemePreset.CyberCyan);
        }

        static int ReadInt(ISettingsStore store, string key, int fallback)
        {
            return int.TryParse(
                store.Read(key),
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,
                out int value
            )
                ? value
                : fallback;
        }

        static float ReadFloat(ISettingsStore store, string key, float fallback)
        {
            return
                float.TryParse(
                    store.Read(key),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out float value
                )
                && !float.IsNaN(value)
                && !float.IsInfinity(value)
                ? value
                : fallback;
        }

        public static int SafeCap(int cap)
        {
            foreach (int value in FrameCaps)
                if (value == cap)
                    return cap;
            return 0;
        }

        public static int SafeUiScalePercent(int percent)
        {
            if (percent <= 0) return 100;
            int best = 100;
            int bestDiff = int.MaxValue;
            for (int i = 0; i < UiScales.Length; i++)
            {
                int diff = Math.Abs(UiScales[i] - percent);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = UiScales[i];
                }
            }
            return best;
        }

        static void ReadResolution(ISettingsStore store, out int width, out int height)
        {
            width = 0;
            height = 0;
            string raw = store.Read(Prefix + "resolution");
            if (string.IsNullOrWhiteSpace(raw) || string.Equals(raw.Trim(), "auto", StringComparison.OrdinalIgnoreCase))
                return;
            int sep = raw.IndexOf('x');
            if (sep <= 0) sep = raw.IndexOf('X');
            if (sep <= 0 || sep >= raw.Length - 1) return;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (int.TryParse(raw.Substring(0, sep), System.Globalization.NumberStyles.Integer, inv, out int w)
                && int.TryParse(raw.Substring(sep + 1), System.Globalization.NumberStyles.Integer, inv, out int h)
                && w >= 640 && h >= 480 && w <= 16384 && h <= 16384)
            {
                width = w;
                height = h;
            }
        }

        public static string FormatResolution(int width, int height) =>
            width >= 640 && height >= 480
                ? width.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + "x"
                    + height.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : "auto";

        public void Clamp()
        {
            if (WindowMode < 0 || WindowMode > 2) WindowMode = Fullscreen ? 1 : 0;
            Fullscreen = WindowMode != 0;
            if (ResolutionWidth < 640 || ResolutionHeight < 480 || ResolutionWidth > 16384 || ResolutionHeight > 16384)
            {
                ResolutionWidth = 0;
                ResolutionHeight = 0;
            }
            if (VisualQuality < NativeVisualQuality.Low || VisualQuality > NativeVisualQuality.Cinematic)
                VisualQuality = NativeVisualQuality.Ultra;
            if (GraphicsPreset < NativeGraphicsPreset.Custom || GraphicsPreset > NativeGraphicsPreset.Cinematic)
                GraphicsPreset = NativeGraphicsPreset.Custom;
            if (ThemePreset < NativeUiThemePreset.Synthwave || ThemePreset > NativeUiThemePreset.StealthCarbon)
                ThemePreset = NativeUiThemePreset.CyberCyan;
            ThemeAccentHue = ((ThemeAccentHue % 360) + 360) % 360;
            ThemeAccentSat = Math.Max(40, Math.Min(100, ThemeAccentSat));
            ThemeSecondaryHue = ((ThemeSecondaryHue % 360) + 360) % 360;
            ThemeSurfaceHue = ((ThemeSurfaceHue % 360) + 360) % 360;
            ThemeSurfaceTone = Math.Max(0, Math.Min(2, ThemeSurfaceTone));
            ThemeDangerHue = ((ThemeDangerHue % 360) + 360) % 360;
            FrameCap = SafeCap(FrameCap);
            UiScalePercent = SafeUiScalePercent(UiScalePercent);
            Fov = Math.Max(60, Math.Min(100, Fov));
            RenderScale = SafeRenderScale(RenderScale);
            Master = Finite01(Master, .8f);
            Music = Finite01(Music, .65f);
            Engine = Finite01(Engine, 1f);
            Sfx = Finite01(Sfx, 1f);
        }

        public static float SafeRenderScale(float value) =>
            float.IsNaN(value) || float.IsInfinity(value) ? 1f : Math.Max(.5f, Math.Min(1.5f, value));

        static float Finite01(float value, float fallback) =>
            float.IsNaN(value) || float.IsInfinity(value)
                ? fallback
                : Math.Max(0, Math.Min(1, value));

        bool MatchesPreset()
        {
            if (GraphicsPreset == NativeGraphicsPreset.Custom) return true;
            return VisualQuality == (NativeVisualQuality)((int)GraphicsPreset - 1)
                && FrameCap == (GraphicsPreset == NativeGraphicsPreset.Low ? 60 : 0)
                && Math.Abs(RenderScale - (GraphicsPreset == NativeGraphicsPreset.Low ? .7f
                    : GraphicsPreset == NativeGraphicsPreset.Medium ? .9f : 1f)) < .0001f
                && VisualAntiAliasing == (GraphicsPreset >= NativeGraphicsPreset.High)
                && DynamicResolution == (GraphicsPreset < NativeGraphicsPreset.High)
                && VisualSsr == (GraphicsPreset >= NativeGraphicsPreset.Ultra)
                && VisualSsao == (GraphicsPreset >= NativeGraphicsPreset.High)
                && VisualGodRays == (GraphicsPreset >= NativeGraphicsPreset.Ultra)
                && VisualLensFx == (GraphicsPreset >= NativeGraphicsPreset.Ultra);
        }

        public static NativeSettings Load(ISettingsStore store)
        {
            ReadResolution(store, out int resW, out int resH);
            var loadedQuality = ReadQuality(store, Prefix + "quality");
            bool legacyFs = ReadBool(store, Prefix + "fullscreen", true);
            string wmRaw = store.Read(Prefix + "windowMode");
            int wm = wmRaw == "windowed" ? 0 : wmRaw == "borderless" ? 1 : wmRaw == "exclusive" ? 2 : (legacyFs ? 1 : 0);
            var s = new NativeSettings
            {
                WindowMode = wm,
                Fullscreen = wm != 0,
                ResolutionChoiceMade = store.Read(Prefix + "resolution") != null,
                ResolutionWidth = resW,
                ResolutionHeight = resH,
                UiScaleChoiceMade = store.Read(Prefix + "uiScale") != null,
                UiScalePercent = ReadInt(store, Prefix + "uiScale", 100),
                Vsync = ReadBool(store, Prefix + "vsync", true),
                FrameCap = ReadInt(store, Prefix + "frameCap", 0),
                Fov = ReadInt(store, Prefix + "fov", 70),
                RenderScale = ReadFloat(store, VisualPrefix + "renderScale", 1f),
                Cockpit = ReadBool(store, Prefix + "cockpit", false),
                EnhancedGraphics = ReadBool(store, Prefix + "enhancedGraphics", true),
                Master = ReadFloat(store, AudioPrefix + "master", .8f),
                Music = ReadFloat(store, AudioPrefix + "music", .65f),
                Engine = ReadFloat(store, AudioPrefix + "eng", 1f),
                Sfx = ReadFloat(store, AudioPrefix + "sfx", 1f),
                BackgroundMute = ReadBool(store, AudioPrefix + "bgMute", true),
                Vibration = ReadBool(store, Prefix + "vibration", true),
                VisualBloom = ReadBool(store, VisualPrefix + "bloom", true),
                ReducedCameraMotion = ReadBool(store, VisualPrefix + "reducedCameraMotion", false),
                VisualShadows = ReadBool(store, VisualPrefix + "shadows", true),
                VisualAtmosphere = ReadBool(store, VisualPrefix + "atmosphere", true),
                VisualMaterials = ReadBool(store, VisualPrefix + "materials", true),
                VisualDetail = ReadBool(store, VisualPrefix + "detail", true),
                VisualCombat = ReadBool(store, VisualPrefix + "combat", true),
                VisualQuality = loadedQuality,
                GraphicsPreset = ReadPreset(store),
                PresetChoiceMade = store.Read(VisualPrefix + "graphicsPreset") != null
                    || store.Read(VisualPrefix + "msaa") != null,
                VisualAntiAliasing = ReadBool(store, VisualPrefix + "msaa", true),
                VisualSsr = ReadBool(store, VisualPrefix + "ssr", loadedQuality >= NativeVisualQuality.Ultra),
                VisualSsao = ReadBool(store, VisualPrefix + "ssao", loadedQuality >= NativeVisualQuality.High),
                VisualGodRays = ReadBool(store, VisualPrefix + "godRays", loadedQuality >= NativeVisualQuality.Ultra),
                VisualLensFx = ReadBool(store, VisualPrefix + "lensFx", loadedQuality >= NativeVisualQuality.Ultra),
                DynamicResolution = ReadBool(store, VisualPrefix + "dynRes", false),
                ThemeChoiceMade = store.Read(Prefix + "themePreset") != null,
                ThemePreset = ReadThemePreset(store),
                ThemeAccentHue = ReadInt(store, Prefix + "themeAccentHue", 324),
                ThemeAccentSat = ReadInt(store, Prefix + "themeAccentSat", 70),
                ThemeSecondaryHue = ReadInt(store, Prefix + "themeSecondaryHue", 185),
                ThemeSurfaceHue = ReadInt(store, Prefix + "themeSurfaceHue", 260),
                ThemeSurfaceTone = ReadInt(store, Prefix + "themeSurfaceTone", 1),
                ThemeDangerHue = ReadInt(store, Prefix + "themeDangerHue", 349),
            };
            s.Clamp();
            if (!s.MatchesPreset()) s.GraphicsPreset = NativeGraphicsPreset.Custom;
            return s;
        }

        public void Reset()
        {
            var defaults = new NativeSettings();
            WindowMode = defaults.WindowMode;
            Fullscreen = defaults.Fullscreen;
            ResolutionWidth = defaults.ResolutionWidth;
            ResolutionHeight = defaults.ResolutionHeight;
            UiScalePercent = defaults.UiScalePercent;
            Vsync = defaults.Vsync;
            FrameCap = defaults.FrameCap;
            Fov = defaults.Fov;
            RenderScale = defaults.RenderScale;
            Cockpit = defaults.Cockpit;
            EnhancedGraphics = defaults.EnhancedGraphics;
            Master = defaults.Master;
            Music = defaults.Music;
            Engine = defaults.Engine;
            Sfx = defaults.Sfx;
            BackgroundMute = defaults.BackgroundMute;
            Vibration = defaults.Vibration;
            VisualBloom = defaults.VisualBloom;
            ReducedCameraMotion = defaults.ReducedCameraMotion;
            DynamicResolution = defaults.DynamicResolution;
            VisualShadows = defaults.VisualShadows;
            VisualAtmosphere = defaults.VisualAtmosphere;
            VisualMaterials = defaults.VisualMaterials;
            VisualDetail = defaults.VisualDetail;
            VisualCombat = defaults.VisualCombat;
            VisualQuality = defaults.VisualQuality;
            VisualAntiAliasing = defaults.VisualAntiAliasing;
            VisualSsr = defaults.VisualSsr;
            VisualSsao = defaults.VisualSsao;
            VisualGodRays = defaults.VisualGodRays;
            VisualLensFx = defaults.VisualLensFx;
            GraphicsPreset = defaults.GraphicsPreset;
            ThemePreset = defaults.ThemePreset;
            ThemeAccentHue = defaults.ThemeAccentHue;
            ThemeAccentSat = defaults.ThemeAccentSat;
            ThemeSecondaryHue = defaults.ThemeSecondaryHue;
            ThemeSurfaceHue = defaults.ThemeSurfaceHue;
            ThemeSurfaceTone = defaults.ThemeSurfaceTone;
            ThemeDangerHue = defaults.ThemeDangerHue;
        }

        public void Save(ISettingsStore store)
        {
            Clamp();
            if (!MatchesPreset()) GraphicsPreset = NativeGraphicsPreset.Custom;
            store.Write(Prefix + "fullscreen", Fullscreen ? "1" : "0");
            store.Write(Prefix + "windowMode", WindowMode == 0 ? "windowed" : WindowMode == 2 ? "exclusive" : "borderless");
            store.Write(Prefix + "vsync", Vsync ? "1" : "0");
            store.Write(
                Prefix + "frameCap",
                FrameCap.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
            store.Write(
                Prefix + "fov",
                Fov.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
            store.Write(Prefix + "cockpit", Cockpit ? "1" : "0");
            store.Write(VisualPrefix + "renderScale", RenderScale.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            store.Write(Prefix + "enhancedGraphics", EnhancedGraphics ? "1" : "0");
            store.Write(Prefix + "vibration", Vibration ? "1" : "0");
            store.Write(VisualPrefix + "bloom", VisualBloom ? "1" : "0");
            store.Write(VisualPrefix + "reducedCameraMotion", ReducedCameraMotion ? "1" : "0");
            store.Write(VisualPrefix + "dynRes", DynamicResolution ? "1" : "0");
            store.Write(VisualPrefix + "shadows", VisualShadows ? "1" : "0");
            store.Write(VisualPrefix + "atmosphere", VisualAtmosphere ? "1" : "0");
            store.Write(VisualPrefix + "materials", VisualMaterials ? "1" : "0");
            store.Write(VisualPrefix + "detail", VisualDetail ? "1" : "0");
            store.Write(VisualPrefix + "combat", VisualCombat ? "1" : "0");
            store.Write(VisualPrefix + "ssr", VisualSsr ? "1" : "0");
            store.Write(VisualPrefix + "ssao", VisualSsao ? "1" : "0");
            store.Write(VisualPrefix + "godRays", VisualGodRays ? "1" : "0");
            store.Write(VisualPrefix + "lensFx", VisualLensFx ? "1" : "0");
            store.Write(Prefix + "quality", VisualQuality.ToString().ToLowerInvariant());
            if (PresetChoiceMade)
            {
                store.Write(VisualPrefix + "msaa", VisualAntiAliasing ? "1" : "0");
                store.Write(VisualPrefix + "graphicsPreset", GraphicsPreset.ToString().ToLowerInvariant());
            }
            if (ResolutionChoiceMade)
                store.Write(Prefix + "resolution", FormatResolution(ResolutionWidth, ResolutionHeight));
            if (UiScaleChoiceMade)
                store.Write(Prefix + "uiScale", UiScalePercent.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (ThemeChoiceMade)
            {
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                store.Write(Prefix + "themePreset", ThemePreset.ToString().ToLowerInvariant());
                store.Write(Prefix + "themeAccentHue", ThemeAccentHue.ToString(inv));
                store.Write(Prefix + "themeAccentSat", ThemeAccentSat.ToString(inv));
                store.Write(Prefix + "themeSecondaryHue", ThemeSecondaryHue.ToString(inv));
                store.Write(Prefix + "themeSurfaceHue", ThemeSurfaceHue.ToString(inv));
                store.Write(Prefix + "themeSurfaceTone", ThemeSurfaceTone.ToString(inv));
                store.Write(Prefix + "themeDangerHue", ThemeDangerHue.ToString(inv));
            }
            store.Write(
                AudioPrefix + "master",
                Master.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            );
            store.Write(
                AudioPrefix + "music",
                Music.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            );
            store.Write(
                AudioPrefix + "eng",
                Engine.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            );
            store.Write(
                AudioPrefix + "sfx",
                Sfx.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            );
            store.Write(AudioPrefix + "bgMute", BackgroundMute ? "1" : "0");
        }

        public void Adjust(int row, int direction)
        {
            switch (row)
            {
                case 83:
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    DynamicResolution = direction > 0;
                    break;
                case 82:
                    ReducedCameraMotion = direction > 0;
                    break;
                case 81:
                {
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    int bestIdx = 0;
                    float bestDiff = float.MaxValue;
                    for (int k = 0; k < RenderScaleSteps.Length; k++)
                    {
                        float d = Math.Abs(RenderScaleSteps[k] - RenderScale);
                        if (d < bestDiff) { bestDiff = d; bestIdx = k; }
                    }
                    int nextIdx = Math.Max(0, Math.Min(RenderScaleSteps.Length - 1, bestIdx + direction));
                    RenderScale = RenderScaleSteps[nextIdx];
                    break;
                }
                case 0:
                    WindowMode = ((WindowMode + (direction >= 0 ? 1 : -1)) % 3 + 3) % 3;
                    Fullscreen = WindowMode != 0;
                    break;
                case 1:
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    Vsync = direction > 0;
                    break;
                case 2:
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    int i = Array.IndexOf(FrameCaps, FrameCap);
                    FrameCap = FrameCaps[
                        Math.Max(0, Math.Min(FrameCaps.Length - 1, i + direction))
                    ];
                    break;
                case 3:
                    Fov = (int)Math.Max(60L, Math.Min(100L, (long)Fov + direction));
                    break;
                case 4:
                    Cockpit = direction > 0;
                    break;
                case 5:
                    Master += direction * .05f;
                    break;
                case 6:
                    Music += direction * .05f;
                    break;
                case 7:
                    Engine += direction * .05f;
                    break;
                case 8:
                    BackgroundMute = direction > 0;
                    break;
                case 9:
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    EnhancedGraphics = direction > 0;
                    break;
                case 10:
                    Sfx += direction * .05f;
                    break;
                case 11:
                    Vibration = direction > 0;
                    break;
                case 12:
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    VisualBloom = direction > 0;
                    break;
                case 86:
                    // A manual choice is recorded, so MSAA applies now and survives a restart.
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    PresetChoiceMade = true;
                    VisualAntiAliasing = direction > 0;
                    break;
                case 13:
                    VisualShadows = direction > 0;
                    break;
                case 14:
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    VisualQuality = (NativeVisualQuality)Math.Max((int)NativeVisualQuality.Low,
                        Math.Min((int)NativeVisualQuality.Cinematic, (long)VisualQuality + direction));
                    break;
                case 15:
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    VisualAtmosphere = direction > 0;
                    break;
                case 16:
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    VisualMaterials = direction > 0;
                    break;
                case 17:
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    VisualDetail = direction > 0;
                    break;
                case 89:
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    VisualCombat = direction > 0;
                    break;
                case 90:
                {
                    const int themePresetCount = 10;
                    int next = (((int)ThemePreset + direction) % themePresetCount + themePresetCount) % themePresetCount;
                    ApplyThemePreset((NativeUiThemePreset)next);
                    break;
                }
                case 91:
                    ThemeChoiceMade = true;
                    ThemePreset = NativeUiThemePreset.Custom;
                    ThemeAccentHue = (ThemeAccentHue + direction * 12 + 360) % 360;
                    break;
                case 92:
                    ThemeChoiceMade = true;
                    ThemePreset = NativeUiThemePreset.Custom;
                    ThemeAccentSat = Math.Max(40, Math.Min(100, ThemeAccentSat + direction * 5));
                    break;
                case 93:
                    ThemeChoiceMade = true;
                    ThemePreset = NativeUiThemePreset.Custom;
                    ThemeSecondaryHue = (ThemeSecondaryHue + direction * 12 + 360) % 360;
                    break;
                case 94:
                    ThemeChoiceMade = true;
                    ThemePreset = NativeUiThemePreset.Custom;
                    ThemeSurfaceHue = (ThemeSurfaceHue + direction * 12 + 360) % 360;
                    break;
                case 95:
                    ThemeChoiceMade = true;
                    ThemePreset = NativeUiThemePreset.Custom;
                    ThemeSurfaceTone = Math.Max(0, Math.Min(2, ThemeSurfaceTone + direction));
                    break;
                case 96:
                    ThemeChoiceMade = true;
                    ThemePreset = NativeUiThemePreset.Custom;
                    ThemeDangerHue = (ThemeDangerHue + direction * 12 + 360) % 360;
                    break;
                case 99:
                {
                    UiScaleChoiceMade = true;
                    int idx = Array.IndexOf(UiScales, SafeUiScalePercent(UiScalePercent));
                    if (idx < 0) idx = Array.IndexOf(UiScales, 100);
                    UiScalePercent = UiScales[Math.Max(0, Math.Min(UiScales.Length - 1, idx + direction))];
                    break;
                }
                case 100:
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    VisualSsr = direction > 0;
                    break;
                case 101:
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    VisualSsao = direction > 0;
                    break;
                case 102:
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    VisualGodRays = direction > 0;
                    break;
                case 103:
                    GraphicsPreset = NativeGraphicsPreset.Custom;
                    VisualLensFx = direction > 0;
                    break;
            }
            Clamp();
        }
    }
}
