using System;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Read-only IMGUI view of the pure original controlsHUD policy. Host integration
    // supplies current witnessed input; this component never polls or captures devices.
    public sealed class NativeControlLegend
    {
        GUIStyle label, key, heldKey;
        readonly GUIContent content = new GUIContent();
        int themeRevision = -1;

        void Styles()
        {
            if (label != null && themeRevision == NativeUiTheme.Revision) return;
            themeRevision = NativeUiTheme.Revision;
            label = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
                { fontSize = 11, clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft },
                NativeFonts.Face.ChakraRegular);
            label.normal.textColor = NativeUiTheme.Ink;
            key = NativeFonts.Apply(new GUIStyle(label)
                { fontSize = 10, alignment = TextAnchor.MiddleCenter }, NativeFonts.Face.OxaniumSemiBold);
            key.normal.textColor = NativeUiTheme.AccentSoft;
            heldKey = new GUIStyle(key);
            heldKey.normal.textColor = NativeUiTheme.Surface;
        }

        static void Fill(Rect bounds, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(bounds, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        static void Outline(Rect b, Color color)
        {
            Fill(new Rect(b.x, b.y, b.width, 1), color);
            Fill(new Rect(b.x, b.yMax - 1, b.width, 1), color);
            Fill(new Rect(b.x, b.y, 1, b.height), color);
            Fill(new Rect(b.xMax - 1, b.y, 1, b.height), color);
        }

        // Coordinates mirror original #controls: left20, bottom164, two columns,
        // width min(300px, 28vw-20px). The caller supplies screen pixels; no Matrix
        // or clipping state escapes this presentation-only method.
        public void Draw(ContextControlLegend.Row[] rows, float screenWidth, float screenHeight, float hudScale = 0)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint || rows == null || rows.Length == 0
                || screenWidth <= 0 || screenHeight <= 0) return;
            float scale = hudScale > 0 ? hudScale : Mathf.Min(screenWidth / 1280f, screenHeight / 720f);
            if (scale <= 0) return;
            Styles();
            Matrix4x4 previous = GUI.matrix;
            try
            {
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1)) * previous;
                float width = screenWidth / scale, height = screenHeight / scale;
                float panelWidth = Mathf.Min(300f, width * .28f - 20f);
                if (width <= 700) panelWidth = width - 24f;
                panelWidth = Mathf.Max(90, panelWidth);
                float x = width <= 700 ? 12 : 20, bottom = width <= 700 ? 182 : 164;
                int count = (rows.Length + 1) / 2;
                float rowHeight = 24, gap = 3; // live: #controls { gap:3px 8px }
                float panelHeight = count * rowHeight + (count - 1) * gap + 14;
                float y = height - bottom - panelHeight;
                Fill(new Rect(x, y, panelWidth, panelHeight), NativeUiTheme.WithAlpha(NativeUiTheme.Surface, .80f));
                float cellWidth = (panelWidth - 22) * .5f;
                for (int i = 0; i < rows.Length; i++)
                {
                    var row = rows[i];
                    float cellX = x + 7 + (i % 2) * (cellWidth + 8);
                    float cellY = y + 7 + (i / 2) * (rowHeight + gap);
                    float cursor = cellX;
                    for (int j = 0; j < row.Actions.Length; j++)
                    {
                        if (j > 0) { GUI.Label(new Rect(cursor, cellY + 2, 6, 18), "/", label); cursor += 6; }
                        string value = row.ShortNames[j];
                        float size = Mathf.Min(64, Mathf.Max(19, value.Length * 6.4f + 7));
                        var bounds = new Rect(cursor, cellY + 2, size, 18);
                        if (row.Held[j]) { Fill(bounds, NativeUiTheme.Accent); Outline(bounds, NativeUiTheme.Ink); }
                        else Outline(bounds, NativeUiTheme.Border);
                        content.text = value;
                        content.tooltip = row.FullNames[j];
                        GUIStyle keyStyle = row.Held[j] ? heldKey : key;
                        GUI.Label(bounds, content, NativeFonts.ForText(keyStyle, value));
                        cursor += size;
                    }
                    GUI.Label(new Rect(cursor + 3, cellY + 2, Math.Max(0, cellX + cellWidth - cursor - 3), 18), row.Label, NativeFonts.ForText(label, row.Label));
                }
            }
            finally { GUI.matrix = previous; }
        }
    }
}
