using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Browser renderSkills: compact pixel-icon skill board, one shared detail card, fish log under Fishing.
    // Accepted profile facts only; no local XP or level is inferred.
    public sealed partial class StationUI
    {
        string skillSelected = "mining";
        bool collectionDragging;

        // _partB.js SKPIX / SKPAL.
        static readonly Dictionary<string, string[]> SkillPixels = new Dictionary<string, string[]>
        {
            ["mining"] = new[] { "..ssssssss..", ".ssshhhsssss", "ss...hh...ss", ".....hh.....", ".....hh.....", "....hh......", "...hh.......", "..hh........", ".hh.........", "hh..........", "h...........", "............" },
            ["salvage"] = new[] { "..oo....oo..", ".ohh....hho.", ".ohh....hho.", ".ohh....hho.", ".oooo..oooo.", ".oooo..oooo.", ".oooo..oooo.", "..oooooooo..", "...oooooo...", "....oooo....", "............", "............" },
            ["engineering"] = new[] { ".ss....ss...", ".sss..sss...", "..ssssss....", "...ssss.....", "....ss......", "....ss......", "....ss......", "....ss......", "...ssss.....", "..ss..ss....", "..ssssss....", "...ssss....." },
            ["hacking"] = new[] { "...g.g.g....", "..sssssss...", ".gsdddddsg..", "..sdgggds...", ".gsdg.gdsg..", "..sdgggds...", ".gsdddddsg..", "..sssssss...", "...g.g.g....", "............", "............", "............" },
            ["hauling"] = new[] { ".hhhhhhhhhh.", "hyyyyyyyyyyh", "hyhyyyyyyhyh", "hyyhyyyyhyyh", "hyyyhyyhyyyh", "hyyyyhhyyyyh", "hyyyyhhyyyyh", "hyyyhyyhyyyh", "hyyhyyyyhyyh", "hyhyyyyyyhyh", "hyyyyyyyyyyh", ".hhhhhhhhhh." },
            ["fishing"] = new[] { ".........s..", "........s.s.", ".......s...s", "......s....s", ".....s.....s", "....s......s", "...s.......y", "..s........y", ".s.....cc..y", "s.....cccc.w", ".....ccwcc..", "......cc...." },
            ["piloting"] = new[] { ".....cc.....", ".....cc.....", "....cccc....", "....cwwc....", "...ccwwcc...", "..cccwwccc..", ".ccccwwcccc.", "cccccwwccccc", "....cwwc....", "....cccc....", "...cc..cc...", "............" },
            ["botany"] = new[] { "......gg....", "....ggggg...", "...ggwgg....", "..ggg.gg....", "....g.g.....", ".....gg..gg.", "....ggggggg.", ".....gg.gg..", ".....gg.....", "....hhhh....", "...hhhhhh...", "............" },
            ["skimming"] = new[] { "....cccc....", "..ccwwwwcc..", ".cc..cc..cc.", "cc..cccc..cc", "cc.cc..cc.cc", ".cc.cwwc.cc.", "..cc....cc..", "....cccc....", "...oo..oo...", "..oo....oo..", "............", "............" },
            ["cooking"] = new[] { "...w....w...", "..w....w....", "............", ".ssssssssss.", ".syyyyyyyys.", ".soooooooos.", ".soooooooos.", "..soooooos..", "...ssssss...", "............", "............", "............" },
        };

        Texture2D SkillIcon(string key)
        {
            if (textures.TryGetValue("skill:" + key, out var cached) && cached)
                return cached;
            if (!SkillPixels.TryGetValue(key, out var rows))
                return null;
            var texture = new Texture2D(16, 16, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            var pixels = new Color[256];
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                {
                    char c = rows[y][x];
                    string hex = c == 's' ? "#c9e6ef" : c == 'h' ? "#718d98" : c == 'o' ? "#8bd6c8" : c == 'g' ? "#69ed9b"
                        : c == 'd' ? "#1e3843" : c == 'y' ? "#d6e8df" : c == 'c' ? "#5fd5ff" : c == 'w' ? "#ffffff" : null;
                    if (hex != null)
                        pixels[(13 - y) * 16 + x + 2] = C(hex); // 2px inset, texture rows run bottom-up
                }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            textures["skill:" + key] = texture;
            return texture;
        }

        static string Whole(double value) => Math.Floor(value).ToString("N0", CultureInfo.InvariantCulture);

        bool SkillView(out SkillProgressDetails.View view)
        {
            view = null;
            try
            {
                var thresholds = Catalog["XP_AT"].ToObject<long[]>();
                var xp = new Dictionary<string, double?>(StringComparer.Ordinal);
                if (profile["skills"] is JObject skills)
                    foreach (var definition in SkillProgressDetails.All)
                    {
                        var value = skills[definition.Key];
                        if (value != null && (value.Type == JTokenType.Integer || value.Type == JTokenType.Float))
                            xp[definition.Key] = (double)value;
                    }
                view = SkillProgressDetails.Build(xp, thresholds, skillSelected);
                return true;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidCastException || ex is OverflowException
                || ex is FormatException)
            { return false; }
        }

        void Skills()
        {
            Text("Skills level up to 60 in Haven, the Drift and Black Rim. They never affect ranked.", note);
            Gap(10);
            if (!SkillView(out var view))
            {
                Text("Skill catalog unavailable", h3);
                return;
            }
            bool wide = contentWidth >= 720;
            float boardWidth = wide ? 370 : contentWidth;
            float detailWidth = wide ? contentWidth - boardWidth - 24 : contentWidth;
            if (wide) RowStart();
            GUILayout.BeginVertical(board, GUILayout.Width(boardWidth));
            RowStart();
            Text("SKILLS", tiny);
            GUILayout.FlexibleSpace();
            Text("LEVEL / MAX", tiny);
            RowEnd();
            Gap(6);
            float tile = Column(boardWidth - 20, 3, 5);
            int column = 0;
            RowStart();
            foreach (var entry in view.Entries)
            {
                if (column == 3) { RowEnd(); Gap(5); RowStart(); column = 0; }
                if (column++ > 0) Gap(5);
                SkillTile(entry, tile, view.SelectedKey);
            }
            if (column == 3) { RowEnd(); Gap(5); RowStart(); column = 0; }
            if (column > 0) Gap(5);
            GUILayout.BeginVertical(hsum, GUILayout.Width(column == 1 ? tile * 2 + 5 : tile), GUILayout.Height(76));
            Text("Total level", center);
            totalLevelStyle ??= new GUIStyle(itemName) { alignment = TextAnchor.UpperCenter };
            Text(view.TotalLevel.HasValue ? view.TotalLevel.Value + " / " + view.MaxTotalLevel : "—", totalLevelStyle);
            Text(view.TotalXp.HasValue ? Whole(view.TotalXp.Value) + " total XP" : "Waiting for all skills", center);
            GUILayout.EndVertical();
            RowEnd();
            Gap(8);
            Text("Levels cap at 60 · Sector progression", center);
            GUILayout.EndVertical();
            if (wide) Gap(24);
            else Gap(16);
            float outer = contentWidth;
            contentWidth = detailWidth;
            GUILayout.BeginVertical(GUILayout.Width(detailWidth));
            SkillDetail(view.Selected);
            if (view.SelectedKey == "fishing")
                FishLog();
            GUILayout.EndVertical();
            contentWidth = outer;
            if (wide) RowEnd();
        }

        void SkillTile(SkillProgressDetails.Entry entry, float width, string selected)
        {
            string key = entry.Skill.Key;
            if (Button("journey:skill:" + key, " ", key == selected ? segOn : seg, true, false,
                GUILayout.Width(width), GUILayout.Height(76)))
                Defer(() =>
                {
                    skillSelected = key;
                    if (key != "fishing") { collectionPreview.Hide(); collectionDragging = false; }
                });
            if (Event.current.type != EventType.Repaint)
                return;
            var rect = GUILayoutUtility.GetLastRect();
            var icon = SkillIcon(key);
            if (icon)
                GUI.DrawTexture(new Rect(rect.x + 8, rect.y + 10, 32, 32), icon);
            // Browser .sklevels: 38x38 box; level top-left, max bottom-right, 28x1 diagonal rotated -48deg.
            var levels = new Rect(rect.xMax - 46, rect.y + 6, 38, 38);
            skillLevelStyle ??= TextStyle(20, H(NativeUiTheme.InkBright), NativeFonts.Face.OxaniumExtraBold, TextAnchor.UpperLeft);
            skillMaxStyle ??= TextStyle(13, H(NativeUiTheme.InkDim), NativeFonts.Face.OxaniumExtraBold, TextAnchor.LowerRight);
            GUI.Label(new Rect(levels.x, levels.y, levels.width, 22),
                entry.Known ? entry.Level.Value.ToString(CultureInfo.InvariantCulture) : "?", skillLevelStyle);
            GUI.Label(new Rect(levels.xMax - 26, levels.yMax - 14, 26, 14),
                SkillProgressDetails.SkillMax.ToString(CultureInfo.InvariantCulture), skillMaxStyle);
            var savedMatrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(-48f, new Vector2(levels.x + 21, levels.y + 19.5f));
            Fill(new Rect(levels.x + 7, levels.y + 19, 28, 1), Mix(NativeUiTheme.Border, NativeUiTheme.BorderStrong, 0.72f));
            GUI.matrix = savedMatrix;
            GUI.Label(new Rect(rect.x + 2, rect.yMax - 22, rect.width - 4, 18), entry.Skill.Name,
                NativeFonts.ForText(center, entry.Skill.Name));
        }

        GUIStyle skillLevelStyle, skillMaxStyle, totalLevelStyle;

        void SkillDetail(SkillProgressDetails.Entry entry)
        {
            GUILayout.BeginVertical(detail);
            RowStart();
            Text(entry.Known ? entry.Level.Value.ToString(CultureInfo.InvariantCulture) : "?", h2, GUILayout.Width(52));
            GUILayout.BeginVertical();
            Text(entry.Skill.Name, h3);
            Text(!entry.Known ? "Loading…"
                : entry.Maxed ? Whole(entry.Xp.Value) + " total XP · Max level"
                : Whole(entry.Xp.Value) + " total XP · "
                    + Math.Ceiling(entry.NextXp.Value).ToString("N0", CultureInfo.InvariantCulture)
                    + " XP to level " + (entry.Level.Value + 1), small);
            GUILayout.EndVertical();
            RowEnd();
            Gap(8);
            Bar(entry.Known ? (float)((entry.Maxed ? 100 : entry.Percent.Value) / 100) : 0, 9,
                NativeUiTheme.InputBg, NativeUiTheme.Accent, GUILayout.ExpandWidth(true));
            Gap(12);
            Text(entry.Skill.How, text);
            Gap(8);
            Divider(NativeUiTheme.Border);
            Gap(8);
            foreach (var row in entry.Details())
            {
                bool level = row.Perk.Level > 0;
                Text((level ? (row.Reached ? "<color=" + H(NativeUiTheme.Accent) + ">✓ </color>" : "· ") + "Level " + row.Perk.Level + ": " : "· ")
                    + row.Perk.Text, level && row.Reached ? PerkOn : PerkOff);
                Gap(4);
            }
            GUILayout.EndVertical();
        }

        GUIStyle perkOn, perkOff;
        GUIStyle PerkOn => perkOn ?? (perkOn = TextStyle(13, H(NativeUiTheme.Ink), NativeFonts.Face.ChakraRegular, rich: true));
        GUIStyle PerkOff => perkOff ?? (perkOff = TextStyle(13, H(NativeUiTheme.InkDim), NativeFonts.Face.ChakraRegular, rich: true));

        GUIStyle fishOption, fishOptionOn, fishOptionSource;

        // Fish log cells keep room on the left for the 40 px icon.
        GUIStyle FishCell(bool selected)
        {
            if (fishOption == null || fishOptionSource != option)
            {
                fishOptionSource = option;
                fishOption = FishCellStyle(option);
                fishOptionOn = FishCellStyle(segOn);
            }
            return selected ? fishOptionOn : fishOption;
        }

        GUIStyle FishCellStyle(GUIStyle source)
        {
            var style = new GUIStyle(source) { alignment = TextAnchor.MiddleLeft };
            style.padding = new RectOffset(48, 6, 4, 4);
            heights[style] = 48;
            return style;
        }

        void FishLog()
        {
            var log = NativeCollectionDetails.Snapshot(Catalog, profile);
            Gap(18);
            NativeCollectionDetails.Header(log, Label);
            if (collectionPreview.SelectedId != null)
            {
                NativeCollectionDetails.Selected(log, collectionPreview, Label);
                float imageSize =
                    scrollViewport.height > 16
                        ? Mathf.Clamp(scrollViewport.height - 16, 64, 220)
                        : 220;
                var image = GUILayoutUtility.GetRect(
                    imageSize,
                    imageSize,
                    GUILayout.Width(imageSize),
                    GUILayout.Height(imageSize)
                );
                if (
                    Event.current.type == EventType.Repaint
                    && collectionPreview.PreviewTexture != null
                )
                {
                    GUI.DrawTexture(image, collectionPreview.PreviewTexture, ScaleMode.ScaleToFit);
                    collectionImageBounds = new Rect(
                        GUIUtility.GUIToScreenPoint(image.position),
                        image.size
                    );
                }
                var ev = Event.current;
                if (ev != null)
                {
                    if (ev.type == EventType.MouseDown && ev.button == 0 && image.Contains(ev.mousePosition))
                    {
                        collectionDragging = true;
                        ev.Use();
                    }
                    else if (collectionDragging && ev.type == EventType.MouseDrag)
                    {
                        collectionPreview.Rotate(ev.delta.x * 0.5f);
                        ev.Use();
                    }
                    else if (collectionDragging && (ev.type == EventType.MouseUp || ev.rawType == EventType.MouseUp))
                    {
                        collectionDragging = false;
                        if (ev.type == EventType.MouseUp)
                            ev.Use();
                    }
                }
                RowStart();
                if (Navigation("collection:orbitLeft", "Rotate left", 120))
                    collectionPreview.Rotate(-30);
                Gap(8);
                if (Navigation("collection:orbitRight", "Rotate right", 120))
                    collectionPreview.Rotate(30);
                RowEnd();
            }
            else
                collectionDragging = false;
            int columns = contentWidth >= 420 ? 3 : 2;
            float width = Column(contentWidth, columns, 6);
            foreach (var group in log.Sectors)
            {
                Gap(10);
                Text(group.Heading, small);
                for (int i = 0; i < group.Entries.Count; i += columns)
                {
                    RowStart();
                    for (int c = 0; c < columns && i + c < group.Entries.Count; c++)
                    {
                        var entry = group.Entries[i + c];
                        if (c > 0) Gap(6);
                        if (Button("collection:" + entry.Id, entry.Caption,
                            FishCell(collectionPreview.SelectedId == entry.Id), true, false,
                            GUILayout.Width(width), GUILayout.Height(48)))
                            Defer(() =>
                            {
                                collectionPreview.Show(entry.Id, entry.Discovered);
                                collectionDragging = false;
                                reveal = "collection:preview";
                            });
                        if (Event.current.type == EventType.Repaint)
                        {
                            var cellRect = GUILayoutUtility.GetLastRect();
                            NativeFishIcons.Draw(new Rect(cellRect.x + 4, cellRect.y + (cellRect.height - 40) * .5f, 40, 40),
                                entry.Id, !entry.Discovered);
                        }
                    }
                    RowEnd();
                }
            }
        }
    }
}
