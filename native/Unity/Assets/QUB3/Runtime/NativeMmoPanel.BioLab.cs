using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // Bio-Industry UI: Greenhouse (Botany), Galley (Cooking & PvP Consumables),
    // and Nebula Skimming (Gas Scooping) inside the unified Galactic Command panel.
    public sealed partial class NativeMmoPanel
    {
        Vector2 bioScroll;

        static readonly (string Id, string Name, int Level, string Sector)[] BioGases =
        {
            ("gas_h2o", "H2O", 1, "Haven / Solara Belt"),
            ("gas_nitrogen", "Nitrogen", 1, "Haven / Solara Belt"),
            ("gas_ion", "Ion Vapor", 1, "Haven / Solara Belt"),
            ("gas_velvet", "Velvet Mist", 8, "Velvet Abyss"),
            ("gas_amber", "Amber Plasma", 18, "The Drift"),
            ("gas_slag", "Solar Gas", 28, "The Foundry"),
            ("gas_aether", "Aether Fume", 40, "Shattered Reach"),
            ("gas_void", "Void Condensate", 50, "Black Rim / The Crucible"),
        };

        // The Warfront footer needs only slot labels. All recipes come from bio_state.
        static readonly (string Id, string Name, string Hotkey, string Badge)[] BioTacticalRecipes =
        {
            ("cons_hull_patch", "Nanite Hull Patch", "7", "+25% HULL"),
            ("cons_shield_cell", "Capacitor Shield Cell", "8", "+35% SHIELD"),
            ("cons_thermal_purge", "Thermal Purge Cell", "9", "ZERO HEAT"),
            ("cons_overdrive_cell", "Overdrive Surge Cell", "0", "+25% SURGE"),
        };

        enum GardenPage { Pods, Reservoir, Guide, Skills, Buyer, Legacy }
        static readonly string[] GardenTabs = { "Pods", "Reservoir", "Field guide", "Skill & care", "Hub buyer", "Legacy" };
        static readonly string[] GardenTips = {
            "Start in Haven: hack the six wrecks near the Hub gate for seeds.",
            "Scoop H2O in Haven or Solara Belt. Dock at the Hub to unload.",
            "Fill the reservoir. Your plants drink automatically, even offline.",
            "Harvest into your hold. Cook the plants or sell them at the Hub."
        };
        static readonly Color Leaf = new Color(0.37f, 0.98f, 0.72f);
        GardenPage gardenPage;
        string selectedSeedId, guideId, saleId, supplyId = "gas_h2o";
        int transferQty = 1;
        bool confirmCompost;
        double checkGrowthAt;
        GUIStyle gardenText, gardenTitle;
        readonly GUIContent gardenContent = new GUIContent();
        readonly List<string> gardenButtons = new List<string>();
        string gardenFocus, gardenPress;
        int gardenFrame;

        void ResetGreenhouse()
        {
            gardenPage = GardenPage.Pods;
            gardenButtons.Clear();
            gardenPress = gardenFocus = saleId = null;
            checkGrowthAt = Clock.Milliseconds / 1000.0 + 2; // Opening already requests a fresh snapshot.
            gardenFrame = Time.frameCount;
            transferQty = 1;
            confirmCompost = false;
            TextFocused = false;
            clearPanelFocus = true;
        }

        void GardenGo(GardenPage page)
        {
            gardenPage = page;
            transferQty = 1;
            confirmCompost = false;
            gardenFocus = GardenTabs[(int)page];
        }

        // Use the same repeating stick / D-pad pulse as the station. Match activations by
        // identity, not index: a live snapshot may have replaced an action since last frame.
        void GardenInput()
        {
            if (Event.current.type != EventType.Repaint) return;
            gardenPress = null;
            var pad = Gamepad.current;
            if (gardenFrame != Time.frameCount && Application.isFocused && !TextFocused && App != null
                && !App.SettingsOpen && !App.MenuOpenForSocial && GUIUtility.hotControl == 0)
            {
                var key = Keyboard.current;
                var nav = App.MenuPad;
                int step = (nav.Down || nav.Right || key?.downArrowKey.wasPressedThisFrame == true || key?.rightArrowKey.wasPressedThisFrame == true ? 1 : 0)
                    - (nav.Up || nav.Left || key?.upArrowKey.wasPressedThisFrame == true || key?.leftArrowKey.wasPressedThisFrame == true ? 1 : 0);
                if (pad?.buttonEast.wasPressedThisFrame == true) Close();
                else if (step != 0 && gardenButtons.Count > 0)
                {
                    int i = gardenButtons.IndexOf(gardenFocus);
                    gardenFocus = i < 0 ? gardenButtons.Contains(GardenTabs[(int)gardenPage]) ? GardenTabs[(int)gardenPage] : gardenButtons[0]
                        : gardenButtons[(i + step + gardenButtons.Count) % gardenButtons.Count];
                }
                else if (pad?.buttonSouth.wasPressedThisFrame == true || key?.enterKey.wasPressedThisFrame == true)
                    gardenPress = gardenFocus;
            }
            gardenFrame = Time.frameCount;
            gardenButtons.Clear();
        }

        bool GardenButton(Rect r, string label, bool enabled = true, bool bright = false, string id = null)
        {
            id = id ?? label;
            bool prior = GUI.enabled;
            GUI.enabled = prior && enabled;
            bool clicked = GUI.Button(r, label, bright && enabled ? accentBtnStyle : actionBtnStyle);
            if (GUI.enabled && Event.current.type == EventType.Repaint)
            {
                gardenButtons.Add(id);
                if (id == gardenFocus) DrawBorder(r, Leaf, 2f);
                if (id == gardenPress) { gardenPress = null; clicked = true; }
            }
            GUI.enabled = prior;
            if (clicked) gardenFocus = id;
            return clicked;
        }

        static void GardenCard(Rect r, Color color)
        {
            GUI.Box(r, GUIContent.none, NativeMenuSkin.RoundedCard);
            NativeMenuSkin.Fill(new Rect(r.x + 8f, r.y, r.width - 16f, 3f), color);
        }

        void GardenLine(Rect r, float y, string text, Color? color = null, float h = 21f, bool title = false)
        {
            GUIStyle s = NativeFonts.ForText(title ? gardenTitle : gardenText, text);
            s.normal.textColor = color ?? NativeUiTheme.Ink;
            var line = new Rect(r.x + 12f, r.y + y, r.width - 24f, h);
            // Batch harvest notes and care lists can span several lines on small panels.
            int size = s.fontSize;
            gardenContent.text = text;
            if (text.Length > 40)
                while (s.fontSize > 12 && s.CalcHeight(gardenContent, line.width) > h) s.fontSize--;
            GUI.Label(line, gardenContent, s);
            s.fontSize = size;
        }

        static string Units(double n) => n.ToString("0.####", CultureInfo.InvariantCulture);
        static string Credits(long n) => n.ToString("N0", CultureInfo.InvariantCulture) + " cr";
        static string GrowthTime(int seconds)
        {
            int days = seconds / 86400, hours = seconds / 3600 % 24, minutes = seconds / 60 % 60;
            if (seconds < 60) return Math.Max(0, seconds) + "s";
            return ((days > 0 ? days + "d " : "") + (hours > 0 ? hours + "h " : "")
                + (minutes > 0 ? minutes + "m" : "") + (seconds < 3600 && seconds % 60 != 0 ? " " + seconds % 60 + "s" : "")).TrimEnd();
        }

        static int Vault(JObject bio, string id) => NumInt(bio?["vaultStock"] as JObject, id);
        static int Held(JObject bio, string id) => NumInt(bio?["holdStock"] as JObject, id);
        static double Tank(JObject bio, string id) => NumDouble(bio["reservoir"] as JObject, id);
        static int BotanyLevel(JObject bio) => NumInt(bio?["skills"] as JObject, "botany", 1);
        static string Chance(JObject bio, string source) => bio?["odds"] is JObject odds && odds[source] != null
            ? Units(NumDouble(odds, source)) + "%" : "—";

        static string Care(JObject bio, JObject plant, bool missingOnly = false)
        {
            string text = "";
            if (plant?["cost"] is JObject cost)
                foreach (var pair in cost)
                {
                    double amount = (double)pair.Value - (missingOnly ? Tank(bio, pair.Key) : 0);
                    if (amount > 0.00001) text += (text.Length > 0 ? " + " : "") + Units(amount) + " " + Str(bio["supplies"] as JObject, pair.Key, pair.Key);
                }
            return text;
        }

        public static int CountReadyBioPlots(Game game)
        {
            int ready = 0;
            if (game?.BioState?["plots"] is JArray plots)
                foreach (JObject pl in plots)
                    if (Bool(pl, "ready") && !Bool(pl, "empty")) ready++;
            return ready;
        }

        static int BioStock(Game game, string id) => NumInt(game?.BioState?["stock"] as JObject, id);

        void DrawBotanyTab(Game game, Rect area)
        {
            GardenInput();
            if (!Open) return;
            var bio = game.BioState;
            var plots = bio?["plots"] as JArray;
            var species = bio?["species"] as JArray;
            bool inside = game.Sector == "greenhouse";
            bool docked = inside && Bool(bio, "greenhouseDocked");
            double now = Clock.Milliseconds / 1000.0;
            int elapsed = (int)Math.Max(0, now - game.BioStateReceivedAt);
            int legacy = 0, found = 0;
            if (species != null)
                foreach (JObject seed in species) if (Bool(seed, "found")) found++;
            if (plots != null)
                foreach (JObject pl in plots)
                {
                    if (Bool(pl, "empty")) continue;
                    if (NumInt(pl, "idx") >= 4) legacy++;
                    // Stop projecting at the next care or harvest boundary until confirmed.
                    int next = NumInt(pl, "nextSec", -1);
                    if (!Bool(pl, "ready") && !Bool(pl, "paused") && now >= checkGrowthAt
                        && elapsed >= (next < 0 ? NumInt(pl, "remSec") : next))
                    {
                        checkGrowthAt = now + 5;
                        game.SendBio("snapshot");
                    }
                }
            if (legacy == 0 && gardenPage == GardenPage.Legacy) GardenGo(GardenPage.Pods);
            string message = docked ? "Private berth  ·  Tend your pods here. Dock at the Hub to unload your harvest."
                : inside ? "Fly to the centre of the greenhouse to dock automatically. No gear needed."
                : gardenPage == GardenPage.Buyer && game.Docked ? "Hub dock  ·  Select a plant and quantity to sell, or compost spare fish."
                : "Pods read-only  ·  Fly through the Hub's Greenhouse gate, then approach the centre to dock.";
            bool notice = !string.IsNullOrEmpty(game.BioNotice) && now < game.BioNoticeUntil;
            if (notice) message = game.BioNotice;
            Rect head = new Rect(area.x, area.y, area.width, 50f);
            GUI.Box(head, GUIContent.none, NativeMenuSkin.RoundedCard);
            NativeMenuSkin.Fill(new Rect(head.x, head.y + 4f, 4f, 42f), Leaf);
            Rect status = new Rect(head.x, head.y, 154f, head.height);
            GardenLine(status, 4f, "BOTANY   Lv " + BotanyLevel(bio), Leaf, 21f, true);
            GardenLine(status, 24f, "Hold  " + NumInt(bio, "used") + " / " + NumInt(bio, "cap"));
            float right = head.xMax - 8f;
            if (docked)
            {
                right -= 132f;
                if (GardenButton(new Rect(right, head.y + 9f, 132f, 32f), "RETURN TO HUB")) game.SendBio("leaveGreenhouse");
                right -= 6f;
            }
            right -= 85f;
            if (GardenButton(new Rect(right, head.y + 9f, 85f, 32f), "REFRESH")) game.SendBio("snapshot");
            GardenLine(new Rect(status.xMax - 8f, head.y, right - status.xMax + 8f, head.height), 0f,
                message, notice ? NativeUiTheme.Gold : NativeUiTheme.Ink, head.height);
            if (plots == null || plots.Count < 4 || species == null || species.Count == 0)
            {
                GardenLine(area, 80f, "Connecting to your greenhouse…  Select Refresh to check again.");
                return;
            }

            int count = GardenTabs.Length - (legacy == 0 ? 1 : 0);
            float width = (area.width + 6f) / count;
            for (int i = 0; i < count; i++)
            {
                var page = (GardenPage)i;
                string label = GardenTabs[i] + (page == GardenPage.Guide ? "  " + found + "/" + species.Count
                    : page == GardenPage.Legacy ? "  " + legacy : "");
                if (GardenButton(new Rect(area.x + i * width, head.yMax + 6f, width - 6f, 31f), label,
                    true, gardenPage == page, GardenTabs[i])) GardenGo(page);
            }
            area.yMin += 96f;
            switch (gardenPage)
            {
                case GardenPage.Pods:
                case GardenPage.Legacy:
                    DrawPods(game, area, plots, species, docked, elapsed);
                    break;
                case GardenPage.Skills: DrawGardenSkills(bio, area); break;
                default: DrawGardenLedger(game, area, species, docked); break;
            }
        }

        void DrawPods(Game game, Rect area, JArray plots, JArray species, bool docked, int elapsed)
        {
            var bio = game.BioState;
            var seed = FindById(species, selectedSeedId);
            if (seed == null)
            {
                foreach (JObject entry in species)
                    if (Vault(bio, Str(entry, "id")) > 0 && BotanyLevel(bio) >= NumInt(entry, "reqLv")) { seed = entry; break; }
                selectedSeedId = Str(seed, "id");
            }
            string crop = Str(seed, "cropName");
            int compost = Vault(bio, "bio_compost"), owned = Vault(bio, selectedSeedId);
            int level = NumInt(seed, "reqLv"), empty = 0, hungry = 0;
            string need = Care(bio, seed, true);
            bool canPlant = owned > 0 && BotanyLevel(bio) >= level && need.Length == 0;
            bool legacy = gardenPage == GardenPage.Legacy;
            float shelf = Mathf.Floor(area.width * 0.32f);
            int columns = legacy ? 1 : 2;
            float w = (area.width - shelf) / columns - 8f, h = (area.height - 8f) / 2f;
            int i = 0;
            foreach (JObject pl in plots)
            {
                int idx = NumInt(pl, "idx");
                bool old = idx >= 4;
                if (!old && Bool(pl, "empty")) empty++;
                else if (!old && !Bool(pl, "fertilized") && !Bool(pl, "ready")) hungry++;
                if (old != legacy || old && Bool(pl, "empty")) continue;
                Rect r = new Rect(area.x + (i % columns) * (w + 8f), area.y + (i / columns) * (h + 8f), w, h);
                i++;
                Rect button = new Rect(r.x + 12f, r.yMax - 41f, r.width - 24f, 31f);
                string label = (old ? "Legacy " : "Pod ") + (idx + 1) + "   /   ";
                if (Bool(pl, "empty"))
                {
                    GardenCard(r, NativeUiTheme.BorderStrong);
                    GardenLine(r, 12f, label + "Empty", NativeUiTheme.InkBright, 24f, true);
                    GardenLine(r, 37f, canPlant ? crop + "   ·   " + GrowthTime(NumInt(seed, "durationSec"))
                        + " to harvest\n" + Care(bio, seed) : GardenTips[idx], null, h - 84f);
                    if (canPlant)
                    {
                        if (GardenButton(button, "Plant " + crop, docked, true, "plant" + idx + selectedSeedId))
                            game.SendBio("plant", new JObject { ["idx"] = idx, ["seedId"] = selectedSeedId });
                    }
                    else if (GardenButton(button, owned > 0 && need.Length > 0 ? "View reservoir" : "Browse seeds", true, false, "browse" + idx))
                        GardenGo(owned > 0 && need.Length > 0 ? GardenPage.Reservoir : GardenPage.Guide);
                    continue;
                }
                bool ready = Bool(pl, "ready"), paused = Bool(pl, "paused"), fed = Bool(pl, "fertilized");
                int rem = NumInt(pl, "remSec"), next = NumInt(pl, "nextSec", -1);
                int active = ready || paused ? 0 : Math.Min(elapsed, next < 0 ? rem : next);
                bool due = !paused && (active >= rem || active == next);
                float progress = (float)NumDouble(pl, "progress");
                progress += (1 - progress) * active / Math.Max(1, rem);
                Color tint = ready ? Leaf : paused ? NativeUiTheme.Gold : NativeUiTheme.Secondary;
                GardenCard(r, tint);
                NativeItemIcons.Draw(new Rect(r.xMax - 37f, r.y + 7f, 25f, 25f), Str(pl, "cropId"));
                GardenLine(r, 8f, label + Str(pl, "name"), NativeUiTheme.InkBright, 23f, true);
                DrawProgressBar(new Rect(r.x + 12f, r.y + 36f, r.width - 24f, 6f), ready ? 1 : progress, "");
                GardenLine(r, 46f, ready ? "Ripe  ·  Safe until collected" : paused ? "Paused  ·  " + GrowthTime(rem) + " left"
                    : due ? "Checking growth…" : "Harvest in " + GrowthTime(rem - active), tint);
                string pending = Str(pl, "pending");
                string detail = ready ? (pending.Length > 0 ? pending : "Harvest goes into your ship's hold.")
                    : paused ? "Missing: " + Str(pl, "missing") + "\n" + Care(bio, pl) : next < 0 ? "No further watering needed."
                    : "Care in " + GrowthTime(next - active) + "\n" + Care(bio, pl);
                GardenLine(r, 68f, detail, null, h - 113f);
                if (ready)
                {
                    if (GardenButton(button, pending.Length == 0 ? "Harvest" : "Collect pending harvest", docked, true, "harvest" + idx))
                        game.SendBio("harvest", new JObject { ["idx"] = idx });
                }
                else if (paused)
                {
                    if (GardenButton(button, "Check reservoir", true, false, "check" + idx)) GardenGo(GardenPage.Reservoir);
                }
                else if (old || fed) GardenLine(r, h - 39f, fed ? "Composted  ·  +1 plant" : "Legacy  ·  Claim when ripe", Leaf);
                else if (GardenButton(button, "Compost  ·  +1 plant", docked && compost > 0 && !due, false, "compost" + idx))
                    game.SendBio("fertilize", new JObject { ["idx"] = idx });
            }
            Rect tray = new Rect(area.xMax - shelf, area.y, shelf, area.height);
            GardenCard(tray, Leaf);
            float x = tray.x + 12f, bw = tray.width - 24f;
            if (legacy)
            {
                GardenLine(tray, 14f, "Legacy harvests", Leaf, 23f, true);
                GardenLine(tray, 44f, "Your previous plants are safe. Collect them here when ripe. These slots retire after harvest.", null, 84f);
                if (GardenButton(new Rect(x, tray.y + 148f, bw, 32f), "Back to pods")) GardenGo(GardenPage.Pods);
                return;
            }
            if (seed != null) NativeItemIcons.Draw(new Rect(tray.xMax - 36f, tray.y + 9f, 24f, 24f), selectedSeedId);
            GardenLine(tray, 10f, seed == null ? "Choose a seed" : crop + "   × " + owned, Leaf, 24f, true);
            GardenLine(tray, 34f, seed == null ? "Discover seeds in the field guide." : owned <= 0 ? "No seeds in vault  ·  Hold: " + Held(bio, selectedSeedId)
                : BotanyLevel(bio) < level ? "Requires Botany Lv " + level : need.Length > 0 ? "Add " + need : "Per pod: " + Care(bio, seed), null, 42f);
            if (GardenButton(new Rect(x, tray.y + 81f, bw, 31f), "Select in field guide", true, !canPlant)) GardenGo(GardenPage.Guide);
            if (GardenButton(new Rect(x, tray.y + 118f, bw, 31f), "Plant all empty", docked && empty > 0 && canPlant))
                game.SendBio("plantAll", new JObject { ["seedId"] = selectedSeedId });
            float y = tray.y + 155f + (area.height - 344f) * 0.5f;
            NativeMenuSkin.Fill(new Rect(x, y + 3f, bw, 1f), NativeUiTheme.Border);
            GardenLine(tray, y - tray.y + 10f, "Tank  " + Units(Tank(bio, "gas_h2o")) + " H2O   ·   Compost  " + compost);
            if (GardenButton(new Rect(x, y + 37f, bw, 31f), "Compost all  ·  +1 per pod", docked && hungry > 0 && compost > 0))
                game.SendBio("fertilizeAll");
            GardenLine(tray, tray.height - 115f, "Each pod yields at least 2 plants. One 50% roll per pod returns a seed. Unclaimed harvests stay safe.", null, 66f);
            int count = CountReadyBioPlots(game);
            if (GardenButton(new Rect(x, tray.yMax - 41f, bw, 31f), "Harvest all  (" + count + ")", docked && count > 0, true))
                game.SendBio("harvestAll");
        }

        readonly List<string> ledgerIds = new List<string>();

        void DrawGardenLedger(Game game, Rect area, JArray species, bool docked)
        {
            var bio = game.BioState;
            bool tank = gardenPage == GardenPage.Reservoir, sale = gardenPage == GardenPage.Buyer;
            var supplies = bio["supplies"] as JObject;
            string selected = tank ? supplyId : sale ? saleId : guideId ?? selectedSeedId;
            ledgerIds.Clear();
            if (tank)
            {
                if (supplies == null || supplies.Count == 0) return;
                foreach (var item in supplies) ledgerIds.Add(item.Key);
            }
            else foreach (JObject seed in species)
            {
                ledgerIds.Add(Str(seed, "id"));
                if (selected == null && Vault(bio, Str(seed, sale ? "crop" : "id")) > 0) selected = Str(seed, "id");
            }
            int index = Math.Max(0, ledgerIds.IndexOf(selected));
            selected = ledgerIds[index];
            const int rows = 6;
            int page = index / rows, pages = (ledgerIds.Count + rows - 1) / rows;
            Rect list = new Rect(area.x, area.y, Mathf.Floor(area.width * 0.51f), area.height);
            Rect detail = new Rect(list.xMax + 8f, area.y, area.width - list.width - 8f, area.height);
            GardenCard(list, NativeUiTheme.Secondary);
            float nameW = Mathf.Floor((list.width - 24f) * 0.51f);
            Rect columns = list;
            columns.xMin += nameW + 12f;
            GardenLine(list, 8f, tank ? "Supply" : sale ? "Plant" : "Species", NativeUiTheme.Secondary);
            GardenLine(columns, 8f, tank ? "Tank   /   Vault   /   Hold" : sale ? "Price each   /   Vault" : "Discovery   /   Vault seeds", NativeUiTheme.Secondary);
            float rowHeight = (list.height - 84f) / rows;
            for (int i = 0; i < rows && page * rows + i < ledgerIds.Count; i++)
            {
                string id = ledgerIds[page * rows + i];
                var entry = tank ? null : FindById(species, id);
                string name = tank ? Str(supplies, id) : "T" + NumInt(entry, "tier") + "   " + Str(entry, "cropName");
                string info = tank ? Units(Tank(bio, id)) + "   /   " + Vault(bio, id) + "   /   " + Held(bio, id)
                    : sale ? Credits(NumInt(entry, "price")) + "   /   " + Vault(bio, Str(entry, "crop"))
                    : (Bool(entry, "found") ? "Found" : "Unseen") + "   /   " + Vault(bio, id);
                Rect row = new Rect(list.x + 12f, list.y + 33f + i * rowHeight, list.width - 24f, rowHeight - 4f);
                NativeMenuSkin.Fill(new Rect(row.x, row.y + 3f, 4f, row.height - 6f), ParseHexOrDefault(Str(entry, "color"), Leaf));
                if (GardenButton(new Rect(row.x + 8f, row.y, nameW - 8f, row.height), name, true, id == selected, id))
                    selected = id;
                GardenLine(new Rect(row.x + nameW, row.y, row.width - nameW, row.height), 0f, info,
                    id == selected ? Leaf : NativeUiTheme.Ink, row.height);
            }
            float y = list.yMax - 42f;
            if (GardenButton(new Rect(list.x + 12f, y, 98f, 31f), "Previous", pages > 1)) selected = ledgerIds[((page + pages - 1) % pages) * rows];
            if (GardenButton(new Rect(list.xMax - 110f, y, 98f, 31f), "Next", pages > 1)) selected = ledgerIds[((page + 1) % pages) * rows];
            GardenLine(new Rect(list.center.x - 48f, y, 96f, 31f), 5f, "Page " + (page + 1) + " / " + pages);
            if (selected != ledgerIds[index]) { transferQty = 1; confirmCompost = false; }
            if (tank) supplyId = selected;
            else if (sale) saleId = selected;
            else guideId = selected;
            var plant = tank ? null : FindById(species, selected);
            if (!tank && !sale) DrawSeedDetails(bio, detail, plant);
            else DrawTransfer(game, detail, plant, docked);
        }

        void DrawSeedDetails(JObject bio, Rect r, JObject seed)
        {
            string id = Str(seed, "id");
            int duration = NumInt(seed, "durationSec"), level = NumInt(seed, "reqLv");
            GardenCard(r, ParseHexOrDefault(Str(seed, "color"), Leaf));
            NativeItemIcons.Draw(new Rect(r.xMax - 46f, r.y + 8f, 32f, 32f), id);
            GardenLine(r, 10f, Str(seed, "name") + "   ·   T" + NumInt(seed, "tier") + "   ·   Lv " + level, Leaf, 24f, true);
            GardenLine(r, 36f, Str(seed, "trait"), null, 45f);
            GardenLine(r, 82f, "Look in  ·  " + Str(seed, "zone"), NativeUiTheme.Gold, 37f);
            GardenLine(r, 121f, "Search wrecks or the first core cut per rock. Rare from fishing and scooping.", null, 43f);
            float y = 166f + (r.height - 344f) * 0.5f;
            GardenLine(r, y, "Base: " + GrowthTime(NumInt(seed, "growSec")) + "   /   Your time: " + GrowthTime(duration));
            GardenLine(r, y + 22f, "Base yield: " + NumInt(seed, "yieldMin") + "–" + NumInt(seed, "yieldMax") + "   ·   "
                + NumInt(seed, "xp") + " XP   ·   " + Credits(NumInt(seed, "price")) + " each");
            GardenLine(r, y + 44f, "Per watering (×" + Math.Max(1, (duration + 86399) / 86400) + "):  " + Care(bio, seed), NativeUiTheme.Secondary, 45f);
            GardenLine(r, r.height - 77f, "Seeds  ·  " + Vault(bio, id) + " vault   /   " + Held(bio, id) + " hold"
                + (BotanyLevel(bio) < level ? "   ·   Needs Lv " + level : ""));
            if (GardenButton(new Rect(r.x + 12f, r.yMax - 46f, r.width - 24f, 34f), "Select for pods", true, true, "choose" + id))
            {
                selectedSeedId = id;
                GardenGo(GardenPage.Pods);
            }
        }

        void DrawTransfer(Game game, Rect r, JObject plant, bool docked)
        {
            var bio = game.BioState;
            bool sale = gardenPage == GardenPage.Buyer;
            string id = sale ? Str(plant, "crop") : supplyId;
            int vault = Vault(bio, id), price = NumInt(plant, "price");
            bool allowed = sale ? game.Docked && game.Sector == "hub" : docked;
            float x = r.x + 12f, w = r.width - 24f;
            GardenCard(r, sale ? NativeUiTheme.Gold : Leaf);
            string heading = sale ? Str(plant, "cropName") + "   /   " + Credits(price) + " each"
                : Str(bio["supplies"] as JObject, id) + "   /   " + Units(Tank(bio, id)) + " in tank";
            GardenLine(r, 12f, heading, sale ? NativeUiTheme.Gold : Leaf, 24f, true);
            double remaining = 0;
            if (!sale && bio["plots"] is JArray plots)
                foreach (JObject pl in plots)
                {
                    int next = NumInt(pl, "nextSec", -1);
                    if (next >= 0 && !Bool(pl, "ready"))
                        remaining += Math.Ceiling((NumInt(pl, "remSec") - next) / 86400.0) * NumDouble(pl["cost"] as JObject, id);
                }
            GardenLine(r, 42f, "Vault  " + vault + "   ·   Hold  " + Held(bio, id) + (sale ? "   ·   Direct sale from vault" : "   ·   Pods still need " + Units(remaining)));
            GardenLine(r, 66f, allowed ? (sale ? "Keep what you need for cooking or trade." : "Add whole units from the vault. No withdrawals.")
                : sale ? "Dock at the Hub to unload and sell crops." : "Dock inside your greenhouse to refill.", NativeUiTheme.Secondary, 38f);
            float y = r.y + 110f + (r.height - 344f) * 0.5f;
            transferQty = Mathf.Clamp(transferQty, 1, Math.Max(1, vault));
            float step = (w + 5f) / 5f;
            for (int i = 0; i < 5; i++)
            {
                int delta = i == 0 ? -10 : i == 1 ? -1 : i == 2 ? 1 : 10;
                int target = i == 4 ? vault : (int)Math.Max(1L, Math.Min(vault, (long)transferQty + delta));
                if (GardenButton(new Rect(x + i * step, y, step - 5f, 31f), i == 4 ? "All" : delta > 0 ? "+" + delta : delta.ToString(),
                    vault > 0 && target != transferQty)) transferQty = target;
            }
            string label = vault == 0 ? "Vault empty" : sale ? "Sell " + transferQty + " for " + Credits((long)transferQty * price)
                : "Add " + transferQty + " to reservoir";
            if (GardenButton(new Rect(x, y + 38f, w, 36f), label, allowed && vault > 0, true, id + label))
            {
                game.SendBio(sale ? "sellCrop" : "refill", new JObject { ["itemId"] = id, ["qty"] = transferQty });
                transferQty = 1;
            }
            NativeMenuSkin.Fill(new Rect(x, y + 89f, w, 1f), NativeUiTheme.Border);
            if (!sale)
            {
                GardenLine(r, r.height - 136f, "Automatic care  ·  Even offline", Leaf, 24f, true);
                GardenLine(r, r.height - 110f, "Pods drink at planting and every 24 hours until ripe. Growth pauses safely if any ingredient runs out.\nScoop H2O and Nitrogen in Haven or Solara Belt. Dock at the Hub to unload.", null, 99f);
                return;
            }
            int fish = NumInt(bio, "fishTotal");
            GardenLine(r, r.height - 137f, "Hub compost   /   " + Vault(bio, "bio_compost") + " in vault", Leaf, 24f, true);
            GardenLine(r, r.height - 108f, "Use all vault junk, common and uncommon fish. Rare and legendary catches stay safe. Compost adds 1 plant per pod.", null, 60f);
            if (GardenButton(new Rect(x, r.yMax - 43f, confirmCompost ? w - 94f : w, 32f), confirmCompost ? "Confirm bulk compost" : "Compost fish…", allowed && fish > 0))
            {
                if (confirmCompost) game.SendBio("compostFish", new JObject { ["bulk"] = true });
                confirmCompost = !confirmCompost;
            }
            if (confirmCompost && GardenButton(new Rect(r.xMax - 100f, r.yMax - 43f, 88f, 32f), "Cancel")) confirmCompost = false;
        }

        void DrawGardenSkills(JObject bio, Rect area)
        {
            var perks = bio["benefits"] as JObject;
            var r = new Rect(area.x, area.y, (area.width - 8f) / 2f, area.height);
            float step = r.height / 10f;
            GardenCard(r, Leaf);
            GardenLine(r, 12f, "Botany   /   Lv " + BotanyLevel(bio) + "   ·   " + NumInt(bio["skills"] as JObject, "botanyXp") + " XP", Leaf, 25f, true);
            GardenLine(r, step * 1.4f, "Growth time   −" + Units(NumDouble(perks, "speedPct")) + "%");
            GardenLine(r, step * 2.3f, "H2O and nutrients   −" + Units(NumDouble(perks, "savePct")) + "% per watering");
            GardenLine(r, step * 3.2f, "Plant yield   ×" + Units(1 + NumDouble(perks, "yieldPct") / 100));
            GardenLine(r, step * 4.1f, "World seed discovery   +" + Units(NumDouble(perks, "findPct")) + "%");
            GardenLine(r, step * 5f, Str(perks, "next"), NativeUiTheme.Gold, step * 2f);
            GardenLine(r, step * 7.1f, "Compost adds 1 plant, once per growing pod. Every harvest rolls just once for 1 matching seed: always 50%, even with skill or compost.", null, step * 2.6f);
            r.x += r.width + 8f;
            GardenCard(r, NativeUiTheme.Secondary);
            GardenLine(r, 12f, "Finding seeds", NativeUiTheme.Secondary, 25f, true);
            GardenLine(r, step * 1.4f, "Wrecks  " + Chance(bio, "wreck") + "     ·     Asteroid cores  " + Chance(bio, "core"));
            GardenLine(r, step * 2.3f, "Fishing  " + Chance(bio, "fish") + "     ·     Scooping  " + Chance(bio, "scoop"));
            GardenLine(r, step * 3.2f, "Start with the six Haven wrecks. Try Solara cores at Mining 10. The field guide shows which species live in each sector. Keep space in your hold.", null, step * 2.5f);
            GardenLine(r, step * 6f, "Your first planting", Leaf, 25f, true);
            GardenLine(r, step * 7f, "Scoop H2O and dock at the Hub to unload. Fly through the Greenhouse gate into the central berth. Fill the reservoir, select a seed and plant it in an empty pod.", null, step * 2.7f);
        }

        // ────────────────────────────────────────────────────────────────────────
        // BIO TAB 2: GALLEY & CONSUMABLES (Cooking + PvP/PvE Rations & Cells)
        // ────────────────────────────────────────────────────────────────────────
        int galleyDish, galleyRoute;
        int galleyCount = 1;

        // The snapshot owns the routes and all debits. Keep a selection by output, not by
        // availability: a receipt must never move the next click to a different ingredient.
        void DrawCookingTab(Game game, Rect area)
        {
            GardenInput();
            if (!Open) return;
            var state = game.BioState;
            if (!(state?["galley"] is JArray book) || book.Count == 0 || !(state["ingredients"] is JObject inputs))
            {
                if (GardenButton(new Rect(area.x, area.y, 220, 34), "Load Galley recipes")) game.SendBio("snapshot");
                return;
            }
            if (gardenText == null) gardenText = new GUIStyle(bodyStyle) { fontSize = 14, richText = false, wordWrap = true };
            if (gardenTitle == null) gardenTitle = new GUIStyle(titleStyle) { fontSize = 16, richText = false, wordWrap = true };
            var dishes = new List<string>();
            foreach (JObject r in book) if (!dishes.Contains((string)r["id"])) dishes.Add((string)r["id"]);
            galleyDish %= dishes.Count;
            string output = dishes[galleyDish];
            var choices = new List<JObject>();
            foreach (JObject r in book) if ((string)r["id"] == output) choices.Add(r);
            galleyRoute %= choices.Count;
            JObject route = choices[galleyRoute];
            string key = (string)route["key"];
            int level = (int?)state["skills"]?["cooking"] ?? 1;
            int gate = (int)route["reqLv"];
            bool docked = game.Docked && game.Sector == "hub";
            int batches = galleyCount;
            int have = BioStock(game, output);
            var buff = state["buff"] as JObject;
            int left = Math.Max(0, NumInt(buff, "remSec") - (int)Math.Max(0, Clock.Milliseconds / 1000.0 - game.BioStateReceivedAt));
            bool active = left > 0 && (string)buff?["id"] == output;
            var cost = (JObject)route["cost"];
            float w = area.width - 24f;
            bioScroll = GUI.BeginScrollView(area, bioScroll, new Rect(0, 0, w, 650 + cost.Count * 48));
            var head = new Rect(0, 0, w, 102);
            GardenCard(head, NativeUiTheme.Gold);
            GardenLine(head, 10, "GALLEY    /    Cooking " + level + "    ·    " + (docked ? "Hub vault" : "Dock at Hub to cook"), null, 23, true);
            GardenLine(head, 38, left > 0 ? "Active: " + (string)buff["name"] + " · " + FormatMmSs(left) : "No active ration", Leaf);
            GardenLine(head, 62, "One ration at a time. Replacing ends the old effect. Timers run offline. No arenas or test range.", null, 38);
            if (GardenButton(new Rect(0, 112, 82, 32), "‹ Dish")) { galleyDish = (galleyDish + dishes.Count - 1) % dishes.Count; galleyRoute = 0; }
            if (GardenButton(new Rect(w - 82, 112, 82, 32), "Dish ›")) { galleyDish = (galleyDish + 1) % dishes.Count; galleyRoute = 0; }
            GardenLine(new Rect(88, 112, w-176, 32), 3, (string)route["name"] + "  ·  " + have + " owned", null, 30, true);
            if (GardenButton(new Rect(0, 154, 100, 30), "‹ Recipe", choices.Count > 1)) galleyRoute = (galleyRoute + choices.Count - 1) % choices.Count;
            if (GardenButton(new Rect(w - 100, 154, 100, 30), "Recipe ›", choices.Count > 1)) galleyRoute = (galleyRoute + 1) % choices.Count;
            GardenLine(new Rect(104, 154, w-208, 30), 4, (string)route["route"] + " · " + (galleyRoute+1) + "/" + choices.Count + " · Lv " + gate, Leaf, 26);
            GardenLine(head, 194, (string)route["blurb"], null, 40);
            if (GardenButton(new Rect(0, 240, 104, 30), "1 batch", true, batches == 1)) galleyCount = 1;
            if (GardenButton(new Rect(112, 240, 104, 30), "5 batches", true, batches == 5)) galleyCount = 5;
            GardenLine(new Rect(220, 240, w-220, 30), 4, "Makes " + batches*(int)route["yieldQty"] + "  ·  +" + batches*(int)route["xp"] + " XP", Leaf, 27, true);
            float y = 284;
            bool ready = true;
            foreach (var pair in cost.Properties())
            {
                int need = batches*(int)pair.Value;
                int stock = NumInt(state["vaultStock"] as JObject, pair.Name);
                int missing = Math.Max(0, need-stock);
                if (missing > 0) ready = false;
                var meta = inputs[pair.Name];
                GardenLine(head, y, (string)meta["name"] + "    " + stock + " / " + need + " in vault" + (missing > 0 ? "    ·    missing " + missing : ""), missing > 0 ? NativeUiTheme.Gold : Leaf);
                GardenLine(head, y+20, (string)meta["source"], null, 28);
                y += 48;
            }
            int fish = (int)route["fish"]*batches, count = NumInt(state,"fishTotal"), needFish = fish;
            long forgone = batches*(long)route["cropValue"];
            if (state["pantry"] is JArray catches) foreach (JObject f in catches)
            {
                int take = (int)Math.Min((long)f["n"], needFish);
                forgone += take*(long)f["price"];
                needFish -= take;
            }
            ready &= needFish == 0;
            GardenLine(head, y, "Common / uncommon fish   " + count + " / " + fish + "    ·    cheapest first" + (needFish>0 ? "    ·    missing " + needFish : ""), needFish>0 ? NativeUiTheme.Gold : Leaf, 36);
            GardenLine(head, y+38, ready ? "Forgone crop + fish sales: " + Credits(forgone) : "Unload or source missing inputs at the player Exchange.", null, 36);
            y += 80;
            if (GardenButton(new Rect(0, y, w*0.48f, 34), level<gate ? "Cooking " + gate + " required" : "Cook ×" + batches, docked && ready && level>=gate, true, "cook:"+key+":"+batches+":"+state["stockId"]))
                game.SendBio("cook", new JObject { ["recipeId"] = key, ["qty"] = batches });
            if ((string)route["kind"] == "buff" && GardenButton(new Rect(w*0.5f, y, w*0.5f, 34), active ? "Already active" : left>0 ? "Replace ration" : "Eat one", game.LocalAlive && !active && have>0 && game.Sector!="gravlab" && !string.IsNullOrEmpty(game.Sector), false, "eat:" + output))
                game.SendBio("eatBuff", new JObject { ["recipeId"] = output });
            if (GardenButton(new Rect(0,y+44, w*0.48f, 32), "Compost one fish", docked && count>0))
                game.SendBio("compostFish", new JObject { ["bulk"] = false });
            if (GardenButton(new Rect(w*0.5f, y+44, w*0.5f, 32), "Refresh vault")) game.SendBio("snapshot");
            GardenLine(head, y+84, "Compost: common → 1, uncommon → 2 · +6 Botany XP. Rare and legendary fish are never selected. Meals use the hold first, then vault.", null, 56);
            GUI.EndScrollView();
        }

        // ────────────────────────────────────────────────────────────────────────
        // BIO TAB 3: NEBULA SKIMMING (Gas Scooping & Vault)
        // ────────────────────────────────────────────────────────────────────────
        void DrawSkimmingTab(Game game, Rect area)
        {
            var bio = game.BioState;
            int level = NumInt(bio?["skills"] as JObject, "skimming", 1);
            var scoop = bio?["scoop"] as JObject;
            if (!game.FuelScoopFitted || Str(scoop, "id") != game.FittedFuelScoopId) scoop = null;
            string tool = !game.FuelScoopFitted ? "Craft and equip a Fuel Scoop in Hub Workshop / Tools."
                : scoop == null ? "Fuel Scoop Mk " + game.FittedFuelScoopTier
                : Str(scoop, "name") + "  [" + Str(scoop, "rarity").ToUpperInvariant() + "]   ·   "
                    + Units(NumInt(scoop, "cdMs") / 1000.0) + "s cycle   ·   +" + NumInt(scoop, "bonusPct") + "% bonus gas";
            Rect hero = new Rect(area.x, area.y, area.width, 110f);
            GardenCard(hero, NativeUiTheme.Secondary);
            GardenLine(hero, 8f, "Nebula skimming   /   Lv " + level + "     ·     Seed chance  " + Chance(bio, "scoop"), NativeUiTheme.Secondary, 24f, true);
            GardenLine(hero, 34f, tool);
            GardenLine(hero, 56f, "Fly into a cloud and hold [K] or fire in Tool Mode. Dock at the Hub to unload before refilling your greenhouse. H2O and Nitrogen are separate gases. Liquid Nitrogen is not a plant nutrient. Seeds are rare here: try wrecks and asteroid cores.", null, 47f);
            float step = (area.height - 116f) / BioGases.Length;
            for (int i = 0; i < BioGases.Length; i++)
            {
                var gas = BioGases[i];
                Rect row = new Rect(area.x, hero.yMax + 6f + step * i, area.width, step - 3f);
                GUI.Box(row, GUIContent.none, NativeMenuSkin.RoundedCard);
                float y = (row.height - 22f) * 0.5f;
                GardenLine(row, y, gas.Name, i < 2 ? Leaf : NativeUiTheme.InkBright, 22f, true);
                row.xMin += 208f;
                GardenLine(row, y, gas.Sector + "   ·   Rec. Lv " + gas.Level, level >= gas.Level ? NativeUiTheme.Ink : NativeUiTheme.Gold);
                row.xMin = row.xMax - 260f;
                GardenLine(row, y, "Vault  " + Vault(bio, gas.Id) + "      /      Hold  " + Held(bio, gas.Id));
            }
        }
    }
}
