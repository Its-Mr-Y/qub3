using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // A read-only companion for StationUI's confirmed Hangar profile. No buttons,
    // transactions, local equip, credits, upgrades, or client-side progression.
    public static class NativeHangarStatistics
    {
        static readonly Color LineColor = new Color(75 / 255f, 49 / 255f, 115 / 255f, 1f);
        static readonly Color TrackColor = new Color(36 / 255f, 22 / 255f, 61 / 255f, 1f);
        static readonly Color AllyColor = new Color(60 / 255f, 240 / 255f, 255 / 255f, 1f);
        static readonly Color InkColor = new Color(243 / 255f, 236 / 255f, 255 / 255f, 1f);
        static GUIStyle cachedLabelBase, rowLabelStyle, valueStyle, deltaStyle;

        static void EnsureRowStyles(GUIStyle label)
        {
            if (rowLabelStyle != null && valueStyle != null && deltaStyle != null && cachedLabelBase == label) return;
            cachedLabelBase = label;
            rowLabelStyle = new GUIStyle(label)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                margin = new RectOffset(0, 0, 0, 0),
                padding = new RectOffset(0, 0, 0, 0),
            };
            valueStyle = new GUIStyle(label)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleRight,
                wordWrap = false,
                margin = new RectOffset(0, 0, 0, 0),
                padding = new RectOffset(0, 0, 0, 0),
            };
            valueStyle.normal.textColor = InkColor;
            NativeFonts.Apply(valueStyle, NativeFonts.Face.OxaniumSemiBold);
            deltaStyle = new GUIStyle(label) { richText = true };
        }

        static void Caption(string text, GUIStyle style) =>
            GUILayout.Label(text, NativeFonts.ForText(style, text));

        public static void Draw(JObject verifiedCatalog, JToken acceptedStationProfile,
            GUIStyle label, GUIStyle heading, string comparedHullId = null)
        {
            GUILayout.Space(12);
            var divider = GUILayoutUtility.GetRect(10, 1, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                var prior = GUI.color;
                GUI.color = LineColor;
                GUI.DrawTexture(divider, Texture2D.whiteTexture);
                GUI.color = prior;
            }
            GUILayout.Space(10);
            Caption("Ranked stats · base hull, weapons and shield (no sector gear/upgrades)", heading);
            if (!HangarRankedStatistics.TryBuild(verifiedCatalog,
                acceptedStationProfile?["lo"], out var snapshot))
            {
                Caption("Ranked comparison unavailable for this confirmed loadout.", label);
                return;
            }
            EnsureRowStyles(label);
            Caption(snapshot.Summary, label);
            Caption("Primary · " + snapshot.Primary.Name + " — " + snapshot.Primary.Label, label);
            Caption("Secondary · " + snapshot.Secondary.Name + " — " + snapshot.Secondary.Label, label);
            Caption("Hull skill · " + snapshot.HullSkill.Name + ": "
                + snapshot.HullSkill.Description, label);
            GUILayout.Space(4);
            foreach (var row in snapshot.Rows)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(row.Label, NativeFonts.ForText(rowLabelStyle, row.Label), GUILayout.Width(116), GUILayout.Height(18));
                GUILayout.Space(10);
                var cell = GUILayoutUtility.GetRect(60, 18, GUILayout.ExpandWidth(true), GUILayout.Height(18));
                if (Event.current.type == EventType.Repaint)
                {
                    var bar = new Rect(cell.x, cell.y + (cell.height - 8f) * 0.5f, cell.width, 8f);
                    var color = GUI.color;
                    GUI.color = TrackColor;
                    GUI.DrawTexture(bar, Texture2D.whiteTexture);
                    GUI.color = AllyColor;
                    GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * (float)(row.Percent / 100),
                        bar.height), Texture2D.whiteTexture);
                    GUI.color = color;
                }
                GUILayout.Space(10);
                GUILayout.Label(row.Text, NativeFonts.ForText(valueStyle, row.Text), GUILayout.Width(68), GUILayout.Height(18));
                GUILayout.EndHorizontal();
                GUILayout.Space(5);
            }
            if (string.IsNullOrEmpty(comparedHullId))
            {
                Caption("Choose Compare beside a fleet hull to inspect catalog base stats. No equip or trial.", label);
                return;
            }
            if (comparedHullId == snapshot.HullId)
            {
                Caption("Comparison selection is your confirmed hull. Choose another hull.", label);
                return;
            }
            if (!HullComparisonPresentation.TryBuild(verifiedCatalog, acceptedStationProfile as JObject,
                comparedHullId, out var comparison))
            {
                Caption("Hull comparison unavailable for this confirmed loadout or catalog hull.", label);
                return;
            }
            Caption("Compare: " + comparison.Preview.HullName + " vs confirmed "
                + comparison.Confirmed.HullName + " · base ranked stats", heading);
            Caption(comparison.Disclosure, label);
            Caption("Catalog hull skill · " + comparison.Preview.HullSkill.Name + ": "
                + comparison.Preview.HullSkill.Description, label);
            foreach (var row in comparison.Rows)
            {
                string deltaText = row.Delta ?? "";
                string deltaMarkup = deltaText.StartsWith("+")
                    ? "<color=#3cf0ff>" + deltaText + "</color>"
                    : deltaText.StartsWith("-")
                        ? "<color=#ff4567>" + deltaText + "</color>"
                        : deltaText;
                string line = row.Label + " · " + row.Confirmed + " → " + row.Preview
                    + " (" + deltaMarkup + ")";
                Caption(line, deltaStyle);
            }
        }
    }
}
