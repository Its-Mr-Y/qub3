using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // No network operation or countdown clock. Uses only accepted Core presentation state.
    public sealed class NativeDeathOverlay
    {
        GUIStyle heading,
            text,
            small,
            button,
            feed;
        Texture2D vignette;
        int themeRevision = -1, vignetteThemeRevision = -1;

        public void Draw(DeathPresentation death, bool menuOpen, double now, System.Action openMenu, bool sourceCenterDrawn = false)
        {
            if (death == null || !death.HasShip)
                return;
            bool themeDirty = themeRevision != NativeUiTheme.Revision;
            if (heading == null || themeDirty)
            {
                heading = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 32,
                    alignment = TextAnchor.MiddleCenter,
                    font = NativeFonts.Get(NativeFonts.Face.OxaniumExtraBold),
                };
                heading.normal.textColor = NativeUiTheme.Danger;
                text = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 18,
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = true,
                    font = NativeFonts.Get(NativeFonts.Face.ChakraRegular),
                };
                text.normal.textColor = NativeUiTheme.Ink;
                small = new GUIStyle(text) { fontSize = 14 };
                small.normal.textColor = NativeUiTheme.InkDim;
                // Browser #feed div: Chakra 14, padding 3px 10px, nowrap, 1px border.
                feed = new GUIStyle(small)
                {
                    alignment = TextAnchor.MiddleLeft,
                    wordWrap = false,
                    richText = true,
                    padding = new RectOffset(10, 10, 3, 3),
                };
            }
            if (button == null || button.normal.background == null || themeDirty)
            {
                button = NativeFonts.Apply(
                    new GUIStyle(NativeMenuSkin.Button(false))
                    {
                        fontSize = 16,
                        fixedHeight = 36,
                    },
                    NativeFonts.Face.ChakraSemiBold
                );
            }
            themeRevision = NativeUiTheme.Revision;
            // Canvas units: the whole overlay follows the Windows display scale (NativeHUD.HudScale).
            float s = NativeHUD.HudScale;
            float cw = Screen.width / s, ch = Screen.height / s;
            Matrix4x4 previousMatrix = GUI.matrix;
            int depth = GUI.depth;
            try
            {
                GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1)) * previousMatrix;
                GUI.depth = -90;
                // Browser feed contains both own and other kills and ghost departures; capped to five / seven seconds.
                if (!menuOpen)
                {
                    // Right-aligned column at top 14, right 16, 4px gap; each row fits its text.
                    float rowY = 14;
                    foreach (var item in death.Feed)
                    {
                        string rich = (item.Rich ?? "")
                            .Replace("#3ee8d2", NativeUiTheme.Hex(NativeUiTheme.Secondary))
                            .Replace("#ff5a4c", NativeUiTheme.Hex(NativeUiTheme.Danger));
                        GUIContent content = new GUIContent(rich);
                        GUIStyle feedStyle = NativeFonts.ForText(feed, rich);
                        Vector2 size = feedStyle.CalcSize(content);
                        float rowW = size.x + 2, rowH = size.y + 2;
                        Rect row = new Rect(cw - 16 - rowW, rowY, rowW, rowH);
                        Color savedFeed = GUI.color;
                        GUI.color = NativeUiTheme.Border; // #4b3173 border
                        GUI.DrawTexture(row, Texture2D.whiteTexture);
                        GUI.color = NativeUiTheme.WithAlpha(NativeUiTheme.InputBg, .72f); // #0c0618
                        GUI.DrawTexture(new Rect(row.x + 1, row.y + 1, rowW - 2, rowH - 2), Texture2D.whiteTexture);
                        GUI.color = savedFeed;
                        GUI.Label(row, content, feedStyle);
                        rowY += rowH + 4;
                    }
                }
                if (death.WasDamaged(now) && !menuOpen)
                {
                    // Browser drawHUD: radial red vignette, alpha = remaining hurt time * 0.5 (0.35 s at hit).
                    float remaining = (float)(death.DamageUntil - now);
                    EnsureVignette(cw, ch);
                    Color previous = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(remaining * 0.5f));
                    GUI.DrawTexture(new Rect(0, 0, cw, ch), vignette);
                    GUI.color = previous;
                }
                if (death.Show && !menuOpen)
                {
                    float width = Mathf.Min(480, cw - 32),
                        x = (cw - width) / 2f;
                    const string menuLabel = "Flight deck · Esc / Start";
                    if (!sourceCenterDrawn)
                    {
                        float y = Mathf.Max(12, ch * .5f - 98);
                        Color saved = GUI.color;
                        GUI.color = NativeUiTheme.Border; // #4b3173 border
                        GUI.DrawTexture(new Rect(x, y, width, 172), Texture2D.whiteTexture);
                        GUI.color = NativeUiTheme.WithAlpha(NativeUiTheme.Surface, 0xe8 / 255f); // #10091ee8
                        GUI.DrawTexture(new Rect(x + 1, y + 1, width - 2, 170), Texture2D.whiteTexture);
                        GUI.color = NativeUiTheme.Danger; // #ff4567 top accent
                        GUI.DrawTexture(new Rect(x, y, width, 2), Texture2D.whiteTexture);
                        GUI.color = saved;
                        GUI.Label(
                            new Rect(x + 12, y + 12, width - 24, 42),
                            DeathPresentation.Heading, // browser death HUD writer overwrites any cause title
                            heading
                        );
                        GUI.Label(new Rect(x + 12, y + 56, width - 24, 32), death.Detail, NativeFonts.ForText(text, death.Detail));
                        if (death.Cause != null)
                            GUI.Label(new Rect(x + 12, y + 88, width - 24, 25), death.Cause, NativeFonts.ForText(small, death.Cause));
                        if (
                            GUI.Button(
                                new Rect(x + 90, y + 121, width - 180, 36),
                                menuLabel,
                                NativeFonts.ForText(button, menuLabel)
                            )
                        )
                            openMenu();
                    }
                    else
                    {
                        GUIStyle causeStyle = death.Cause != null ? NativeFonts.ForText(small, death.Cause) : null;
                        float causeH = causeStyle != null ? Mathf.Max(22f, causeStyle.CalcHeight(new GUIContent(death.Cause), width - 24f)) : 0f;
                        float boxH = (death.Cause != null ? 12f + causeH + 10f : 12f) + 36f + 12f;
                        float y = Mathf.Clamp(Mathf.Max(ch * .30f + 92f, ch * .5f - 10f), 12f, Mathf.Max(12f, ch - boxH - 12f));
                        Color saved = GUI.color;
                        GUI.color = NativeUiTheme.Border; // #4b3173 border
                        GUI.DrawTexture(new Rect(x, y, width, boxH), Texture2D.whiteTexture);
                        GUI.color = NativeUiTheme.WithAlpha(NativeUiTheme.Surface, 0xe8 / 255f); // #10091ee8
                        GUI.DrawTexture(new Rect(x + 1, y + 1, width - 2, boxH - 2), Texture2D.whiteTexture);
                        GUI.color = NativeUiTheme.Danger; // #ff4567 top accent
                        GUI.DrawTexture(new Rect(x, y, width, 2), Texture2D.whiteTexture);
                        GUI.color = saved;
                        float btnY = y + 12f;
                        if (death.Cause != null)
                        {
                            GUI.Label(new Rect(x + 12, y + 12f, width - 24, causeH), death.Cause, causeStyle);
                            btnY += causeH + 10f;
                        }
                        if (
                            GUI.Button(
                                new Rect(x + 90, btnY, width - 180, 36),
                                menuLabel,
                                NativeFonts.ForText(button, menuLabel)
                            )
                        )
                            openMenu();
                    }
                }
            }
            finally
            {
                GUI.depth = depth;
                GUI.matrix = previousMatrix;
            }
        }

        // Cached radial alpha ramp in canvas units: clear at min(W,H)*0.35, full red alpha at max(W,H)*0.7.
        // Rebuilt only when the canvas size changes; the hurt strength is applied through GUI.color.
        void EnsureVignette(float cw, float ch)
        {
            int w = Mathf.Max(1, Mathf.RoundToInt(cw / 8)), h = Mathf.Max(1, Mathf.RoundToInt(ch / 8));
            if (vignette != null && vignette.width == w && vignette.height == h
                && vignetteThemeRevision == NativeUiTheme.Revision)
                return;
            vignetteThemeRevision = NativeUiTheme.Revision;
            if (vignette != null)
                Object.Destroy(vignette);
            float r0 = Mathf.Min(w, h) * 0.35f, r1 = Mathf.Max(w, h) * 0.7f;
            float cx = w / 2f, cy = h / 2f;
            Color32 danger = NativeUiTheme.Danger;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float dy = y + .5f - cy;
                for (int x = 0; x < w; x++)
                {
                    float dx = x + .5f - cx;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01((d - r0) / (r1 - r0)) * 255f);
                    pixels[y * w + x] = new Color32(danger.r, danger.g, danger.b, a);
                }
            }
            vignette = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            vignette.SetPixels32(pixels);
            vignette.Apply(false);
        }
    }
}
