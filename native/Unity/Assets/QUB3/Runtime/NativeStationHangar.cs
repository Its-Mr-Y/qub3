using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Browser renderHangar parity: Ship / Weapons / Shield / Paint / Cosmetics / Upgrades tabs, card text,
    // upgrade previews, ui click sound. All verbs still go through Act -> Game.Service -> Station.TryRequest.
    public sealed partial class StationUI
    {
        int htab;
        string bookCategory = "", bookItem = "";
        NativeNoticeAudio uiAudio;
        GUIStyle cardBlurb, tallGold;
        GUIStyle tallGoldBase;
        GUIStyle hullHead, loadoutLine;
        GUIStyle licNote, eqTag;
        Texture2D eqTagBase;
        GUIStyle hangarTabIdle, hangarTabIdleBase, hangarTabOn, hangarTabOnBase;
        readonly Dictionary<string, GUIStyle> swatchStyles = new Dictionary<string, GUIStyle>(StringComparer.Ordinal);
        string swatchHint, swatchHintSlot;
        string nextSwatchHint, nextSwatchHintSlot;

        // Browser sfx('ui') on buy / upgrade. Optional: never breaks a station request.
        void UiSound()
        {
            try
            {
                if (uiAudio == null) uiAudio = GetComponent<NativeNoticeAudio>() ?? gameObject.AddComponent<NativeNoticeAudio>();
                var scope = new NoticeScope(game.Generation, game.WorldEpoch, game.MatchMid, game.Predictor.Spawn);
                uiAudio.PlaySound(NoticeSound.Ui, scope, scope, Time.realtimeSinceStartupAsDouble, false);
            }
            catch (Exception) { uiAudio = null; }
        }

        bool BuyItem(string cat, string key)
        {
            bool sent = Act("buy", "cat", cat, "key", key);
            if (sent) UiSound();
            return sent;
        }

        void HangarView()
        {
            var lo = (JObject)profile["lo"];
            // Browser #hangar hides .hangarwhy and .hsum on the Cosmetics tab (_head.html).
            if (HangarTabs.ShowsStats(htab))
            {
                Text("Your ship, guns and shield are bought here with credits and fly in every mode, including arena and ranked. Crafted sector gear is in the Workshop.", note);
                if (HangarRankedStatistics.TryBuild(Catalog, lo, out var loadout))
                {
                    if (hullHead == null)
                    {
                        hullHead = TextStyle(17, H(NativeUiTheme.Ink), NativeFonts.Face.OxaniumSemiBold);
                        loadoutLine = TextStyle(14, H(NativeUiTheme.InkDim), NativeFonts.Face.ChakraRegular);
                    }
                    GUILayout.BeginVertical(hsum);
                    Text(loadout.HullName, hullHead);
                    Text(loadout.Primary.Name + " + " + loadout.Secondary.Name + " · " + loadout.ShieldName + " · " + loadout.HullSkill.Name, loadoutLine);
                    GUILayout.EndVertical();
                    Gap(8);
                }
            }
            RowStart();
            for (int i = 0; i < HangarTabs.Ids.Length; i++)
            {
                if (contentWidth < 620 && i == 4) { RowEnd(); RowStart(); }
                else if (i > 0) Gap(6);
                if (Button("htab:" + HangarTabs.Ids[i], HangarTabs.Labels[i], HangarTabStyle(htab == i),
                    true, false, GUILayout.ExpandWidth(true)))
                {
                    int next = i;
                    Defer(() =>
                    {
                        htab = next;
                        scroll = Vector2.zero;
                        if (htab != 4 && liveryShowroom) liveryShowroom.Hide();
                    });
                }
            }
            Gap(6);
            if (Button("htab:builds", "Builds", HangarTabStyle(htab == 6), true, false, GUILayout.ExpandWidth(true)))
            {
                Defer(() =>
                {
                    htab = 6;
                    scroll = Vector2.zero;
                    if (liveryShowroom) liveryShowroom.Hide();
                });
            }
            RowEnd();
            Divider(NativeUiTheme.Border);
            Gap(8);
            switch (htab)
            {
                case 0: ShipTab(lo); break;
                case 1: WeaponTab(lo); break;
                case 2: ShieldTab(lo); break;
                case 3: PaintTab(lo); break;
                case 4: CosmeticsTab(lo); break;
                case 6: BuildsTab(lo); break;
                default: UpgradeTab(lo); break;
            }
            if (HangarTabs.ShowsStats(htab))
                NativeHangarStatistics.Draw(Catalog, profile, text, title, comparedHullId);
        }

        void ShipTab(JObject lo)
        {
            Label("Each ship keeps its own weapons, shield and paint.");
            TrialBox();
            Label("Fleet", true);
            var cards = new List<Action<float>>();
            foreach (var entry in ((JObject)Catalog["HULLS"]).Properties())
            {
                var hull = entry.Name;
                var def = entry.Value;
                if (!Matches(hull, (string)def["name"]))
                    continue;
                bool owned = Has(profile["owned"]?["hull"], hull);
                bool equipped = (string)lo["hull"] == hull;
                cards.Add(width => OptCard(width, equipped, (string)def["name"],
                    def["hp"] + " hull · " + def["sh"] + " shield · " + def["spd"] + " m/s · " + def["blurb"], () =>
                    {
                        RowStart();
                        if (Navigation("compare:" + hull, comparedHullId == hull ? "Comparing" : "Compare", 0))
                            Defer(() => comparedHullId = comparedHullId == hull ? null : hull);
                        if (owned)
                        {
                            if (equipped)
                            {
                                Gap(6);
                                EquippedTag();
                            }
                            else if (Click("hull:" + hull, "Equip", true, 0))
                                ChangeLo("hull", hull);
                        }
                        else if (!(bool?)profile["picked"] == true && Has(Catalog["STARTERS"], hull))
                        {
                            if (Click("starter:" + hull, "Choose starter", true, 0))
                                if (Act("starter", "hull", hull)) UiSound();
                        }
                        else
                        {
                            long cost = Number(Catalog["PRICES"]["hull"][hull]);
                            if (Buy("buyhull:" + hull, "Unlock · " + cost + " cr", Number(profile["credits"]) >= cost))
                                BuyItem("hull", hull);
                        }
                        RowEnd();
                        if (HangarCards.ShowsLicenceHint(hull, owned, profile["project"]))
                            Text("Or earn it free: Your first ship license, on the Flight deck.", LicNoteStyle());
                    }));
            }
            OptGrid(cards);
        }

        void WeaponTab(JObject lo)
        {
            WeaponSection(lo, "Primary (left click)", "wep", "wep", "equip");
            WeaponSection(lo, "Secondary (right click)", "wep2", "secondary", "buywep2");
        }

        void WeaponSection(JObject lo, string heading, string slot, string idPrefix, string buyPrefix)
        {
            Label(heading, true);
            var defs = (JObject)Catalog["WEAPONS"];
            var cards = new List<Action<float>>();
            foreach (var e in ((JObject)Catalog["PRICES"]["wep"]).Properties())
            {
                var def = defs[e.Name];
                if (!Matches(e.Name, (string)def?["name"])) continue;
                bool owned = Has(profile["owned"]?["wep"], e.Name);
                bool eq = owned && (string)lo[slot] == e.Name;
                cards.Add(width => OptCard(width, eq, (string)def?["name"],
                    (string)def?["blurb"] + " " + HangarCards.WeaponLine(def), () =>
                    {
                        if (owned)
                        {
                            if (eq)
                                EquippedTag();
                            else if (Click(idPrefix + e.Name, "Equip", true, 0))
                                ChangeLo(slot, e.Name);
                        }
                        else if (Buy(buyPrefix == "equip" ? "buywep" + e.Name : buyPrefix + e.Name, "Unlock · " + e.Value + " cr",
                            Number(profile["credits"]) >= Number(e.Value)))
                            BuyItem("wep", e.Name);
                    }));
            }
            OptGrid(cards);
        }

        void ShieldTab(JObject lo)
        {
            Label("Match your shield to the damage you expect. The loadout screen before each match shows the enemy mix.");
            var defs = (JObject)Catalog["SHIELDS"];
            var cards = new List<Action<float>>();
            foreach (var e in ((JObject)Catalog["PRICES"]["shd"]).Properties())
            {
                var def = defs[e.Name];
                if (!Matches(e.Name, (string)def?["name"])) continue;
                bool owned = Has(profile["owned"]?["shd"], e.Name);
                bool eq = owned && (string)lo["shd"] == e.Name;
                cards.Add(width => OptCard(width, eq, (string)def?["name"],
                    (string)def?["blurb"] + " " + HangarCards.ShieldLine(def), () =>
                    {
                        if (owned)
                        {
                            if (eq)
                                EquippedTag();
                            else if (Click("shd" + e.Name, "Equip", true, 0))
                                ChangeLo("shd", e.Name);
                        }
                        else if (Buy("buyshd" + e.Name, "Unlock · " + e.Value + " cr", Number(profile["credits"]) >= Number(e.Value)))
                            BuyItem("shd", e.Name);
                    }));
            }
            OptGrid(cards);
        }

        struct RoleBuildPreset
        {
            public string Id, Name, RoleTag, Blurb, Hull, Wep, Wep2, Shield, GearStats;
        }

        static readonly RoleBuildPreset[] RoleBuilds =
        {
            new RoleBuildPreset
            {
                Id = "brawler", Name = "Brawler · Close-Range Burst", RoleTag = "ATK + DEF",
                Blurb = "Dive into close range and shred targets with 6-pellet Scatter Flak bursts and homing Rocket Pods.",
                Hull = "breacher", Wep = "flak", Wep2 = "rocket", Shield = "deflector",
                GearStats = "Stack ATK + DEF (Striker / Bulwark gear)"
            },
            new RoleBuildPreset
            {
                Id = "speedster", Name = "Speedster · Fast Dogfighter", RoleTag = "AGI + DEX",
                Blurb = "High-mobility skirmisher using rapid Rotary Gatling streams and chain-lightning Arc Emitters.",
                Hull = "interceptor", Wep = "gatling", Wep2 = "arc", Shield = "adaptive",
                GearStats = "Stack AGI + DEX (Zephyr / Deadeye gear)"
            },
            new RoleBuildPreset
            {
                Id = "tank", Name = "Juggernaut · Frontline Tank", RoleTag = "DEF + MND",
                Blurb = "Soak World Boss and Warfront fire with heavy armor while lobbing wide-splash Plasma Mortars.",
                Hull = "aegis", Wep = "plasma", Wep2 = "kinetic", Shield = "blast",
                GearStats = "Stack DEF + MND (Bulwark gear)"
            },
            new RoleBuildPreset
            {
                Id = "medic", Name = "Field Medic · Co-op Healer", RoleTag = "MND + DEF",
                Blurb = "Restore ally shields and hull with the Nanite Repair Beam and clear escorts with Arc Emitter. Level G -> Pilot -> Healing Tree.",
                Hull = "oracle", Wep = "medbeam", Wep2 = "arc", Shield = "refractor",
                GearStats = "Stack MND + DEF (Mender gear)"
            },
            new RoleBuildPreset
            {
                Id = "sniper", Name = "Sharpshooter · Long-Range DPS", RoleTag = "DEX + ATK",
                Blurb = "Pick off bosses and rivals from 850m+ with heavy Mag Driver slugs and continuous Pulse Laser beams.",
                Hull = "lancer", Wep = "mag", Wep2 = "laser", Shield = "refractor",
                GearStats = "Stack DEX + ATK (Deadeye / Striker gear)"
            },
            new RoleBuildPreset
            {
                Id = "harvester", Name = "Frontier Harvester · Gatherer", RoleTag = "DEX + AGI",
                Blurb = "Safe all-purpose mining, salvage and fishing build with strong self-defense. Fit your Rig in Workshop.",
                Hull = "anchor", Wep = "arc", Wep2 = "flak", Shield = "adaptive",
                GearStats = "Stack DEX + AGI (Utility perks: Deep Vein / Twin-Cast)"
            }
        };

        string buildAppliedNote = "";

        string CatalogName(string group, string id) =>
            (string)Catalog?[group]?[id]?["name"] ?? id;

        void BuildsTab(JObject lo)
        {
            Label("One-click starter role builds. Applies all unlocked weapons, shield and hull immediately — unlock the ideal hull in Ship tab anytime.");
            if (!string.IsNullOrEmpty(buildAppliedNote))
            {
                Text(buildAppliedNote, bold);
                Gap(4);
            }
            var cards = new List<Action<float>>();
            foreach (var preset in RoleBuilds)
            {
                var p = preset;
                bool hullOwned = Has(profile["owned"]?["hull"], p.Hull);
                bool wepOwned = Has(profile["owned"]?["wep"], p.Wep);
                bool wep2Owned = Has(profile["owned"]?["wep"], p.Wep2);
                bool shdOwned = Has(profile["owned"]?["shd"], p.Shield);
                bool active = (string)lo["wep"] == p.Wep
                    && (string)lo["wep2"] == p.Wep2
                    && (!shdOwned || (string)lo["shd"] == p.Shield)
                    && (!hullOwned || (string)lo["hull"] == p.Hull);
                string hullText = CatalogName("HULLS", p.Hull) + (hullOwned ? " (Owned)" : " (Unlock in Ship tab)");
                string details = p.Blurb
                    + "\nHull: " + hullText
                    + "\nWeapons: " + CatalogName("WEAPONS", p.Wep) + " + " + CatalogName("WEAPONS", p.Wep2)
                    + " · Shield: " + CatalogName("SHIELDS", p.Shield)
                    + "\nGear Focus: " + p.GearStats;
                cards.Add(width => OptCard(width, active, p.Name + " [" + p.RoleTag + "]", details, () =>
                {
                    RowStart();
                    if (active)
                    {
                        EquippedTag();
                    }
                    else if (Click("build:" + p.Id, hullOwned ? "Apply Full Build" : "Apply Weapons & Shield", true, 0))
                    {
                        var nextLo = (JObject)profile["lo"].DeepClone();
                        if (hullOwned) nextLo["hull"] = p.Hull;
                        if (wepOwned) nextLo["wep"] = p.Wep;
                        if (wep2Owned) nextLo["wep2"] = p.Wep2;
                        if (shdOwned) nextLo["shd"] = p.Shield;
                        if (Act("lo", "lo", nextLo))
                        {
                            UiSound();
                            buildAppliedNote = hullOwned
                                ? "Applied " + p.Name + "!"
                                : "Applied " + p.Name + " weapons & shield (unlock " + CatalogName("HULLS", p.Hull) + " in Ship tab to complete).";
                        }
                    }
                    RowEnd();
                }));
            }
            OptGrid(cards);
        }

        static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex ?? "", out var c) ? c : Color.white;
        }

        // Browser .opts: two equal columns with 8px gaps. Cards are built first, then laid out in pairs.
        void OptGrid(List<Action<float>> cards)
        {
            float width = Column(contentWidth, 2, 8);
            for (int i = 0; i < cards.Count; i += 2)
            {
                RowStart();
                cards[i](width);
                if (i + 1 < cards.Count)
                {
                    Gap(8);
                    cards[i + 1](width);
                }
                RowEnd();
                Gap(8);
            }
        }

        // Browser .opt card (optOn when equipped): name, blurb, then the card's own actions. Min height 64.
        void OptCard(float width, bool on, string name, string blurb, Action body)
        {
            GUILayout.BeginVertical(on ? optOn : opt, GUILayout.Width(width), GUILayout.MinHeight(64), GUILayout.ExpandHeight(true));
            Text(name, bold);
            Text(blurb, CardBlurb());
            body?.Invoke();
            GUILayout.FlexibleSpace();
            GUILayout.EndVertical();
        }

        // Browser .opt .buy: gold purchase button for locked items; same request path as Click.
        bool Buy(string id, string caption, bool allowed) => Button(id, caption, btnGold, allowed, true);

        GUIStyle CardBlurb()
        {
            if (cardBlurb == null) cardBlurb = TextStyle(13, H(NativeUiTheme.InkDim), NativeFonts.Face.ChakraRegular);
            return cardBlurb;
        }

        GUIStyle LicNoteStyle()
        {
            if (licNote == null)
            {
                licNote = TextStyle(12, H(NativeUiTheme.AccentHover), NativeFonts.Face.ChakraRegular);
                licNote.margin = new RectOffset(0, 0, 4, 0);
            }
            return licNote;
        }

        void EquippedTag()
        {
            string eqBgHex = HA(NativeUiTheme.WithAlpha(Mix(NativeUiTheme.SurfaceSelected, NativeUiTheme.Backdrop, 0.25f), 0.88f));
            string eqBorderHex = HA(NativeUiTheme.WithAlpha(NativeUiTheme.Accent, 0.60f));
            var bg = Bake(eqBgHex, eqBgHex, eqBorderHex, 3);
            if (eqTag == null || eqTagBase != bg)
            {
                eqTagBase = bg;
                eqTag = TextStyle(10, H(NativeUiTheme.AccentHover), NativeFonts.Face.ChakraSemiBold, TextAnchor.MiddleCenter, false);
                eqTag.padding = new RectOffset(6, 6, 2, 2);
                eqTag.margin = new RectOffset(0, 0, 4, 0);
                eqTag.border = new RectOffset(3, 3, 3, 3);
                eqTag.normal.background = bg;
            }
            Text("EQUIPPED", eqTag, GUILayout.ExpandWidth(false));
        }

        // Browser .up .buy: gold upgrade button, 40px tall.
        GUIStyle UpgradeButton()
        {
            if (tallGold == null || tallGoldBase != btnGold)
            {
                tallGold = new GUIStyle(btnGold);
                tallGoldBase = btnGold;
            }
            heights[tallGold] = 40;
            return tallGold;
        }

        // Browser #hangar .htabs .tab: flex:1 0 auto, font-size:14px, padding:6px, min-height:42px.
        GUIStyle HangarTabStyle(bool selected)
        {
            if (selected)
            {
                if (hangarTabOn == null || hangarTabOnBase != tabOn)
                {
                    hangarTabOn = CloneHangarTab(tabOn);
                    hangarTabOnBase = tabOn;
                }
                heights[hangarTabOn] = 42;
                return hangarTabOn;
            }
            if (hangarTabIdle == null || hangarTabIdleBase != tabStyle)
            {
                hangarTabIdle = CloneHangarTab(tabStyle);
                hangarTabIdleBase = tabStyle;
            }
            heights[hangarTabIdle] = 42;
            return hangarTabIdle;
        }

        static GUIStyle CloneHangarTab(GUIStyle source) => new GUIStyle(source)
        {
            padding = new RectOffset(6, 6, 6, 6),
            margin = new RectOffset(0, 0, 3, 0),
            wordWrap = false,
            fontSize = 14,
            alignment = TextAnchor.MiddleCenter,
        };

        // Browser .sw: a filled 36x36 swatch; the fill is the paint hex. Cached per hex to avoid per-frame allocations.
        GUIStyle SwatchStyle(string hex)
        {
            string key = hex ?? "";
            var fill = Bake(hex, hex, null);
            if (swatchStyles.TryGetValue(key, out var style) && style.normal.background == fill)
                return style;
            style = new GUIStyle();
            style.normal.background = fill;
            style.hover.background = fill;
            style.active.background = fill;
            swatchStyles[key] = style;
            return style;
        }

        string SwatchHintLabel(JToken entry)
        {
            string name = (string)entry[0];
            if (entry.Count() > 2 && entry[2]?.Type == JTokenType.String)
            {
                string item = (string)entry[2];
                int tierIndex = (int?)Catalog["FINISHES"]?[item]?["tier"] ?? 3;
                var tier = Catalog["PAINT_TIERS"]?[tierIndex] as JArray;
                if (tier != null && tier.Count >= 2)
                    return name + " · " + tier[0] + " · " + tier[1];
            }
            return name;
        }

        // Browser .sw buttons: 36px swatches wrapping with 8px gaps; the hovered or focused name shows below its group.
        void Swatches(JObject lo, string slot, JArray list, int start, Func<int, bool> visible)
        {
            int perRow = Math.Max(1, (int)Math.Floor((contentWidth - 20 + 8) / 44));
            int shown = 0;
            bool canSend = !game.Station.PendingRequest && !game.Station.PendingTrade && !game.Station.RecoveryRequired;
            for (int i = 0; i < list.Count; i++)
            {
                if (!visible(i)) continue;
                if (shown % perRow == 0) { if (shown > 0) { GUILayout.FlexibleSpace(); RowEnd(); Gap(6); } RowStart(); }
                else Gap(8);
                shown++;
                bool on = (int?)lo[slot] == start + i;
                string id = (slot == "eng" ? "engine" : slot) + i;
                // Keep swatches visually enabled during in-flight requests so the grid never flashes dim on click.
                if (Button(id, "", SwatchStyle((string)list[i][1]), true, false, GUILayout.Width(36), GUILayout.Height(36)) && !on && canSend)
                    ChangeLo(slot, start + i);
                if (Event.current.type == EventType.Repaint)
                {
                    var rect = GUILayoutUtility.GetLastRect();
                    Outline(rect, on ? Color.white : NativeUiTheme.Border, 2);
                    if (on)
                        Outline(new Rect(rect.x + 2, rect.y + 2, rect.width - 4, rect.height - 4), NativeUiTheme.Backdrop, 2);
                    if (rect.Contains(Event.current.mousePosition) || (focusedId == id && padFocus))
                    {
                        nextSwatchHint = SwatchHintLabel(list[i]);
                        nextSwatchHintSlot = slot;
                    }
                }
            }
            if (shown > 0) { GUILayout.FlexibleSpace(); RowEnd(); }
            string caption = swatchHintSlot == slot && swatchHint != null ? swatchHint : " ";
            GUILayout.Label(caption, NativeFonts.ForText(small, caption), GUILayout.Height(20f));
        }

        void PaintTab(JObject lo)
        {
            if (Event.current.type == EventType.Repaint)
                nextSwatchHint = nextSwatchHintSlot = null;
            var paints = (JArray)Catalog["PAINTS"];
            Func<int, bool> paintVisible = i =>
            {
                string finish = (paints[i].Count() > 2 ? (string)paints[i][2] : null) ?? ((JObject)Catalog["FINISHES"]).Properties()
                    .FirstOrDefault(p => (int?)p.Value["index"] == i)?.Name;
                return (finish == null || Has(profile["finishes"], finish)) && Matches("paint" + i, (string)paints[i][0]);
            };
            Label("Body", true);
            Swatches(lo, "paint", paints, 0, paintVisible);
            Label("Trim", true);
            Swatches(lo, "trim", paints, 0, paintVisible);
            Label("Landing gear", true);
            bool factoryGearOn = (int?)lo["gearPaint"] == -1;
            if (Click("factorygear", "Factory steel" + (factoryGearOn ? " ✓" : "")) && !factoryGearOn)
                ChangeLo("gearPaint", -1);
            Swatches(lo, "gearPaint", paints, 0, paintVisible);
            Label("Engines", true);
            var engines = (JArray)Catalog["ENGINES"];
            Swatches(lo, "eng", engines, 0, i => engines[i].Count() < 3 || Has(profile["finishes"], engines[i][2]));
            Label("Cockpit and stripes always show your team colour.");
            if (Event.current.type == EventType.Repaint
                && (nextSwatchHint != swatchHint || nextSwatchHintSlot != swatchHintSlot))
            {
                string capturedHint = nextSwatchHint;
                string capturedSlot = nextSwatchHintSlot;
                Defer(() => { swatchHint = capturedHint; swatchHintSlot = capturedSlot; });
            }
        }

        void CosmeticsTab(JObject lo)
        {
            if (game.Station.PilotSupported)
            {
                Label("Cockpit", true);
                float width = Column(contentWidth, 2, 6);
                RowStart();
                if (Navigation("pilot-look", game.Station.PilotConfirmed ? "Edit pilot" : "Create your pilot", width))
                    app.RequestHangarStudio(false);
                Gap(6);
                if (Navigation("dashboard", "Dashboard figures", width)) app.RequestHangarStudio(true);
                RowEnd();
                Text("One pilot for your fleet. Each ship keeps its own dashboard.", CardBlurb());
                Gap(8);
            }
            string acceptedEquipped = game.Station.EquippedLivery ?? game.AcceptedAccountEquippedLivery
                ?? (game.Station.Profile != null && (game.Station.Liveries != null || game.AcceptedTesterLiveries != null) ? "" : null);
            if (acceptedEquipped == null)
            {
                liveryShowroom.Hide();
                Label("Fleet livery status unavailable.");
            }
            else
                liveryShowroom.Draw(Catalog, game.Station, profile, lo,
                    game.Session.Connected && game.Generation == game.Session.Generation
                        && game.Station.Supported, game.Docked,
                    game.AcceptedTesterLiveries, acceptedEquipped, Label, Click,
                    id => Act("equipLivery", "id", id), Navigation);
            Label("Thruster trail", true);
            bool noTrailOn = string.IsNullOrEmpty((string)lo["trail"]);
            if (Click("notrail", "Default exhaust" + (noTrailOn ? " ✓" : "")) && !noTrailOn)
                ChangeLo("trail", "");
            if (profile["owned"]?["trails"] is JArray trails)
                foreach (var trail in trails)
                {
                    string trailId = (string)trail;
                    bool on = (string)lo["trail"] == trailId;
                    if (Click("trail" + trail, Name(trailId) + (on ? " ✓" : "")) && !on)
                        ChangeLo("trail", trail);
                }
            Label("Earn achievement trails or craft colors in Workshop → Trails at Engineering 5.");
        }

        // Browser .ups: one .up row per upgrade (name + blurb left, gold buy right, three level pips).
        void UpgradeTab(JObject lo)
        {
            Label("Credit upgrades count in Haven, the Drift and Black Rim only, and stack with crafted Workshop modules. Arena and ranked fly on base stats, so everyone is even.");
            var upProfile = profile["up"];
            if (HangarUpgradePreview.TryStats(Catalog, lo, upProfile, out var now))
                Label("With upgrades · Hull " + now.Hull + " · Shield " + now.Shield + " · Speed "
                    + Math.Floor(now.Speed + .5) + " m/s · Turn "
                    + now.Turn.ToString("F2", CultureInfo.InvariantCulture) + " · Weapon heat "
                    + Math.Floor(now.Heat * 100 + .5) + "%");
            foreach (var up in ((JObject)Catalog["UPGRADES"]).Properties())
            {
                int level = (int?)upProfile?[up.Name] ?? 0;
                RowStart();
                GUILayout.BeginVertical(opt, GUILayout.ExpandWidth(true));
                Text((string)up.Value["name"], bold);
                Text((string)up.Value["blurb"], CardBlurb());
                RowStart();
                for (int p = 0; p < 3; p++)
                {
                    if (p > 0) Gap(4);
                    Bar(p < level ? 1f : 0f, 6, Mix(NativeUiTheme.SurfaceHi, NativeUiTheme.Border, 0.12f),
                        NativeUiTheme.Accent, GUILayout.Width(16));
                }
                RowEnd();
                string preview = HangarUpgradePreview.Preview(Catalog, lo, upProfile, up.Name);
                if (preview.Length > 0) Text("Next level · " + preview, CardBlurb());
                GUILayout.EndVertical();
                if (level < (int)Catalog["UP_MAX"])
                {
                    long cost = HangarUpgradePreview.Cost(Catalog, upProfile, up.Name);
                    if (Button("up" + up.Name, "Upgrade · " + cost + " cr", UpgradeButton(),
                        Number(profile["credits"]) >= cost, true, GUILayout.Width(150)))
                        if (Act("upgrade", "k", up.Name)) UiSound();
                }
                else
                    Text("Maxed", note, GUILayout.Width(150));
                RowEnd();
                Gap(8);
            }
        }
    }
}
