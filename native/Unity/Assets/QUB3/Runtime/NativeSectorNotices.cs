using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Sector mode tag (#modetag), edge warning (#warn), and the Drift "Under fire" tool-to-weapons drop (#center).
    // Presentation only; no authority. Host calls Tick once per Update.
    public sealed class NativeSectorNotices : MonoBehaviour
    {
        static Color Line => NativeUiTheme.Border;
        static Color Ink => NativeUiTheme.Ink;
        static Color Dim => NativeUiTheme.InkDim;
        static Color Enemy => NativeUiTheme.Danger;
        static Color ToolYellow => NativeUiTheme.Gold;
        static Color Panel => NativeUiTheme.WithAlpha(NativeUiTheme.Surface, .78f);

        readonly SectorNotices.UnderFireTracker tracker = new SectorNotices.UnderFireTracker();
        string sector;
        bool visible, edge, toolMode;
        float bannerUntil;
        int themeRevision = -1;
        Game game;
        NativeApp app;
        GUIStyle modeStyle, warnStyle, titleStyle, titleShadowStyle, detailStyle;

        // Returns true when the host must leave tool mode.
        public bool Tick(Game game, bool toolMode)
        {
            this.toolMode = toolMode;
            this.game = game;
            visible = false; edge = false;
            if (game == null || !game.Playing || !game.LocalAlive || game.World == null || !game.World.Ready)
            {
                tracker.Reset();
                return false;
            }
            visible = true;
            if (game.Sector != sector) { sector = game.Sector; tracker.Reset(); }
            var pos = game.Predictor.State.Position;
            edge = SectorEdgeWarning.Active(!string.IsNullOrEmpty(sector), true,
                System.Math.Sqrt(pos.X * pos.X + pos.Y * pos.Y + pos.Z * pos.Z), game.World.Bound);
            if (!tracker.Observe(sector, toolMode, true, game.Hp + game.Shield)) return false;
            bannerUntil = Time.unscaledTime + (float)SectorNotices.UnderFireSeconds;
            return true;
        }

        void OnGUI()
        {
            if (app == null) app = GetComponent<NativeApp>();
            if (Event.current.type != EventType.Repaint || !visible || game == null || app == null || app.IsOverlayOpen) return;

            if (themeRevision != NativeUiTheme.Revision)
            {
                themeRevision = NativeUiTheme.Revision;
                modeStyle = warnStyle = titleStyle = titleShadowStyle = detailStyle = null;
            }
            float s = NativeHUD.HudScale;
            if (s <= 0) return;
            Color previous = GUI.color;

            DrawModeTag(s);

            if (edge && !(game.Weapons.PrimaryHot && game.Weapons.SecondaryHot))
            {
                // #warn: top 62%, Oxanium ExtraBold 18, enemy colour, centred.
                var style = Style(ref warnStyle, NativeFonts.Face.OxaniumExtraBold, Mathf.RoundToInt(18 * s), Enemy, TextAnchor.UpperCenter);
                GUI.color = Color.white;
                string text = CompetitiveMatchState.Arena(sector) ? "Leaving the combat zone" : SectorEdgeWarning.Text;
                GUI.Label(new Rect(0, Screen.height * .62f, Screen.width, 28 * s), text, NativeFonts.ForText(style, text));
            }

            if (Time.unscaledTime < bannerUntil)
            {
                // #center: top 30%, Oxanium ExtraBold 40, ink, 2px black shadow; detail is Chakra SemiBold 16 dim beneath.
                float top = Screen.height * .3f;
                float titleH = 48 * s;
                string title = SectorNotices.UnderFireTitle;
                var shadow = Style(ref titleShadowStyle, NativeFonts.Face.OxaniumExtraBold, Mathf.RoundToInt(40 * s), Color.black, TextAnchor.UpperCenter);
                var head = Style(ref titleStyle, NativeFonts.Face.OxaniumExtraBold, Mathf.RoundToInt(40 * s), Ink, TextAnchor.UpperCenter);
                GUI.color = Color.white;
                var offset = new Rect(2 * s, top + 2 * s, Screen.width, titleH);
                GUI.Label(offset, title, NativeFonts.ForText(shadow, title));
                GUI.Label(new Rect(0, top, Screen.width, titleH), title, NativeFonts.ForText(head, title));

                string detailText = SectorNotices.UnderFireDetail;
                var detail = Style(ref detailStyle, NativeFonts.Face.ChakraSemiBold, Mathf.RoundToInt(16 * s), Dim, TextAnchor.UpperCenter);
                GUI.Label(new Rect(0, top + titleH, Screen.width, 24 * s), detailText, NativeFonts.ForText(detail, detailText));
            }

            GUI.color = previous;
        }

        // #modetag: right 20, bottom 150, padding 4/10, 1px line border, Oxanium SemiBold 12 uppercase.
        void DrawModeTag(float s)
        {
            if (app.IsOverlayOpen || (app.View != null && app.View.Cockpit) || SectorNotices.HudTag(sector) == null) return;

            string key = app.InputCardHint("mode");
            string text;
            if (toolMode)
            {
                string toolId = game.Fitted.Get("tool")?.Id;
                string tool = toolId == null ? null : (string)StationUI.Catalog?["CRAFT"]?[toolId]?["name"];
                text = "Tool · " + (tool ?? "Mining laser") + " · " + key + " for weapons";
            }
            else if (sector == "abyss" || sector == "drift" || sector == "foundry" || sector == "reach" || sector == "rim")
            {
                text = "Combat · " + key + " for tools";
            }
            else
            {
                text = "Weapons offline · " + key + " for tools";
            }
            text = text.ToUpperInvariant();

            Color accent = toolMode ? ToolYellow : Line;
            Color ink = toolMode ? ToolYellow : Ink;
            var style = Style(ref modeStyle, NativeFonts.Face.OxaniumSemiBold, Mathf.RoundToInt(12 * s), ink, TextAnchor.MiddleLeft);
            style.padding = new RectOffset(0, 0, 0, 0);
            style.margin = new RectOffset(0, 0, 0, 0);
            style.wordWrap = false;

            Vector2 textSize = style.CalcSize(new GUIContent(text));
            float padX = 10 * s, padY = 4 * s, border = Mathf.Max(1f, s);
            float w = textSize.x + 2 * padX + 2 * border;
            float h = textSize.y + 2 * padY + 2 * border;
            float x = Screen.width - 20 * s - w;
            float y = Screen.height - 150 * s - h;
            var box = new Rect(x, y, w, h);

            // Background fill, then the 1px border on all four edges.
            GUI.color = Panel;
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = accent;
            GUI.DrawTexture(new Rect(box.xMin, box.yMin, box.width, border), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(box.xMin, box.yMax - border, box.width, border), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(box.xMin, box.yMin, border, box.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(box.xMax - border, box.yMin, border, box.height), Texture2D.whiteTexture);

            GUI.color = Color.white;
            var inner = new Rect(box.xMin + border + padX, box.yMin + border + padY, textSize.x, textSize.y);
            GUI.Label(inner, text, NativeFonts.ForText(style, text));
        }

        // Builds (or rebuilds when the scaled size changes) a font-applied label style with an explicit colour.
        static GUIStyle Style(ref GUIStyle style, NativeFonts.Face face, int fontSize, Color colour, TextAnchor anchor)
        {
            if (style == null || style.fontSize != fontSize)
            {
                style = new GUIStyle(GUI.skin.label)
                {
                    fontSize = fontSize,
                    alignment = anchor,
                    wordWrap = false,
                    padding = new RectOffset(0, 0, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0),
                };
                NativeFonts.Apply(style, face);
            }
            style.normal.textColor = colour;
            return style;
        }
    }
}
