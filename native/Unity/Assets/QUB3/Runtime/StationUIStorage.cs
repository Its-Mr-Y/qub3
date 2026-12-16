using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Browser workshop panes Storage (vault grid + paints and salvage) and Sell fish.
    public sealed partial class StationUI
    {
        bool sellFish;
        bool vaultGearRequested;
        string vaultSelected;
        string selectedGridGearId;
        string selectedGridWorkshopKey;
        bool selectedGridEquipped;
        string selectedGridEquippedSlot;
        double lastGridClickAt;
        string lastGridClickKey;
        FishBuyerPresentation fish;
        int fishRevision = -1;

        struct VaultTooltipData
        {
            public bool Active;
            public Vector2 Anchor;
            public string IconKey, Slot, Family;
            public string Title, Subtitle, Body, Hint;
            public Color Accent;
        }
        VaultTooltipData vaultHoverTip;
        GUIStyle gridTagStyle, gridCountStyle;

        void VaultPage()
        {
            if (game.GearState == null && !vaultGearRequested)
            {
                vaultGearRequested = true;
                game.SendGear("snapshot");
            }
            fishBuyer.Bind(Catalog, profile, game.Station.Revision, game.Session,
                game.Generation, game.Docked, game.Session.Connected,
                game.Station.PendingRequest || game.Station.PendingTrade,
                game.Station.RecoveryRequired, game.Station.CorrelationAdmitted,
                game.Station.CommandError);
            if (sellFish)
            {
                finishInventory.Hide();
                SellFish();
                return;
            }
            if (Event.current.type == EventType.Repaint)
                vaultHoverTip.Active = false;

            gridTagStyle ??= new GUIStyle(tiny) { alignment = TextAnchor.UpperLeft };
            gridCountStyle ??= new GUIStyle(tiny) { alignment = TextAnchor.LowerRight, fontStyle = FontStyle.Bold };

            var allStored = (profile["vault"] as JObject)?.Properties().Where(p => Number(p.Value) > 0).ToList()
                ?? new System.Collections.Generic.List<JProperty>();
            var workshopEquipItems = new System.Collections.Generic.List<JProperty>();
            var componentItems = new System.Collections.Generic.List<JProperty>();
            for (int i = 0; i < allStored.Count; i++)
            {
                var prop = allStored[i];
                var craftDef = Catalog?["CRAFT"]?[prop.Name];
                if (craftDef != null && craftDef["slot"] != null && craftDef["part"] == null)
                    workshopEquipItems.Add(prop);
                else
                    componentItems.Add(prop);
            }

            // ── SECTION 1: EQUIPPED LOADOUT + MINECRAFT-STYLE ITEM GRID (WEAPONS & MODULES) ──
            Text("Ship Gear & Item Vault", h3);
            Text("Equipped loadout + Minecraft-style item grid for weapons, shields, thrusters & modules. Hover any slot for full stats; click to inspect or double-click to equip.", note);
            Gap(8);

            // 1A. Equipped 4-Slot Bar (WEAPON / SHIELD / THRUSTER / UTILITY)
            var equipped = game.GearState?["equipped"] as JObject;
            string[] eqSlots = { "weapon", "shield", "thruster", "utility" };
            string[] eqLabels = { "WEAPON", "SHIELD", "THRUSTER", "UTILITY" };
            RowStart();
            for (int i = 0; i < eqSlots.Length; i++)
            {
                if (i > 0) Gap(10);
                var eqItem = equipped?[eqSlots[i]] as JObject;
                DrawMinecraftEquippedSlot(eqSlots[i], eqLabels[i], eqItem);
            }
            GUILayout.FlexibleSpace();
            RowEnd();
            Gap(10);

            // 1B. Minecraft-Style Square Item Grid (All Gear Vault Rolled Items + Workshop Equipment)
            var gearInv = game.GearState?["inventory"] as JArray;
            int gearCount = gearInv != null ? gearInv.Count : 0;
            int totalGridItems = gearCount + workshopEquipItems.Count;
            const float tileSize = 66f;
            const float tileGap = 7f;
            int gridCols = Mathf.Max(4, Mathf.FloorToInt((contentWidth + tileGap) / (tileSize + tileGap)));
            int displaySlots = Mathf.Max(gridCols * 2, ((totalGridItems + gridCols - 1) / gridCols) * gridCols);

            for (int rowStart = 0; rowStart < displaySlots; rowStart += gridCols)
            {
                RowStart();
                for (int c = 0; c < gridCols; c++)
                {
                    if (c > 0) Gap(tileGap);
                    int idx = rowStart + c;
                    if (idx < gearCount && gearInv[idx] is JObject gItem)
                        DrawMinecraftGearTile(gItem, tileSize);
                    else if (idx >= gearCount && (idx - gearCount) < workshopEquipItems.Count)
                        DrawMinecraftWorkshopTile(workshopEquipItems[idx - gearCount], tileSize);
                    else
                        DrawEmptyMinecraftTile(tileSize);
                }
                GUILayout.FlexibleSpace();
                RowEnd();
                Gap(tileGap);
            }

            // 1C. Selected Grid Item Inspector & Action Bar
            DrawSelectedGridInspector(equipped, gearInv);

            Gap(16);
            Divider(NativeUiTheme.Border);
            Gap(14);

            // ── SECTION 2: COMPONENTS, ORES, MATERIALS, BIO-GOODS & FISH (COMPACT STORAGE) ──
            Text("Components, Materials & Resources", h3);
            Text("Dock on the Hub ring to unload. Ores, ingots, enemy drops, Bio seeds/crops/gases, rations, cells & fish are stored safely here.", note);
            Gap(10);
            if (componentItems.Count == 0)
                Text("Empty. Mine in Haven or Solara Belt, skim gas clouds with [K], or salvage wrecks in the Drift, then dock at the Hub.", note);
            int columns = contentWidth >= 640 ? 4 : 2;
            float width = Column(contentWidth, columns, 10);
            for (int i = 0; i < componentItems.Count; i += columns)
            {
                RowStart();
                for (int c = 0; c < columns && i + c < componentItems.Count; c++)
                {
                    if (c > 0) Gap(10);
                    VaultCell(componentItems[i + c].Name, componentItems[i + c].Value.ToString(), width);
                }
                RowEnd();
                Gap(4);
            }
            if (vaultSelected != null && Vault(vaultSelected) > 0)
            {
                string flavor = NativeItemFlavor.Examine(vaultSelected, (string)Catalog["CRAFT"]?[vaultSelected]?["fam"]);
                if (flavor.Length > 0)
                    Text(Name(vaultSelected) + " · “" + flavor + "”", small);
            }

            Gap(14);
            Text("Paints and salvage", h3);
            foreach (var entry in allStored)
                SalvageRow(entry.Name, entry.Value.ToString());
            finishInventory.Draw(Catalog, profile, game.Station.Revision, Navigation, text, null);

            // Floating Hover Tooltip rendered on top on Repaint
            DrawVaultHoverTooltip();
        }

        void DrawMinecraftEquippedSlot(string slotKey, string slotLabel, JObject gItem)
        {
            const float size = 72f;
            Rect rect = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size));
            bool isSelected = selectedGridEquipped && selectedGridEquippedSlot == slotKey;
            bool hasItem = gItem != null;
            bool isStarter = hasItem && gItem["starter"]?.Type == JTokenType.Boolean && (bool)gItem["starter"];
            bool oneOfOne = hasItem && gItem["oneOfOne"]?.Type == JTokenType.Boolean && (bool)gItem["oneOfOne"];
            string rarity = hasItem ? (string)gItem["rarity"] ?? "common" : "";
            string fam = hasItem ? ((string)gItem["weaponFamily"] ?? (string)gItem["toolFamily"]) : null;
            string craftId = hasItem ? ((string)gItem["craftId"] ?? (string)gItem["craftedFrom"]) : null;
            Color rCol = hasItem ? NativeItemIcons.RarityColor(rarity, isStarter, oneOfOne) : NativeUiTheme.Border;

            if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
            {
                selectedGridEquipped = hasItem;
                selectedGridEquippedSlot = hasItem ? slotKey : null;
                selectedGridGearId = hasItem ? (string)gItem["id"] : null;
                selectedGridWorkshopKey = null;
            }

            if (Event.current.type != EventType.Repaint) return;
            bool hover = rect.Contains(Event.current.mousePosition);
            Fill(rect, NativeUiTheme.WithAlpha(hasItem ? NativeUiTheme.SurfaceHi : NativeUiTheme.InputBg, 0.94f));
            Outline(rect, isSelected ? NativeUiTheme.Accent : hover ? Color.Lerp(rCol, Color.white, 0.35f) : rCol);
            Fill(new Rect(rect.x + 2, rect.y + 2, rect.width - 4, 3), rCol);
            GUI.Label(new Rect(rect.x + 5, rect.y + 5, rect.width - 10, 14), slotLabel, gridTagStyle);
            if (hasItem)
            {
                NativeItemIcons.Draw(new Rect(rect.x + 18, rect.y + 20, 36, 36), craftId ?? (string)gItem["id"], slotKey, fam);
                string tag = isStarter ? "BASE" : "Lv" + (int)(gItem["minLevel"] ?? 1);
                GUI.Label(new Rect(rect.x + 4, rect.yMax - 16, rect.width - 8, 14), tag, gridCountStyle);
                if (hover)
                    SetGearHoverTooltip(rect, gItem, "EQUIPPED " + slotLabel + " · Click to inspect/unequip");
            }
            else
            {
                GUI.Label(new Rect(rect.x + 6, rect.y + 30, rect.width - 12, 16), "EMPTY", gridTagStyle);
            }
        }

        void DrawMinecraftGearTile(JObject gItem, float size)
        {
            string gId = (string)gItem["id"] ?? "";
            string slotKey = (string)gItem["slot"] ?? "weapon";
            string fam = (string)gItem["weaponFamily"] ?? (string)gItem["toolFamily"];
            string craftId = (string)gItem["craftId"] ?? (string)gItem["craftedFrom"];
            bool isStarter = gItem["starter"]?.Type == JTokenType.Boolean && (bool)gItem["starter"];
            bool oneOfOne = gItem["oneOfOne"]?.Type == JTokenType.Boolean && (bool)gItem["oneOfOne"];
            string rarity = (string)gItem["rarity"] ?? "common";
            Color rCol = NativeItemIcons.RarityColor(rarity, isStarter, oneOfOne);
            bool isSelected = !selectedGridEquipped && selectedGridGearId == gId;

            Rect rect = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size));
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (lastGridClickKey == "g:" + gId && (now - lastGridClickAt) < 0.35 && !string.IsNullOrEmpty(gId))
                {
                    game.SendGear("equip", new JObject { ["itemId"] = gId });
                    lastGridClickKey = null;
                }
                else
                {
                    lastGridClickKey = "g:" + gId;
                    lastGridClickAt = now;
                    selectedGridEquipped = false;
                    selectedGridEquippedSlot = null;
                    selectedGridGearId = gId;
                    selectedGridWorkshopKey = null;
                }
            }

            if (Event.current.type != EventType.Repaint) return;
            bool hover = rect.Contains(Event.current.mousePosition);
            Fill(rect, NativeUiTheme.WithAlpha(isSelected ? NativeUiTheme.SurfaceSelected : NativeUiTheme.InputBg, 0.95f));
            Fill(new Rect(rect.x + 2, rect.y + 2, rect.width - 4, rect.height - 4), NativeUiTheme.WithAlpha(rCol, hover ? 0.16f : 0.07f));
            Outline(rect, isSelected ? NativeUiTheme.Accent : hover ? Color.Lerp(rCol, Color.white, 0.4f) : rCol);
            Fill(new Rect(rect.x + 2, rect.y + 2, rect.width - 4, 2), rCol);
            NativeItemIcons.Draw(new Rect(rect.x + 15, rect.y + 15, size - 30, size - 30), craftId ?? gId, slotKey, fam);
            string topTag = isStarter ? "BASE" : "Lv" + (int)(gItem["minLevel"] ?? 1);
            GUI.Label(new Rect(rect.x + 4, rect.y + 4, rect.width - 8, 13), topTag, gridTagStyle);
            string botTag = slotKey.Length > 3 ? slotKey.Substring(0, 3).ToUpperInvariant() : slotKey.ToUpperInvariant();
            GUI.Label(new Rect(rect.x + 4, rect.yMax - 15, rect.width - 8, 13), botTag, gridCountStyle);

            if (hover)
                SetGearHoverTooltip(rect, gItem, "Click to select · Double-click to Equip");
        }

        void DrawMinecraftWorkshopTile(JProperty prop, float size)
        {
            string key = prop.Name;
            string qty = prop.Value.ToString();
            var def = Catalog?["CRAFT"]?[key];
            string fam = (string)def?["fam"];
            string slotKey = (string)def?["slot"] ?? "mod";
            int tier = def?["tier"] != null ? (int)def["tier"] : 1;
            string toolRar = slotKey == "tool" ? (string)profile?["toolRarities"]?[key] : null;
            Color rCol = !string.IsNullOrEmpty(toolRar)
                ? NativeItemIcons.RarityColor(toolRar)
                : tier >= 5 ? NativeItemIcons.RarityColor("legendary")
                : tier == 4 ? NativeItemIcons.RarityColor("exotic")
                : tier == 3 ? NativeItemIcons.RarityColor("rare")
                : tier == 2 ? NativeItemIcons.RarityColor("uncommon")
                : NativeItemIcons.RarityColor("common");
            bool isSelected = !selectedGridEquipped && selectedGridWorkshopKey == key;

            Rect rect = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size));
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
            {
                selectedGridEquipped = false;
                selectedGridEquippedSlot = null;
                selectedGridGearId = null;
                selectedGridWorkshopKey = key;
            }

            if (Event.current.type != EventType.Repaint) return;
            bool hover = rect.Contains(Event.current.mousePosition);
            Fill(rect, NativeUiTheme.WithAlpha(isSelected ? NativeUiTheme.SurfaceSelected : NativeUiTheme.InputBg, 0.95f));
            Fill(new Rect(rect.x + 2, rect.y + 2, rect.width - 4, rect.height - 4), NativeUiTheme.WithAlpha(rCol, hover ? 0.16f : 0.06f));
            Outline(rect, isSelected ? NativeUiTheme.Accent : hover ? Color.Lerp(rCol, Color.white, 0.4f) : rCol);
            Fill(new Rect(rect.x + 2, rect.y + 2, rect.width - 4, 2), rCol);
            NativeItemIcons.Draw(new Rect(rect.x + 15, rect.y + 15, size - 30, size - 30), key, slotKey, fam);
            GUI.Label(new Rect(rect.x + 4, rect.y + 4, rect.width - 8, 13), "Mk" + tier, gridTagStyle);
            GUI.Label(new Rect(rect.x + 4, rect.yMax - 15, rect.width - 8, 13), "×" + qty, gridCountStyle);

            if (hover)
            {
                string flavor = NativeItemFlavor.Examine(key, fam);
                vaultHoverTip = new VaultTooltipData
                {
                    Active = true,
                    Anchor = Event.current.mousePosition,
                    IconKey = key,
                    Slot = slotKey,
                    Family = fam,
                    Title = Name(key),
                    Subtitle = "WORKSHOP " + slotKey.ToUpperInvariant() + " · Mk " + tier
                        + (!string.IsNullOrEmpty(toolRar) ? " · " + toolRar.ToUpperInvariant() : "")
                        + " · Qty ×" + qty,
                    Body = string.IsNullOrEmpty(flavor) ? "Crafted ship hardware stored safely in your Vault." : flavor,
                    Hint = "Click to fit in Workshop or list on Exchange",
                    Accent = rCol,
                };
            }
        }

        void DrawEmptyMinecraftTile(float size)
        {
            Rect rect = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size));
            if (Event.current.type != EventType.Repaint) return;
            Fill(rect, NativeUiTheme.WithAlpha(NativeUiTheme.InputBg, 0.45f));
            Outline(rect, NativeUiTheme.WithAlpha(NativeUiTheme.Border, 0.55f));
        }

        void SetGearHoverTooltip(Rect rect, JObject gItem, string hint)
        {
            bool isStarter = gItem["starter"]?.Type == JTokenType.Boolean && (bool)gItem["starter"];
            bool oneOfOne = gItem["oneOfOne"]?.Type == JTokenType.Boolean && (bool)gItem["oneOfOne"];
            string rarity = (string)gItem["rarity"] ?? "common";
            string slotKey = (string)gItem["slot"] ?? "gear";
            string fam = (string)gItem["weaponFamily"] ?? (string)gItem["toolFamily"];
            string craftId = (string)gItem["craftId"] ?? (string)gItem["craftedFrom"];
            int minLv = (int)(gItem["minLevel"] ?? 1);
            double power = gItem["powerMult"] != null ? (double)gItem["powerMult"] : 1.0;
            var bodyParts = new System.Collections.Generic.List<string>();
            if (Math.Abs(power - 1.0) > 0.001)
                bodyParts.Add("Power +" + Math.Round((power - 1.0) * 100.0, 1) + "%");
            int scoopYield = gItem["scoopYieldBonus"] != null ? (int)gItem["scoopYieldBonus"] : 0;
            int scoopSpeed = gItem["scoopSpeedBonus"] != null ? (int)gItem["scoopSpeedBonus"] : 0;
            if (scoopYield > 0 || scoopSpeed > 0)
                bodyParts.Add("Fuel Scoop: +" + scoopYield + "% Gas/Seed Yield · +" + scoopSpeed + "% Skim Speed");
            if (gItem["stats"] is JObject st)
                foreach (var p in st.Properties())
                    if ((int)p.Value != 0) bodyParts.Add("+" + p.Value + " " + p.Name.ToUpperInvariant());
            if (gItem["perks"] is JArray perks && perks.Count > 0)
            {
                var pNames = new System.Collections.Generic.List<string>();
                foreach (var pk in perks)
                {
                    string pn = (string)pk?["name"] ?? (string)pk?["id"];
                    if (!string.IsNullOrEmpty(pn)) pNames.Add(pn);
                }
                if (pNames.Count > 0) bodyParts.Add("Perks: " + string.Join(", ", pNames));
            }
            if (bodyParts.Count == 0)
                bodyParts.Add(isStarter ? "Standardized Lv 1 Hub & PvP base weapon." : "Rolled ship module.");
            string rarLabel = isStarter ? "HUB / PVP BASE" : oneOfOne ? "1-OF-1 UNIQUE" : rarity.ToUpperInvariant();
            vaultHoverTip = new VaultTooltipData
            {
                Active = true,
                Anchor = Event.current.mousePosition,
                IconKey = craftId ?? (string)gItem["id"],
                Slot = slotKey,
                Family = fam,
                Title = (string)gItem["name"] ?? "Gear",
                Subtitle = rarLabel + " · " + slotKey.ToUpperInvariant() + (string.IsNullOrEmpty(fam) ? "" : " (" + fam.ToUpperInvariant() + ")") + " · Req Lv " + minLv,
                Body = string.Join("\n", bodyParts),
                Hint = hint,
                Accent = NativeItemIcons.RarityColor(rarity, isStarter, oneOfOne),
            };
        }

        void DrawSelectedGridInspector(JObject equipped, JArray gearInv)
        {
            JObject selGear = null;
            if (selectedGridEquipped && !string.IsNullOrEmpty(selectedGridEquippedSlot))
                selGear = equipped?[selectedGridEquippedSlot] as JObject;
            else if (!string.IsNullOrEmpty(selectedGridGearId) && gearInv != null)
            {
                for (int i = 0; i < gearInv.Count; i++)
                    if (gearInv[i] is JObject o && (string)o["id"] == selectedGridGearId) { selGear = o; break; }
            }

            if (selGear != null)
            {
                bool isStarter = selGear["starter"]?.Type == JTokenType.Boolean && (bool)selGear["starter"];
                bool oneOfOne = selGear["oneOfOne"]?.Type == JTokenType.Boolean && (bool)selGear["oneOfOne"];
                string rarity = (string)selGear["rarity"] ?? "common";
                string gId = (string)selGear["id"] ?? "";
                string gSlot = (string)selGear["slot"] ?? "gear";
                Color rCol = NativeItemIcons.RarityColor(rarity, isStarter, oneOfOne);
                GUILayout.BeginHorizontal(rowA);
                Rect iconR = GUILayoutUtility.GetRect(36, 36, GUILayout.Width(36), GUILayout.Height(36));
                NativeItemIcons.Draw(iconR, (string)selGear["craftId"] ?? (string)selGear["craftedFrom"] ?? gId,
                    gSlot, (string)selGear["weaponFamily"] ?? (string)selGear["toolFamily"]);
                Gap(10);
                GUILayout.BeginVertical();
                Text("<color=" + H(rCol) + ">" + ((string)selGear["name"] ?? "Gear") + "</color>  ·  "
                    + (isStarter ? "HUB / PVP BASE" : rarity.ToUpperInvariant()) + "  ·  " + gSlot.ToUpperInvariant(), bold);
                Text("Req Lv " + (int)(selGear["minLevel"] ?? 1)
                    + (selGear["powerMult"] != null ? "  ·  Power " + Math.Round(((double)selGear["powerMult"]) * 100.0) + "%" : ""), small);
                GUILayout.EndVertical();
                GUILayout.FlexibleSpace();
                if (selectedGridEquipped)
                {
                    if (Click("vault-unequip:" + gSlot, "Unequip", true, 100))
                    {
                        game.SendGear("unequip", new JObject { ["slot"] = gSlot });
                        selectedGridEquipped = false;
                    }
                }
                else
                {
                    if (!string.IsNullOrEmpty(gId) && Click("vault-equip:" + gId, "Equip", true, 92))
                        game.SendGear("equip", new JObject { ["itemId"] = gId });
                    if (!isStarter && !string.IsNullOrEmpty(gId))
                    {
                        Gap(6);
                        if (Click("vault-salvage:" + gId, "Salvage", true, 92))
                        {
                            game.SendGear("salvage", new JObject { ["itemId"] = gId });
                            selectedGridGearId = null;
                        }
                    }
                }
                GUILayout.EndHorizontal();
                return;
            }

            if (!string.IsNullOrEmpty(selectedGridWorkshopKey) && Vault(selectedGridWorkshopKey) > 0)
            {
                string key = selectedGridWorkshopKey;
                string fam = (string)Catalog?["CRAFT"]?[key]?["fam"];
                string slotKey = (string)Catalog?["CRAFT"]?[key]?["slot"] ?? "mod";
                GUILayout.BeginHorizontal(rowA);
                Rect iconR = GUILayoutUtility.GetRect(36, 36, GUILayout.Width(36), GUILayout.Height(36));
                NativeItemIcons.Draw(iconR, key, slotKey, fam);
                Gap(10);
                GUILayout.BeginVertical();
                Text(Name(key) + "  ×" + Vault(key), bold);
                string fl = NativeItemFlavor.Examine(key, fam);
                Text(string.IsNullOrEmpty(fl) ? "Workshop " + slotKey + " stored in Vault." : fl, small);
                GUILayout.EndVertical();
                GUILayout.FlexibleSpace();
                if (game.Docked && (slotKey == "tool" || slotKey == "util" || slotKey == "mod"))
                {
                    if (Click("vault-quickfit:" + key, "Equip " + (slotKey == "tool" ? "Tool" : slotKey == "util" ? "Utility" : "Module"), true, 108))
                        Act("fit", "slot", slotKey, "item", key);
                    Gap(6);
                }
                if (Button("vault-fit:" + key, "Open Equip Tab", btn, true, false))
                    Defer(() => { workshopTab = 1; SetTab(2, false); });
                Gap(6);
                if (Button("vault-sell:" + key, "List on Exchange", btnText, true, false))
                    Defer(() => { SetTab(4, false); SetExchangeView("browse"); OpenOrderEditor("sell", key, null); });
                GUILayout.EndHorizontal();
            }
        }

        void DrawVaultHoverTooltip()
        {
            if (Event.current.type != EventType.Repaint || !vaultHoverTip.Active) return;
            float tipW = 300f;
            float tipH = 118f;
            Vector2 m = vaultHoverTip.Anchor;
            float tx = m.x + 16f;
            if (tx + tipW > contentWidth) tx = Mathf.Max(4f, m.x - tipW - 14f);
            float ty = Mathf.Max(4f, m.y - 12f);
            Rect box = new Rect(tx, ty, tipW, tipH);
            Fill(box, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, 0.98f));
            Outline(box, vaultHoverTip.Accent);
            Fill(new Rect(box.x + 2, box.y + 2, box.width - 4, 3), vaultHoverTip.Accent);
            NativeItemIcons.Draw(new Rect(box.x + 10, box.y + 14, 34, 34), vaultHoverTip.IconKey, vaultHoverTip.Slot, vaultHoverTip.Family);
            GUI.Label(new Rect(box.x + 52, box.y + 10, box.width - 60, 20),
                "<color=" + H(vaultHoverTip.Accent) + ">" + vaultHoverTip.Title + "</color>", bold);
            GUI.Label(new Rect(box.x + 52, box.y + 28, box.width - 60, 16), vaultHoverTip.Subtitle, tiny);
            GUI.Label(new Rect(box.x + 10, box.y + 54, box.width - 20, 42), vaultHoverTip.Body, small);
            GUI.Label(new Rect(box.x + 10, box.yMax - 18, box.width - 20, 14), vaultHoverTip.Hint, tiny);
        }

        void VaultCell(string key, string count, float width)
        {
            if (Button("vault:" + key, " ", cell, true, false, GUILayout.Width(width)))
                Defer(() => vaultSelected = key);
            if (Event.current.type != EventType.Repaint)
                return;
            var rect = GUILayoutUtility.GetLastRect();
            GUI.Label(new Rect(rect.x + 14, rect.y + 10, width - 28, 20), count, NativeFonts.ForText(bold, count));
            string label = Name(key);
            NativeItemIcons.Draw(new Rect(rect.x + 10, rect.y + 32, 24, 24), key);
            GUI.Label(new Rect(rect.x + 40, rect.y + 34, width - 50, 26), label, NativeFonts.ForText(small, label));
            if (rect.Contains(Event.current.mousePosition))
            {
                string fl = NativeItemFlavor.Examine(key, (string)Catalog?["CRAFT"]?[key]?["fam"]);
                vaultHoverTip = new VaultTooltipData
                {
                    Active = true,
                    Anchor = Event.current.mousePosition,
                    IconKey = key,
                    Title = label,
                    Subtitle = ExchangeFilters.CategoryOf(Catalog, key).ToUpperInvariant() + " · In Vault: ×" + count,
                    Body = string.IsNullOrEmpty(fl) ? "Stored safely in your Hub component vault." : fl,
                    Hint = "Click to inspect · Tradable on the Hub Exchange",
                    Accent = NativeUiTheme.Accent,
                };
            }
        }

        // Browser #finish-inventory row: identify / unlock / plot the actionable items, or list them.
        void SalvageRow(string key, string count)
        {
            bool canister = Catalog["PAINT_CASES"][key] != null;
            bool finish = Catalog["FINISHES"][key] != null || key == "hunterGlow";
            bool lead = key == "wreckLead";
            if (!canister && !finish && !lead)
                return;
            GUILayout.BeginHorizontal(rowA);
            Text(Name(key) + "  ×" + count + (canister ? " · possible Mk I–V" : ""), bold);
            GUILayout.FlexibleSpace();
            if (canister && Click("identify" + key, "Identify", true, 110))
                Act("workshopItem", "action", "identify", "item", key);
            if (finish)
            {
                bool collected = Has(profile["finishes"], key);
                if (Click("unlock" + key, collected ? "Already collected" : "Unlock", !collected, 140))
                    Act("workshopItem", "action", "unlock", "item", key);
            }
            if (lead)
            {
                bool plotted = (bool?)profile["wreckTrip"] == true;
                if (Click("plot", plotted ? "Route plotted" : "Plot Drift wreck", !plotted, 140))
                    Act("workshopItem", "action", "plot", "item", key);
            }
            Gap(10);
            if (Button("list:" + key, "List for sale", btnText, true, false))
                Defer(() =>
                {
                    SetTab(4, false);
                    SetExchangeView("browse");
                    OpenOrderEditor("sell", key, null);
                });
            GUILayout.EndHorizontal();
            Gap(6);
        }

        bool Sell(string key, bool all) =>
            fishBuyer.TrySell(key, all, game.Session, game.Generation, game.Station.Revision,
                game.Docked, game.Session.Connected,
                game.Station.PendingRequest || game.Station.PendingTrade,
                game.Station.RecoveryRequired,
                request => game.Service(request, Time.realtimeSinceStartupAsDouble));

        void SellFish()
        {
            Text("Sell your catch", h3);
            Text(FishBuyerPresentation.Intro, note);
            if (fish == null || fishRevision != game.Station.Revision
                || !ReferenceEquals(fish.SessionIdentity, game.Session)
                || fish.Generation != game.Generation)
            {
                fishRevision = game.Station.Revision;
                try
                {
                    fish = FishBuyerPresentation.FromAccepted(Catalog, profile, game.Station.Revision,
                        game.Session, game.Generation);
                }
                catch (FormatException) { fish = null; }
            }
            if (fish == null)
            {
                Text("Fish buyer unavailable. Reconnect to refresh.", note);
                return;
            }
            Text(FishBuyerPresentation.Share + " · " + fish.Credits + " credits", note);
            if (fishBuyer.Issued && (!game.Station.CorrelationAdmitted || game.Station.RecoveryRequired))
                Text("Sale submitted. Reconnect before another sale.", small);
            Gap(8);
            if (fish.Rows.Count == 0)
            {
                Text(FishBuyerPresentation.Empty, note);
                return;
            }
            bool can = fishBuyer.CanSell;
            foreach (var row in fish.Rows)
            {
                GUILayout.BeginHorizontal(rowA);
                var iconRect = GUILayoutUtility.GetRect(22, 22, GUILayout.Width(22), GUILayout.Height(22));
                NativeFishIcons.Draw(iconRect, row.Key);
                Gap(6);
                Color rowColor = NativeUiTheme.RemapLegacy(row.Color, NativeUiTheme.Ink);
                Text("<color=" + H(rowColor) + ">" + row.Name + "</color>  <color="
                    + H(NativeUiTheme.InkDim) + ">×" + row.Count
                    + " · " + row.UnitPrice + " cr each · " + row.Rarity + "</color>", note);
                GUILayout.FlexibleSpace();
                if (Click("sell:" + row.Key, row.OneLabel, can, 80))
                    Sell(row.Key, false);
                Gap(6);
                if (Click("sellall:" + row.Key, row.AllLabel, can, 150))
                    Sell(row.Key, true);
                GUILayout.EndHorizontal();
                Gap(6);
            }
            GUILayout.BeginHorizontal(rowB);
            Text("Everything  " + fish.TotalText, bold);
            GUILayout.FlexibleSpace();
            if (Click("sellfish:all", "Sell all fish", can, 150))
                Sell("all", true);
            GUILayout.EndHorizontal();
        }
    }
}
