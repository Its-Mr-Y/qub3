using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // StationUI mounts this companion INSIDE the confirmed Vault. Existing buttons
    // continue to own identify/unlock/plot/list requests; these are disclosures and
    // preview-only navigation, never a second transaction path.
    public sealed class NativeFinishInventory : MonoBehaviour
    {
        NativeFinishPreview stage;
        int acceptedRevision = -1;
        string selectedId;
        string slot = "paint";
        readonly Dictionary<string, Texture2D> rowTextures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        readonly Dictionary<string, GUIStyle> rowStyles = new Dictionary<string, GUIStyle>(StringComparer.Ordinal);
        readonly Dictionary<string, GUIStyle> rowTextStyles = new Dictionary<string, GUIStyle>(StringComparer.Ordinal);
        GUIStyle cachedTextBase;
        int themeRevision = -1;
        static Color RowBgColor => NativeUiTheme.SurfaceCard;
        static Color SwatchBorderColor => Color.Lerp(NativeUiTheme.InkDim, NativeUiTheme.Ink, 0.83f);
        static Color PreviewBgColor => NativeUiTheme.PreviewBg;
        static Color PreviewBorderColor => NativeUiTheme.Border;
        public string SelectedId => selectedId;
        public string SelectedSlot => slot;
        public Texture PreviewTexture => stage ? stage.PreviewTexture : null;

        void Awake() => stage = gameObject.AddComponent<NativeFinishPreview>();
        static void Caption(string value, GUIStyle style) =>
            GUILayout.Label(value, NativeFonts.ForText(style, value));

        static Color ParseColor(string hex, Color fallback) =>
            !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out var color) ? color : fallback;

        static string RarityHex(JObject catalog, string rarity)
        {
            if (!string.IsNullOrEmpty(rarity) && catalog?["PAINT_TIERS"] is JArray tiers)
                foreach (var entry in tiers)
                    if (entry is JArray pair && pair.Count >= 3 && (string)pair[1] == rarity
                        && pair[2]?.Type == JTokenType.String)
                        return (string)pair[2];
            return NativeUiTheme.Hex(NativeUiTheme.Border);
        }

        GUIStyle RowStyle(string rarityHex)
        {
            string key = string.IsNullOrEmpty(rarityHex) ? NativeUiTheme.Hex(NativeUiTheme.Border) : rarityHex;
            if (rowStyles.TryGetValue(key, out var style)
                && rowTextures.TryGetValue(key, out var tex) && tex != null)
                return style;
            const int width = 12, height = 8;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            Color accent = ParseColor(key, NativeUiTheme.Border);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    texture.SetPixel(x, y, x < 3 ? accent : RowBgColor);
            texture.Apply(false, true);
            rowTextures[key] = texture;
            style = new GUIStyle
            {
                padding = new RectOffset(11, 8, 8, 8),
                margin = new RectOffset(0, 0, 0, 0),
                border = new RectOffset(4, 1, 1, 1),
            };
            style.normal.background = texture;
            rowStyles[key] = style;
            return style;
        }

        GUIStyle RowTextStyle(GUIStyle label, string rarityHex)
        {
            if (cachedTextBase != label)
            {
                cachedTextBase = label;
                rowTextStyles.Clear();
            }
            string key = string.IsNullOrEmpty(rarityHex) ? NativeUiTheme.Hex(NativeUiTheme.Ink) : rarityHex;
            if (rowTextStyles.TryGetValue(key, out var style))
                return style;
            style = new GUIStyle(label);
            style.normal.textColor = ParseColor(key, NativeUiTheme.Ink);
            rowTextStyles[key] = style;
            return style;
        }

        void EnsureTheme()
        {
            int rev = NativeUiTheme.Revision;
            if (themeRevision == rev) return;
            ReleaseRowTheme();
            themeRevision = rev;
        }
        void ReleaseRowTheme()
        {
            foreach (var tex in rowTextures.Values)
                if (tex) Destroy(tex);
            rowTextures.Clear();
            rowStyles.Clear();
            rowTextStyles.Clear();
            cachedTextBase = null;
        }
        public void Hide()
        {
            selectedId = null;
            slot = "paint";
            acceptedRevision = -1;
            if (stage) stage.Hide();
        }
        void OnDestroy()
        {
            Hide();
            ReleaseRowTheme();
            themeRevision = -1;
        }

        // navigate = existing StationUI.Navigation, preserving its D-pad focus model.
        // Do NOT use StationUI.Click: preview stays usable while a trade is pending.
        public void Draw(JObject catalog, JObject acceptedProfile, int revision,
            Func<string, string, float, bool> navigate, GUIStyle label, GUIStyle heading)
        {
            EnsureTheme();
            if (heading != null) Caption("Paints and salvage", heading);
            if (!FinishInventoryPresentation.TryBuild(catalog, acceptedProfile, out var snapshot))
            {
                Hide();
                Caption("Paints unavailable. Reconnect to refresh.", label);
                return;
            }
            if (revision != acceptedRevision)
            {
                acceptedRevision = revision;
                if (selectedId != null && !FinishInventoryPresentation.TryPreview(
                    catalog, acceptedProfile, selectedId, slot, out _))
                {
                    selectedId = null;
                    if (stage) stage.Hide();
                }
            }
            if (snapshot.Items.Count == 0 && snapshot.PreviewOptions.Count == 0)
                Caption("Unload an unidentified paint canister or rare salvage at the Hub to use it here.", label);
            foreach (var item in snapshot.Items)
            {
                string rarityHex = RarityHex(catalog, item.Rarity);
                string description = item.Name + " ×" + item.Count + " · "
                    + (item.Tier == null ? "" : item.Tier + " · " + item.Rarity + " · ")
                    + item.Detail + " · " + item.State;
                GUILayout.BeginVertical(RowStyle(rarityHex));
                GUILayout.BeginHorizontal();
                if (!string.IsNullOrEmpty(item.Swatch))
                {
                    var swatchRect = GUILayoutUtility.GetRect(14, 16, GUILayout.Width(14), GUILayout.Height(16));
                    if (Event.current.type == EventType.Repaint)
                    {
                        var box = new Rect(swatchRect.x, swatchRect.y + 1, 14, 14);
                        var prior = GUI.color;
                        GUI.color = ParseColor(item.Swatch, Color.white);
                        GUI.DrawTexture(box, Texture2D.whiteTexture);
                        GUI.color = SwatchBorderColor;
                        GUI.DrawTexture(new Rect(box.x, box.y, box.width, 1), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(box.x, box.yMax - 1, box.width, 1), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(box.x, box.y, 1, box.height), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(box.xMax - 1, box.y, 1, box.height), Texture2D.whiteTexture);
                        GUI.color = prior;
                    }
                    GUILayout.Space(8);
                }
                Caption(description, item.Rarity != null ? RowTextStyle(label, rarityHex) : label);
                GUILayout.EndHorizontal();
                if (item.CanPreview && navigate != null
                    && navigate("finish-preview-" + item.Id,
                        (selectedId == item.Id ? "• " : "") + "Preview " + item.Name, 220))
                    selectedId = item.Id;
                GUILayout.EndVertical();
                GUILayout.Space(6);
            }
            foreach (var item in snapshot.PreviewOptions)
                if (!item.InVault && navigate != null
                    && navigate("finish-preview-" + item.Id,
                        (selectedId == item.Id ? "• " : "") + "Preview " + item.Name, 240))
                    selectedId = item.Id;
            if (selectedId == null) { if (stage) stage.Hide(); return; }
            GUILayout.BeginHorizontal();
            if (navigate != null && navigate("finish-slot-hull", (slot == "paint" ? "• " : "") + "Hull", 96))
                slot = "paint";
            if (navigate != null && navigate("finish-slot-trim", (slot == "trim" ? "• " : "") + "Trim", 96))
                slot = "trim";
            GUILayout.EndHorizontal();
            if (!FinishInventoryPresentation.TryPreview(catalog, acceptedProfile,
                selectedId, slot, out var choice))
            {
                // Current accepted revision removed this key or corrupted its palette.
                selectedId = null;
                if (stage) stage.Hide();
                return;
            }
            Caption(choice.Name + " · " + choice.FinishName + " · "
                + choice.HullName + " · " + (slot == "paint" ? "Hull" : "Trim"), label);
            if (stage)
            {
                stage.Show(choice);
                if (stage.PreviewTexture)
                {
                    var previewRect = GUILayoutUtility.GetRect(280, 160, GUILayout.Width(280), GUILayout.Height(160));
                    if (Event.current.type == EventType.Repaint)
                    {
                        var prior = GUI.color;
                        GUI.color = PreviewBgColor;
                        GUI.DrawTexture(previewRect, Texture2D.whiteTexture);
                        GUI.color = prior;
                        GUI.DrawTexture(previewRect, stage.PreviewTexture, ScaleMode.ScaleToFit);
                        GUI.color = PreviewBorderColor;
                        GUI.DrawTexture(new Rect(previewRect.x, previewRect.y, previewRect.width, 1), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(previewRect.x, previewRect.yMax - 1, previewRect.width, 1), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(previewRect.x, previewRect.y, 1, previewRect.height), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(previewRect.xMax - 1, previewRect.y, 1, previewRect.height), Texture2D.whiteTexture);
                        GUI.color = prior;
                    }
                }
                else Caption("Loading preview…", label);
            }
        }
    }
}
