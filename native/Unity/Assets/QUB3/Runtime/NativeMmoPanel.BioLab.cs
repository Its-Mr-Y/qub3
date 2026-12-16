using System;
using System.Globalization;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // v32.0 Bio-Industry UI: Hydroponics Bay (Botany), Galley (Cooking & PvP Consumables),
    // and Nebula Skimming (Gas Scooping) inside the unified Galactic Command panel.
    public sealed partial class NativeMmoPanel
    {
        Vector2 bioScroll;
        string selectedSeedId = "seed_glowkelp";

        readonly struct BioSeedDef
        {
            public readonly string Id, Name, CropName, Zone;
            public readonly int Tier, ReqLv, GrowSec, BuyPrice;
            public BioSeedDef(string id, string name, string cropName, int tier, int reqLv, int growSec, int buyPrice, string zone)
            {
                Id = id; Name = name; CropName = cropName; Tier = tier;
                ReqLv = reqLv; GrowSec = growSec; BuyPrice = buyPrice; Zone = zone;
            }
        }

        readonly struct BioRecipeDef
        {
            public readonly string Id, Name, Kind, Badge, Ingredients, Blurb, Hotkey;
            public readonly int ReqLv, YieldQty, CdSec;
            public BioRecipeDef(string id, string name, string kind, int reqLv, int yieldQty, string badge, string ingredients, string blurb, string hotkey = "", int cdSec = 0)
            {
                Id = id; Name = name; Kind = kind; ReqLv = reqLv; YieldQty = yieldQty;
                Badge = badge; Ingredients = ingredients; Blurb = blurb; Hotkey = hotkey; CdSec = cdSec;
            }
        }

        readonly struct BioGasDef
        {
            public readonly string Id, Name, Sector, SeedDrop;
            public readonly int Tier, ReqLv;
            public BioGasDef(string id, string name, int tier, int reqLv, string sector, string seedDrop)
            {
                Id = id; Name = name; Tier = tier; ReqLv = reqLv; Sector = sector; SeedDrop = seedDrop;
            }
        }

        static readonly BioSeedDef[] BioSeeds =
        {
            new BioSeedDef("seed_glowkelp", "Glowkelp Spores", "Glowkelp", 1, 1, 90, 35, "Haven / Solara Belt"),
            new BioSeedDef("seed_starpepper", "Starpepper Seeds", "Starpepper", 2, 5, 180, 110, "Solara / Velvet Abyss"),
            new BioSeedDef("seed_cryomoss", "Cryomoss Spores", "Cryomoss", 3, 15, 300, 0, "The Drift clouds"),
            new BioSeedDef("seed_solbloom", "Solbloom Bulbs", "Solbloom", 4, 25, 480, 0, "The Foundry clouds"),
            new BioSeedDef("seed_nebula_orchid", "Nebula Orchid Pod", "Nebula Orchid", 5, 38, 720, 0, "Shattered Reach clouds"),
            new BioSeedDef("seed_voidspore", "Voidspore Nucleus", "Voidspore", 6, 50, 900, 0, "Black Rim clouds"),
        };

        static readonly BioGasDef[] BioGases =
        {
            new BioGasDef("gas_ion", "Ion Vapor", 1, 1, "Haven / Solara Belt", "Glowkelp Spores"),
            new BioGasDef("gas_velvet", "Velvet Mist", 2, 8, "Velvet Abyss", "Starpepper Seeds"),
            new BioGasDef("gas_amber", "Amber Plasma", 3, 18, "The Drift", "Cryomoss Spores"),
            new BioGasDef("gas_slag", "Solar Gas", 4, 28, "The Foundry", "Solbloom Bulbs"),
            new BioGasDef("gas_aether", "Aether Fume", 5, 40, "Shattered Reach", "Nebula Orchid Pod"),
            new BioGasDef("gas_void", "Void Condensate", 6, 50, "Black Rim", "Voidspore Nucleus"),
        };

        static readonly BioRecipeDef[] BioBuffRecipes =
        {
            new BioRecipeDef("food_solara_skewer", "Solara Fish Skewer", "buff", 1, 2, "+8% DMG · 30m", "2 Glowkelp + 1 Compost + 1 Fish", "Boosts weapon damage in PvE and the Warfront."),
            new BioRecipeDef("food_miners_feast", "Prospector Chowder", "buff", 1, 2, "+25% YIELD · 30m", "2 Glowkelp + 2 Ion Vapor + 1 Fish", "+25% mining & nebula skimming yield."),
            new BioRecipeDef("food_pepper_seared", "Starpepper Seared Fillet", "buff", 8, 2, "+10% ROF · 30m", "2 Starpepper + 2 Velvet Mist + 1 Fish", "+10% attack speed & faster weapon cooling."),
            new BioRecipeDef("food_cryo_broth", "Cryomoss Bastion Broth", "buff", 18, 2, "+12% DEF · 30m", "2 Cryomoss + 2 Amber Plasma + 2 Fish", "+12% max hull & shield capacity."),
            new BioRecipeDef("food_solar_elixir", "Solbloom Velocity Elixir", "buff", 28, 2, "+10% AGI · 30m", "2 Solbloom + 2 Solar Gas + 1 Fish", "+10% ship speed & boost recovery."),
            new BioRecipeDef("food_orchid_tea", "Nebula Orchid Infusion", "buff", 38, 2, "+18% HEAL · 30m", "2 Nebula Orchid + 2 Aether Fume + 1 Fish", "+18% Med-Beam heal & shield regen."),
            new BioRecipeDef("food_void_banquet", "Apex Void Banquet", "buff", 50, 2, "+10% ALL · 45m", "2 Voidspore + 3 Void Gas + 1 Orchid + 2 Fish", "+10% all combat stats for 45 min."),
        };

        static readonly BioRecipeDef[] BioTacticalRecipes =
        {
            new BioRecipeDef("cons_hull_patch", "Nanite Hull Patch", "tactical", 1, 3, "+25% HULL", "2 Compost + 1 Glowkelp", "Instant 25% hull repair in PvE and the Warfront.", "7", 30),
            new BioRecipeDef("cons_shield_cell", "Capacitor Shield Cell", "tactical", 5, 3, "+35% SHIELD", "2 Ion Vapor + 1 Glowkelp", "Instant 35% shield surge in PvE and the Warfront.", "8", 25),
            new BioRecipeDef("cons_thermal_purge", "Thermal Purge Cell", "tactical", 12, 3, "ZERO HEAT", "1 Starpepper + 2 Velvet Mist", "Dumps 100% weapon heat + 5s cool fire.", "9", 20),
            new BioRecipeDef("cons_overdrive_cell", "Overdrive Surge Cell", "tactical", 20, 3, "+25% SURGE", "1 Cryomoss + 2 Amber Plasma", "Instant full boost + 6s +25% speed surge.", "0", 30),
        };

        public static int CountReadyBioPlots(Game game)
        {
            if (game?.BioState == null) return 0;
            var plots = game.BioState["plots"] as JArray;
            if (plots == null) return 0;
            double elapsed = Math.Max(0, Clock.Milliseconds / 1000.0 - game.BioStateReceivedAt);
            int ready = 0;
            foreach (JObject pl in plots)
            {
                if ((bool?)pl["empty"] == true) continue;
                int rem = Math.Max(0, ((int?)pl["remSec"] ?? 0) - (int)Math.Floor(elapsed));
                if ((bool?)pl["ready"] == true || rem <= 0) ready++;
            }
            return ready;
        }

        static int BioStock(Game game, string id)
        {
            if (game?.BioState?["stock"] is JObject st && st[id] != null)
                return (int)st[id];
            return 0;
        }

        // ────────────────────────────────────────────────────────────────────────
        // BIO TAB 1: HYDROPONICS BAY (Botany)
        // ────────────────────────────────────────────────────────────────────────
        void DrawBotanyTab(Game game, Rect area)
        {
            var bio = game.BioState;
            bool docked = game.Docked;
            int botLv = (int?)bio?["skills"]?["botany"] ?? 1;
            int compost = BioStock(game, "bio_compost");
            int fishTotal = (int?)bio?["fishTotal"] ?? 0;
            int readyCount = CountReadyBioPlots(game);
            double elapsed = bio != null ? Math.Max(0, Clock.Milliseconds / 1000.0 - game.BioStateReceivedAt) : 0;

            float viewH = 660f;
            bioScroll = GUI.BeginScrollView(area, bioScroll, new Rect(0f, 0f, area.width - 18f, viewH));
            float w = area.width - 22f;
            float y = 0f;

            // Header + Bulk Action Strip (Zero Click Tax!)
            Rect topCard = new Rect(0f, y, w, 98f);
            GUI.Box(topCard, GUIContent.none, NativeMenuSkin.RoundedCard);
            NativeMenuSkin.Fill(new Rect(topCard.x, topCard.y, 4f, topCard.height), new Color(0.24f, 0.96f, 0.65f, 1f));

            GUI.Label(new Rect(14f, y + 8f, 360f, 22f),
                "HYDROPONICS BAY  ·  BOTANY LV " + botLv + " / 60",
                NativeFonts.ForText(sectionStyle, "HYDROPONICS BAY"));
            string invSummary = "Bio-Compost: " + compost + "   ·   Fish in Vault: " + fishTotal
                + (docked ? "   ·   DOCKED (READY)" : "   ·   DOCK AT HUB TO PLANT / HARVEST");
            GUI.Label(new Rect(14f, y + 30f, w - 110f, 20f), invSummary, NativeFonts.ForText(dimStyle, invSummary));
            if (GUI.Button(new Rect(w - 94f, y + 8f, 82f, 24f), "REFRESH", actionBtnStyle))
                game.SendBio("snapshot");

            // 4 One-Click Bulk Actions
            float bw = (w - 46f) / 4f;
            float by = y + 58f;
            GUI.enabled = docked;
            if (GUI.Button(new Rect(14f, by, bw, 30f), "PLANT ALL EMPTY", actionBtnStyle))
                game.SendBio("plantAll", new JObject { ["seedId"] = selectedSeedId });
            if (GUI.Button(new Rect(20f + bw, by, bw, 30f), "FERTILIZE ALL (" + compost + ")", actionBtnStyle))
                game.SendBio("fertilizeAll");
            if (GUI.Button(new Rect(26f + bw * 2f, by, bw, 30f),
                readyCount > 0 ? "HARVEST ALL (" + readyCount + ")" : "HARVEST ALL",
                readyCount > 0 ? accentBtnStyle : actionBtnStyle))
                game.SendBio("harvestAll");
            if (GUI.Button(new Rect(32f + bw * 3f, by, bw, 30f), "COMPOST COMMON FISH", actionBtnStyle))
                game.SendBio("compostFish", new JObject { ["bulk"] = true });
            GUI.enabled = true;
            y += 108f;

            // 6 Hydroponic Pods (3x2 Grid)
            var plots = bio?["plots"] as JArray;
            float podGap = 10f;
            float podW = (w - podGap * 2f) / 3f;
            float podH = 114f;
            for (int i = 0; i < 6; i++)
            {
                int col = i % 3;
                int row = i / 3;
                float px = col * (podW + podGap);
                float py = y + row * (podH + podGap);
                Rect pod = new Rect(px, py, podW, podH);
                GUI.Box(pod, GUIContent.none, NativeMenuSkin.RoundedCard);

                JObject pl = (plots != null && i < plots.Count) ? plots[i] as JObject : null;
                bool empty = pl == null || (bool?)pl["empty"] == true;
                if (empty)
                {
                    NativeMenuSkin.Fill(new Rect(pod.x, pod.y, pod.width, 2f), NativeUiTheme.BorderSubtle);
                    GUI.Label(new Rect(pod.x + 12f, pod.y + 10f, pod.width - 24f, 20f),
                        "POD #" + (i + 1) + "  ·  EMPTY", NativeFonts.ForText(titleStyle, "POD"));
                    GUI.Label(new Rect(pod.x + 12f, pod.y + 34f, pod.width - 24f, 34f),
                        "Select a seed below, then click Plant.", NativeFonts.ForText(dimStyle, "Select a seed"));
                    GUI.enabled = docked && BioStock(game, selectedSeedId) > 0;
                    if (GUI.Button(new Rect(pod.x + 12f, pod.y + 74f, pod.width - 24f, 28f), "PLANT SELECTED SEED", actionBtnStyle))
                        game.SendBio("plant", new JObject { ["idx"] = i, ["seedId"] = selectedSeedId });
                    GUI.enabled = true;
                }
                else
                {
                    string cropName = (string)pl["name"] ?? "Crop";
                    bool fert = (bool?)pl["fertilized"] == true;
                    int baseRem = (int?)pl["remSec"] ?? 0;
                    int remSec = Math.Max(0, baseRem - (int)Math.Floor(elapsed));
                    bool ready = (bool?)pl["ready"] == true || remSec <= 0;
                    float baseProg = (float?)pl["progress"] ?? 0f;
                    float prog = ready ? 1f : Mathf.Clamp01(baseProg + (baseRem > 0 ? (float)(elapsed / Math.Max(1.0, baseRem)) * (1f - baseProg) : 0f));

                    Color barCol = ready ? new Color(0.24f, 0.96f, 0.65f, 1f) : (fert ? NativeUiTheme.Gold : NativeUiTheme.Secondary);
                    NativeMenuSkin.Fill(new Rect(pod.x, pod.y, pod.width, 3f), barCol);
                    GUI.Label(new Rect(pod.x + 12f, pod.y + 10f, pod.width - 24f, 20f),
                        "POD #" + (i + 1) + "  ·  " + cropName.ToUpperInvariant(), NativeFonts.ForText(titleStyle, cropName));
                    string sub = ready
                        ? "MATURE — READY TO HARVEST!" + (fert ? " (+1 BONUS)" : "")
                        : "Growing: " + FormatMmSs(remSec) + (fert ? "  ·  FERTILIZED" : "");
                    GUI.Label(new Rect(pod.x + 12f, pod.y + 32f, pod.width - 24f, 18f), sub, NativeFonts.ForText(dimStyle, sub));

                    DrawProgressBar(new Rect(pod.x + 12f, pod.y + 52f, pod.width - 24f, 16f), prog,
                        ready ? "100% READY" : Mathf.RoundToInt(prog * 100f) + "%");

                    GUI.enabled = docked;
                    if (ready)
                    {
                        if (GUI.Button(new Rect(pod.x + 12f, pod.y + 76f, pod.width - 24f, 28f), "HARVEST", accentBtnStyle))
                            game.SendBio("harvest", new JObject { ["idx"] = i });
                    }
                    else if (!fert)
                    {
                        GUI.enabled = docked && compost > 0;
                        if (GUI.Button(new Rect(pod.x + 12f, pod.y + 76f, pod.width - 24f, 28f), "FERTILIZE (-50% TIME)", actionBtnStyle))
                            game.SendBio("fertilize", new JObject { ["idx"] = i });
                    }
                    else
                    {
                        GUI.Label(new Rect(pod.x + 12f, pod.y + 78f, pod.width - 24f, 24f),
                            "Bio-Compost active (+1 yield)", NativeFonts.ForText(dimStyle, "Bio-Compost"));
                    }
                    GUI.enabled = true;
                }
            }
            y += (podH + podGap) * 2f + 6f;

            // Seed Vault & Supply Selector
            Rect seedCard = new Rect(0f, y, w, 290f);
            GUI.Box(seedCard, GUIContent.none, NativeMenuSkin.RoundedCard);
            NativeMenuSkin.DrawSectionHeader(new Rect(12f, y + 8f, w - 24f, 22f), "SEED VAULT & SUPPLY  (CLICK TO SELECT FOR PLANTING)");
            float sy = y + 36f;
            for (int s = 0; s < BioSeeds.Length; s++)
            {
                var sd = BioSeeds[s];
                bool sel = selectedSeedId == sd.Id;
                int owned = BioStock(game, sd.Id);
                int crops = BioStock(game, "crop_" + sd.Id.Substring(5));
                Rect row = new Rect(12f, sy, w - 24f, 38f);
                DrawRect(row, sel ? NativeUiTheme.SurfaceSelected : (s % 2 == 0 ? NativeUiTheme.SurfaceMid : NativeUiTheme.Surface));
                if (sel) NativeMenuSkin.Fill(new Rect(row.x, row.y, 3f, row.height), NativeUiTheme.Accent);

                if (GUI.Button(new Rect(row.x + 8f, row.y + 5f, 175f, 28f),
                    (sel ? "● " : "") + sd.Name, sel ? accentBtnStyle : actionBtnStyle))
                    selectedSeedId = sd.Id;

                string info = "T" + sd.Tier + " · Lv " + sd.ReqLv + " · " + FormatMmSs(sd.GrowSec)
                    + " · Seeds: " + owned + " · Crops: " + crops + "  (" + sd.Zone + ")";
                GUI.Label(new Rect(row.x + 192f, row.y + 9f, row.width - 360f, 22f), info, NativeFonts.ForText(bodyStyle, info));

                if (sd.BuyPrice > 0)
                {
                    GUI.enabled = docked;
                    if (GUI.Button(new Rect(row.xMax - 158f, row.y + 6f, 74f, 26f), "BUY " + sd.BuyPrice + "cr", actionBtnStyle))
                        game.SendBio("buySeed", new JObject { ["seedId"] = sd.Id, ["qty"] = 1 });
                    if (GUI.Button(new Rect(row.xMax - 80f, row.y + 6f, 74f, 26f), "BUY ×5", actionBtnStyle))
                        game.SendBio("buySeed", new JObject { ["seedId"] = sd.Id, ["qty"] = 5 });
                    GUI.enabled = true;
                }
                else
                {
                    GUI.Label(new Rect(row.xMax - 160f, row.y + 9f, 152f, 20f),
                        "Skim clouds / Exchange", NativeFonts.ForText(dimStyle, "Skim clouds"));
                }
                sy += 41f;
            }

            GUI.EndScrollView();
        }

        // ────────────────────────────────────────────────────────────────────────
        // BIO TAB 2: GALLEY & CONSUMABLES (Cooking + PvP/PvE Rations & Cells)
        // ────────────────────────────────────────────────────────────────────────
        void DrawCookingTab(Game game, Rect area)
        {
            var bio = game.BioState;
            bool docked = game.Docked;
            int cookLv = (int?)bio?["skills"]?["cooking"] ?? 1;
            int fishTotal = (int?)bio?["fishTotal"] ?? 0;
            var buff = bio?["buff"] as JObject;
            double elapsed = bio != null ? Math.Max(0, Clock.Milliseconds / 1000.0 - game.BioStateReceivedAt) : 0;

            float viewH = 740f;
            bioScroll = GUI.BeginScrollView(area, bioScroll, new Rect(0f, 0f, area.width - 18f, viewH));
            float w = area.width - 22f;
            float y = 0f;

            // Active Buff & Galley Status Banner
            Rect head = new Rect(0f, y, w, 72f);
            GUI.Box(head, GUIContent.none, NativeMenuSkin.RoundedCard);
            NativeMenuSkin.Fill(new Rect(head.x, head.y, 4f, head.height), NativeUiTheme.Gold);
            GUI.Label(new Rect(14f, y + 8f, 380f, 22f),
                "STARSHIP GALLEY  ·  COOKING LV " + cookLv + " / 60",
                NativeFonts.ForText(sectionStyle, "STARSHIP GALLEY"));

            string buffLine = "Active Pilot Ration: None — cook or eat a ration below for 30–45 min stats!";
            if (buff != null && !string.IsNullOrEmpty((string)buff["name"]))
            {
                int rem = Math.Max(0, ((int?)buff["remSec"] ?? 0) - (int)Math.Floor(elapsed));
                if (rem > 0)
                    buffLine = "ACTIVE RATION: " + (string)buff["name"] + "  (" + (string)buff["label"] + " · " + FormatMmSs(rem) + " left)";
            }
            GUI.Label(new Rect(14f, y + 36f, w - 120f, 22f), buffLine, NativeFonts.ForText(bodyStyle, buffLine));
            GUI.Label(new Rect(w - 170f, y + 10f, 156f, 20f), "Fish in Vault: " + fishTotal, NativeFonts.ForText(dimStyle, "Fish"));
            y += 82f;

            // Two Columns: Left = Timed Pilot Rations (Stat Buffs), Right = Frontline Tactical Cells ([7]-[0])
            float colGap = 12f;
            float leftW = Mathf.Floor((w - colGap) * 0.56f);
            float rightW = w - colGap - leftW;

            NativeMenuSkin.DrawSectionHeader(new Rect(0f, y, leftW, 22f), "PILOT RATIONS  (30–45 MIN · PVE & WARFRONT)");
            NativeMenuSkin.DrawSectionHeader(new Rect(leftW + colGap, y, rightW, 22f), "FRONTLINE TACTICAL CELLS  (HOTKEYS [7]–[0])", NativeUiTheme.Accent);
            y += 28f;

            float ly = y;
            for (int i = 0; i < BioBuffRecipes.Length; i++)
            {
                var r = BioBuffRecipes[i];
                int owned = BioStock(game, r.Id);
                Rect card = new Rect(0f, ly, leftW, 84f);
                GUI.Box(card, GUIContent.none, NativeMenuSkin.RoundedCard);
                NativeMenuSkin.Fill(new Rect(card.x, card.y, 3f, card.height), owned > 0 ? NativeUiTheme.Gold : NativeUiTheme.Border);

                GUI.Label(new Rect(card.x + 10f, card.y + 6f, leftW - 140f, 20f),
                    r.Name + "  (Lv " + r.ReqLv + ")", NativeFonts.ForText(titleStyle, r.Name));
                badgeStyle.normal.textColor = NativeUiTheme.Secondary;
                GUI.Label(new Rect(card.xMax - 135f, card.y + 6f, 126f, 20f), r.Badge, badgeStyle);

                GUI.Label(new Rect(card.x + 10f, card.y + 27f, leftW - 20f, 18f),
                    "Recipe (×" + r.YieldQty + "): " + r.Ingredients + "   ·   Owned: " + owned,
                    NativeFonts.ForText(dimStyle, r.Ingredients));

                float bx = card.x + 10f;
                GUI.enabled = docked && cookLv >= r.ReqLv;
                if (GUI.Button(new Rect(bx, card.y + 50f, 84f, 26f), "COOK ×1", actionBtnStyle))
                    game.SendBio("cook", new JObject { ["recipeId"] = r.Id, ["qty"] = 1 });
                if (GUI.Button(new Rect(bx + 90f, card.y + 50f, 84f, 26f), "COOK ×5", actionBtnStyle))
                    game.SendBio("cook", new JObject { ["recipeId"] = r.Id, ["qty"] = 5 });
                GUI.enabled = owned > 0;
                if (GUI.Button(new Rect(card.xMax - 108f, card.y + 50f, 98f, 26f), "EAT NOW", owned > 0 ? accentBtnStyle : actionBtnStyle))
                    game.SendBio("eatBuff", new JObject { ["recipeId"] = r.Id });
                GUI.enabled = true;
                ly += 90f;
            }

            float ry = y;
            for (int i = 0; i < BioTacticalRecipes.Length; i++)
            {
                var r = BioTacticalRecipes[i];
                int owned = BioStock(game, r.Id);
                Rect card = new Rect(leftW + colGap, ry, rightW, 108f);
                GUI.Box(card, GUIContent.none, NativeMenuSkin.RoundedCard);
                NativeMenuSkin.Fill(new Rect(card.x, card.y, 3f, card.height), NativeUiTheme.Accent);

                GUI.Label(new Rect(card.x + 10f, card.y + 7f, rightW - 105f, 20f),
                    "[" + r.Hotkey + "] " + r.Name, NativeFonts.ForText(titleStyle, r.Name));
                badgeStyle.normal.textColor = NativeUiTheme.Gold;
                GUI.Label(new Rect(card.xMax - 98f, card.y + 7f, 90f, 20f), r.Badge, badgeStyle);

                GUI.Label(new Rect(card.x + 10f, card.y + 28f, rightW - 20f, 18f),
                    r.Blurb, NativeFonts.ForText(bodyStyle, r.Blurb));
                GUI.Label(new Rect(card.x + 10f, card.y + 48f, rightW - 20f, 18f),
                    "Lv " + r.ReqLv + " · Yield ×" + r.YieldQty + ": " + r.Ingredients + " · Stock: " + owned,
                    NativeFonts.ForText(dimStyle, r.Ingredients));

                GUI.enabled = docked && cookLv >= r.ReqLv;
                if (GUI.Button(new Rect(card.x + 10f, card.y + 74f, 96f, 26f), "COOK ×1 (3)", actionBtnStyle))
                    game.SendBio("cook", new JObject { ["recipeId"] = r.Id, ["qty"] = 1 });
                if (GUI.Button(new Rect(card.x + 112f, card.y + 74f, 106f, 26f), "COOK ×5 (15)", actionBtnStyle))
                    game.SendBio("cook", new JObject { ["recipeId"] = r.Id, ["qty"] = 5 });
                GUI.enabled = true;
                ry += 116f;
            }

            // Exchange Note Card on Right Column
            Rect exNote = new Rect(leftW + colGap, ry + 4f, rightW, 96f);
            GUI.Box(exNote, GUIContent.none, NativeMenuSkin.RoundedCard);
            NativeMenuSkin.Fill(new Rect(exNote.x, exNote.y, 3f, exNote.height), NativeUiTheme.Secondary);
            GUI.Label(new Rect(exNote.x + 12f, exNote.y + 10f, rightW - 24f, 20f),
                "TRADE ON THE HUB EXCHANGE", NativeFonts.ForText(sectionStyle, "TRADE"));
            GUI.Label(new Rect(exNote.x + 12f, exNote.y + 34f, rightW - 24f, 54f),
                "Trade seeds, crops, nebula gases, rations and tactical cells under Bio & Cooking at the Hub Exchange. Supply Black Rim expeditions and Strike crews.",
                NativeFonts.ForText(dimStyle, "All Seeds"));

            GUI.EndScrollView();
        }

        // ────────────────────────────────────────────────────────────────────────
        // BIO TAB 3: NEBULA SKIMMING (Gas Scooping & Vault)
        // ────────────────────────────────────────────────────────────────────────
        void DrawSkimmingTab(Game game, Rect area)
        {
            var bio = game.BioState;
            int skimLv = (int?)bio?["skills"]?["skimming"] ?? 1;
            float w = area.width;
            float y = area.y;

            Rect hero = new Rect(area.x, y, w, 136f);
            GUI.Box(hero, GUIContent.none, NativeMenuSkin.RoundedCard);
            var scoopObj = bio?["scoop"] as JObject;
            bool hasScoop = scoopObj != null || game.FuelScoopFitted;
            string scoopName = (string)scoopObj?["name"] ?? (game.FuelScoopFitted ? "Fuel Scoop Mk " + game.FittedFuelScoopTier : null);
            string scoopRar = (string)scoopObj?["rarity"] ?? game.FittedFuelScoopRarity ?? "common";
            int cdMs = (int?)scoopObj?["cdMs"] ?? (int)Math.Round(game.FuelScoopIntervalSec * 1000.0);
            int bonusPct = (int?)scoopObj?["bonusPct"] ?? 0;
            int seedPct = (int?)scoopObj?["seedPct"] ?? 14;
            NativeMenuSkin.Fill(new Rect(hero.x, hero.y, 4f, hero.height),
                hasScoop ? NativeItemIcons.RarityColor(scoopRar) : NativeUiTheme.Gold);
            GUI.Label(new Rect(hero.x + 14f, hero.y + 10f, w - 28f, 22f),
                "NEBULA SKIMMING  ·  SKIMMING LV " + skimLv + " / 60",
                NativeFonts.ForText(sectionStyle, "NEBULA SKIMMING"));
            string scoopLine = hasScoop
                ? "FITTED TOOL: " + scoopName + " [" + scoopRar.ToUpperInvariant() + "]  ·  "
                    + (cdMs / 1000.0).ToString("F2") + "s cycle  ·  +" + bonusPct + "% bonus gas  ·  " + seedPct + "% exotic seed chance"
                : "NO FUEL SCOOP FITTED — Craft & equip a Fuel Scoop (Mk I–V) in Hub Workshop → Tools (slot: Tool).";
            badgeStyle.normal.textColor = hasScoop ? NativeItemIcons.RarityColor(scoopRar) : NativeUiTheme.Gold;
            GUI.Label(new Rect(hero.x + 14f, hero.y + 34f, w - 28f, 20f), scoopLine, badgeStyle);
            GUI.Label(new Rect(hero.x + 14f, hero.y + 58f, w - 28f, 68f),
                "HOW TO SKIM: Craft a Fuel Scoop Mk I–V at the Hub Workshop (Tools tab) — higher Engineering boosts Rare / Exotic / Legendary craft rolls for faster cycles and bonus yield. Fit it in your Tool slot, fly into any sector gas cloud, and hold [K] (or LMB in Tool Mode) to scoop nebula gas and exotic Seed Pods!",
                NativeFonts.ForText(bodyStyle, "HOW TO SKIM"));
            y += 148f;

            NativeMenuSkin.DrawSectionHeader(new Rect(area.x, y, w, 22f), "NEBULA GAS CATALOG & VAULT STOCK");
            y += 28f;

            for (int i = 0; i < BioGases.Length; i++)
            {
                var g = BioGases[i];
                int owned = BioStock(game, g.Id);
                bool unlocked = skimLv >= g.ReqLv;
                Rect row = new Rect(area.x, y, w, 46f);
                GUI.Box(row, GUIContent.none, NativeMenuSkin.RoundedCard);
                NativeMenuSkin.Fill(new Rect(row.x, row.y, 3f, row.height), unlocked ? NativeUiTheme.Secondary : NativeUiTheme.BorderSubtle);

                GUI.Label(new Rect(row.x + 12f, row.y + 6f, 220f, 20f),
                    "T" + g.Tier + "  " + g.Name, NativeFonts.ForText(titleStyle, g.Name));
                GUI.Label(new Rect(row.x + 12f, row.y + 24f, 440f, 18f),
                    "Sector: " + g.Sector + "   ·   Rec. Skimming Lv " + g.ReqLv + "   ·   Bonus Seed: " + g.SeedDrop,
                    NativeFonts.ForText(dimStyle, g.Sector));

                badgeStyle.normal.textColor = owned > 0 ? NativeUiTheme.Gold : NativeUiTheme.InkDim;
                GUI.Label(new Rect(row.xMax - 120f, row.y + 13f, 108f, 22f), "STOCK: " + owned, badgeStyle);
                y += 52f;
            }
        }
    }
}
