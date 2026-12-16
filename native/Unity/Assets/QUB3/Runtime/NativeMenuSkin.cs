using System.Collections.Generic;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Flight-deck IMGUI skin. Tokens from live public/_head.html (:root and the #menu/#pause
    // block): a clone of GUI.skin, so other overlays keep their own styles. Call only from OnGUI.
    public static class NativeMenuSkin
    {
        public static Color Bg => NativeUiTheme.Backdrop;
        public static Color Ink => NativeUiTheme.Ink;
        public static Color Dim => NativeUiTheme.InkDim;
        public static Color Line => NativeUiTheme.Border;
        public static Color Accent => NativeUiTheme.Accent;
        public static Color Danger => NativeUiTheme.Danger;

        static int builtRevision = -1;
        static GUISkin skin;
        static GUISkin retiredSkin;
        static GUIStyle eyebrow, title, heading, note, primary, primarySelected, secondary, buttonSelected,
            nav, navSelected, link, linkSelected, summary, summarySelected, card, dialog,
            roundedPanel, roundedCard, pillButton, pillActive, tab, tabActive, input, sectionHeader;
        static readonly List<Texture2D> Textures = new List<Texture2D>();
        static readonly List<Texture2D> RetiredTextures = new List<Texture2D>();

        public static GUISkin Skin { get { Ensure(); return skin; } }
        public static GUIStyle Eyebrow { get { Ensure(); return eyebrow; } }
        public static GUIStyle Title { get { Ensure(); return title; } }
        public static GUIStyle Heading { get { Ensure(); return heading; } }
        public static GUIStyle Note { get { Ensure(); return note; } }
        public static GUIStyle Card { get { Ensure(); return card; } }
        public static GUIStyle Dialog { get { Ensure(); return dialog; } }
        public static GUIStyle RoundedPanel { get { Ensure(); return roundedPanel; } }
        public static GUIStyle RoundedCard { get { Ensure(); return roundedCard; } }
        public static GUIStyle PillButton { get { Ensure(); return pillButton; } }
        public static GUIStyle PillActive { get { Ensure(); return pillActive; } }
        public static GUIStyle Tab { get { Ensure(); return tab; } }
        public static GUIStyle TabActive { get { Ensure(); return tabActive; } }
        public static GUIStyle Secondary { get { Ensure(); return secondary; } }
        public static GUIStyle Input { get { Ensure(); return input; } }
        public static GUIStyle SectionHeader { get { Ensure(); return sectionHeader; } }

        // "focused" is the keyboard/controller row, not IMGUI text focus.
        public static GUIStyle Button(bool focused) { Ensure(); return focused ? buttonSelected : skin.button; }
        public static GUIStyle Primary(bool focused) { Ensure(); return focused ? primarySelected : primary; }
        public static GUIStyle Nav(bool focused) { Ensure(); return focused ? navSelected : nav; }
        public static GUIStyle Link(bool focused) { Ensure(); return focused ? linkSelected : link; }
        public static GUIStyle Summary(bool focused) { Ensure(); return focused ? summarySelected : summary; }

        public static void Fill(Rect rect, Color color)
        {
            var prior = GUI.color;
            GUI.color = color * prior;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = prior;
        }

        // Centred menu panel with 9-sliced rounded glass surface and top accent edge.
        public static void Panel(Rect rect)
        {
            Ensure();
            GUI.Box(rect, GUIContent.none, dialog);
            float inset = Mathf.Min(10f, rect.width * 0.25f);
            Fill(new Rect(rect.x + inset, rect.y + 1f, Mathf.Max(0f, rect.width - inset * 2f), 2.5f), Accent);
        }

        // Draws a sleek section header with a glowing left accent bar.
        public static void DrawSectionHeader(Rect rect, string text, Color? accentOverride = null)
        {
            Ensure();
            Color barColor = accentOverride ?? NativeUiTheme.Secondary;
            Fill(new Rect(rect.x, rect.y + 2f, 3f, Mathf.Max(8f, rect.height - 4f)), barColor);
            Fill(new Rect(rect.x + 3f, rect.y + 3f, 2f, Mathf.Max(6f, rect.height - 6f)), NativeUiTheme.WithAlpha(barColor, 0.25f));
            var prev = sectionHeader.normal.textColor;
            sectionHeader.normal.textColor = barColor;
            GUI.Label(new Rect(rect.x + 10f, rect.y, Mathf.Max(0f, rect.width - 10f), rect.height), text, sectionHeader);
            sectionHeader.normal.textColor = prev;
        }

        static Color Hex(int rgb, float alpha = 1f) =>
            new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, alpha);

        // Fast procedural 9-slice rounded-corner glass texture with anti-aliased corners,
        // vertical dark-glass gradient, crisp 1px outer border, 1px top inner sheen, and optional soft drop shadow.
        public static Texture2D MakeRoundedRectTex(
            int size,
            int radius,
            Color topFill,
            Color bottomFill,
            Color borderColor,
            Color topHighlight,
            bool softShadow)
        {
            size = Mathf.Clamp(size, 16, 128);
            int r = Mathf.Clamp(radius, 1, size / 2 - 3);
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float shadowInset = softShadow ? 2f : 0.5f;
            float cx = size * 0.5f;
            float cy = size * 0.5f + (softShadow ? 0.6f : 0f);
            float hx = size * 0.5f - shadowInset;
            float hy = size * 0.5f - shadowInset;
            float topInnerY = cy + hy - 1.0f;
            var pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                float py = y + 0.5f;
                float gradT = Mathf.Clamp01((py - (cy - hy)) / Mathf.Max(1f, 2f * hy));
                Color gradFill = Color.Lerp(bottomFill, topFill, gradT);
                float sheenBand = Mathf.Clamp01(1f - Mathf.Abs(py - (topInnerY - 0.5f)) / 1.25f);

                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f;
                    float qx = Mathf.Abs(px - cx) - (hx - r);
                    float qy = Mathf.Abs(py - cy) - (hy - r);
                    float ox = Mathf.Max(qx, 0f);
                    float oy = Mathf.Max(qy, 0f);
                    float dist = Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;

                    float outerCov = Mathf.Clamp01(0.5f - dist);
                    float innerCov = Mathf.Clamp01(-0.5f - dist);

                    Color outCol = Color.clear;

                    if (softShadow && outerCov < 1f)
                    {
                        float sqx = Mathf.Abs(px - cx) - (hx - r);
                        float sqy = Mathf.Abs((py + 1.2f) - cy) - (hy - r);
                        float sox = Mathf.Max(sqx, 0f);
                        float soy = Mathf.Max(sqy, 0f);
                        float sdist = Mathf.Sqrt(sox * sox + soy * soy) + Mathf.Min(Mathf.Max(sqx, sqy), 0f) - r;
                        float sAlpha = Mathf.Clamp01(1f - Mathf.Max(0f, sdist) / 2.2f) * 0.30f;
                        outCol = new Color(0f, 0f, 0f, sAlpha);
                    }

                    if (outerCov > 0.001f)
                    {
                        Color fill = gradFill;
                        if (sheenBand > 0.001f && topHighlight.a > 0.001f)
                        {
                            float sa = sheenBand * topHighlight.a;
                            fill.r = Mathf.Lerp(fill.r, topHighlight.r, sa);
                            fill.g = Mathf.Lerp(fill.g, topHighlight.g, sa);
                            fill.b = Mathf.Lerp(fill.b, topHighlight.b, sa);
                        }

                        Color shapeCol = Color.Lerp(borderColor, fill, innerCov);
                        shapeCol.a *= outerCov;

                        // Alpha-composite shapeCol over shadow outCol
                        float srcA = shapeCol.a;
                        float dstA = outCol.a;
                        float finalA = srcA + dstA * (1f - srcA);
                        if (finalA > 0.0001f)
                        {
                            outCol.r = (shapeCol.r * srcA + outCol.r * dstA * (1f - srcA)) / finalA;
                            outCol.g = (shapeCol.g * srcA + outCol.g * dstA * (1f - srcA)) / finalA;
                            outCol.b = (shapeCol.b * srcA + outCol.b * dstA * (1f - srcA)) / finalA;
                            outCol.a = finalA;
                        }
                    }

                    pixels[y * size + x] = outCol;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(false, false);
            Textures.Add(texture);
            return texture;
        }

        // Solid fill with per-edge border widths, nine-sliced by the style border.
        static Texture2D Frame(Color fill, Color edge, int left = 1, int right = 1, int top = 1, int bottom = 1)
        {
            const int size = 8;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++) // texture row 0 is the bottom edge
                    texture.SetPixel(x, y, x < left || x >= size - right || y >= size - top || y < bottom ? edge : fill);
            texture.Apply();
            Textures.Add(texture);
            return texture;
        }

        static Texture2D Thumb(Color fill, int radius = 3)
        {
            const int size = 16;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(radius - x - .5f, x + .5f - (size - radius), 0f);
                    float dy = Mathf.Max(radius - y - .5f, y + .5f - (size - radius), 0f);
                    float alpha = radius > 0 ? Mathf.Clamp01(radius + 1f - Mathf.Sqrt(dx * dx + dy * dy)) : 1f;
                    var color = fill;
                    color.a *= alpha;
                    texture.SetPixel(x, y, color);
                }
            texture.Apply();
            Textures.Add(texture);
            return texture;
        }

        // 18x18 texture with a 14x14 checkbox in the top-left (x: 1..14, y: 2..15) and clear right/bottom
        // stretch margins so border=(16,0,16,0) draws a crisp checkbox without stretching across toggle text.
        static Texture2D Checkbox(Color fill, Color edge, bool checkedMark, Color tick)
        {
            const int size = 18;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    if (x < 1 || x > 14 || y < 2 || y > 15)
                    {
                        texture.SetPixel(x, y, Color.clear);
                        continue;
                    }
                    bool border = x == 1 || x == 14 || y == 2 || y == 15;
                    texture.SetPixel(x, y, border ? edge : fill);
                }
            if (checkedMark)
            {
                for (int x = 4; x <= 6; x++)
                {
                    int y = 12 - x;
                    texture.SetPixel(x, y, tick);
                    texture.SetPixel(x, y + 1, tick);
                }
                for (int x = 6; x <= 11; x++)
                {
                    int y = 6 + (x - 6);
                    texture.SetPixel(x, y, tick);
                    texture.SetPixel(x, y + 1, tick);
                }
            }
            texture.Apply();
            Textures.Add(texture);
            return texture;
        }

        static void State(GUIStyleState state, Texture2D background, Color text)
        {
            state.background = background;
            state.textColor = text;
        }

        static void Paint(GUIStyle style, Texture2D normal, Color text, Texture2D hover, Color hoverText, int borderPad = 3)
        {
            State(style.normal, normal, text);
            State(style.onNormal, hover, hoverText);
            State(style.hover, hover, hoverText);
            State(style.onHover, hover, hoverText);
            State(style.active, hover, hoverText);
            State(style.onActive, hover, hoverText);
            State(style.focused, normal, text);
            State(style.onFocused, hover, hoverText);
            style.border = new RectOffset(borderPad, borderPad, borderPad, borderPad);
        }

        static void Ensure()
        {
            int rev = NativeUiTheme.Revision;
            // Textures can be released by a domain/scene reload while the statics survive.
            bool valid = skin != null && Textures.Count > 0 && Textures[0] != null;
            if (valid && builtRevision == rev) return;
            // Never destroy/swap active IMGUI skins or textures mid-MouseUp/Repaint; wait for next Layout pass.
            if (valid && Event.current != null && Event.current.type != EventType.Layout) return;
            foreach (var texture in RetiredTextures) if (texture != null) Object.Destroy(texture);
            RetiredTextures.Clear();
            if (retiredSkin != null) { Object.Destroy(retiredSkin); retiredSkin = null; }
            RetiredTextures.AddRange(Textures);
            Textures.Clear();
            retiredSkin = skin;
            skin = Object.Instantiate(GUI.skin);
            skin.hideFlags = HideFlags.HideAndDontSave;
            builtRevision = rev;

            bool synthwave = NativeUiTheme.Preset == NativeUiThemePreset.Synthwave;
            Color ink = NativeUiTheme.Ink;
            Color inkBright = NativeUiTheme.InkBright;
            Color dim = NativeUiTheme.InkDim;
            Color line = NativeUiTheme.Border;
            Color lineSubtle = NativeUiTheme.BorderSubtle;
            Color lineStrong = NativeUiTheme.BorderStrong;
            Color accent = NativeUiTheme.Accent;
            Color accentHover = NativeUiTheme.AccentHover;
            Color accentInk = NativeUiTheme.AccentInk;
            Color accentSoft = NativeUiTheme.AccentSoft;
            Color secondaryCol = NativeUiTheme.Secondary;
            Color inputBg = NativeUiTheme.InputBg;
            Color btnIdleFill = synthwave ? Hex(0x1b1033) : NativeUiTheme.SurfaceCard;
            Color btnHotFill = synthwave ? Hex(0x2a184c) : NativeUiTheme.SurfaceHover;

            Color sheenSoft = new Color(1f, 1f, 1f, 0.09f);
            Color sheenHot = Color.Lerp(new Color(1f, 1f, 1f, 0.16f), NativeUiTheme.WithAlpha(accent, 0.22f), 0.35f);
            Color sheenAccent = new Color(1f, 1f, 1f, 0.24f);
            Color sheenNone = new Color(1f, 1f, 1f, 0.03f);

            const int texSize = 48;
            const int panelRadius = 8;
            const int panelBorder = panelRadius + 2; // 10
            const int ctrlRadius = 6;
            const int ctrlBorder = ctrlRadius + 2;   // 8

            var clear = Frame(Color.clear, Color.clear);
            var trackBg = MakeRoundedRectTex(24, 5,
                NativeUiTheme.WithAlpha(NativeUiTheme.Surface, 0.72f),
                NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, 0.85f),
                NativeUiTheme.WithAlpha(line, 0.55f), Color.clear, false);
            var thumbIdle = MakeRoundedRectTex(24, 5,
                NativeUiTheme.ScrollThumb,
                Color.Lerp(NativeUiTheme.ScrollThumb, NativeUiTheme.SurfaceHi, 0.25f),
                Color.Lerp(NativeUiTheme.ScrollThumb, accent, 0.35f), sheenSoft, false);
            var thumbHot = MakeRoundedRectTex(24, 5,
                synthwave ? Hex(0x8e5ce0) : Color.Lerp(NativeUiTheme.ScrollThumb, accent, 0.55f),
                synthwave ? Hex(0x6c3eb8) : Color.Lerp(NativeUiTheme.ScrollThumb, lineStrong, 0.65f),
                accent, sheenHot, false);
            var thumbActive = MakeRoundedRectTex(24, 5,
                Color.Lerp(accent, NativeUiTheme.Secondary, 0.35f),
                accent,
                NativeUiTheme.InkBright, sheenHot, false);

            var vsb = new GUIStyle
            {
                name = "verticalscrollbar",
                fixedWidth = 14,
                border = new RectOffset(5, 5, 5, 5),
                padding = new RectOffset(2, 2, 2, 2),
            };
            vsb.normal.background = trackBg;
            skin.verticalScrollbar = vsb;
            var vthumb = new GUIStyle
            {
                name = "verticalscrollbarthumb",
                fixedWidth = 10,
                border = new RectOffset(4, 4, 5, 5),
                padding = new RectOffset(0, 0, 14, 14),
            };
            Paint(vthumb, thumbIdle, ink, thumbHot, ink);
            vthumb.active.background = thumbActive;
            vthumb.focused.background = thumbHot;
            skin.verticalScrollbarThumb = vthumb;
            skin.verticalScrollbarUpButton = new GUIStyle { name = "verticalscrollbarupbutton", fixedWidth = 0, fixedHeight = 0 };
            skin.verticalScrollbarDownButton = new GUIStyle { name = "verticalscrollbardownbutton", fixedWidth = 0, fixedHeight = 0 };

            var hsb = new GUIStyle
            {
                name = "horizontalscrollbar",
                fixedHeight = 12,
                border = new RectOffset(5, 5, 5, 5),
                padding = new RectOffset(2, 2, 2, 2),
            };
            hsb.normal.background = trackBg;
            skin.horizontalScrollbar = hsb;
            var hthumb = new GUIStyle
            {
                name = "horizontalscrollbarthumb",
                fixedHeight = 8,
                border = new RectOffset(5, 5, 4, 4),
                padding = new RectOffset(14, 14, 0, 0),
            };
            Paint(hthumb, thumbIdle, ink, thumbHot, ink);
            hthumb.active.background = thumbActive;
            skin.horizontalScrollbarThumb = hthumb;
            skin.horizontalScrollbarLeftButton = new GUIStyle { name = "horizontalscrollbarleftbutton", fixedWidth = 0, fixedHeight = 0 };
            skin.horizontalScrollbarRightButton = new GUIStyle { name = "horizontalscrollbarrightbutton", fixedWidth = 0, fixedHeight = 0 };

            var label = skin.label;
            NativeFonts.Apply(label, NativeFonts.Face.ChakraRegular);
            label.fontSize = 14; label.wordWrap = true;
            label.normal.textColor = label.hover.textColor = ink;

            // 9-sliced rounded glass button textures
            var idle = MakeRoundedRectTex(texSize, ctrlRadius,
                Color.Lerp(btnIdleFill, NativeUiTheme.SurfaceHi, 0.45f),
                Color.Lerp(btnIdleFill, NativeUiTheme.Surface, 0.35f),
                line, sheenSoft, false);
            var hot = MakeRoundedRectTex(texSize, ctrlRadius,
                Color.Lerp(btnHotFill, accent, 0.14f),
                Color.Lerp(btnHotFill, NativeUiTheme.SurfaceCard, 0.20f),
                lineStrong, sheenHot, false);
            var selectedFrame = MakeRoundedRectTex(texSize, ctrlRadius,
                Color.Lerp(NativeUiTheme.SurfaceSelected, accent, 0.24f),
                NativeUiTheme.SurfaceSelected,
                accent, sheenHot, false);

            var button = skin.button;
            NativeFonts.Apply(button, NativeFonts.Face.ChakraSemiBold);
            button.fontSize = 14; button.wordWrap = true;
            button.alignment = TextAnchor.MiddleCenter;
            button.padding = new RectOffset(12, 12, 8, 8);
            button.margin = new RectOffset(3, 3, 3, 3);
            Paint(button, idle, ink, hot, inkBright, ctrlBorder);
            State(button.onNormal, selectedFrame, inkBright);
            State(button.onFocused, selectedFrame, inkBright);
            buttonSelected = new GUIStyle(button);
            Paint(buttonSelected, selectedFrame, inkBright, hot, inkBright, ctrlBorder);
            State(buttonSelected.onNormal, selectedFrame, inkBright);
            State(buttonSelected.onFocused, selectedFrame, inkBright);

            // 9-sliced rounded glass text inputs
            var fieldIdle = MakeRoundedRectTex(texSize, ctrlRadius,
                Color.Lerp(inputBg, NativeUiTheme.Surface, 0.25f),
                inputBg,
                line, sheenNone, false);
            var fieldHot = MakeRoundedRectTex(texSize, ctrlRadius,
                Color.Lerp(inputBg, NativeUiTheme.SurfaceMid, 0.40f),
                inputBg,
                accent, NativeUiTheme.WithAlpha(accent, 0.18f), false);

            var field = skin.textField;
            NativeFonts.Apply(field, NativeFonts.Face.ChakraRegular);
            field.fontSize = 15; field.padding = new RectOffset(10, 10, 8, 6);
            Paint(field, fieldIdle, ink, fieldIdle, ink, ctrlBorder);
            State(field.focused, fieldHot, inkBright);
            State(field.onFocused, fieldHot, inkBright);

            var textArea = skin.textArea;
            NativeFonts.Apply(textArea, NativeFonts.Face.ChakraRegular);
            textArea.fontSize = 15; textArea.wordWrap = true;
            textArea.padding = new RectOffset(10, 10, 8, 8);
            Paint(textArea, fieldIdle, ink, fieldIdle, ink, ctrlBorder);
            State(textArea.focused, fieldHot, inkBright);
            State(textArea.onFocused, fieldHot, inkBright);

            input = new GUIStyle(field)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(10, 10, 5, 5),
            };
            Paint(input, fieldIdle, inkBright, fieldIdle, inkBright, ctrlBorder);
            State(input.focused, fieldHot, inkBright);
            State(input.onFocused, fieldHot, inkBright);

            // 9-sliced rounded glass box & window
            var boxFill = MakeRoundedRectTex(texSize, panelRadius,
                NativeUiTheme.WithAlpha(Color.Lerp(NativeUiTheme.SurfaceMid, NativeUiTheme.SurfaceHi, 0.30f), 0.94f),
                NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceMid, 0.96f),
                lineSubtle, sheenSoft, false);
            var box = skin.box;
            NativeFonts.Apply(box, NativeFonts.Face.ChakraRegular);
            box.fontSize = 14; box.padding = new RectOffset(14, 14, 10, 12);
            Paint(box, boxFill, ink, boxFill, ink, panelBorder);

            var toggleOff = Checkbox(inputBg, line, false, ink);
            var toggleOffHot = Checkbox(synthwave ? Hex(0x160d2b) : NativeUiTheme.SurfaceCard, lineStrong, false, inkBright);
            var toggleOn = Checkbox(NativeUiTheme.SurfaceSelected, accent, true, inkBright);
            var toggleOnHot = Checkbox(synthwave ? Hex(0x3f1b5c) : Color.Lerp(NativeUiTheme.SurfaceSelected, accent, 0.25f), accentHover, true, inkBright);
            var toggle = skin.toggle;
            NativeFonts.Apply(toggle, NativeFonts.Face.ChakraRegular);
            toggle.fontSize = 14; toggle.wordWrap = true;
            toggle.border = new RectOffset(16, 0, 16, 0);
            toggle.overflow = new RectOffset(0, 0, 0, 0);
            toggle.padding = new RectOffset(22, 4, 2, 2);
            State(toggle.normal, toggleOff, ink);
            State(toggle.focused, toggleOff, ink);
            State(toggle.hover, toggleOffHot, inkBright);
            State(toggle.active, toggleOffHot, inkBright);
            State(toggle.onNormal, toggleOn, inkBright);
            State(toggle.onFocused, toggleOn, inkBright);
            State(toggle.onHover, toggleOnHot, inkBright);
            State(toggle.onActive, toggleOnHot, inkBright);

            eyebrow = NativeFonts.Apply(new GUIStyle(label) { fontSize = 11 }, NativeFonts.Face.OxaniumSemiBold);
            eyebrow.normal.textColor = accentSoft;
            title = NativeFonts.Apply(new GUIStyle(label) { fontSize = 38, wordWrap = false },
                NativeFonts.Face.OxaniumExtraBold);
            title.normal.textColor = inkBright;
            heading = NativeFonts.Apply(new GUIStyle(label) { fontSize = 20 }, NativeFonts.Face.OxaniumSemiBold);
            heading.normal.textColor = ink;
            note = new GUIStyle(label) { fontSize = 12 };
            note.normal.textColor = dim;

            sectionHeader = NativeFonts.Apply(new GUIStyle(label)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);
            sectionHeader.normal.textColor = secondaryCol;

            // Primary accent rounded button
            var pri = MakeRoundedRectTex(texSize, ctrlRadius,
                Color.Lerp(accent, Color.white, 0.08f),
                Color.Lerp(accent, NativeUiTheme.Surface, 0.16f),
                accentHover, sheenAccent, false);
            var priHot = MakeRoundedRectTex(texSize, ctrlRadius,
                Color.Lerp(accentHover, Color.white, 0.12f),
                accent,
                inkBright, sheenAccent, false);
            var priSelected = MakeRoundedRectTex(texSize, ctrlRadius,
                Color.Lerp(accentHover, Color.white, 0.16f),
                accent,
                inkBright, sheenAccent, true);
            primary = new GUIStyle(button) { fontSize = 15 };
            Paint(primary, pri, accentInk, priHot, accentInk, ctrlBorder);
            primarySelected = new GUIStyle(primary);
            Paint(primarySelected, priSelected, accentInk, priHot, accentInk, ctrlBorder);

            // Secondary (cyan/secondary-accent) rounded button
            var secNormal = MakeRoundedRectTex(texSize, ctrlRadius,
                Color.Lerp(btnIdleFill, secondaryCol, 0.16f),
                Color.Lerp(btnIdleFill, NativeUiTheme.Surface, 0.30f),
                NativeUiTheme.WithAlpha(secondaryCol, 0.65f), NativeUiTheme.WithAlpha(secondaryCol, 0.20f), false);
            var secHot = MakeRoundedRectTex(texSize, ctrlRadius,
                Color.Lerp(btnHotFill, secondaryCol, 0.28f),
                Color.Lerp(btnIdleFill, secondaryCol, 0.14f),
                secondaryCol, NativeUiTheme.WithAlpha(secondaryCol, 0.32f), false);
            secondary = new GUIStyle(button) { fontSize = 13 };
            Paint(secondary, secNormal, inkBright, secHot, inkBright, ctrlBorder);

            var navHot = Frame(NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceSelected, .75f), accent, 0, 0, 0, 2);
            nav = new GUIStyle(button) { richText = true, alignment = TextAnchor.MiddleLeft, fontSize = 15 };
            nav.margin = new RectOffset(0, 0, 0, 0);
            Paint(nav, Frame(Color.clear, line, 0, 0, 0, 1), ink, navHot, inkBright);
            navSelected = new GUIStyle(nav);
            Paint(navSelected, navHot, inkBright, navHot, inkBright);

            link = new GUIStyle(button) { fontSize = 12, wordWrap = false };
            Paint(link, clear, accentSoft, hot, inkBright, ctrlBorder);
            linkSelected = new GUIStyle(link);
            Paint(linkSelected, selectedFrame, inkBright, hot, inkBright, ctrlBorder);

            var summaryIdle = MakeRoundedRectTex(texSize, ctrlRadius,
                Color.Lerp(btnIdleFill, NativeUiTheme.SurfaceHi, 0.32f),
                btnIdleFill,
                lineSubtle, sheenSoft, false);
            summary = new GUIStyle(button) { richText = true, alignment = TextAnchor.MiddleLeft, fontSize = 14 };
            summary.padding = new RectOffset(16, 16, 12, 12);
            Paint(summary, summaryIdle, ink, hot, inkBright, ctrlBorder);
            summarySelected = new GUIStyle(summary);
            Paint(summarySelected, selectedFrame, inkBright, hot, inkBright, ctrlBorder);

            // 9-sliced rounded glass card & dialog/window
            var cardFill = MakeRoundedRectTex(texSize, panelRadius,
                NativeUiTheme.WithAlpha(Color.Lerp(NativeUiTheme.SurfaceHi, NativeUiTheme.SurfaceHover, 0.28f), 0.94f),
                NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceCard, 0.96f),
                line, sheenSoft, true);
            card = new GUIStyle(box) { alignment = TextAnchor.UpperLeft };
            card.padding = new RectOffset(18, 18, 14, 16);
            Paint(card, cardFill, ink, cardFill, ink, panelBorder);

            var dialogFill = MakeRoundedRectTex(texSize, panelRadius,
                NativeUiTheme.WithAlpha(Color.Lerp(NativeUiTheme.Surface, NativeUiTheme.SurfaceHi, 0.35f), 0.96f),
                NativeUiTheme.WithAlpha(Color.Lerp(NativeUiTheme.Backdrop, NativeUiTheme.Surface, 0.72f), 0.98f),
                lineStrong, sheenSoft, true);
            dialog = new GUIStyle(box);
            Paint(dialog, dialogFill, ink, dialogFill, ink, panelBorder);

            skin.window = new GUIStyle(dialog);
            Paint(skin.window, dialogFill, ink, dialogFill, ink, panelBorder);

            // Clean public helper styles for NativeMmoPanel, StationUI, NativeHUD
            roundedPanel = new GUIStyle(dialog)
            {
                padding = new RectOffset(16, 16, 14, 14),
            };
            roundedCard = new GUIStyle(card)
            {
                padding = new RectOffset(14, 14, 12, 12),
            };

            var tabIdleTex = MakeRoundedRectTex(texSize, ctrlRadius,
                NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceHi, 0.90f),
                NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceCard, 0.92f),
                line, sheenSoft, false);
            var tabHoverTex = MakeRoundedRectTex(texSize, ctrlRadius,
                NativeUiTheme.WithAlpha(Color.Lerp(NativeUiTheme.SurfaceHover, accent, 0.16f), 0.96f),
                NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceHi, 0.96f),
                lineStrong, sheenHot, false);
            var tabActiveTex = MakeRoundedRectTex(texSize, ctrlRadius,
                Color.Lerp(accent, Color.white, 0.10f),
                Color.Lerp(accent, NativeUiTheme.SurfaceSelected, 0.18f),
                accentHover, sheenAccent, true);

            tab = NativeFonts.Apply(new GUIStyle(button)
            {
                fontSize = 12,
                wordWrap = false,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(12, 12, 6, 6),
            }, NativeFonts.Face.OxaniumExtraBold);
            Paint(tab, tabIdleTex, dim, tabHoverTex, inkBright, ctrlBorder);

            tabActive = new GUIStyle(tab);
            Paint(tabActive, tabActiveTex, accentInk, tabActiveTex, accentInk, ctrlBorder);

            var pillIdleTex = MakeRoundedRectTex(texSize, ctrlRadius,
                NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceMid, 0.88f),
                NativeUiTheme.WithAlpha(NativeUiTheme.Surface, 0.92f),
                lineSubtle, sheenNone, false);
            var pillHoverTex = MakeRoundedRectTex(texSize, ctrlRadius,
                NativeUiTheme.WithAlpha(Color.Lerp(NativeUiTheme.SurfaceHi, secondaryCol, 0.15f), 0.95f),
                NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceCard, 0.95f),
                NativeUiTheme.WithAlpha(secondaryCol, 0.75f), sheenSoft, false);
            var pillActiveTex = MakeRoundedRectTex(texSize, ctrlRadius,
                NativeUiTheme.WithAlpha(Color.Lerp(NativeUiTheme.SurfaceSelected, secondaryCol, 0.25f), 0.98f),
                NativeUiTheme.WithAlpha(Color.Lerp(NativeUiTheme.SurfaceHi, secondaryCol, 0.12f), 0.98f),
                secondaryCol, NativeUiTheme.WithAlpha(secondaryCol, 0.30f), false);

            pillButton = NativeFonts.Apply(new GUIStyle(button)
            {
                fontSize = 11,
                wordWrap = false,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(10, 10, 4, 4),
            }, NativeFonts.Face.OxaniumSemiBold);
            Paint(pillButton, pillIdleTex, dim, pillHoverTex, inkBright, ctrlBorder);

            pillActive = new GUIStyle(pillButton);
            Paint(pillActive, pillActiveTex, inkBright, pillActiveTex, inkBright, ctrlBorder);
        }
    }
}
