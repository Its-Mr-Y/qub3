using System;
using System.Collections.Generic;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Station theme: CSS values from the browser client (public/_head.html) and the IMGUI widgets
    // shared by every station screen. Textures are baked once and destroyed with the component.
    public sealed partial class StationUI
    {
        readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        readonly Dictionary<GUIStyle, float> heights = new Dictionary<GUIStyle, float>();
        readonly List<Action> deferred = new List<Action>();
        readonly Dictionary<string, Rect> buttonRects = new Dictionary<string, Rect>();
        string openSelect;
        float contentWidth;
        int builtThemeRevision = -1;
        GUISkin skin;
        GUIStyle text, small, title, h3, field,
            // buttons
            btn, btnPri, btnGhost, btnGold, btnText, tabStyle, tabOn, seg, segOn, select, option,
            // text roles
            eyebrow, h2, note, tiny, bold, itemName, cardName, money, badge, badgeOn, right, center,
            // containers
            box, card, cardFit, cardHead, cardBody, opt, optOn, rrow, cell, postbox, detail, board,
            stnote, hsum, journey, material, rowA, rowB,
            // workshop fit card and station header stats row
            fitCard, fitTool, fitGun, fitUtil, fitPart, stat, vaultSource;

        static Color C(string hex) =>
            ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;

        static string H(Color c) => NativeUiTheme.Hex(c);

        static string HA(Color c) => NativeUiTheme.HexAlpha(c);

        static Color Mix(Color a, Color b, float t) => Color.Lerp(a, b, t);

        // Rounded rectangle with a top-to-bottom gradient, 1px border and optional accent edge.
        Texture2D Bake(string top, string bottom, string border, int radius = 0,
            string leftAccent = null, string topAccent = null, string bottomAccent = null)
        {
            string key = top + bottom + border + radius + leftAccent + "|" + topAccent + "|" + bottomAccent;
            if (textures.TryGetValue(key, out var cached) && cached)
                return cached;
            int w = 32, h = 64;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            Color a = C(top), b = C(bottom), line = border == null ? Color.clear : C(border);
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var color = Color.Lerp(b, a, y / (h - 1f)); // texture row 0 is the bottom
                    float dx = Mathf.Max(radius - x - .5f, x + .5f - (w - radius), 0);
                    float dy = Mathf.Max(radius - y - .5f, y + .5f - (h - radius), 0);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1 || (radius > 0 && d > radius - 1);
                    if (edge && border != null)
                        color = line;
                    if (leftAccent != null && x < 3) color = C(leftAccent);
                    if (topAccent != null && y >= h - 3) color = C(topAccent);
                    if (bottomAccent != null && y < 2) color = C(bottomAccent);
                    if (radius > 0 && d > radius)
                        color.a *= Mathf.Clamp01(radius + 1 - d);
                    pixels[y * w + x] = color;
                }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            textures[key] = texture;
            return texture;
        }

        static GUIStyle TextStyle(int size, string color, NativeFonts.Face face,
            TextAnchor anchor = TextAnchor.UpperLeft, bool wrap = true, bool rich = false)
        {
            var style = new GUIStyle
            {
                fontSize = size,
                alignment = anchor,
                wordWrap = wrap,
                richText = rich,
                clipping = TextClipping.Clip,
                margin = new RectOffset(0, 0, 2, 2),
            };
            style.normal.textColor = C(color);
            return NativeFonts.Apply(style, face);
        }

        GUIStyle ButtonStyle(int size, string color, NativeFonts.Face face, float height,
            Texture2D normal, Texture2D hover, string hoverColor = null, int padX = 12,
            TextAnchor anchor = TextAnchor.MiddleCenter, int slice = 6)
        {
            var style = TextStyle(size, color, face, anchor, true);
            style.padding = new RectOffset(padX, padX, 5, 5);
            style.margin = new RectOffset(0, 0, 3, 3);
            style.border = new RectOffset(slice, slice, slice, slice);
            style.normal.background = normal;
            style.hover.background = hover;
            style.hover.textColor = C(hoverColor ?? color);
            style.active.background = hover;
            style.active.textColor = style.hover.textColor;
            heights[style] = height;
            return style;
        }

        static GUIStyle Box(Texture2D background, int padX, int padY, int slice = 9)
        {
            var style = new GUIStyle
            {
                padding = new RectOffset(padX, padX, padY, padY),
                margin = new RectOffset(0, 0, 0, 0),
                border = new RectOffset(slice, slice, slice, slice),
            };
            style.normal.background = background;
            return style;
        }

        void EnsureTheme()
        {
            int rev = NativeUiTheme.Revision;
            if (skin != null && textures.Count > 0 && builtThemeRevision == rev)
                return;
            if (builtThemeRevision != rev)
                ReleaseTheme();
            builtThemeRevision = rev;
            const NativeFonts.Face R = NativeFonts.Face.ChakraRegular,
                M = NativeFonts.Face.ChakraMedium,
                S = NativeFonts.Face.ChakraSemiBold,
                O = NativeFonts.Face.OxaniumSemiBold,
                X = NativeFonts.Face.OxaniumExtraBold;
            var clear = Bake("#00000000", "#00000000", null);

            string inkHex = H(NativeUiTheme.Ink);
            string inkBrightHex = H(NativeUiTheme.InkBright);
            string inkDimHex = H(NativeUiTheme.InkDim);
            string bodyInkHex = H(Mix(NativeUiTheme.InkDim, NativeUiTheme.Ink, 0.53f));
            string tinyInkHex = H(Mix(NativeUiTheme.InkDim, NativeUiTheme.AccentSoft, 0.50f));
            string badgeInkHex = H(Mix(NativeUiTheme.InkDim, NativeUiTheme.Ink, 0.62f));
            string btnInkHex = H(Mix(NativeUiTheme.InkDim, NativeUiTheme.Ink, 0.83f));
            string accentHex = H(NativeUiTheme.Accent);
            string accentHoverHex = H(NativeUiTheme.AccentHover);
            string accentInkHex = H(NativeUiTheme.AccentInk);
            string accentSoftHex = H(NativeUiTheme.AccentSoft);
            string secondaryHex = H(NativeUiTheme.Secondary);
            string goldHex = H(NativeUiTheme.Gold);
            string inputBgHex = H(NativeUiTheme.InputBg);
            string surfaceHex = H(NativeUiTheme.Surface);
            string surfaceMidHex = H(NativeUiTheme.SurfaceMid);
            string surfaceHiHex = H(NativeUiTheme.SurfaceHi);
            string surfaceSelectedHex = H(NativeUiTheme.SurfaceSelected);
            string borderHex = H(NativeUiTheme.Border);
            string borderSubtleHex = H(NativeUiTheme.BorderSubtle);
            string borderStrongHex = H(NativeUiTheme.BorderStrong);
            string scrollThumbHex = H(NativeUiTheme.ScrollThumb);
            string tabOnInkHex = H(Mix(NativeUiTheme.AccentHover, NativeUiTheme.InkBright, 0.72f));
            string cardBottomHex = H(Mix(NativeUiTheme.Backdrop, NativeUiTheme.SurfaceMid, 0.90f));
            string boxTopHex = H(Mix(NativeUiTheme.Surface, NativeUiTheme.SurfaceHi, 0.43f));

            text = TextStyle(13, bodyInkHex, R);
            small = TextStyle(12, inkDimHex, R);
            note = TextStyle(14, inkDimHex, R, rich: true);
            tiny = TextStyle(10, tinyInkHex, S);
            bold = TextStyle(15, inkHex, S);
            h3 = TextStyle(18, inkHex, O);
            h3.margin = new RectOffset(0, 0, 4, 4);
            title = h3;
            h2 = TextStyle(36, inkBrightHex, X, rich: true);
            eyebrow = TextStyle(10, accentSoftHex, X, rich: true);
            itemName = TextStyle(17, inkHex, O);
            cardName = TextStyle(24, inkBrightHex, X);
            money = TextStyle(13, goldHex, O, TextAnchor.MiddleRight, false);
            badge = TextStyle(9, badgeInkHex, S, TextAnchor.MiddleCenter, false);
            badge.padding = new RectOffset(8, 8, 4, 4);
            badge.border = new RectOffset(2, 2, 2, 2);
            string badgeBgHex = HA(NativeUiTheme.WithAlpha(NativeUiTheme.InputBg, 0.85f));
            string badgeBorderHex = HA(NativeUiTheme.WithAlpha(Mix(NativeUiTheme.Border, NativeUiTheme.BorderStrong, 0.72f), 0.40f));
            badge.normal.background = Bake(badgeBgHex, badgeBgHex, badgeBorderHex);
            badgeOn = new GUIStyle(badge);
            string badgeOnBgHex = HA(NativeUiTheme.WithAlpha(Mix(NativeUiTheme.SurfaceSelected, NativeUiTheme.Backdrop, 0.25f), 0.88f));
            string badgeOnBorderHex = HA(NativeUiTheme.WithAlpha(NativeUiTheme.Accent, 0.60f));
            badgeOn.normal.background = Bake(badgeOnBgHex, badgeOnBgHex, badgeOnBorderHex);
            badgeOn.normal.textColor = NativeUiTheme.AccentHover;
            right = TextStyle(11, inkDimHex, R, TextAnchor.UpperRight);
            center = TextStyle(11, btnInkHex, S, TextAnchor.UpperCenter);

            field = TextStyle(14, inkHex, R, TextAnchor.MiddleLeft, false);
            field.padding = new RectOffset(8, 8, 6, 6);
            field.margin = new RectOffset(0, 0, 3, 3);
            field.border = new RectOffset(3, 3, 3, 3);
            field.normal.background = Bake(inputBgHex, inputBgHex, borderHex);
            field.focused.background = Bake(inputBgHex, inputBgHex, accentHex);
            field.focused.textColor = field.hover.textColor = field.normal.textColor;
            field.hover.background = field.normal.background;
            heights[field] = 36;

            string btnFillHex = H(Mix(NativeUiTheme.SurfaceCard, NativeUiTheme.SurfaceHi, 0.25f));
            string btnOverHex = H(Mix(NativeUiTheme.SurfaceHi, NativeUiTheme.BorderStrong, 0.11f));
            var fill = Bake(btnFillHex, btnFillHex, borderHex, 5);
            var over = Bake(btnOverHex, btnOverHex, borderStrongHex, 5);
            btn = ButtonStyle(13, btnInkHex, S, 40, fill, over, inkBrightHex);
            btnPri = ButtonStyle(14, accentInkHex, S, 40, Bake(accentHex, accentHex, accentHex, 2),
                Bake(accentHoverHex, accentHoverHex, accentHoverHex, 2), accentInkHex);
            btnGhost = ButtonStyle(14, bodyInkHex, S, 40, clear, over, inkBrightHex);
            string goldBgHex = H(Mix(NativeUiTheme.Backdrop, NativeUiTheme.Gold, 0.12f));
            string goldBorderHex = H(Mix(NativeUiTheme.Backdrop, NativeUiTheme.Gold, 0.52f));
            string goldHoverHex = H(Mix(NativeUiTheme.Backdrop, NativeUiTheme.Gold, 0.18f));
            btnGold = ButtonStyle(13, goldHex, S, 34, Bake(goldBgHex, goldBgHex, goldBorderHex),
                Bake(goldHoverHex, goldHoverHex, goldHex));
            string btnTextHex = H(Mix(NativeUiTheme.AccentSoft, NativeUiTheme.InkBright, 0.15f));
            btnText = ButtonStyle(12, btnTextHex, M, 28, clear, clear, accentHoverHex, 2, TextAnchor.MiddleLeft);
            string tabHoverBgHex = HA(NativeUiTheme.WithAlpha(NativeUiTheme.Accent, 18f / 255f));
            tabStyle = ButtonStyle(14, inkDimHex, S, 46, clear, Bake(tabHoverBgHex, tabHoverBgHex, null), inkBrightHex, 8);
            tabOn = ButtonStyle(14, tabOnInkHex, S, 46, Bake(surfaceSelectedHex, surfaceSelectedHex, null, 0, null, null, accentHex),
                Bake(surfaceSelectedHex, surfaceSelectedHex, null, 0, null, null, accentHex), null, 8);
            seg = ButtonStyle(12, btnInkHex, S, 32, Bake(btnFillHex, btnFillHex, borderHex, 2),
                Bake(btnOverHex, btnOverHex, borderStrongHex, 2), inkBrightHex, 10);
            segOn = ButtonStyle(12, tabOnInkHex, S, 32, Bake(surfaceSelectedHex, surfaceSelectedHex, accentHex, 2),
                Bake(surfaceSelectedHex, surfaceSelectedHex, accentHex, 2), null, 10);
            select = ButtonStyle(12, btnInkHex, R, 36, Bake(inputBgHex, inputBgHex, borderHex, 3),
                Bake(inputBgHex, inputBgHex, borderStrongHex, 3), null, 10, TextAnchor.MiddleLeft);
            option = ButtonStyle(12, btnInkHex, R, 30, Bake(boxTopHex, boxTopHex, borderHex),
                Bake(surfaceSelectedHex, surfaceSelectedHex, accentHex), tabOnInkHex, 10, TextAnchor.MiddleLeft);

            box = Box(Bake(boxTopHex, surfaceHex, borderHex, 6), 12, 12);
            card = Box(Bake(surfaceHiHex, cardBottomHex, borderHex, 2), 1, 1);
            cardFit = Box(Bake(surfaceSelectedHex, surfaceSelectedHex, accentHex, 2, accentHex), 3, 1);
            string cardHeadTopHex = H(Mix(NativeUiTheme.SurfaceHover, NativeUiTheme.Border, 0.14f));
            string cardHeadLineHex = H(Mix(NativeUiTheme.Border, NativeUiTheme.BorderStrong, 0.16f));
            cardHead = Box(Bake(cardHeadTopHex, surfaceMidHex, null, 0, null, null, cardHeadLineHex), 19, 16);
            cardBody = Box(null, 19, 12);
            opt = Box(Bake(surfaceHiHex, cardBottomHex, borderHex, 5), 12, 10);
            optOn = Box(Bake(surfaceSelectedHex, surfaceSelectedHex, accentHex, 5, accentHex), 12, 10);
            rrow = Box(Bake(surfaceHiHex, cardBottomHex, borderHex, 6), 18, 14);
            cell = ButtonStyle(12, btnInkHex, R, 62, Bake(btnFillHex, btnFillHex, borderHex, 5),
                Bake(btnOverHex, btnOverHex, borderStrongHex, 5), inkBrightHex);
            postbox = Box(Bake("#00000000", "#00000000", borderHex), 14, 12, 3);
            detail = Box(Bake(surfaceHiHex, cardBottomHex, borderHex), 20, 18, 3);
            string boardTopHex = H(Mix(NativeUiTheme.SurfaceHi, NativeUiTheme.Border, 0.10f));
            string boardBottomHex = H(Mix(NativeUiTheme.Surface, NativeUiTheme.SurfaceHi, 0.50f));
            string boardBorderHex = H(Mix(NativeUiTheme.Border, NativeUiTheme.BorderStrong, 0.30f));
            board = Box(Bake(boardTopHex, boardBottomHex, boardBorderHex), 10, 10, 3);
            string stnoteBgHex = H(Mix(NativeUiTheme.SurfaceHi, NativeUiTheme.SurfaceSelected, 0.25f));
            stnote = Box(Bake(stnoteBgHex, stnoteBgHex, null, 0, accentHex), 12, 8, 4);
            hsum = Box(Bake(inputBgHex, inputBgHex, borderHex), 12, 10, 3);
            journey = Box(Bake(surfaceHiHex, cardBottomHex, borderHex, 8), 22, 18);
            string materialBgHex = HA(NativeUiTheme.WithAlpha(NativeUiTheme.Border, 54f / 255f));
            material = Box(Bake(materialBgHex, materialBgHex, null), 8, 3, 3);
            string surfaceCardHex = H(NativeUiTheme.SurfaceCard);
            rowA = Box(Bake(surfaceCardHex, surfaceCardHex, null, 0, null, null, borderSubtleHex), 10, 8, 3);
            rowB = Box(Bake(surfaceMidHex, surfaceMidHex, null, 0, null, null, borderSubtleHex), 10, 8, 3);
            // Browser .fitcard (background is vertical-only here; the CSS is 130deg).
            fitCard = Box(Bake(surfaceHiHex, cardBottomHex, borderHex, 2), 20, 20, 3);
            fitTool = TextStyle(10, accentHoverHex, S);
            fitGun = TextStyle(10, secondaryHex, S);
            fitUtil = TextStyle(10, H(Mix(NativeUiTheme.AccentSoft, NativeUiTheme.BorderStrong, 0.30f)), S);
            fitPart = TextStyle(10, goldHex, S);
            // Browser #stskills: 12px stats, values Ink, vault source muted ink.
            stat = TextStyle(12, inkDimHex, R, TextAnchor.UpperLeft, false, true);
            vaultSource = TextStyle(12, H(Mix(NativeUiTheme.InkDim, NativeUiTheme.Border, 0.24f)), R, TextAnchor.UpperRight, false);

            // Thin browser-style scrollbar; textfield/scrollview use a private skin copy.
            skin = Instantiate(GUI.skin);
            skin.hideFlags = HideFlags.HideAndDontSave;
            skin.verticalScrollbar = new GUIStyle { name = "verticalscrollbar", fixedWidth = 8 };
            skin.verticalScrollbar.normal.background = clear;
            var thumb = Box(Bake(scrollThumbHex, scrollThumbHex, null, 4), 0, 0, 5);
            thumb.name = "verticalscrollbarthumb";
            thumb.fixedWidth = 8;
            skin.verticalScrollbarThumb = thumb;
            skin.verticalScrollbarUpButton = new GUIStyle { name = "verticalscrollbarupbutton" };
            skin.verticalScrollbarDownButton = new GUIStyle { name = "verticalscrollbardownbutton" };
            skin.horizontalScrollbar = new GUIStyle { name = "horizontalscrollbar", fixedHeight = 8 };
            skin.horizontalScrollbar.normal.background = clear;
            var hThumb = Box(Bake(scrollThumbHex, scrollThumbHex, null, 4), 0, 0, 5);
            hThumb.name = "horizontalscrollbarthumb";
            hThumb.fixedHeight = 8;
            skin.horizontalScrollbarThumb = hThumb;
            skin.horizontalScrollbarLeftButton = new GUIStyle { name = "horizontalscrollbarleftbutton" };
            skin.horizontalScrollbarRightButton = new GUIStyle { name = "horizontalscrollbarrightbutton" };
        }

        void ReleaseTheme()
        {
            foreach (var texture in textures.Values)
                if (texture)
                    Destroy(texture);
            textures.Clear();
            heights.Clear();
            if (skin)
                Destroy(skin);
            skin = null;
            builtThemeRevision = -1;
            pagerLabel = null;
            deckNavStyle = null;
            listName = null;
            listText = null;
            craftableStyle = null;
            craftableStyleBase = null;
            materialStyle = null;
            skillLevelStyle = null;
            skillMaxStyle = null;
            totalLevelStyle = null;
            perkOn = null;
            perkOff = null;
            fishOption = null;
            fishOptionOn = null;
            fishOptionSource = null;
            cardBlurb = null;
            tallGold = null;
            tallGoldBase = null;
            hullHead = null;
            loadoutLine = null;
            licNote = null;
            eqTag = null;
            eqTagBase = null;
            hangarTabIdle = null;
            hangarTabIdleBase = null;
            hangarTabOn = null;
            hangarTabOnBase = null;
            swatchStyles.Clear();
        }

        // Browser .stationhead::after: 180x100 patch of 135deg stripes, transparent 0-10px then #90c9c909 10-13px.
        // Built once and cached with the other theme textures.
        Texture2D StripePatch()
        {
            const string key = "stripe-patch";
            if (textures.TryGetValue(key, out var cached) && cached)
                return cached;
            const int w = 180, h = 100;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            Color stripe = NativeUiTheme.WithAlpha(NativeUiTheme.Accent, 12f / 255f), none = new Color(0, 0, 0, 0);
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // Texture row 0 is the bottom; CSS y runs downwards.
                    float yDown = h - 1 - y;
                    float along = ((x + .5f + yDown + .5f) * 0.70710678f) % 13f;
                    pixels[y * w + x] = along >= 10f ? stripe : none;
                }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            textures[key] = texture;
            return texture;
        }

        // Eyebrow colour per fit slot kind (browser [data-kind] accents).
        GUIStyle FitEyebrow(string kind) =>
            kind == "tool" ? fitTool : kind == "gun" ? fitGun : kind == "util" || kind == "mod" ? fitUtil
            : kind == "part" ? fitPart : tiny;

        // UI-only state changes apply before the next Layout pass so Layout and Repaint always agree.
        void Defer(Action change) => deferred.Add(change);

        static void Fill(Rect area, Color color, float radius = 0) =>
            GUI.DrawTexture(area, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, radius);

        static void Outline(Rect area, Color color, float width = 1, float radius = 0) =>
            GUI.DrawTexture(area, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, width, radius);

        bool StationActionReady => !game.Station.PendingRequest && !game.Station.PendingTrade
            && !game.Station.RecoveryRequired;

        // The one button path: mouse, D-pad focus + A and smoke activation all go through here.
        bool Button(string id, string caption, GUIStyle style, bool allowed, bool action,
            params GUILayoutOption[] options)
        {
            bool old = GUI.enabled;
            bool ready = allowed && (!action || StationActionReady);
            GUI.enabled = action ? old && ready : allowed;
            // Keep the cursor on a temporarily busy action, but never enable it or queue a retry.
            bool holdFocus = action && allowed && id == focusedId && !game.Station.RecoveryRequired;
            if ((ready || holdFocus) && Event.current.type == EventType.Repaint)
            {
                frameIds.Add(id);
                if (action) frameActions.Add(id);
            }
            var all = new List<GUILayoutOption>(options);
            if (heights.TryGetValue(style, out float height))
                all.Add(GUILayout.MinHeight(height));
            bool mouse = GUILayout.Button(caption, NativeFonts.ForText(style, caption), all.ToArray());
            bool pad = activate == id && Event.current.type == EventType.Layout && ready;
            if (pad)
                activate = null;
            if (Event.current.type == EventType.Repaint)
            {
                var rect = GUILayoutUtility.GetLastRect();
                if (inScroll)
                    buttonRects[id] = rect;
                if (id == focusedId && padFocus)
                    Outline(new Rect(rect.x - 2, rect.y - 2, rect.width + 4, rect.height + 4), NativeUiTheme.Accent, 2, 5);
            }
            GUI.enabled = old;
            return mouse || pad;
        }

        // Server action button (disabled while a request is pending or recovery is required).
        bool Click(string id, string caption, bool allowed = true, float width = 0) =>
            width > 0
                ? Button(id, caption, btn, allowed, true, GUILayout.Width(width))
                : Button(id, caption, btn, allowed, true);

        // Navigation remains available while a transaction is pending.
        bool Navigation(string id, string caption, float width) =>
            width > 0
                ? Button(id, caption, btn, true, false, GUILayout.Width(width))
                : Button(id, caption, btn, true, false);

        void Text(string value, GUIStyle style, params GUILayoutOption[] options) =>
            GUILayout.Label(value, NativeFonts.ForText(style, value), options);

        // Companion views (projects, liveries, collection) draw their captions through this.
        void Label(string value, bool heading = false) => Text(value, heading ? h3 : text);

        static void Gap(float pixels) => GUILayout.Space(pixels);

        float Column(float width, int columns, float gap) => Mathf.Floor((width - gap * (columns - 1)) / columns);

        // Browser .st/.prog bars.
        void Bar(float fraction, float height, string background, string fillColor, params GUILayoutOption[] options) =>
            Bar(fraction, height, C(background), C(fillColor), options);

        void Bar(float fraction, float height, Color background, Color fillColor, params GUILayoutOption[] options)
        {
            var all = new List<GUILayoutOption>(options) { GUILayout.Height(height) };
            var rect = GUILayoutUtility.GetRect(10, height, all.ToArray());
            if (Event.current.type != EventType.Repaint)
                return;
            Fill(rect, background);
            rect.width *= Mathf.Clamp01(fraction);
            Fill(rect, fillColor);
        }

        // Stand-in for a browser <select>: a button that unfolds its options below itself.
        void Select(string id, string current, IList<KeyValuePair<string, string>> options, Action<string> pick,
            float width, bool action = false, Func<string, string> optionId = null, Func<string, bool> allowed = null)
        {
            GUILayout.BeginVertical(GUILayout.Width(width));
            bool hasOptions = options.Count > 0;
            if (Button(id, hasOptions ? current + "  ▾" : "No alternatives", select, hasOptions, false, GUILayout.Width(width)))
                Defer(() => openSelect = openSelect == id ? null : id);
            if (hasOptions && openSelect == id)
                foreach (var entry in options)
                {
                    string key = entry.Key;
                    if (Button(optionId?.Invoke(key) ?? id + ":" + key, entry.Value, option,
                        allowed?.Invoke(key) ?? true, action, GUILayout.Width(width)))
                        Defer(() =>
                        {
                            CloseSelect();
                            pick(key);
                        });
                }
            GUILayout.EndVertical();
        }
    }
}
