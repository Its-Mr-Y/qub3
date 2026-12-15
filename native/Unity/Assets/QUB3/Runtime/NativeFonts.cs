using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Optional, unmodified OFL font assets in Resources/Cockpit. Never owns or destroys Fonts.
    // Keep builtin fallback for missing assets and unsupported Unicode, including user-supplied text.
    public static class NativeFonts
    {
        public enum Face
        {
            ChakraRegular,
            ChakraMedium,
            ChakraSemiBold,
            OxaniumSemiBold,
            OxaniumExtraBold,
        }

        static readonly string[] Paths =
        {
            "Cockpit/ChakraPetch-Regular",
            "Cockpit/ChakraPetch-Medium",
            "Cockpit/ChakraPetch-SemiBold",
            "Cockpit/Oxanium-SemiBold",
            "Cockpit/Oxanium-ExtraBold",
        };
        static readonly Font[] Fonts = new Font[5];
        static readonly bool[] Loaded = new bool[5];
        static Font legacy;
        static bool legacyLoaded;
        static readonly ConditionalWeakTable<GUIStyle, GUIStyle> FallbackStyles =
            new ConditionalWeakTable<GUIStyle, GUIStyle>();

        public static Font Legacy
        {
            get
            {
                if (!legacyLoaded)
                {
                    legacy = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    legacyLoaded = true;
                }
                return legacy;
            }
        }

        public static Font Get(Face face)
        {
            int index = (int)face;
            if (index < 0 || index >= Paths.Length)
                throw new ArgumentOutOfRangeException(nameof(face));
            if (!Loaded[index])
            {
                Fonts[index] = Resources.Load<Font>(Paths[index]);
                Loaded[index] = true;
            }
            return Fonts[index] != null ? Fonts[index] : Legacy;
        }

        // IMGUI cannot mix fonts inside a label: use the entire label's builtin fallback
        // if any glyph is unavailable. UTF-16 surrogate pairs cannot be queried by
        // Font.HasCharacter(char) so select the fallback for those too.
        public static Font ForText(Font preferred, string value)
        {
            Font fallback = Legacy;
            if (preferred == null)
                return fallback;
            if (fallback == null || preferred == fallback || string.IsNullOrEmpty(value))
                return preferred;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '\n' || c == '\r' || c == '\t')
                    continue;
                if (char.IsSurrogate(c) || !preferred.HasCharacter(c))
                    return fallback;
            }
            return preferred;
        }

        // Assign fonts only at style creation. FontStyle.Normal avoids synthesizing
        // browser weights on top of the real imported 500/600/800 face.
        public static GUIStyle Apply(GUIStyle style, Face face)
        {
            style.font = Get(face);
            style.fontStyle = FontStyle.Normal;
            return style;
        }

        // Cache one cloned style per original, only on missing-glyph labels; do not
        // mutate a shared style or allocate a GUIStyle in OnGUI every frame.
        public static GUIStyle ForText(GUIStyle style, string value)
        {
            Font replacement = ForText(style.font, value);
            if (replacement == null || replacement == style.font)
                return style;
            if (!FallbackStyles.TryGetValue(style, out GUIStyle alternate))
            {
                alternate = new GUIStyle(style) { font = replacement };
                FallbackStyles.Add(style, alternate);
            }
            else
            {
                // Callers often mutate fontSize, alignment, or textColor on base styles between frames.
                alternate.fontSize = style.fontSize;
                alternate.alignment = style.alignment;
                alternate.fontStyle = style.fontStyle;
                alternate.wordWrap = style.wordWrap;
                alternate.clipping = style.clipping;
                alternate.normal.textColor = style.normal.textColor;
            }
            return alternate;
        }
    }
}
