using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.FishingPolicy;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Opt-in receive-only IMGUI surface. No local fish phase/outcome is ever synthesized.
    public sealed class NativeFishingHUD : MonoBehaviour
    {
        NativeApp app;
        Game previous;
        World world;
        int generation, mid, spawn;
        long epoch;
        JObject card;
        FishingCatchArtFacts artFacts;
        CreatureCollectionPreview sprite;
        Vector2 cardScroll;
        double cardUntil;
        int noticeSeen; double noticeUntil; string noticeTitle, noticeDetail, bigNote;
        Texture2D gradientTexture;
        string gradientKey;
        int themeRevision = -1;
        GUIStyle label, catchStyle, nameStyle, detailStyle, loreStyle, factStyle, button;
        GUIStyle noticeTitleStyle, noticeShadowStyle, noticeDetailStyle, bigNoteStyle, statusStyle;
        static Color InkColor => NativeUiTheme.Ink;
        static Color DimColor => NativeUiTheme.InkDim;
        static Color LineColor => NativeUiTheme.Border;
        public void Attach(NativeApp host)
        {
            app = host;
            // Separate from StationUI's Journey preview. That component owns its
            // collection selection; this receives only a current server catch.
            sprite = gameObject.AddComponent<CreatureCollectionPreview>();
        }
        void HideSprite() { if (sprite) sprite.Hide(); }
        void OnDisable() { HideSprite(); }
        void OnDestroy()
        {
            HideSprite();
            if (gradientTexture != null) { Destroy(gradientTexture); gradientTexture = null; }
            gradientKey = null;
        }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        public bool CatchCardVisibleForSmoke => card != null && Time.realtimeSinceStartupAsDouble < cardUntil;
#endif
        bool Current(Game g) => g != null && g.FishingScopeCurrent() && g.Generation == generation
            && g.WorldEpoch == epoch && g.MatchMid == mid && g.Predictor.Spawn == spawn
            && ReferenceEquals(g.World, world);
        void Update()
        {
            var g = app?.CurrentGame;
            if (g == null || !g.FishingScopeCurrent())
            { previous = null; card = null; noticeUntil = 0; noticeSeen = 0; artFacts = null; HideSprite(); return; }
            if (!ReferenceEquals(previous, g) || !ReferenceEquals(world, g.World)
                || generation != g.Generation || epoch != g.WorldEpoch
                || mid != g.MatchMid || spawn != g.Predictor.Spawn)
            {
                previous = g; world = g.World; generation = g.Generation;
                epoch = g.WorldEpoch; mid = g.MatchMid; spawn = g.Predictor.Spawn;
                card = null; artFacts = null; cardScroll = Vector2.zero; HideSprite();
                noticeUntil = 0; noticeSeen = g.Fishing.NoticeSeq;
            }
            if (g.Fishing.NoticeSeq != noticeSeen)
            {
                noticeSeen = g.Fishing.NoticeSeq;
                noticeTitle = g.Fishing.NoticeTitle; noticeDetail = g.Fishing.NoticeDetail; bigNote = g.Fishing.BigNote;
                noticeUntil = Time.realtimeSinceStartupAsDouble + g.Fishing.NoticeSeconds;
            }
            if (g.Fishing.CatchCardPending && g.Fishing.LastCatch != null)
            {
                card = (JObject)g.Fishing.LastCatch.DeepClone(); cardUntil = Time.realtimeSinceStartupAsDouble + 6.5;
                cardScroll = Vector2.zero; artFacts = null; HideSprite();
                if (StationUI.Catalog != null)
                    FishingCatchArtFacts.TryRead(card, StationUI.Catalog, CreatureArt.Catalog, out artFacts);
                g.Fishing.AcknowledgeCard();
            }
            // Original peachTrailStart closes the catch card. Keep a receipt witness
            // across an immediately following peachPocket/peachMark in the same Pump.
            if (FishingCatchCardText.RetiredByTrail(card, g.Fishing.RetiredCatchTag)
                || card != null && Time.realtimeSinceStartupAsDouble > cardUntil) card = null;
            if (card == null || artFacts == null || app.IsOverlayOpen) HideSprite();
            else sprite?.Show(artFacts.Id, true); // confirmed private catch, NOT collection profile mutation
        }
        static void CopyState(GUIStyleState target, GUIStyleState source)
        {
            target.background = source.background;
            target.textColor = source.textColor;
        }
        static void ApplyButtonSkin(GUIStyle target, GUIStyle source)
        {
            CopyState(target.normal, source.normal);
            CopyState(target.onNormal, source.onNormal);
            CopyState(target.hover, source.hover);
            CopyState(target.onHover, source.onHover);
            CopyState(target.active, source.active);
            CopyState(target.onActive, source.onActive);
            CopyState(target.focused, source.focused);
            CopyState(target.onFocused, source.onFocused);
            target.border = new RectOffset(source.border.left, source.border.right, source.border.top, source.border.bottom);
            target.padding = new RectOffset(source.padding.left, source.padding.right, source.padding.top, source.padding.bottom);
            target.margin = new RectOffset(source.margin.left, source.margin.right, source.margin.top, source.margin.bottom);
            target.alignment = source.alignment;
            target.font = source.font;
            target.fontStyle = source.fontStyle;
            target.richText = false;
        }
        static GUIStyle TextStyle(GUIStyle baseStyle, string text)
        {
            GUIStyle resolved = NativeFonts.ForText(baseStyle, text);
            if (!ReferenceEquals(resolved, baseStyle))
            {
                resolved.fontSize = baseStyle.fontSize;
                resolved.normal.textColor = baseStyle.normal.textColor;
                resolved.alignment = baseStyle.alignment;
                resolved.wordWrap = baseStyle.wordWrap;
            }
            return resolved;
        }
        void Styles()
        {
            if (label != null && button != null && button.normal.background != null
                && themeRevision == NativeUiTheme.Revision) return;
            themeRevision = NativeUiTheme.Revision;
            label = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter };
            NativeFonts.Apply(label, NativeFonts.Face.ChakraRegular);
            label.normal.textColor = InkColor;
            catchStyle = new GUIStyle(label) { fontSize = 18, wordWrap = true };
            NativeFonts.Apply(catchStyle, NativeFonts.Face.OxaniumExtraBold);
            nameStyle = new GUIStyle(catchStyle) { alignment = TextAnchor.UpperLeft, fontSize = 18 };
            detailStyle = new GUIStyle(label) { alignment = TextAnchor.UpperLeft, fontSize = 12, wordWrap = true };
            loreStyle = new GUIStyle(label) { alignment = TextAnchor.UpperLeft, fontSize = 13, wordWrap = true };
            factStyle = new GUIStyle(detailStyle);
            factStyle.normal.textColor = DimColor;
            button = new GUIStyle(GUI.skin.button) { fontSize = 14, wordWrap = true };
            ApplyButtonSkin(button, NativeMenuSkin.Button(false));
            noticeTitleStyle = new GUIStyle(label);
            noticeShadowStyle = new GUIStyle(label);
            noticeDetailStyle = new GUIStyle(label);
            bigNoteStyle = new GUIStyle(label);
            statusStyle = new GUIStyle(label);
        }
        // Sets font face, size (already HudScale-adjusted) and colour before measuring or drawing.
        static void Sized(GUIStyle style, NativeFonts.Face face, float size, Color colour, TextAnchor anchor)
        {
            NativeFonts.Apply(style, face);
            style.fontSize = Mathf.Max(1, Mathf.RoundToInt(size));
            style.alignment = anchor;
            style.wordWrap = true;
            style.normal.textColor = colour;
        }
        static Color Faded(Color c, float alpha) => new Color(c.r, c.g, c.b, c.a * alpha);
        // Source datum.Font is CSS: "12px" / "11px" Chakra Regular, "600 13px" Chakra SemiBold,
        // "800 30px" Oxanium ExtraBold. The leading weight selects the face; the trailing px is the size.
        static void ParseGaugeFont(string font, out NativeFonts.Face face, out float size)
        {
            face = NativeFonts.Face.ChakraRegular;
            size = 12;
            if (string.IsNullOrEmpty(font)) return;
            var parts = font.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return;
            string px = parts[parts.Length - 1];
            if (px.EndsWith("px", StringComparison.Ordinal) && float.TryParse(px.Substring(0, px.Length - 2),
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsed)
                && parsed > 0)
                size = parsed;
            int weight = 400;
            if (parts.Length >= 2 && int.TryParse(parts[0], out int parsedWeight)) weight = parsedWeight;
            if (weight >= 800) face = NativeFonts.Face.OxaniumExtraBold;
            else if (weight >= 600) face = NativeFonts.Face.ChakraSemiBold;
        }
        // Datum values are canvas px; the caller has already set GUI.matrix to HudScale.
        void DrawGaugeText(HudDatum datum)
        {
            ParseGaugeFont(datum.Font, out var face, out float size);
            NativeFonts.Apply(label, face);
            label.fontSize = Mathf.Max(1, Mathf.RoundToInt(size));
            label.wordWrap = false;
            Color ink = Paint(datum.Color);
            string align = datum.Align;
            label.alignment = align == "left" ? TextAnchor.MiddleLeft
                : align == "right" ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter;
            float width = datum.Values.Count >= 3 ? (float)datum.Values[2] : 530;
            float x = (float)datum.Values[0], y = (float)datum.Values[1];
            // Canvas baseline is alphabetic; centre the box .36em above it with height headroom for 30px headings.
            float centreY = y - .36f * size;
            float boxH = Mathf.Max(28f, size * 1.45f);
            float left = align == "left" ? x : align == "right" ? x - width : x - width * .5f;
            var box = new Rect(left, centreY - boxH * .5f, width, boxH);
            if (datum.ShadowBlur.HasValue && datum.ShadowBlur.Value > 0)
            {
                Color shadowColor = Paint(datum.ShadowColor);
                shadowColor.a *= ink.a;
                label.normal.textColor = shadowColor;
                GUI.Label(new Rect(box.x + 1.5f, box.y + 1.5f, box.width, box.height), datum.Text, TextStyle(label, datum.Text));
            }
            label.normal.textColor = ink;
            GUI.Label(box, datum.Text, TextStyle(label, datum.Text));
        }
        static Color Paint(string color)
        {
            if (color == "@gradient0") return NativeUiTheme.WithAlpha(NativeUiTheme.AccentSoft, .55f);
            if (string.Equals(color, "rgba(6,9,15,.75)", StringComparison.OrdinalIgnoreCase))
                return NativeUiTheme.RemapLegacy(color, Color.white);
            if (color != null && color.StartsWith("rgba(", StringComparison.Ordinal))
            {
                var values = color.Substring(5, color.Length - 6).Split(',');
                if (values.Length == 4 && float.TryParse(values[0], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float r)
                    && float.TryParse(values[1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float g)
                    && float.TryParse(values[2], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float b)
                    && float.TryParse(values[3], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float a))
                    return new Color(r / 255f, g / 255f, b / 255f, a);
            }
            return NativeUiTheme.RemapLegacy(color, Color.white);
        }
        static void Fill(Rect rect, Color color)
        {
            Color old = GUI.color; GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }
        Texture2D GradientTexture(HudDatum datum)
        {
            var stops = datum?.Stops;
            if (stops == null || stops.Count == 0) return null;
            var sb = new System.Text.StringBuilder();
            sb.Append(NativeUiTheme.Revision).Append('|');
            for (int i = 0; i < stops.Count; i++)
                sb.Append(stops[i].Offset.ToString("R", System.Globalization.CultureInfo.InvariantCulture))
                    .Append(':').Append(stops[i].Color).Append(';');
            string key = sb.ToString();
            if (gradientTexture != null && gradientKey == key) return gradientTexture;
            const int width = 256;
            if (gradientTexture == null)
                gradientTexture = new Texture2D(width, 1, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
            var colors = new Color[stops.Count];
            for (int i = 0; i < stops.Count; i++) colors[i] = Paint(stops[i].Color);
            var pixels = new Color[width];
            for (int x = 0; x < width; x++)
            {
                float t = x / (float)(width - 1);
                if (t <= stops[0].Offset) pixels[x] = colors[0];
                else if (t >= stops[stops.Count - 1].Offset) pixels[x] = colors[stops.Count - 1];
                else
                {
                    Color c = colors[colors.Length - 1];
                    for (int i = 0; i < stops.Count - 1; i++)
                    {
                        double a = stops[i].Offset, b = stops[i + 1].Offset;
                        if (t <= b)
                        {
                            float u = b > a ? (float)((t - a) / (b - a)) : 1f;
                            c = Color.Lerp(colors[i], colors[i + 1], Mathf.Clamp01(u));
                            break;
                        }
                    }
                    pixels[x] = c;
                }
            }
            gradientTexture.SetPixels(pixels);
            gradientTexture.Apply(false);
            gradientKey = key;
            return gradientTexture;
        }
        static bool RockCellMined(Game game, int rock, int support)
        {
            if (game?.World?.Bodies == null) return false;
            foreach (var body in game.World.Bodies)
            {
                var field = body.Field;
                if (field == null || field.FieldId != rock) continue;
                try { return field.IsRemoved(support); } catch (Exception) { return false; }
            }
            return false;
        }
        static Rect RectOf(FishingCatchCardLayout.Box box) =>
            new Rect((float)box.X, (float)box.Y, (float)box.Width, (float)box.Height);
        void DrawCard(FishingCatchCardLayout.Box box)
        {
            if (card == null || Time.realtimeSinceStartupAsDouble >= cardUntil) return;
            float s = NativeHUD.HudScale;
            var area = RectOf(box);
            Fill(area, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, .90f));
            // 1px #2b3540 border, drawn as four edge fills.
            Fill(new Rect(area.x, area.y, area.width, 1), LineColor);
            Fill(new Rect(area.x, area.yMax - 1, area.width, 1), LineColor);
            Fill(new Rect(area.x, area.y, 1, area.height), LineColor);
            Fill(new Rect(area.xMax - 1, area.y, 1, area.height), LineColor);
            string id = (string)card["id"];
            if (id == null || !FishingCatalog.FishById.TryGetValue(id, out var fish)) return;
            Sized(catchStyle, NativeFonts.Face.OxaniumExtraBold, 18 * s, InkColor, TextAnchor.MiddleCenter);
            if (artFacts == null)
            {
                // Mismatched resource/species identity cannot display another fish's
                // lore or mesh. Retain the confirmed received text only.
                string receipt = FishingCatchCardText.FromReceipt(card, fish);
                GUI.Label(new Rect(area.x + 9, area.y + 5, area.width - 18, area.height - 10),
                    receipt, TextStyle(catchStyle, receipt));
                return;
            }
            const float icon = 72, gap = 12;
            Sized(nameStyle, NativeFonts.Face.OxaniumExtraBold, 18 * s, InkColor, TextAnchor.UpperLeft);
            Sized(detailStyle, NativeFonts.Face.ChakraRegular, 13 * s, DimColor, TextAnchor.UpperLeft);
            Sized(loreStyle, NativeFonts.Face.ChakraRegular, 13 * s, InkColor, TextAnchor.UpperLeft);
            Sized(factStyle, NativeFonts.Face.ChakraRegular, 13 * s, InkColor, TextAnchor.UpperLeft);
            Sized(statusStyle, NativeFonts.Face.ChakraRegular, 12 * s, DimColor, TextAnchor.UpperLeft);
            // Keep the content narrower than the viewport after Unity adds its
            // vertical scrollbar; avoid horizontal clipping on narrow windows.
            float contentWidth = (float)FishingCatchCardLayout.ContentWidth(box);
            float textX = icon + gap, textWidth = Mathf.Max(1, contentWidth - textX);
            string title = artFacts.Name + ((bool)card["first"] ? " · New" : "");
            string status = FishingCatchCardText.FromReceipt(card, fish);
            status = status.Substring(status.IndexOf('\n') + 1); // same accepted outcome/XP, no second catch
            nameStyle.normal.textColor = Paint(artFacts.TitleColor);
            var titleStyle = TextStyle(nameStyle, title);
            var subStyle = TextStyle(detailStyle, artFacts.Subtitle);
            var flavorStyle = TextStyle(loreStyle, artFacts.Flavor);
            var descStyle = TextStyle(factStyle, artFacts.Description);
            var stStyle = TextStyle(statusStyle, status);
            float titleHeight = titleStyle.CalcHeight(new GUIContent(title), textWidth);
            float detailY = titleHeight + 3;
            float detailHeight = subStyle.CalcHeight(new GUIContent(artFacts.Subtitle), textWidth);
            float loreY = Mathf.Max(icon, detailY + detailHeight) + 8;
            float loreHeight = flavorStyle.CalcHeight(new GUIContent(artFacts.Flavor), contentWidth);
            float factY = loreY + loreHeight + 5;
            float factHeight = descStyle.CalcHeight(new GUIContent(artFacts.Description), contentWidth);
            float statusY = factY + factHeight + 8;
            float statusHeight = stStyle.CalcHeight(new GUIContent(status), contentWidth);
            float contentHeight = statusY + statusHeight + 8;
            GUISkin prevSkin = GUI.skin;
            GUI.skin = NativeMenuSkin.Skin;
            try
            {
                cardScroll = GUI.BeginScrollView(new Rect(area.x + 8, area.y + 5, area.width - 16, area.height - 10),
                    cardScroll, new Rect(0, 0, contentWidth, contentHeight), false, false);
                if (sprite && sprite.SelectedId == id && sprite.HasSubject && sprite.PreviewTexture != null)
                    GUI.DrawTexture(new Rect(0, 0, icon, icon), sprite.PreviewTexture, ScaleMode.ScaleToFit);
                GUI.Label(new Rect(textX, 0, textWidth, titleHeight), title, titleStyle);
                GUI.Label(new Rect(textX, detailY, textWidth, detailHeight), artFacts.Subtitle, subStyle);
                GUI.Label(new Rect(0, loreY, contentWidth, loreHeight), artFacts.Flavor, flavorStyle);
                GUI.Label(new Rect(0, factY, contentWidth, factHeight), artFacts.Description, descStyle);
                GUI.Label(new Rect(0, statusY, contentWidth, statusHeight), status, stStyle);
                GUI.EndScrollView();
            }
            finally { GUI.skin = prevSkin; }
        }
        void OnGUI()
        {
            var g = app?.CurrentGame;
            if (!Current(g) || app.IsOverlayOpen) return;
            Styles();
            float s = NativeHUD.HudScale;
            // One policy draw for each source-equivalent visible HUD draw, NOT Update or fixed steps.
            if (Event.current.type == EventType.Repaint)
            {
                var facts = FishingProfileFacts.Read(g.Station.Profile);
                var tool = g.Fitted.Get("tool");
                var reticle = NativeHUD.ReticleScreen(app, g) / s;
                V3 playerPos = g.Predictor.State.Position;
                V3? peachPuff = null;
                if (g.Sector == "haven" && g.Fishing.PeachSites.Count > 0)
                {
                    double best = double.MaxValue;
                    foreach (var site in g.Fishing.PeachSites)
                    {
                        if (RockCellMined(g, site.Rock, site.Support)) continue;
                        double d = (site.Puff - playerPos).Length;
                        if (d < best) { best = d; peachPuff = site.Puff; }
                    }
                }
                var context = new FishingHudContext
                {
                    HasPlayer = true, PlayerAlive = g.LocalAlive, State = "match", Sector = g.Sector,
                    Tool = app.FishingToolMode, FitKnown = tool != null,
                    FitToolId = tool?.Id, ViewWidth = Screen.width / s,
                    ReticleX = reticle.x, ReticleY = reticle.y,
                    AnimationSeconds = Time.realtimeSinceStartupAsDouble,
                    Offer = g.Fishing.OfferedTag.HasValue,
                    Pocket = g.Fishing.Pocket.HasValue,
                    Trail = g.Fishing.Trail != null && g.Fishing.TrailTag != null,
                    PeachPuff = peachPuff,
                    PlayerVisualPosition = playerPos,
                    BaitKnown = facts.BaitKnown,
                    BaitItem = facts.BaitItem, BaitCount = facts.BaitCount,
                    FishingXp = facts.FishingXp,
                };
                // Unknown sites/bait/fit suppress only unavailable hints, never invent proximity.
                if (g.Fishing.Phase.TryDraw(context, Time.realtimeSinceStartupAsDouble * 1000,
                    out var frame, out _) && frame.Admitted)
                {
                    // Datum values are canvas px: draw them under a HudScale matrix, then restore.
                    Matrix4x4 hudMatrix = GUI.matrix;
                    GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
                    try
                    {
                        HudDatum latestGradient = null;
                        foreach (var datum in frame.Data)
                        {
                            if (datum.Kind == "gradient") latestGradient = datum;
                            else if (datum.Kind == "rect")
                            {
                                var rect = new Rect((float)datum.Values[0], (float)datum.Values[1],
                                    (float)datum.Values[2], (float)datum.Values[3]);
                                if (datum.Color != null && datum.Color.StartsWith("@gradient", StringComparison.Ordinal)
                                    && latestGradient != null)
                                {
                                    var tex = GradientTexture(latestGradient);
                                    if (tex != null)
                                    {
                                        Color oldColor = GUI.color; GUI.color = Color.white;
                                        GUI.DrawTexture(rect, tex);
                                        GUI.color = oldColor;
                                        continue;
                                    }
                                }
                                Fill(rect, Paint(datum.Color));
                            }
                            else if (datum.Kind == "text" && !string.IsNullOrEmpty(datum.Text))
                                DrawGaugeText(datum);
                        }
                    }
                    finally { GUI.matrix = hudMatrix; }
                }
            }
            if (Event.current.type == EventType.Repaint && Time.realtimeSinceStartupAsDouble < noticeUntil)
            {
                float a = Mathf.Clamp01((float)(noticeUntil - Time.realtimeSinceStartupAsDouble) / .5f);
                Color old = GUI.color; GUI.color = new Color(1, 1, 1, a);
                // Live #center: top 30%, Oxanium ExtraBold 40 with a black shadow; detail is Chakra SemiBold 16 dim.
                float titleTop = Screen.height * .3f, titleSize = 40 * s;
                float titleH = Mathf.Ceil(titleSize * 1.25f);
                if (!string.IsNullOrEmpty(noticeTitle))
                {
                    Sized(noticeShadowStyle, NativeFonts.Face.OxaniumExtraBold, titleSize, Color.black, TextAnchor.UpperCenter);
                    Sized(noticeTitleStyle, NativeFonts.Face.OxaniumExtraBold, titleSize, InkColor, TextAnchor.UpperCenter);
                    var titleRect = new Rect(0, titleTop, Screen.width, titleH);
                    GUI.Label(new Rect(titleRect.x, titleRect.y + 2 * s, titleRect.width, titleRect.height), noticeTitle, TextStyle(noticeShadowStyle, noticeTitle));
                    GUI.Label(titleRect, noticeTitle, TextStyle(noticeTitleStyle, noticeTitle));
                }
                if (!string.IsNullOrEmpty(noticeDetail))
                {
                    Sized(noticeDetailStyle, NativeFonts.Face.ChakraSemiBold, 16 * s, DimColor, TextAnchor.UpperCenter);
                    var detStyle = TextStyle(noticeDetailStyle, noticeDetail);
                    float detailH = detStyle.CalcHeight(new GUIContent(noticeDetail), Screen.width);
                    GUI.Label(new Rect(0, titleTop + titleH, Screen.width, detailH), noticeDetail, detStyle);
                }
                // Live #bignote: centred, width min(800, 92vw), padding 16, rgba(20,5,5,.92), 2px #ffb35c border.
                if (!string.IsNullOrEmpty(bigNote))
                {
                    float boxW = Mathf.Min(800 * s, .92f * Screen.width), pad = 16 * s;
                    Sized(bigNoteStyle, NativeFonts.Face.OxaniumExtraBold, 34 * s, Color.white, TextAnchor.MiddleCenter);
                    var bigStyle = TextStyle(bigNoteStyle, bigNote);
                    float textW = boxW - 2 * pad;
                    float boxH = bigStyle.CalcHeight(new GUIContent(bigNote), textW) + 2 * pad;
                    var box = new Rect((Screen.width - boxW) * .5f, (Screen.height - boxH) * .5f, boxW, boxH);
                    Fill(box, Faded(NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceCard, .94f), a));
                    var border = Faded(NativeUiTheme.Gold, a);
                    float b = 2 * s;
                    Fill(new Rect(box.x, box.y, box.width, b), border);
                    Fill(new Rect(box.x, box.yMax - b, box.width, b), border);
                    Fill(new Rect(box.x, box.y, b, box.height), border);
                    Fill(new Rect(box.xMax - b, box.y, b, box.height), border);
                    GUI.Label(new Rect(box.x + pad, box.y + pad, textW, boxH - 2 * pad), bigNote, bigStyle);
                }
                GUI.color = old;
            }
            if (!FishingCatchCardLayout.TryFor(Screen.width, Screen.height,
                out var cardBox, out var tagBox, out var keepBox, out var markBox)) return;
            if (card != null) DrawCard(cardBox);
            // A catch receipt is not a local action grant across death, overlay or scope change.
            if (!g.LocalAlive) return;
            if (g.Fishing.OfferedTag.HasValue && g.Sector == "haven")
            {
                int tag = g.Fishing.OfferedTag.Value;
                var a = RectOf(tagBox);
                var b = RectOf(keepBox);
                if (GUI.Button(a, "TAG PEACHSKIP", button)) g.FishingRequest("fishTag", tag);
                // Node fishKeep only clears the offer: it cannot put a discarded fish in cargo.
                if (GUI.Button(b, "DISMISS TAG OFFER", button))
                    g.FishingRequest("fishKeep", tag);
            }
            else if (g.Fishing.PocketTag.HasValue && g.Sector == "haven")
            {
                int tag = g.Fishing.PocketTag.Value;
                if (GUI.Button(RectOf(markBox), "MARK PEACHSKIP", button))
                    g.FishingRequest("fishMark", tag);
            }
        }
    }
}
