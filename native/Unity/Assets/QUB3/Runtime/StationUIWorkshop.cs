using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Browser workshop panes Craft / Equip / Refine. Facts come from WorkshopRecipePlanner;
    // every verb still goes through Act -> Game.Service -> Station.TryRequest.
    public sealed partial class StationUI
    {
        int workshopTab;
        GUIStyle craftableStyle, craftableStyleBase;
        string craftCategory = "tools", baitKey = "", baitQuantity = "10", loreOpen;
        bool craftableOnly;
        readonly Dictionary<string, int> tiers = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, int> refineQuantity = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, string> fitSlots = new Dictionary<string, string>(StringComparer.Ordinal);

        // Mirrors STATION_ART in live public/_partB.js: family (or item id) -> Resources/StationArt file.
        static readonly Dictionary<string, string> StationArt = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "rig", "fishing-rig-v2" },
            { "mlaser", "mining-laser-v2" },
            { "plaser", "pulse-laser-v1" },
            { "acan", "autocannon-v1" },
            { "rpod", "rocket-pods-v1" },
            { "mdrv", "mag-driver-v1" },
            { "cargo", "cargo-pod-v1" },
            { "armor", "armor-plating-v1" },
            { "wtune", "weapon-tuning-kit-v1" },
            { "sboost", "shield-booster-v1" },
            { "lattice", "qubite-lattice-v1" },
            { "prismBait", "bait-lure-v1" },
            { "softBait", "bait-lure-v1" },
            { "peachBait", "bait-lure-v1" },
            { "flashBait", "bait-lure-v1" },
            { "pearlCase3", "haven-pearlescent-v1" },
            { "bait", "bait-lure-v1" },
            { "trails", "engine-trails-v1" },
        };
        readonly Dictionary<string, Texture2D> stationArtTextures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        Material stationArtScreenMat;
        bool stationArtScreenAttempted;

        Material StationArtScreenMaterial()
        {
            if (stationArtScreenMat == null && !stationArtScreenAttempted)
            {
                stationArtScreenAttempted = true;
                Shader shader = Resources.Load<Shader>("StationArtScreen");
                if (shader != null && shader.isSupported)
                    stationArtScreenMat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            return stationArtScreenMat;
        }

        Texture2D StationArtTexture(string family, string id)
        {
            string key = string.IsNullOrEmpty(family) ? id : family;
            if (!StationArt.TryGetValue(key ?? "", out string file))
            {
                string cat = !string.IsNullOrEmpty(id) ? (string)Catalog?["CRAFT"]?[id]?["category"] : null;
                if (!string.IsNullOrEmpty(cat) && StationArt.TryGetValue(cat, out string catFile))
                    file = catFile;
                else if (!string.IsNullOrEmpty(id) && Catalog?["TRAILS"]?[id] != null)
                    file = "engine-trails-v1";
                else
                    return null;
            }
            if (!stationArtTextures.TryGetValue(file, out Texture2D texture))
            {
                texture = Resources.Load<Texture2D>("StationArt/" + file);
                stationArtTextures[file] = texture;
            }
            return texture;
        }

        // Mirrors `#station .equipmentart` (`mix-blend-mode: screen`) and `.slotdrawing.hasart img` (`opacity: .85; mix-blend-mode: screen`).
        void DrawStationArt(Rect box, Texture2D texture, float alpha = 1f)
        {
            if (texture == null || box.width <= 0 || box.height <= 0 || texture.width <= 0 || texture.height <= 0) return;
            float scale = Mathf.Min(box.width / texture.width, box.height / texture.height);
            float w = texture.width * scale, h = texture.height * scale;
            var rect = new Rect(box.x + (box.width - w) * 0.85f, box.y + (box.height - h) * 0.5f, w, h);
            Material mat = StationArtScreenMaterial();
            if (mat != null)
            {
                Graphics.DrawTexture(rect, texture, new Rect(0f, 0f, 1f, 1f), 0, 0, 0, 0, new Color(1f, 1f, 1f, alpha), mat);
                return;
            }
            Color previous = GUI.color;
            try
            {
                if (alpha < 1f)
                    GUI.color = new Color(previous.r, previous.g, previous.b, previous.a * alpha);
                GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, true);
            }
            finally
            {
                GUI.color = previous;
            }
        }

        static KeyValuePair<string, string> Pair(string key, string value) => new KeyValuePair<string, string>(key, value);

        static string Title(string value) =>
            string.IsNullOrEmpty(value) ? value : char.ToUpperInvariant(value[0]) + value.Substring(1);

        void Workshop()
        {
            if (workshopTab == 1 && !(profile["lo"] is JObject))
            {
                Text("Waiting for ship loadout…", note);
                return;
            }
            var plan = new WorkshopRecipePlanner(Catalog, profile, game.Docked);
            if (workshopTab == 1) EquipPane(plan);
            else if (workshopTab == 2) RefinePane(plan);
            else CraftPane(plan);
        }

        void Intro(string heading, string detailText)
        {
            bool wide = contentWidth >= 640;
            if (wide) RowStart();
            Text(heading, h3, GUILayout.ExpandWidth(false));
            if (wide) GUILayout.FlexibleSpace();
            Text(detailText, small);
            if (wide) RowEnd();
            Gap(10);
        }

        void BrowseRecipes(string category)
        {
            SetTab(2);
            workshopTab = 0;
            craftCategory = category;
            focusedId = "workshop:category:" + category;
            revealFocus = padFocus;
        }

        void CraftPane(WorkshopRecipePlanner plan)
        {
            Intro("Craft your loadout", "From your vault to your next flight. Crafted gear rolls Common → Legendary rarity.");
            int engLv = Mathf.Clamp(plan.EngineeringLevel, 1, 60);
            float t = (engLv - 1) / 59f;
            int rarePct = Mathf.RoundToInt(15f + (26f - 15f) * t);
            int exoticPct = Mathf.RoundToInt(8f + (24f - 8f) * t);
            int legPct = Mathf.RoundToInt(3f + (18f - 3f) * t);
            Text("Engineering Lv " + engLv + " Craft Rarity Odds:  "
                + "Rare " + rarePct + "%  ·  Exotic " + exoticPct + "%  ·  Legendary " + legPct + "%  (Higher Engineering increases rarity chance)", small);
            Gap(8);
            bool wide = contentWidth >= 860;
            RowStart();
            foreach (string category in WorkshopRecipePlanner.Categories)
            {
                string key = category;
                if (Button("workshop:category:" + key, Title(key), craftCategory == key ? segOn : seg, true, false,
                    GUILayout.Width(Math.Min(96, Column(contentWidth, 7, 6)))))
                    Defer(() => craftCategory = key);
                Gap(6);
            }
            if (!wide) { GUILayout.FlexibleSpace(); RowEnd(); RowStart(); }
            GUILayout.FlexibleSpace();
            if (craftableStyle == null || craftableStyleBase != btnText)
            {
                craftableStyleBase = btnText;
                craftableStyle = new GUIStyle(btnText)
                {
                    padding = new RectOffset(24, 6, 5, 5),
                    alignment = TextAnchor.MiddleLeft,
                };
            }
            if (Button("workshop:craftable", "Craftable now", craftableStyle, true, false, GUILayout.Width(124), GUILayout.Height(32)))
                Defer(() => craftableOnly = !craftableOnly);
            if (Event.current.type == EventType.Repaint)
            {
                var rect = GUILayoutUtility.GetLastRect();
                var square = new Rect(rect.x + 2, rect.y + (rect.height - 14f) * 0.5f, 14, 14);
                Fill(square, craftableOnly ? NativeUiTheme.Accent : NativeUiTheme.InputBg, 2);
                Outline(square, NativeUiTheme.BorderStrong, 1, 2);
            }
            RowEnd();
            Gap(14);
            var page = plan.Plan(craftCategory, craftableOnly, tiers);
            if (page.Empty)
            {
                Text("No recipes in this category can be crafted here.", note);
                if (craftableOnly && Button("workshop:show-all", "Show all recipes", btnText, true, false))
                    Defer(() => craftableOnly = false);
                return;
            }
            int columns = contentWidth >= 640 ? 2 : 1;
            float width = Column(contentWidth, columns, 18);
            for (int i = 0; i < page.Cards.Count; i += columns)
            {
                RowStart();
                for (int c = 0; c < columns && i + c < page.Cards.Count; c++)
                {
                    if (c > 0) Gap(18);
                    CraftCard(plan, page, page.Cards[i + c], width);
                }
                RowEnd();
                Gap(18);
            }
        }

        void CraftCard(WorkshopRecipePlanner plan, WorkshopRecipePlanner.Page page, WorkshopRecipePlanner.Recipe recipe, float width)
        {
            GUIStyle cardStyle = recipe.Fitted ? cardFit : card;
            GUILayout.BeginVertical(cardStyle, GUILayout.Width(width), GUILayout.ExpandHeight(true));
            bool available = recipe.MeetsRequirements || recipe.Fitted || recipe.Owned > 0;
            string statusText = recipe.Status.ToUpperInvariant();
            string titleText = recipe.Name ?? "";
            GUIStyle statusStyle = NativeFonts.ForText(available ? badgeOn : badge, statusText);
            GUIStyle nameStyle = NativeFonts.ForText(cardName, titleText);
            float headInnerWidth = Mathf.Max(40f, width - cardStyle.padding.horizontal - cardHead.padding.horizontal);
            Vector2 statusSize = statusStyle.CalcSize(new GUIContent(statusText));
            float nameHeight = nameStyle.CalcHeight(new GUIContent(titleText), headInnerWidth);
            float headHeight = Mathf.Max(190f, cardHead.padding.vertical + statusSize.y + 18f + nameHeight);
            Rect headRect = GUILayoutUtility.GetRect(GUIContent.none, cardHead, GUILayout.ExpandWidth(true), GUILayout.Height(headHeight));
            if (Event.current.type == EventType.Repaint && headRect.width > 0 && headRect.height > 0)
            {
                GUI.Box(headRect, GUIContent.none, cardHead);
                Texture2D art = StationArtTexture(recipe.Family, recipe.Id);
                if (art != null)
                    DrawStationArt(headRect, art);
                else
                {
                    float ico = 84f;
                    NativeItemIcons.Draw(new Rect(headRect.x + (headRect.width - ico) * 0.5f,
                        headRect.y + (headRect.height - ico) * 0.44f, ico, ico), recipe.Id, null, recipe.Family);
                }
                float contentX = headRect.x + cardHead.padding.left;
                float contentW = Mathf.Max(0f, headRect.width - cardHead.padding.horizontal);
                GUI.Label(new Rect(contentX, headRect.y + cardHead.padding.top, Mathf.Min(statusSize.x, contentW), statusSize.y),
                    statusText, statusStyle);
                GUI.Label(new Rect(contentX, headRect.yMax - cardHead.padding.bottom - nameHeight, contentW, nameHeight),
                    titleText, nameStyle);
            }
            float inner = width - 42;
            GUILayout.BeginVertical(cardBody);
            bool sendable = game.Docked;
            string slot = null;
            RowStart();
            if (recipe.CanQuickFit)
            {
                var allowed = recipe.FitSlots;
                slot = fitSlots.TryGetValue(recipe.Id, out string saved) && allowed.Contains(saved) ? saved : allowed[0];
                string chosen = slot;
                if (Button("workshop:quick-fit:" + recipe.Id,
                    "Equip " + (chosen == "tool" ? "tool" : chosen == "util" ? "utility" : chosen == "mod" ? "module" : ""),
                    btnPri, sendable && plan.CanQuickFit(recipe.Id, chosen), true))
                    Act("fit", "slot", chosen, "item", recipe.Id);
                Gap(8);
            }
            if (Button("craft" + recipe.Id,
                recipe.Trail && recipe.TrailOwned ? "Unlocked" : recipe.CraftableHere
                    ? recipe.Owned > 0 || recipe.Fitted ? "Craft another" : "Craft"
                    : !recipe.MeetsEngineering ? "Needs Engineering " + recipe.Engineering : "Missing materials",
                recipe.CanQuickFit || recipe.Fitted ? btn : btnPri,
                sendable && recipe.CraftableHere && plan.CanCraft(recipe.Id), true))
                Act("craft", "item", recipe.Id);
            GUILayout.FlexibleSpace();
            RowEnd();
            if (recipe.CanQuickFit && recipe.FitSlots.Count > 1)
                Select("workshop:fit-slot:" + recipe.Id, slot == "gun1" ? "Primary gun" : "Secondary gun",
                    new[] { Pair("gun1", "Primary gun"), Pair("gun2", "Secondary gun") },
                    s => fitSlots[recipe.Id] = s, inner);
            if (!string.IsNullOrEmpty(recipe.Blurb))
                Text(recipe.Blurb, small);
            if (recipe.Part)
                Text(recipe.Yield > 1 ? "Batch of " + recipe.Yield
                    : recipe.Category == "finishes" ? "Collectible finish" : "Component", small);
            if (recipe.Trail)
                Text("Permanent thruster trail · Engineering " + recipe.Engineering, small);
            if (recipe.Versions.Count > 1)
            {
                Text("Version", tiny);
                Select("workshop:tier:" + recipe.Family, VersionLabel(recipe),
                    recipe.Versions.Select(v => Pair(v.Tier.ToString(), VersionLabel(v))).ToList(),
                    t => tiers[recipe.Family] = int.Parse(t), inner);
            }
            Gap(8);
            Divider(NativeUiTheme.Border);
            Gap(6);
            if (!recipe.Trail) Text("Makes " + recipe.Yield + " · +" + recipe.Xp + " Engineering XP", small);
            Text("IN VAULT / NEEDED", tiny);
            foreach (var m in recipe.Materials)
            {
                GUILayout.BeginHorizontal(material);
                string tint = m.Missing > 0
                    ? H(NativeUiTheme.AccentHover)
                    : H(Mix(NativeUiTheme.InkDim, NativeUiTheme.Ink, 0.53f));
                Text("<color=" + tint + ">" + m.Name + "</color>", MaterialStyle, GUILayout.ExpandWidth(true));
                Text("<color=" + tint + ">" + m.Owned + " / " + m.Needed + "</color>", MaterialStyle, GUILayout.ExpandWidth(false));
                GUILayout.EndHorizontal();
                if (m.Missing > 0) Text("Missing " + m.Missing + " · " + m.Origin, small);
                Gap(3);
            }
            if (page.GasRefiningHint(recipe) is string conversion)
                Text("Refine: " + conversion, small);
            RowStart();
            Text("Engineering " + recipe.Engineering, small);
            GUILayout.FlexibleSpace();
            string rolledRar = recipe.Category == "tools" ? (string)profile?["toolRarities"]?[recipe.Id] : null;
            if (!string.IsNullOrEmpty(rolledRar))
            {
                Color rc = NativeItemIcons.RarityColor(rolledRar);
                Text("<color=" + H(rc) + ">Best Roll: " + rolledRar.ToUpperInvariant() + "</color>", MaterialStyle, GUILayout.ExpandWidth(false));
                Gap(8);
            }
            if (recipe.Owned > 0)
                Text(recipe.Owned + " in vault", right);
            RowEnd();
            if (recipe.CanRefineMissing && Button("workshop:to-refine:" + recipe.Id, "Refine materials →", btnText, true, false))
                Defer(() =>
                {
                    SetTab(2);
                    workshopTab = 2;
                });
            string lore = NativeItemFlavor.Examine(recipe.Id, recipe.Family);
            if (lore.Length > 0)
            {
                if (Button("lore:" + recipe.Id, (loreOpen == recipe.Id ? "▾ " : "▸ ") + "Examine", btnText, true, false))
                    Defer(() => loreOpen = loreOpen == recipe.Id ? null : recipe.Id);
                if (loreOpen == recipe.Id)
                    Text(lore, small);
            }
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            GUILayout.EndVertical();
        }

        GUIStyle materialStyle;
        GUIStyle MaterialStyle => materialStyle ?? (materialStyle = TextStyle(12,
            H(Mix(NativeUiTheme.InkDim, NativeUiTheme.Ink, 0.53f)), NativeFonts.Face.ChakraMedium, rich: true));

        static string VersionLabel(WorkshopRecipePlanner.Recipe v) =>
            v.Name + (v.Owned > 0 || v.Fitted ? " · Owned" : "") + " · Eng " + v.Engineering;

        void RefinePane(WorkshopRecipePlanner plan)
        {
            Intro("Refine ore and gas", "Use materials from your vault. Quantity selects the output.");
            bool compact = contentWidth < 600;
            foreach (var row in plan.Refineries())
            {
                var choices = row.Choices;
                int chosen = refineQuantity.TryGetValue(row.Id, out int saved) && choices.Contains(saved)
                    ? saved : Math.Max(1, row.Maximum);
                Func<int, string> label = n => n == row.Maximum && n > 1
                    ? (row.AllIsCapped ? "Up to " : "All · ") + n : n.ToString();
                GUILayout.BeginVertical(rrow);
                RowStart();
                Rect refIconRect = GUILayoutUtility.GetRect(38, 38, GUILayout.Width(38), GUILayout.Height(38));
                if (Event.current.type == EventType.Repaint)
                {
                    Fill(refIconRect, NativeUiTheme.InputBg);
                    Outline(refIconRect, NativeUiTheme.Border);
                    NativeItemIcons.Draw(new Rect(refIconRect.x + 5, refIconRect.y + 5, 28, 28), row.Id);
                }
                Gap(10);
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                Text(row.Conversion, bold);
                Text(row.BatchDetails(chosen), small);
                GUILayout.EndVertical();
                if (compact) { RowEnd(); RowStart(); }
                else Gap(16);
                GUILayout.BeginVertical(GUILayout.Width(110));
                Text("Quantity", tiny);
                Select("workshop:qty:" + row.Id, label(chosen),
                    choices.Select(n => Pair(n.ToString(), label(n))).ToList(),
                    n => refineQuantity[row.Id] = int.Parse(n), 110);
                GUILayout.EndVertical();
                Gap(16);
                GUILayout.BeginVertical(GUILayout.Width(90));
                Gap(19);
                // Selection takes effect next GUI event; never transmit stale quantity if the vault changed.
                if (Button("refine" + row.Id, "Refine", btn, game.Docked && plan.CanRefine(row.Id, chosen), true,
                    GUILayout.Width(90)))
                    Act("refine", "r", row.Id, "n", chosen);
                GUILayout.EndVertical();
                RowEnd();
                GUILayout.EndVertical();
                Gap(12);
            }
        }

        void EquipPane(WorkshopRecipePlanner plan)
        {
            Text("Prepare your ship", h3);
            Text("All pilots start with the standardized Hub/PvP base weapon set. Equip base weapons or crafted upgrades below — unequipped weapons and modules are stored in your Vault.", note);
            Gap(12);
            Mounts();
            Gap(14);
            var slots = ((JArray)Catalog["FIT_SLOTS"]).Values<string>().ToList();
            int columns = contentWidth >= 520 ? 2 : 1;
            float width = Column(contentWidth, columns, 18);
            for (int i = 0; i < slots.Count; i += columns)
            {
                RowStart();
                for (int c = 0; c < columns && i + c < slots.Count; c++)
                {
                    if (c > 0) Gap(18);
                    FitCard(plan, slots[i + c], width);
                }
                RowEnd();
                Gap(18);
            }
            Bait();
        }

        void FitCard(WorkshopRecipePlanner plan, string slot, float width)
        {
            string current = (string)(profile["fit"] as JObject)?[slot];
            bool isGunSlot = slot.StartsWith("gun", StringComparison.Ordinal);
            string loWepKey = isGunSlot ? ((string)profile["lo"]?[slot == "gun1" ? "wep" : "wep2"] ?? "laser") : null;
            string fallback = slot == "tool" ? "Standard mining laser"
                : isGunSlot
                    ? "Base · " + ((string)Catalog["WEAPONS"]?[loWepKey ?? ""]?["name"] ?? "Pulse Laser") + " (Hub/PvP)"
                    : "No module fitted";
            GUILayout.BeginVertical(fitCard, GUILayout.Width(width), GUILayout.ExpandHeight(true));
            string kind = slot == "tool" ? "tool" : isGunSlot ? "gun" : slot;
            string eyebrowText = slot == "tool" ? "TOOL" : slot == "util" ? "UTILITY" : slot == "mod" ? "MODULE"
                : slot == "gun1" ? "PRIMARY GUN" : "SECONDARY GUN";
            string titleText = (current == null ? fallback : Name(current)) ?? "";
            Texture2D art = current != null ? StationArtTexture((string)Catalog["CRAFT"]?[current]?["fam"], current) : null;
            GUIStyle eyebrowStyle = NativeFonts.ForText(FitEyebrow(kind), eyebrowText);
            GUIStyle titleStyle = NativeFonts.ForText(itemName, titleText);
            float headInnerWidth = Mathf.Max(40f, width - fitCard.padding.horizontal);
            float textWidth = art != null ? Mathf.Max(40f, headInnerWidth - 90f) : headInnerWidth;
            float eyebrowHeight = eyebrowStyle.CalcHeight(new GUIContent(eyebrowText), textWidth);
            float titleHeight = titleStyle.CalcHeight(new GUIContent(titleText), textWidth);
            float textHeight = eyebrowHeight + 6f + titleHeight;
            float headHeight = art != null ? Mathf.Max(80f, textHeight) : textHeight;
            Rect headRect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none, GUILayout.ExpandWidth(true), GUILayout.Height(headHeight));
            if (Event.current.type == EventType.Repaint && headRect.width > 0 && headRect.height > 0)
            {
                if (art != null)
                    DrawStationArt(new Rect(headRect.xMax - 110f, headRect.y, 110f, 80f), art, 0.85f);
                else if (!string.IsNullOrEmpty(current))
                    NativeItemIcons.Draw(new Rect(headRect.xMax - 64f, headRect.y + 10f, 52f, 52f),
                        current, null, (string)Catalog["CRAFT"]?[current]?["fam"]);
                float drawWidth = (art != null || !string.IsNullOrEmpty(current))
                    ? Mathf.Max(0f, headRect.width - 90f) : headRect.width;
                GUI.Label(new Rect(headRect.x, headRect.y, drawWidth, eyebrowHeight), eyebrowText, eyebrowStyle);
                GUI.Label(new Rect(headRect.x, headRect.y + eyebrowHeight + 6f, drawWidth, titleHeight), titleText, titleStyle);
            }
            Gap(4);
            var options = new List<KeyValuePair<string, string>>();
            if (current != null && !isGunSlot)
                options.Add(Pair("", fallback));
            if (isGunSlot && Catalog["WEAPONS"] is JObject wepDefs)
            {
                foreach (var w in wepDefs.Properties())
                {
                    if (!Has(profile["owned"]?["wep"], w.Name)) continue;
                    bool isCurrentBase = current == null && loWepKey == w.Name;
                    if (isCurrentBase) continue;
                    string wName = (string)w.Value?["name"] ?? w.Name;
                    options.Add(Pair("base:" + w.Name, "Base · " + wName + " (Hub/PvP)"));
                }
            }
            foreach (var e in ((JObject)Catalog["CRAFT"]).Properties())
                if (plan.FitsSlot(e.Name, slot) && Vault(e.Name) > 0)
                    options.Add(Pair(e.Name, Name(e.Name) + " ×" + Vault(e.Name)));
            Select("slot:" + slot, titleText, options,
                key =>
                {
                    if (key.StartsWith("base:", StringComparison.Ordinal))
                    {
                        string wepId = key.Substring(5);
                        if (current != null)
                            Act("fit", "slot", slot, "item", null);
                        ChangeLo(slot == "gun1" ? "wep" : "wep2", wepId);
                    }
                    else
                    {
                        Act("fit", "slot", slot, "item", key.Length == 0 ? null : key);
                    }
                }, width - 40, true,
                key => key.Length == 0 ? "unfit" + slot : "fit" + slot + key);
            if (current != null)
            {
                string blurb = (string)Catalog["CRAFT"]?[current]?["blurb"];
                if (!string.IsNullOrEmpty(blurb))
                    Text(blurb, small);
            }
            Text(current != null ? "Changing equipment returns the old item to your Vault."
                : slot == "tool" ? "Mine with the standard laser, or fit a Fishing Rig or Fuel Scoop."
                : isGunSlot ? "Switch between all 9 base weapons above, or craft upgraded tiers in Workshop."
                : "Craft an upgrade to fit this slot.", small);
            string category = slot == "tool" ? "tools" : slot.StartsWith("gun", StringComparison.Ordinal) ? "weapons" : "modules";
            if (Button("workshop:browse:" + slot, "Browse " + category + " →", btnText, true, false))
                Defer(() => BrowseRecipes(category));
            GUILayout.EndVertical();
        }

        static string MountLabel(string key, bool hold) =>
            key == "racks" ? "Outboard racks" : key == "port" ? "Port · left" : key == "starboard" ? "Starboard · right"
            : hold ? "Center hold" : "Centerline";

        void Mounts()
        {
            GUILayout.BeginVertical(postbox);
            Text("Hull mounts", h3);
            string hull = (string)profile["lo"]["hull"];
            var choices = rigPreparation.Choices(profile, Catalog, game.Docked).ToList();
            var current = choices.FirstOrDefault(x => x.Current);
            if (current != null)
            {
                float w = Column(contentWidth - 28, 2, 12);
                RowStart();
                MountSelect("Cargo mounting", true, choices, current.Hold, current.Winch, hull, w);
                Gap(12);
                MountSelect("Winch mounting", false, choices, current.Hold, current.Winch, hull, w);
                RowEnd();
            }
            Text(rigPreparation.MountSummary(profile, Catalog, game.Docked), text);
            foreach (var choice in choices)
                if (!choice.CanRequest && !choice.Current && current != null
                    && (choice.Hold == current.Hold || choice.Winch == current.Winch))
                    Text(MountLabel(choice.Hold, true) + " / " + MountLabel(choice.Winch, false) + ": " + choice.Reason, small);
            GUILayout.EndVertical();
        }

        void MountSelect(string caption, bool hold, List<Qub3.Native.RigPreparationPresentation.MountCard> choices,
            string currentHold, string currentWinch, string hull, float width)
        {
            var other = choices.Where(x => hold ? x.Winch == currentWinch : x.Hold == currentHold).ToList();
            var options = other.Select(x => Pair(hold ? x.Hold : x.Winch, MountLabel(hold ? x.Hold : x.Winch, hold))).ToList();
            GUILayout.BeginVertical(GUILayout.Width(width));
            Text(caption, tiny);
            Select(hold ? "mount:hold" : "mount:winch", MountLabel(hold ? currentHold : currentWinch, hold), options,
                key => Act("mount", "hull", hull, "hold", hold ? key : currentHold, "winch", hold ? currentWinch : key),
                width, true,
                key => "mount" + (hold ? key : currentHold) + (hold ? currentWinch : key),
                key => other.Any(x => (hold ? x.Hold : x.Winch) == key && x.CanRequest));
            GUILayout.EndVertical();
        }

        void Bait()
        {
            GUILayout.BeginVertical(postbox);
            Text("Rig bait", h3);
            Text(rigPreparation.BaitSummary(profile, Catalog), text);
            var owned = ((JObject)Catalog["BAITS"]).Properties().Select(p => p.Name).Where(k => Vault(k) > 0).ToList();
            string key = owned.Contains(baitKey) ? baitKey : owned.FirstOrDefault();
            RowStart();
            GUILayout.BeginVertical(GUILayout.Width(220));
            Text("Bait from vault", tiny);
            if (owned.Count > 0)
                Select("baititem", Name(key) + " ×" + Vault(key),
                    owned.Select(k => Pair(k, Name(k) + " ×" + Vault(k))).ToList(), k => baitKey = k, 220);
            else
                Button("baititem", "No bait in vault", select, false, false, GUILayout.Width(220));
            GUILayout.EndVertical();
            Gap(10);
            GUILayout.BeginVertical();
            Text("Pieces", tiny);
            GUI.SetNextControlName("stationText:baitQty");
            baitQuantity = GUILayout.TextField(baitQuantity, 2, NativeFonts.ForText(field, baitQuantity),
                GUILayout.Width(70), GUILayout.Height(36));
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            RowEnd();
            var option = key == null ? null : rigPreparation.Bait(profile, Catalog, game.Docked, key, baitQuantity);
            RowStart();
            if (Click(key == null ? "baitnone" : "bait" + key, "Attach bait", option != null && option.CanLoad, 130)
                && option?.RequestQuantity != null)
                Act("workshopItem", "action", "loadBait", "item", key, "n", option.RequestQuantity.Value);
            Gap(8);
            if (Click("unloadbait", "Unload",
                rigPreparation.Bait(profile, Catalog, game.Docked, (string)(profile["bait"] as JObject)?["item"], baitQuantity).CanUnload, 100))
                Act("workshopItem", "action", "unloadBait");
            Gap(8);
            if (Button("browsebait", "Craft bait →", btnText, true, false))
                Defer(() => BrowseRecipes("bait"));
            GUILayout.FlexibleSpace();
            RowEnd();
            if (option == null)
                Text("Craft bait in the Workshop or buy it at the Exchange.", small);
            else
            {
                Text(rigPreparation.BaitEffect(profile, Catalog, key), small);
                if (!option.CanLoad && option.Reason != null)
                    Text("Load disabled: " + option.Reason, small);
            }
            GUILayout.EndVertical();
        }
    }
}
