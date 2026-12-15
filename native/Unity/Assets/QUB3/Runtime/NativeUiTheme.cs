using System;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Global live UI color theme shared across ALL IMGUI menus, Station, HUD overlays,
    // 3D preview backdrops, and first-person cockpit screens. Base default is Dark Synthwave.
    public static class NativeUiTheme
    {
        public static int Revision { get; private set; } = 1;
        public static NativeUiThemePreset Preset { get; private set; } = NativeUiThemePreset.CyberCyan;
        public static float UiScale { get; private set; } = 1f;

        // Surfaces (base defaults = Dark Synthwave)
        public static Color Backdrop { get; private set; } = FromHex(0x090612);
        public static Color Surface { get; private set; } = FromHex(0x10091e);
        public static Color SurfaceMid { get; private set; } = FromHex(0x140c26);
        public static Color SurfaceHi { get; private set; } = FromHex(0x1e1238);
        public static Color SurfaceCard { get; private set; } = FromHex(0x1a0f30);
        public static Color SurfaceHover { get; private set; } = FromHex(0x24143e);
        public static Color SurfaceSelected { get; private set; } = FromHex(0x2f1444);
        public static Color InputBg { get; private set; } = FromHex(0x0c0718);
        public static Color PreviewBg { get; private set; } = FromHex(0x0e081f);

        // Borders & scrollbars
        public static Color Border { get; private set; } = FromHex(0x4b3173);
        public static Color BorderSubtle { get; private set; } = FromHex(0x33224d);
        public static Color BorderStrong { get; private set; } = FromHex(0x8e52d8);
        public static Color ScrollThumb { get; private set; } = FromHex(0x5a3888);

        // Accents & semantics
        public static Color Accent { get; private set; } = FromHex(0xff4db8);
        public static Color AccentHover { get; private set; } = FromHex(0xff80cf);
        public static Color AccentInk { get; private set; } = FromHex(0x160414);
        public static Color AccentSoft { get; private set; } = FromHex(0xc98fff);
        public static Color Secondary { get; private set; } = FromHex(0x3cf0ff);
        public static Color Gold { get; private set; } = FromHex(0xffb85c);
        public static Color Danger { get; private set; } = FromHex(0xff4567);

        // Typography
        public static Color Ink { get; private set; } = FromHex(0xf3ecff);
        public static Color InkBright { get; private set; } = FromHex(0xfaf5ff);
        public static Color InkDim { get; private set; } = FromHex(0xa796c9);

        // First-person cockpit panel tokens (derived from active theme)
        public static Color CockpitScreenBg { get; private set; } = FromHex(0x10091e, 0.88f);
        public static Color CockpitScreenBgHighContrast { get; private set; } = FromHex(0x090612, 0.96f);
        public static Color CockpitTrack { get; private set; } = FromHex(0x261642, 0.85f);

        static string lastSignature = "";

        public static Color FromHex(int rgb, float alpha = 1f) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);

        public static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        public static string Hex(Color c) =>
            "#" + ColorUtility.ToHtmlStringRGB(c).ToLowerInvariant();

        public static string HexAlpha(Color c) =>
            "#" + ColorUtility.ToHtmlStringRGBA(c).ToLowerInvariant();

        public static Color PickContrastInk(Color bg)
        {
            float lum = 0.2126f * bg.r + 0.7152f * bg.g + 0.0722f * bg.b;
            return lum > 0.42f ? FromHex(0x120614) : FromHex(0xfaf5ff);
        }

        public static void Apply(NativeSettings settings)
        {
            if (settings == null) return;
            UiScale = Mathf.Clamp(settings.UiScale, 0.75f, 1.5f);
            string sig = string.Concat(
                settings.ThemePreset.ToString().ToLowerInvariant(), "|",
                settings.ThemeAccentHue, "|",
                settings.ThemeAccentSat, "|",
                settings.ThemeSecondaryHue, "|",
                settings.ThemeSurfaceHue, "|",
                settings.ThemeSurfaceTone, "|",
                settings.ThemeDangerHue);
            if (sig == lastSignature) return;
            lastSignature = sig;
            Preset = settings.ThemePreset;

            switch (settings.ThemePreset)
            {
                case NativeUiThemePreset.Synthwave:
                    ApplySynthwave();
                    break;
                case NativeUiThemePreset.CyberCyan:
                    ApplyCyberCyan();
                    break;
                case NativeUiThemePreset.SolarSunset:
                    ApplySolarSunset();
                    break;
                case NativeUiThemePreset.EmeraldGrid:
                    ApplyEmeraldGrid();
                    break;
                case NativeUiThemePreset.CrimsonVoid:
                    ApplyCrimsonVoid();
                    break;
                case NativeUiThemePreset.ArcticFrost:
                    ApplyArcticFrost();
                    break;
                case NativeUiThemePreset.RoyalGold:
                    ApplyRoyalGold();
                    break;
                case NativeUiThemePreset.NebulaViolet:
                    ApplyNebulaViolet();
                    break;
                case NativeUiThemePreset.StealthCarbon:
                    ApplyStealthCarbon();
                    break;
                default:
                    ApplyCustom(
                        settings.ThemeAccentHue,
                        settings.ThemeAccentSat,
                        settings.ThemeSecondaryHue,
                        settings.ThemeSurfaceHue,
                        settings.ThemeSurfaceTone,
                        settings.ThemeDangerHue);
                    break;
            }
            Revision++;
        }

        static void ApplyArcticFrost()
        {
            Backdrop = FromHex(0x060b14);
            Surface = FromHex(0x0d1726);
            SurfaceMid = FromHex(0x132033);
            SurfaceHi = FromHex(0x1c2f4a);
            SurfaceCard = FromHex(0x142438);
            SurfaceHover = FromHex(0x1d344f);
            SurfaceSelected = FromHex(0x214466);
            InputBg = FromHex(0x09111c);
            PreviewBg = FromHex(0x0b1422);
            Border = FromHex(0x3a6185);
            BorderSubtle = FromHex(0x233c54);
            BorderStrong = FromHex(0x7cc8ff);
            ScrollThumb = FromHex(0x4c7ca8);
            Accent = FromHex(0x88e0ff);
            AccentHover = FromHex(0xb8f0ff);
            AccentInk = FromHex(0x07131f);
            AccentSoft = FromHex(0xa8d4ff);
            Secondary = FromHex(0x52f2e8);
            Gold = FromHex(0xffd27a);
            Danger = FromHex(0xff5968);
            Ink = FromHex(0xedf7ff);
            InkBright = FromHex(0xffffff);
            InkDim = FromHex(0x98b7d4);
            CockpitScreenBg = WithAlpha(Surface, 0.88f);
            CockpitScreenBgHighContrast = WithAlpha(Backdrop, 0.96f);
            CockpitTrack = FromHex(0x1b2e47, 0.85f);
        }

        static void ApplyRoyalGold()
        {
            Backdrop = FromHex(0x09080d);
            Surface = FromHex(0x141219);
            SurfaceMid = FromHex(0x1b1822);
            SurfaceHi = FromHex(0x282330);
            SurfaceCard = FromHex(0x1f1b26);
            SurfaceHover = FromHex(0x2c2636);
            SurfaceSelected = FromHex(0x3a2f20);
            InputBg = FromHex(0x0e0c12);
            PreviewBg = FromHex(0x100e14);
            Border = FromHex(0x6e5932);
            BorderSubtle = FromHex(0x453820);
            BorderStrong = FromHex(0xe8b954);
            ScrollThumb = FromHex(0x826939);
            Accent = FromHex(0xf2c14e);
            AccentHover = FromHex(0xffd878);
            AccentInk = FromHex(0x171005);
            AccentSoft = FromHex(0xe0c482);
            Secondary = FromHex(0x58d4ff);
            Gold = FromHex(0xffc95c);
            Danger = FromHex(0xff525e);
            Ink = FromHex(0xfaf4e6);
            InkBright = FromHex(0xfffdf7);
            InkDim = FromHex(0xb8ab91);
            CockpitScreenBg = WithAlpha(Surface, 0.88f);
            CockpitScreenBgHighContrast = WithAlpha(Backdrop, 0.96f);
            CockpitTrack = FromHex(0x292218, 0.85f);
        }

        static void ApplyNebulaViolet()
        {
            Backdrop = FromHex(0x080614);
            Surface = FromHex(0x120d26);
            SurfaceMid = FromHex(0x181233);
            SurfaceHi = FromHex(0x241c4a);
            SurfaceCard = FromHex(0x1d163b);
            SurfaceHover = FromHex(0x2a2154);
            SurfaceSelected = FromHex(0x37246e);
            InputBg = FromHex(0x0d091c);
            PreviewBg = FromHex(0x0f0b21);
            Border = FromHex(0x544296);
            BorderSubtle = FromHex(0x352961);
            BorderStrong = FromHex(0x9b7cff);
            ScrollThumb = FromHex(0x6450ad);
            Accent = FromHex(0xa875ff);
            AccentHover = FromHex(0xc4a1ff);
            AccentInk = FromHex(0x110724);
            AccentSoft = FromHex(0x9eb8ff);
            Secondary = FromHex(0x5ee6ff);
            Gold = FromHex(0xffc069);
            Danger = FromHex(0xff4d73);
            Ink = FromHex(0xf2eeff);
            InkBright = FromHex(0xfbfaff);
            InkDim = FromHex(0xa49ac9);
            CockpitScreenBg = WithAlpha(Surface, 0.88f);
            CockpitScreenBgHighContrast = WithAlpha(Backdrop, 0.96f);
            CockpitTrack = FromHex(0x231b45, 0.85f);
        }

        static void ApplyStealthCarbon()
        {
            Backdrop = FromHex(0x07080a);
            Surface = FromHex(0x101216);
            SurfaceMid = FromHex(0x16191f);
            SurfaceHi = FromHex(0x21262e);
            SurfaceCard = FromHex(0x181c22);
            SurfaceHover = FromHex(0x232933);
            SurfaceSelected = FromHex(0x20323a);
            InputBg = FromHex(0x0b0d10);
            PreviewBg = FromHex(0x0d1014);
            Border = FromHex(0x3b434f);
            BorderSubtle = FromHex(0x272d36);
            BorderStrong = FromHex(0x738599);
            ScrollThumb = FromHex(0x4b5563);
            Accent = FromHex(0x64d2d9);
            AccentHover = FromHex(0x90e6ec);
            AccentInk = FromHex(0x081314);
            AccentSoft = FromHex(0x9cb3c2);
            Secondary = FromHex(0x88b4d8);
            Gold = FromHex(0xe8bc6b);
            Danger = FromHex(0xf0565c);
            Ink = FromHex(0xe8edf2);
            InkBright = FromHex(0xf8fafc);
            InkDim = FromHex(0x919ba8);
            CockpitScreenBg = WithAlpha(Surface, 0.88f);
            CockpitScreenBgHighContrast = WithAlpha(Backdrop, 0.96f);
            CockpitTrack = FromHex(0x1e232b, 0.85f);
        }

        static void ApplySynthwave()
        {
            Backdrop = FromHex(0x090612);
            Surface = FromHex(0x10091e);
            SurfaceMid = FromHex(0x140c26);
            SurfaceHi = FromHex(0x1e1238);
            SurfaceCard = FromHex(0x1a0f30);
            SurfaceHover = FromHex(0x24143e);
            SurfaceSelected = FromHex(0x2f1444);
            InputBg = FromHex(0x0c0718);
            PreviewBg = FromHex(0x0e081f);
            Border = FromHex(0x4b3173);
            BorderSubtle = FromHex(0x33224d);
            BorderStrong = FromHex(0x8e52d8);
            ScrollThumb = FromHex(0x5a3888);
            Accent = FromHex(0xff4db8);
            AccentHover = FromHex(0xff80cf);
            AccentInk = FromHex(0x160414);
            AccentSoft = FromHex(0xc98fff);
            Secondary = FromHex(0x3cf0ff);
            Gold = FromHex(0xffb85c);
            Danger = FromHex(0xff4567);
            Ink = FromHex(0xf3ecff);
            InkBright = FromHex(0xfaf5ff);
            InkDim = FromHex(0xa796c9);
            CockpitScreenBg = WithAlpha(Surface, 0.88f);
            CockpitScreenBgHighContrast = WithAlpha(Backdrop, 0.96f);
            CockpitTrack = FromHex(0x261642, 0.85f);
        }

        static void ApplyCyberCyan()
        {
            Backdrop = FromHex(0x060b12);
            Surface = FromHex(0x0b131d);
            SurfaceMid = FromHex(0x0f1a28);
            SurfaceHi = FromHex(0x16263a);
            SurfaceCard = FromHex(0x121f2e);
            SurfaceHover = FromHex(0x192c42);
            SurfaceSelected = FromHex(0x16384d);
            InputBg = FromHex(0x081018);
            PreviewBg = FromHex(0x09111b);
            Border = FromHex(0x2d4a63);
            BorderSubtle = FromHex(0x1e3346);
            BorderStrong = FromHex(0x4ea5d9);
            ScrollThumb = FromHex(0x355c7a);
            Accent = FromHex(0x5fd5ff);
            AccentHover = FromHex(0x90e4ff);
            AccentInk = FromHex(0x04131c);
            AccentSoft = FromHex(0x88e8d8);
            Secondary = FromHex(0x5ff7a6);
            Gold = FromHex(0xffc857);
            Danger = FromHex(0xff5263);
            Ink = FromHex(0xe9f3f8);
            InkBright = FromHex(0xf5fbff);
            InkDim = FromHex(0x8fa8ba);
            CockpitScreenBg = WithAlpha(Surface, 0.88f);
            CockpitScreenBgHighContrast = WithAlpha(Backdrop, 0.96f);
            CockpitTrack = FromHex(0x182b3d, 0.85f);
        }

        static void ApplySolarSunset()
        {
            Backdrop = FromHex(0x120810);
            Surface = FromHex(0x1b0d19);
            SurfaceMid = FromHex(0x231121);
            SurfaceHi = FromHex(0x30172e);
            SurfaceCard = FromHex(0x281326);
            SurfaceHover = FromHex(0x381b34);
            SurfaceSelected = FromHex(0x471e35);
            InputBg = FromHex(0x150a14);
            PreviewBg = FromHex(0x180b17);
            Border = FromHex(0x693458);
            BorderSubtle = FromHex(0x47233c);
            BorderStrong = FromHex(0xc4608c);
            ScrollThumb = FromHex(0x7c3e68);
            Accent = FromHex(0xff9248);
            AccentHover = FromHex(0xffb578);
            AccentInk = FromHex(0x1c0a04);
            AccentSoft = FromHex(0xffc988);
            Secondary = FromHex(0xffd859);
            Gold = FromHex(0xffe07d);
            Danger = FromHex(0xff425e);
            Ink = FromHex(0xfff0eb);
            InkBright = FromHex(0xfff8f5);
            InkDim = FromHex(0xc79cb2);
            CockpitScreenBg = WithAlpha(Surface, 0.88f);
            CockpitScreenBgHighContrast = WithAlpha(Backdrop, 0.96f);
            CockpitTrack = FromHex(0x381c30, 0.85f);
        }

        static void ApplyEmeraldGrid()
        {
            Backdrop = FromHex(0x05100e);
            Surface = FromHex(0x091a18);
            SurfaceMid = FromHex(0x0d2320);
            SurfaceHi = FromHex(0x13332e);
            SurfaceCard = FromHex(0x102a26);
            SurfaceHover = FromHex(0x173c36);
            SurfaceSelected = FromHex(0x164a3e);
            InputBg = FromHex(0x071513);
            PreviewBg = FromHex(0x081715);
            Border = FromHex(0x245d52);
            BorderSubtle = FromHex(0x184038);
            BorderStrong = FromHex(0x3eb89a);
            ScrollThumb = FromHex(0x2d7365);
            Accent = FromHex(0x3df5a7);
            AccentHover = FromHex(0x7affc4);
            AccentInk = FromHex(0x041a10);
            AccentSoft = FromHex(0x88f2d8);
            Secondary = FromHex(0x4ce2ff);
            Gold = FromHex(0xffca63);
            Danger = FromHex(0xff4d6d);
            Ink = FromHex(0xeafcf5);
            InkBright = FromHex(0xf5fffb);
            InkDim = FromHex(0x8ab8aa);
            CockpitScreenBg = WithAlpha(Surface, 0.88f);
            CockpitScreenBgHighContrast = WithAlpha(Backdrop, 0.96f);
            CockpitTrack = FromHex(0x143832, 0.85f);
        }

        static void ApplyCrimsonVoid()
        {
            Backdrop = FromHex(0x0d0609);
            Surface = FromHex(0x170a10);
            SurfaceMid = FromHex(0x1f0e16);
            SurfaceHi = FromHex(0x2d1420);
            SurfaceCard = FromHex(0x25101a);
            SurfaceHover = FromHex(0x361826);
            SurfaceSelected = FromHex(0x471729);
            InputBg = FromHex(0x12080d);
            PreviewBg = FromHex(0x14090e);
            Border = FromHex(0x63283d);
            BorderSubtle = FromHex(0x421a29);
            BorderStrong = FromHex(0xb8466d);
            ScrollThumb = FromHex(0x78324b);
            Accent = FromHex(0xff3864);
            AccentHover = FromHex(0xff6b8b);
            AccentInk = FromHex(0x1a0309);
            AccentSoft = FromHex(0xff9bb5);
            Secondary = FromHex(0xffa94d);
            Gold = FromHex(0xffcf6e);
            Danger = FromHex(0xff5238);
            Ink = FromHex(0xfeedf2);
            InkBright = FromHex(0xfff6f9);
            InkDim = FromHex(0xbd91a1);
            CockpitScreenBg = WithAlpha(Surface, 0.88f);
            CockpitScreenBgHighContrast = WithAlpha(Backdrop, 0.96f);
            CockpitTrack = FromHex(0x331622, 0.85f);
        }

        static void ApplyCustom(int accentHue, int accentSat, int secondaryHue, int surfaceHue, int surfaceTone, int dangerHue)
        {
            float ah = (((accentHue % 360) + 360) % 360) / 360f;
            float asat = Mathf.Clamp(accentSat / 100f, 0.40f, 1f);
            float sh = (((secondaryHue % 360) + 360) % 360) / 360f;
            float bh = (((surfaceHue % 360) + 360) % 360) / 360f;
            float dh = (((dangerHue % 360) + 360) % 360) / 360f;

            float baseV = surfaceTone <= 0 ? 0.07f : surfaceTone == 1 ? 0.11f : 0.16f;
            float baseS = surfaceTone <= 0 ? 0.56f : surfaceTone == 1 ? 0.62f : 0.54f;

            Backdrop = Color.HSVToRGB(bh, Mathf.Min(0.70f, baseS + 0.05f), Mathf.Max(0.04f, baseV * 0.62f));
            Surface = Color.HSVToRGB(bh, baseS, baseV);
            SurfaceMid = Color.HSVToRGB(bh, baseS, baseV + 0.035f);
            SurfaceCard = Color.HSVToRGB(bh, baseS, baseV + 0.06f);
            SurfaceHi = Color.HSVToRGB(bh, baseS * 0.96f, baseV + 0.095f);
            SurfaceHover = Color.HSVToRGB(bh, baseS * 0.92f, baseV + 0.125f);
            SurfaceSelected = Color.Lerp(SurfaceHi, Color.HSVToRGB(ah, asat, 0.42f), 0.42f);
            InputBg = Color.HSVToRGB(bh, Mathf.Min(0.70f, baseS + 0.04f), Mathf.Max(0.05f, baseV * 0.82f));
            PreviewBg = Color.HSVToRGB(bh, baseS, Mathf.Max(0.06f, baseV * 0.92f));

            BorderSubtle = Color.HSVToRGB(bh, 0.50f, baseV + 0.19f);
            Border = Color.HSVToRGB(bh, 0.54f, baseV + 0.34f);
            BorderStrong = Color.Lerp(Color.HSVToRGB(bh, 0.58f, 0.78f), Color.HSVToRGB(ah, asat, 0.88f), 0.40f);
            ScrollThumb = Color.HSVToRGB(bh, 0.56f, baseV + 0.42f);

            Accent = Color.HSVToRGB(ah, asat, 1.0f);
            AccentHover = Color.HSVToRGB(ah, Mathf.Max(0.28f, asat * 0.72f), 1.0f);
            AccentInk = PickContrastInk(Accent);
            AccentSoft = Color.HSVToRGB(ah, Mathf.Max(0.30f, asat * 0.58f), 1.0f);
            Secondary = Color.HSVToRGB(sh, 0.78f, 1.0f);
            Gold = FromHex(0xffb85c);
            Danger = Color.HSVToRGB(dh, 0.74f, 1.0f);

            Ink = Color.HSVToRGB(bh, 0.07f, 0.98f);
            InkBright = Color.HSVToRGB(bh, 0.03f, 1.0f);
            InkDim = Color.HSVToRGB(bh, 0.24f, 0.78f);

            CockpitScreenBg = WithAlpha(Surface, 0.88f);
            CockpitScreenBgHighContrast = WithAlpha(Backdrop, 0.96f);
            CockpitTrack = WithAlpha(Color.HSVToRGB(bh, baseS, baseV + 0.14f), 0.85f);
        }

        // Remaps Core/browser legacy hex tokens cleanly onto the active player theme.
        public static Color RemapLegacy(string raw, Color fallback)
        {
            if (string.IsNullOrEmpty(raw)) return fallback;
            switch (raw.Trim().ToLowerInvariant())
            {
                case "#bff6ff":
                case "#d9e4ea":
                case "#e9eff1":
                case "#f3ecff":
                    return Ink;
                case "#5fd5ff":
                case "#5ff7a6":
                case "#5fb8ff":
                case "#9be8d4":
                case "#3cf0ff":
                    return Secondary;
                case "#ff4db8":
                case "#ff80cf":
                    return Accent;
                case "#c98fff":
                    return AccentSoft;
                case "#ffd23d":
                case "#ff9c3e":
                case "#ffb84d":
                case "#ffb85c":
                    return Gold;
                case "#ff3838":
                case "#ff5a5f":
                case "#ff4567":
                    return Danger;
                case "#93a1ad":
                case "#a796c9":
                    return InkDim;
                case "rgba(6,9,15,.75)":
                    return WithAlpha(Surface, 0.85f);
            }
            if (ColorUtility.TryParseHtmlString(raw, out var parsed)) return parsed;
            return fallback;
        }
    }
}
