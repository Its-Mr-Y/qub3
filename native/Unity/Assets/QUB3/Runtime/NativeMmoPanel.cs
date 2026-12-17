using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Dark-synthwave tabbed MMO overlay for Quests (GW2 Wizard's Vault),
    // Nova Token Shop & Timed Boons/Consumables, Guilds, Contracts/Bounties,
    // Tier-2 Ship Roles & Support Modules, and Hub Social (Chat, Inspect, Direct Trade).
    // Toggled via [G] in NativeApp; closes cleanly on [Esc] or [G] (when not typing).
    public sealed partial class NativeMmoPanel : MonoBehaviour
    {
        public NativeApp App;
        public bool Open { get; private set; }
        public bool TextFocused { get; private set; }
        bool clearPanelFocus;

        enum MmoPillar { Pilot, BioLab, Pvp, Activities, Community }
        enum MainTab { Gear, Healing, Botany, Cooking, Skimming, Quests, Shop, Guild, Contracts, Roles, Social, RankedPvp, Warfront, Strikes, Market, Ladder }
        enum GuildSubTab { Roster, Chat, Vault }
        enum ContractsSubTab { Faction, Hauling, Bounties }

        MmoPillar activePillar = MmoPillar.Pilot;
        MainTab activeTab = MainTab.Gear;
        MainTab lastPilotTab = MainTab.Gear;
        MainTab lastBioTab = MainTab.Botany;
        MainTab lastPvpTab = MainTab.RankedPvp;
        MainTab lastActivitiesTab = MainTab.Quests;
        string rankedMode = "any"; // "any" | "tdm" | "dom"
        MainTab lastCommunityTab = MainTab.Guild;
        GuildSubTab guildSubTab = GuildSubTab.Roster;
        ContractsSubTab contractsSubTab = ContractsSubTab.Faction;

        Vector2 gearScroll;
        Vector2 healingScroll;
        Vector2 questsScroll;
        Vector2 shopScroll;
        const float ShopIconSize = 48f;
        const float ShopIconInset = 12f;
        const float ShopTextInset = ShopIconInset + ShopIconSize + 10f;
        static Dictionary<string, Texture2D> shopIcons;
        Vector2 guildScroll;
        Vector2 chatScroll;
        Vector2 contractsScroll;
        Vector2 rolesScroll;
        Vector2 hubChatScroll;
        Vector2 warfrontScroll;
        Vector2 strikesScroll;
        Vector2 marketScroll;
        Vector2 ladderScroll;

        // Phases 3-5 UI state drafts
        static readonly Color SolarisCyan = new Color(0.235f, 0.941f, 1f, 1f);     // #3cf0ff
        static readonly Color ObsidianMagenta = new Color(1f, 0.302f, 0.722f, 1f); // #ff4db8
        static readonly string[] InstanceRoles = { "dps", "logistics", "recon", "barge" };
        static readonly string[] InstanceRoleLabels = { "DPS", "LOGISTICS", "RECON", "BARGE" };
        int selectedInstanceRoleIdx = 0;

        static readonly string[] ExchangeSlotFilters = { "", "weapon", "shield", "thruster", "utility" };
        static readonly string[] ExchangeSlotLabels = { "ALL SLOTS", "WEAPON", "SHIELD", "THRUSTER", "UTILITY" };
        static readonly string[] ExchangeRarityFilters = { "", "uncommon", "rare", "exotic", "legendary", "unique" };
        static readonly string[] ExchangeRarityLabels = { "ALL RARITIES", "UNCOMMON", "RARE", "EXOTIC", "LEGENDARY", "UNIQUE" };
        int exSlotFilterIdx = 0;
        int exRarityFilterIdx = 0;
        string exPriceDraft = "2500";

        static readonly (string Key, string Label)[] LadderCategories =
        {
            ("pilot_level", "PILOT LEVEL"),
            ("world_bosses", "WORLD BOSSES"),
            ("wvw_score", "WARFRONT SCORE"),
            ("instance_clears", "STRIKE / RAID"),
            ("guild_prestige", "GUILD PRESTIGE"),
        };
        int selectedLadderIdx = 0;

        // Guild form drafts
        string createName = "";
        string createTag = "";
        int createCrestIndex = 0;
        string motdDraft = "";
        int motdSyncedRevision = -1;
        string inviteDraft = "";
        string chatDraft = "";
        string vaultAmountDraft = "500";
        bool confirmDisband;

        // Wave 2: Contracts / Bounty drafts
        string bountyTargetDraft = "";
        string bountyRewardDraft = "2500";
        string bountyReasonDraft = "";

        // Wave 2: Hub Social drafts (Multi-channel chat, Inspect, Direct Trade)
        static readonly string[] SocialChannels = { "global", "sector", "guild", "trade" };
        int activeChatChannelIndex = 0;
        string hubChatDraft = "";
        string inspectDraft = "";
        string tradeTargetDraft = "";
        string tradeCreditsDraft = "0";

        string statusBanner = "";
        double statusBannerUntil;

        static readonly string[] CrestPresets =
        {
            "#38bdf8", // Cyber Cyan
            "#ff4db8", // Synthwave Magenta
            "#a855f7", // Neon Violet
            "#ffb85c", // Solar Gold
            "#3df5a7", // Emerald Grid
            "#ff4567", // Crimson Void
        };

        Texture2D whiteTex;
        Texture2D gradientTex;
        Texture2D sectionBarTex;
        int themeRev = -1;

        GUIStyle headerStyle;
        GUIStyle sectionStyle;
        GUIStyle titleStyle;
        GUIStyle bodyStyle;
        GUIStyle dimStyle;
        GUIStyle badgeStyle;
        GUIStyle pillarBtnStyle;
        GUIStyle pillarActiveStyle;
        GUIStyle tabBtnStyle;
        GUIStyle tabActiveStyle;
        GUIStyle actionBtnStyle;
        GUIStyle accentBtnStyle;
        GUIStyle dangerBtnStyle;
        GUIStyle inputStyle;
        GUIStyle subBarStyle;
        GUIStyle tokenPillStyle;

        public bool IsRankedPvpOpen => Open && activeTab == MainTab.RankedPvp;
        public bool IsBioLabOpen => Open && activePillar == MmoPillar.BioLab;

        public void OpenRankedPvp(Game game = null)
        {
            SelectTab(game, MainTab.RankedPvp);
            SetOpen(true, game);
        }

        public void OpenBioLab(Game game = null, bool cookingTab = false)
        {
            SelectTab(game, cookingTab ? MainTab.Cooking : MainTab.Botany);
            SetOpen(true, game);
        }

        public void OpenPilotGear(Game game = null)
        {
            SelectTab(game, MainTab.Gear);
            SetOpen(true, game);
        }

        public void OpenGuildTab(Game game = null)
        {
            SelectTab(game, MainTab.Guild);
            SetOpen(true, game);
        }

        public void SetOpen(bool open, Game game = null)
        {
            if (Open == open) return;
            Open = open;
            TextFocused = false;
            confirmDisband = false;
            // Keyboard and dock shortcuts run outside OnGUI. Defer the IMGUI call.
            clearPanelFocus = true;
            if (Open && activeTab == MainTab.Botany) ResetGreenhouse();
            if (Open && game != null)
            {
                game.SendGear("snapshot");
                game.SendHealing("snapshot");
                game.SendBio("snapshot");
                game.SendProgressionRequest();
                game.SendQuest("snapshot");
                game.SendGuild("snapshot");
                game.SendGuildHall("snapshot");
                game.SendContract("snapshot");
                game.SendRolesRequest();
                game.SendDirectTrade("snapshot");
                game.SendMetaEventRequest();
                game.SendWvw("snapshot");
                game.SendInstances("list");
                game.SendGearExchange("browse");
                game.SendMmoLeaderboardRequest();
                if (game.Guild.HasGuild)
                {
                    motdDraft = game.Guild.Motd ?? "";
                    motdSyncedRevision = game.Guild.Revision;
                }
            }
        }

        public void Close() => SetOpen(false);

        void ShowStatus(string message)
        {
            statusBanner = message ?? "";
            statusBannerUntil = Time.realtimeSinceStartupAsDouble + 4.0;
        }

        void EnsureResources()
        {
            if (whiteTex == null)
            {
                whiteTex = MakeSolid(Color.white);
            }
            if (gradientTex != null && themeRev == NativeUiTheme.Revision && headerStyle != null)
                return;

            themeRev = NativeUiTheme.Revision;
            DestroyTex(ref gradientTex);
            DestroyTex(ref sectionBarTex);

            gradientTex = new Texture2D(64, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            gradientTex.wrapMode = TextureWrapMode.Clamp;
            for (int x = 0; x < 64; x++)
                gradientTex.SetPixel(x, 0, Color.Lerp(NativeUiTheme.Secondary, NativeUiTheme.Accent, x / 63f));
            gradientTex.Apply(false, true);

            sectionBarTex = new Texture2D(6, 4, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            Color barCore = NativeUiTheme.Secondary;
            Color barGlow = NativeUiTheme.WithAlpha(NativeUiTheme.Secondary, 0.25f);
            for (int y = 0; y < 4; y++)
            {
                for (int x = 0; x < 6; x++)
                {
                    Color c = x < 3 ? barCore : (x == 3 ? barGlow : Color.clear);
                    sectionBarTex.SetPixel(x, y, c);
                }
            }
            sectionBarTex.Apply(false, true);

            headerStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 18,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);
            headerStyle.normal.textColor = NativeUiTheme.InkBright;

            sectionStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(10, 0, 0, 0),
                border = new RectOffset(4, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);
            sectionStyle.normal.background = sectionBarTex;
            sectionStyle.normal.textColor = NativeUiTheme.Secondary;

            titleStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumSemiBold);
            titleStyle.normal.textColor = NativeUiTheme.InkBright;

            bodyStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraRegular);
            bodyStyle.normal.textColor = NativeUiTheme.Ink;

            gardenText = new GUIStyle(bodyStyle) { fontSize = 14, richText = false };
            gardenTitle = new GUIStyle(titleStyle) { fontSize = 16, richText = false };

            dimStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraRegular);
            dimStyle.normal.textColor = NativeUiTheme.InkDim;

            badgeStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(4, 4, 0, 0),
            }, NativeFonts.Face.OxaniumSemiBold);

            // Base all buttons, tabs, pills, and inputs on NativeMenuSkin's 9-sliced rounded glass styles
            var skinTab = NativeMenuSkin.Tab;
            var skinTabActive = NativeMenuSkin.TabActive;
            var skinPill = NativeMenuSkin.PillButton;
            var skinPillActive = NativeMenuSkin.PillActive;
            var skinBtn = NativeMenuSkin.Button(false);
            var skinPrimary = NativeMenuSkin.Primary(false);
            var skinInput = NativeMenuSkin.Input;

            pillarBtnStyle = new GUIStyle(skinTab)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(10, 10, 6, 6),
            };
            pillarActiveStyle = new GUIStyle(skinTabActive)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(10, 10, 6, 6),
            };

            tabBtnStyle = new GUIStyle(skinPill)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(10, 10, 4, 4),
            };
            tabActiveStyle = new GUIStyle(skinPillActive)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(10, 10, 4, 4),
            };

            actionBtnStyle = NativeFonts.Apply(new GUIStyle(skinBtn)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(8, 8, 3, 3),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumSemiBold);
            actionBtnStyle.normal.textColor = NativeUiTheme.InkBright;
            actionBtnStyle.hover.textColor = NativeUiTheme.Secondary;
            actionBtnStyle.active.textColor = NativeUiTheme.Secondary;

            accentBtnStyle = NativeFonts.Apply(new GUIStyle(skinPrimary)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(8, 8, 3, 3),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumSemiBold);

            dangerBtnStyle = new GUIStyle(actionBtnStyle);
            dangerBtnStyle.normal.textColor = NativeUiTheme.Danger;
            dangerBtnStyle.hover.textColor = NativeUiTheme.InkBright;

            inputStyle = new GUIStyle(skinInput)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(8, 8, 4, 4),
            };

            subBarStyle = new GUIStyle(NativeMenuSkin.RoundedCard)
            {
                padding = new RectOffset(6, 6, 4, 4),
            };

            tokenPillStyle = new GUIStyle(skinPill)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(8, 8, 2, 2),
            };
            tokenPillStyle.normal.textColor = NativeUiTheme.Gold;
            tokenPillStyle.hover.textColor = NativeUiTheme.Gold;
        }

        void Awake()
        {
            if (App == null) App = GetComponent<NativeApp>();
        }

        void OnDestroy()
        {
            DestroyTex(ref whiteTex);
            DestroyTex(ref gradientTex);
            DestroyTex(ref sectionBarTex);
        }

        void OnGUI()
        {
            if (clearPanelFocus)
            {
                GUI.FocusControl(null);
                clearPanelFocus = false;
            }
            if (!Open)
            {
                TextFocused = false;
                return;
            }

            var host = App != null ? App : GetComponent<NativeApp>();
            var game = host?.CurrentGame;
            if (host == null || game == null || !game.Welcomed || game.Fatal)
            {
                Close();
                return;
            }

            EnsureResources();
            GUI.depth = -20;

            // Keep the entire Bio workspace visible, including on scaled handheld screens.
            bool bioPanel = activePillar == MmoPillar.BioLab;
            float scale = GetUiScale();
            if (bioPanel && Screen.width > 0 && Screen.height > 0)
                scale = Mathf.Min(scale, Mathf.Min(Screen.width / 960f, Screen.height / 660f));
            // Keep both the new left icon column and the right-hand controls on screen.
            if (activeTab == MainTab.Shop && Screen.width > 0 && Screen.height > 0)
                scale = Mathf.Min(scale, Mathf.Min(Screen.width / 780f, Screen.height / 550f));
            float virtualW = Screen.width / scale;
            float virtualH = Screen.height / scale;
            Matrix4x4 prevMatrix = GUI.matrix;
            GUISkin prevSkin = GUI.skin;
            if (Mathf.Abs(scale - 1f) > 0.001f)
                GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            GUI.skin = NativeMenuSkin.Skin;

            try
            {
            // Track whether any named text field currently owns keyboard input
            string focusedCtrl = GUI.GetNameOfFocusedControl();
            TextFocused = !string.IsNullOrEmpty(focusedCtrl) && focusedCtrl.StartsWith("mmo_input_", StringComparison.Ordinal);

            // Sync MOTD draft when guild revision changes (and user isn't editing it)
            if (game.Guild.HasGuild && motdSyncedRevision != game.Guild.Revision && focusedCtrl != "mmo_input_motd")
            {
                motdDraft = game.Guild.Motd ?? "";
                motdSyncedRevision = game.Guild.Revision;
            }

            // Dimmed fullscreen backdrop
            DrawRect(new Rect(0f, 0f, virtualW, virtualH), NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, 0.78f));

            float bottomReserve = game.Docked ? 58f : 16f;
            float availH = Mathf.Max(420f, virtualH - bottomReserve - 16f);
            float panelW = Mathf.Clamp(virtualW * 0.82f, 760f, 1080f);
            float panelH = Mathf.Clamp(availH * 0.90f, 460f, Mathf.Min(740f, availH));
            if (bioPanel)
            {
                panelW = Mathf.Min(1080f, virtualW - 32f);
                panelH = Mathf.Min(740f, availH);
            }
            Rect panel = new Rect((virtualW - panelW) * 0.5f, 16f + (availH - panelH) * 0.5f, panelW, panelH);

            // Sleek 9-sliced rounded glass panel + inset top accent gradient strip
            GUI.Box(panel, GUIContent.none, NativeMenuSkin.RoundedPanel);
            GUI.DrawTexture(new Rect(panel.x + 10f, panel.y + 1f, panel.width - 20f, 3f), gradientTex);

            float pad = 18f;
            float y = panel.y + 14f;
            float innerW = panel.width - pad * 2f;

            // Header bar with glowing left accent bar + Live Pilot Telemetry Strip
            NativeMenuSkin.Fill(new Rect(panel.x + pad, y + 3f, 3.5f, 22f), NativeUiTheme.Accent);
            GUI.Label(new Rect(panel.x + pad + 11f, y, 250f, 26f), "GALACTIC COMMAND", headerStyle);

            // Live Pilot Telemetry (Rank Tier · Credits · Nova Tokens · Active Ration)
            var guideProf = game.Station?.GuideProfile ?? game.Station?.Profile;
            int liveRating = (int?)guideProf?["rating"] ?? 1000;
            long liveCredits = (long?)guideProf?["credits"] ?? 0;
            ResolveRankTier(liveRating, out string rTier, out Color rCol, out _, out _);
            int novaTokens = game.Quests != null ? game.Quests.NovaTokens : 0;

            string telem = (game.Callsign ?? "Pilot") + "  ·  " + rTier + " " + liveRating
                + "  ·  " + liveCredits.ToString("N0", CultureInfo.InvariantCulture) + " cr"
                + (game.Docked ? "  ·  DOCKED" : "  ·  " + (game.Sector ?? "hub").ToUpperInvariant());
            GUI.Label(new Rect(panel.x + pad + 265f, y + 4f, innerW - 535f, 20f),
                telem, NativeFonts.ForText(dimStyle, telem));

            Rect tokenPill = new Rect(panel.xMax - pad - 252f, y + 1f, 158f, 25f);
            GUI.Box(tokenPill, "NOVA TOKENS: " + novaTokens.ToString("N0", CultureInfo.InvariantCulture), tokenPillStyle);

            if (GUI.Button(new Rect(panel.xMax - pad - 86f, y + 1f, 86f, 25f), "CLOSE [Esc]", actionBtnStyle))
            {
                Close();
                return;
            }

            y += 34f;

            // ── 5-Pillar Command Navigation Bar (Clear Space-MMO Hierarchy) ──
            int claimable = game.Quests != null ? game.Quests.ClaimableQuestCount : 0;
            int invites = game.Guild.Invites.Count;
            int readyPlots = CountReadyBioPlots(game);
            int unspentPts = NumInt(game.PilotProgression, "unspentStatPoints", 0);
            string pilotPillarLabel = unspentPts > 0 ? "PILOT & GEAR (" + unspentPts + ")" : "PILOT & GEAR";
            string bioPillarLabel = readyPlots > 0 ? "BIO-LAB (" + readyPlots + " READY)" : "BIO-LAB";
            string pvpPillarLabel = (game.Matches != null && game.Matches.Queued) ? "PVP HUB (QUEUED)" : "PVP HUB";
            string activitiesPillarLabel = claimable > 0 ? "ACTIVITIES (" + claimable + ")" : "ACTIVITIES";
            string communityPillarLabel = invites > 0 ? "SOCIAL & GUILD (" + invites + ")" : "SOCIAL & GUILD";

            float pillarGap = 7f;
            float pillarH = 32f;
            float pillarW = (innerW - pillarGap * 4f) / 5f;
            float px = panel.x + pad;

            if (GUI.Button(new Rect(px, y, pillarW, pillarH), pilotPillarLabel,
                activePillar == MmoPillar.Pilot ? pillarActiveStyle : pillarBtnStyle))
                SelectPillar(game, MmoPillar.Pilot);
            px += pillarW + pillarGap;

            if (GUI.Button(new Rect(px, y, pillarW, pillarH), bioPillarLabel,
                activePillar == MmoPillar.BioLab ? pillarActiveStyle : pillarBtnStyle))
                SelectPillar(game, MmoPillar.BioLab);
            px += pillarW + pillarGap;

            if (GUI.Button(new Rect(px, y, pillarW, pillarH), pvpPillarLabel,
                activePillar == MmoPillar.Pvp ? pillarActiveStyle : pillarBtnStyle))
                SelectPillar(game, MmoPillar.Pvp);
            px += pillarW + pillarGap;

            if (GUI.Button(new Rect(px, y, pillarW, pillarH), activitiesPillarLabel,
                activePillar == MmoPillar.Activities ? pillarActiveStyle : pillarBtnStyle))
                SelectPillar(game, MmoPillar.Activities);
            px += pillarW + pillarGap;

            if (GUI.Button(new Rect(px, y, pillarW, pillarH), communityPillarLabel,
                activePillar == MmoPillar.Community ? pillarActiveStyle : pillarBtnStyle))
                SelectPillar(game, MmoPillar.Community);

            y += pillarH + 6f;

            // ── Sub-Tab Pill Bar for the active pillar ──
            float subBarH = 32f;
            Rect subBarRect = new Rect(panel.x + pad, y, innerW, subBarH);
            GUI.Box(subBarRect, GUIContent.none, subBarStyle);

            float pillGap = 6f;
            float pillY = y + 4f;
            float pillH = 24f;
            float sx = subBarRect.x + 8f;

            if (activePillar == MmoPillar.Pilot)
            {
                DrawSubPill(game, ref sx, pillY, 150f, pillH, pillGap, "GEAR & STATS", MainTab.Gear);
                DrawSubPill(game, ref sx, pillY, 145f, pillH, pillGap, "HEALING TREE", MainTab.Healing);
                DrawSubPill(game, ref sx, pillY, 130f, pillH, pillGap, "ROLES & T2", MainTab.Roles);
            }
            else if (activePillar == MmoPillar.BioLab)
            {
                string botLbl = readyPlots > 0 ? "GREENHOUSE (" + readyPlots + ")" : "GREENHOUSE";
                DrawSubPill(game, ref sx, pillY, 165f, pillH, pillGap, botLbl, MainTab.Botany);
                DrawSubPill(game, ref sx, pillY, 175f, pillH, pillGap, "GALLEY & COOKING", MainTab.Cooking);
                DrawSubPill(game, ref sx, pillY, 165f, pillH, pillGap, "NEBULA SKIMMING", MainTab.Skimming);
            }
            else if (activePillar == MmoPillar.Pvp)
            {
                DrawSubPill(game, ref sx, pillY, 165f, pillH, pillGap, "PVP DIRECTOR", MainTab.RankedPvp);
                DrawSubPill(game, ref sx, pillY, 140f, pillH, pillGap, "WARFRONT", MainTab.Warfront);
                DrawSubPill(game, ref sx, pillY, 130f, pillH, pillGap, "LADDER", MainTab.Ladder);
            }
            else if (activePillar == MmoPillar.Activities)
            {
                string questsLabel = claimable > 0 ? "QUESTS (" + claimable + ")" : "QUESTS";
                DrawSubPill(game, ref sx, pillY, 135f, pillH, pillGap, questsLabel, MainTab.Quests);
                DrawSubPill(game, ref sx, pillY, 150f, pillH, pillGap, "STRIKES & RAID", MainTab.Strikes);
                DrawSubPill(game, ref sx, pillY, 130f, pillH, pillGap, "CONTRACTS", MainTab.Contracts);
                DrawSubPill(game, ref sx, pillY, 130f, pillH, pillGap, "NOVA SHOP", MainTab.Shop);
            }
            else
            {
                string guildLabel = invites > 0 ? "GUILD & HALL (" + invites + ")" : "GUILD & HALL";
                DrawSubPill(game, ref sx, pillY, 160f, pillH, pillGap, guildLabel, MainTab.Guild);
                DrawSubPill(game, ref sx, pillY, 150f, pillH, pillGap, "GEAR MARKET", MainTab.Market);
                DrawSubPill(game, ref sx, pillY, 140f, pillH, pillGap, "HUB SOCIAL", MainTab.Social);
            }

            // Cross-Link Dock Shortcuts on right side of Sub-Bar (eliminates Menu Islands!)
            if (game.Docked && game.Sector == "hub" && App != null)
            {
                float rx = subBarRect.xMax - 8f;
                if (GUI.Button(new Rect(rx - 86f, pillY, 86f, pillH), "EXCHANGE", tabBtnStyle))
                { Close(); App.OpenDockedStationPage(4); return; }
                rx -= 92f;
                if (GUI.Button(new Rect(rx - 90f, pillY, 90f, pillH), "WORKSHOP", tabBtnStyle))
                { Close(); App.OpenDockedStationPage(2); return; }
                rx -= 96f;
                if (GUI.Button(new Rect(rx - 78f, pillY, 78f, pillH), "HANGAR", tabBtnStyle))
                { Close(); App.OpenDockedStationPage(1); return; }
            }

            y += subBarH + 10f;

            // Transient status feedback line (local status or server gear notice)
            string activeBanner = null;
            if (!string.IsNullOrEmpty(statusBanner) && Time.realtimeSinceStartupAsDouble < statusBannerUntil)
                activeBanner = statusBanner;
            else if (!string.IsNullOrEmpty(game.GearNotice) && Clock.Milliseconds / 1000.0 < game.GearNoticeUntil)
                activeBanner = game.GearNotice;

            if (activeTab != MainTab.Botany && !string.IsNullOrEmpty(activeBanner))
            {
                Rect banner = new Rect(panel.x + pad, y, innerW, 24f);
                GUI.Box(banner, GUIContent.none, subBarStyle);
                NativeMenuSkin.Fill(new Rect(banner.x + 2f, banner.y + 3f, 3f, banner.height - 6f), NativeUiTheme.Secondary);
                badgeStyle.normal.textColor = NativeUiTheme.Secondary;
                GUI.Label(banner, activeBanner, NativeFonts.ForText(badgeStyle, activeBanner));
                y += 30f;
            }

            Rect content = new Rect(panel.x + pad, y, innerW, panel.yMax - y - pad);
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            switch (activeTab)
            {
                case MainTab.Gear:
                    DrawGearTab(game, content);
                    break;
                case MainTab.Healing:
                    DrawHealingTreeTab(game, content);
                    break;
                case MainTab.Botany:
                    DrawBotanyTab(game, content);
                    break;
                case MainTab.Cooking:
                    DrawCookingTab(game, content);
                    break;
                case MainTab.Skimming:
                    DrawSkimmingTab(game, content);
                    break;
                case MainTab.Quests:
                    DrawQuestsTab(game, content, nowMs);
                    break;
                case MainTab.Shop:
                    DrawShopTab(game, content, nowMs);
                    break;
                case MainTab.Guild:
                    DrawGuildTab(game, content);
                    break;
                case MainTab.Contracts:
                    DrawContractsTab(game, content, nowMs);
                    break;
                case MainTab.Roles:
                    DrawRolesTab(game, content);
                    break;
                case MainTab.RankedPvp:
                    DrawPvpDirectorTab(game, content);
                    break;
                case MainTab.Warfront:
                    DrawWarfrontTab(game, content);
                    break;
                case MainTab.Strikes:
                    DrawStrikesTab(game, content);
                    break;
                case MainTab.Market:
                    DrawGearMarketTab(game, content);
                    break;
                case MainTab.Ladder:
                    DrawLadderTab(game, content);
                    break;
                case MainTab.Social:
                    DrawHubSocialTab(game, content);
                    break;
            }
            }
            finally
            {
                GUI.skin = prevSkin;
                GUI.matrix = prevMatrix;
            }
        }

        // PvP Director moved to NativeMmoPanel.PvpHub.cs (DrawPvpDirectorTab)

        // ────────────────────────────────────────────────────────────────────────
        // TAB 0: GEAR & PILOT LEVEL (MMO Phase 1 Progression & Tiered Gear)
        // ────────────────────────────────────────────────────────────────────────
        static readonly (string Key, string Label)[] GearSlots =
        {
            ("weapon", "WEAPON"),
            ("shield", "SHIELD"),
            ("thruster", "THRUSTER"),
            ("utility", "UTILITY"),
        };

        void DrawGearTab(Game game, Rect area)
        {
            var prog = game.PilotProgression;
            var gear = game.GearState;

            int level = Math.Max(1, NumInt(prog, "level", 1));
            int maxLevel = Math.Max(1, NumInt(prog, "maxLevel", 60));
            int xpInto = Math.Max(0, NumInt(prog, "xpIntoLevel", 0));
            int xpForNext = Math.Max(0, NumInt(prog, "xpForNext", 0));
            double pctRaw = NumDouble(prog, "pct", -1.0);
            float xpRatio;
            if (level >= maxLevel)
                xpRatio = 1f;
            else if (pctRaw >= 0.0)
                xpRatio = Mathf.Clamp01((float)(pctRaw > 1.0 ? pctRaw / 100.0 : pctRaw));
            else
                xpRatio = xpForNext > 0 ? Mathf.Clamp01((float)xpInto / xpForNext) : 0f;

            string unlockedStr = FormatUnlockedTiers(prog?["unlockedTiers"]);
            string nextGateStr = FormatNextGate(prog?["nextGate"]);

            // Top Pilot Progression & Active PvE Gear Stat Summary card
            float topH = 122f;
            Rect topCard = new Rect(area.x, area.y, area.width, topH);
            DrawRect(topCard, NativeUiTheme.SurfaceMid);
            DrawBorder(topCard, NativeUiTheme.Border, 1f);
            DrawRect(new Rect(topCard.x, topCard.y, 3f, topCard.height), NativeUiTheme.Accent);

            float ty = topCard.y + 8f;
            float tx = topCard.x + 14f;
            float tw = topCard.width - 28f;

            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(tx, ty, 280f, 22f), "PILOT LEVEL " + level + " / " + maxLevel, titleStyle);

            if (GUI.Button(new Rect(topCard.xMax - 96f, ty - 1f, 82f, 24f), "REFRESH", actionBtnStyle))
            {
                game.SendGear("snapshot");
                game.SendProgressionRequest();
                ShowStatus("Requested latest pilot progression & gear.");
            }
            ty += 25f;

            string xpBarText = level >= maxLevel
                ? "MAX PILOT LEVEL REACHED"
                : xpInto.ToString("N0", CultureInfo.InvariantCulture) + " / "
                    + xpForNext.ToString("N0", CultureInfo.InvariantCulture) + " XP  ("
                    + Mathf.RoundToInt(xpRatio * 100f) + "%)";
            DrawProgressBar(new Rect(tx, ty, tw, 20f), xpRatio, xpBarText);
            ty += 26f;

            string metaLine = "Unlocked Gear Tiers: " + unlockedStr
                + (string.IsNullOrEmpty(nextGateStr) ? "" : "    |    Next Gate: " + nextGateStr);
            dimStyle.normal.textColor = NativeUiTheme.Ink;
            GUI.Label(new Rect(tx, ty, tw, 18f), metaLine, dimStyle);
            ty += 22f;

            // Active PvE gear stat summary pills
            var mods = gear?["modifiers"] as JObject;
            string statSummary = "ACTIVE PVE BONUSES:   "
                + "Weapon " + FormatMultPct(mods, "weaponDmgMult")
                + "  ·  Shield " + FormatMultPct(mods, "shieldCapMult")
                + "  ·  Regen " + FormatMultPct(mods, "shieldRegenMult")
                + "  ·  Speed " + FormatMultPct(mods, "speedMult")
                + "  ·  Mining " + FormatMultPct(mods, "miningYieldMult")
                + "  ·  Fishing " + FormatMultPct(mods, "fishingLuckMult")
                + "  ·  Heat Vent " + FormatMultPct(mods, "heatVentMult");
            Rect statStrip = new Rect(tx, ty, tw, 24f);
            DrawRect(statStrip, NativeUiTheme.SurfaceCard);
            DrawBorder(statStrip, NativeUiTheme.BorderSubtle, 1f);
            badgeStyle.normal.textColor = NativeUiTheme.Secondary;
            GUI.Label(statStrip, statSummary, badgeStyle);

            // Scrollable area below: Pilot Build Attributes Card + Equipped 2x2 Grid + Gear Bag
            Rect scrollArea = new Rect(area.x, topCard.yMax + 10f, area.width, area.yMax - topCard.yMax - 10f);
            float viewW = scrollArea.width - 18f;

            var equipped = gear?["equipped"] as JObject;
            var inventory = gear?["inventory"] as JArray;
            int invCount = inventory != null ? inventory.Count : 0;
            int bagCap = Math.Max(1, NumInt(gear, "bagCap", 40));

            float attrCardH = 136f;
            float slotH = 106f;
            float bagCardH = 88f;
            float bagStride = 94f;
            float equippedSectionH = 26f + 2f * (slotH + 8f) + 10f;
            float bagSectionH = 28f + Math.Max(1, invCount) * bagStride + 16f;
            float totalH = attrCardH + 12f + equippedSectionH + bagSectionH;

            gearScroll = GUI.BeginScrollView(scrollArea, gearScroll, new Rect(0f, 0f, viewW, totalH));
            float cy = 0f;

            // Sleek rounded Pilot Build Attributes Card (STR, DEF, DEX, AGI, MND + Stat Point Allocation)
            DrawPilotBuildAttributesCard(game, prog, new Rect(0f, cy, viewW, attrCardH), mods);
            cy += attrCardH + 12f;

            // 4 Equipped Slots in a 2x2 grid
            GUI.Label(new Rect(0f, cy, viewW, 22f), "EQUIPPED GEAR (4 SLOTS)", sectionStyle);
            cy += 26f;

            float colGap = 10f;
            float slotW = (viewW - colGap) * 0.5f;

            for (int i = 0; i < GearSlots.Length; i++)
            {
                int col = i % 2;
                int row = i / 2;
                Rect slotRect = new Rect(col * (slotW + colGap), cy + row * (slotH + 8f), slotW, slotH);
                var (slotKey, slotLabel) = GearSlots[i];
                var item = equipped?[slotKey] as JObject;
                DrawEquippedSlotCard(game, slotRect, slotKey, slotLabel, item);
            }
            cy += 2f * (slotH + 8f) + 10f;

            // Gear Vault (unequipped weapons & modules)
            GUI.Label(new Rect(0f, cy, viewW, 22f), "GEAR VAULT · UNEQUIPPED WEAPONS & MODULES (" + invCount + " / " + bagCap + ")", sectionStyle);
            cy += 26f;

            if (inventory == null || invCount == 0)
            {
                DrawEmptyCard(new Rect(0f, cy, viewW, 56f),
                    "Your Gear Vault is empty. Unequipped weapons, modules, and tiered drops are stored here.");
            }
            else
            {
                for (int i = 0; i < invCount; i++)
                {
                    if (inventory[i] is JObject item)
                    {
                        DrawBagItemCard(game, new Rect(0f, cy, viewW, bagCardH), item, level);
                        cy += bagStride;
                    }
                }
            }

            GUI.EndScrollView();
        }

        static readonly (string Key, string AllocKey, string Label, string Hex)[] RpgStatDefs =
        {
            ("atk", "str", "STR", "#ff5c7a"),
            ("def", "def", "DEF", "#3cf0ff"),
            ("dex", "dex", "DEX", "#ffb85c"),
            ("agi", "agi", "AGI", "#4cffb0"),
            ("mnd", "mnd", "MND", "#c98fff"),
        };

        void DrawPilotBuildAttributesCard(Game game, JObject prog, Rect r, JObject mods)
        {
            GUI.Box(r, GUIContent.none, NativeMenuSkin.RoundedCard);

            var statsObj = mods?["stats"] as JObject;
            var pilotStatsObj = prog?["pilotStats"] as JObject;
            int unspent = Math.Max(0, NumInt(prog, "unspentStatPoints", 0));
            int spent = Math.Max(0, NumInt(prog, "spentStatPoints", 0));
            int resetCost = Math.Max(0, NumInt(prog, "statResetCost", 500));

            string rawArch = Str(mods, "buildArchetype", "");
            if (string.IsNullOrWhiteSpace(rawArch)) rawArch = "BALANCED";
            string archUpper = rawArch.Trim().ToUpperInvariant();
            Color archCol = ArchetypeColor(archUpper);

            NativeMenuSkin.Fill(new Rect(r.x + 2f, r.y + 8f, 3.5f, r.height - 16f), archCol);

            float ix = r.x + 14f;
            float iw = r.width - 28f;
            float iy = r.y + 8f;

            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(ix, iy, 230f, 22f), "PILOT BUILD ATTRIBUTES", titleStyle);

            Color ptsCol = unspent > 0 ? NativeUiTheme.Gold : NativeUiTheme.InkDim;
            string ptsText = unspent > 0 ? "UNSPENT: " + unspent + " PTS" : "ALL POINTS SPENT";
            Rect ptsPill = new Rect(ix + 224f, iy, 148f, 22f);
            DrawRect(ptsPill, NativeUiTheme.WithAlpha(ptsCol, unspent > 0 ? 0.22f : 0.10f));
            DrawBorder(ptsPill, ptsCol, unspent > 0 ? 1.5f : 1f);
            badgeStyle.normal.textColor = ptsCol;
            GUI.Label(ptsPill, ptsText, badgeStyle);

            float rightX = r.xMax - 14f;
            if (spent > 0)
            {
                Rect resetBtn = new Rect(rightX - 118f, iy, 118f, 22f);
                if (GUI.Button(resetBtn, "RESET (" + resetCost + " cr)", actionBtnStyle))
                {
                    game.SendProgressionOp("resetStats");
                    ShowStatus("Resetting stat points (-" + resetCost + " cr)...");
                }
                rightX -= 126f;
            }

            string badgeText = "BUILD: " + archUpper;
            float badgeW = Mathf.Clamp(badgeText.Length * 8.0f + 22f, 116f, 190f);
            Rect archPill = new Rect(rightX - badgeW, iy, badgeW, 22f);
            DrawRect(archPill, NativeUiTheme.WithAlpha(archCol, 0.18f));
            DrawBorder(archPill, archCol, 1.5f);
            badgeStyle.normal.textColor = archCol;
            GUI.Label(archPill, badgeText, badgeStyle);

            iy += 30f;

            int maxVal = 60;
            int[] values = new int[RpgStatDefs.Length];
            for (int i = 0; i < RpgStatDefs.Length; i++)
            {
                values[i] = Math.Max(0, NumInt(statsObj, RpgStatDefs[i].Key, 0));
                if (values[i] > maxVal) maxVal = values[i];
            }

            float gap = 10f;
            float colW = (iw - gap * (RpgStatDefs.Length - 1)) / RpgStatDefs.Length;

            for (int i = 0; i < RpgStatDefs.Length; i++)
            {
                var def = RpgStatDefs[i];
                int val = values[i];
                int allocVal = Math.Max(0, NumInt(pilotStatsObj, def.AllocKey, 0));
                Color col = ParseHexOrDefault(def.Hex, NativeUiTheme.Secondary);
                float bx = ix + i * (colW + gap);

                titleStyle.normal.textColor = col;
                GUI.Label(new Rect(bx, iy, colW * 0.45f, 18f), def.Label, titleStyle);

                titleStyle.alignment = TextAnchor.MiddleRight;
                titleStyle.normal.textColor = NativeUiTheme.InkBright;
                GUI.Label(new Rect(bx + colW * 0.45f, iy, colW * 0.55f, 18f),
                    val.ToString(CultureInfo.InvariantCulture) + (allocVal > 0 ? " (+" + allocVal + ")" : ""), titleStyle);
                titleStyle.alignment = TextAnchor.MiddleLeft;

                Rect track = new Rect(bx, iy + 22f, colW, 12f);
                DrawRect(track, NativeUiTheme.CockpitTrack);
                float ratio = maxVal > 0 ? Mathf.Clamp01((float)val / maxVal) : 0f;
                if (ratio > 0.001f)
                {
                    DrawRect(new Rect(track.x + 1f, track.y + 1f, (track.width - 2f) * ratio, track.height - 2f), col);
                }
                DrawBorder(track, NativeUiTheme.WithAlpha(col, 0.55f), 1f);

                bool prevEn = GUI.enabled;
                GUI.enabled = unspent > 0;
                Rect addBtn = new Rect(bx, iy + 40f, colW, 24f);
                if (GUI.Button(addBtn, "+1 " + def.Label, unspent > 0 ? accentBtnStyle : actionBtnStyle))
                {
                    game.SendProgressionOp("alloc", new JObject { ["stat"] = def.AllocKey, ["amount"] = 1 });
                    ShowStatus("Allocated +1 " + def.Label + "...");
                }
                GUI.enabled = prevEn;
            }

            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(ix, r.yMax - 20f, iw, 16f),
                "STR Damage  ·  DEF Hull & Shield  ·  DEX Attack Speed & Vent  ·  AGI Speed & Boost  ·  MND Healing & Regen",
                dimStyle);
        }

        static Color ArchetypeColor(string archetype)
        {
            if (string.IsNullOrEmpty(archetype)) return NativeUiTheme.Secondary;
            string a = archetype.Trim().ToUpperInvariant();
            if (a.Contains("STRIKER") || a.Contains("ASSAULT") || a.Contains("BERSERKER"))
                return ParseHexOrDefault("#ff5c7a", NativeUiTheme.Danger);
            if (a.Contains("TANK") || a.Contains("BASTION") || a.Contains("VANGUARD") || a.Contains("BULWARK"))
                return ParseHexOrDefault("#3cf0ff", NativeUiTheme.Secondary);
            if (a.Contains("PRECISION") || a.Contains("MARKSMAN") || a.Contains("SNIPER") || a.Contains("TACTICIAN"))
                return ParseHexOrDefault("#ffb85c", NativeUiTheme.Gold);
            if (a.Contains("SPEED") || a.Contains("INTERCEPT") || a.Contains("SCOUT") || a.Contains("RUNNER"))
                return ParseHexOrDefault("#4cffb0", NativeUiTheme.Secondary);
            if (a.Contains("HEAL") || a.Contains("MEDIC") || a.Contains("SUPPORT") || a.Contains("MIND"))
                return ParseHexOrDefault("#c98fff", NativeUiTheme.Accent);
            return NativeUiTheme.Secondary;
        }

        static string FormatItemStatChips(JObject item)
        {
            if (item == null) return "";
            var stats = item["stats"] as JObject;
            var parts = new List<string>(6);
            if (stats != null)
            {
                for (int i = 0; i < RpgStatDefs.Length; i++)
                {
                    int v = NumInt(stats, RpgStatDefs[i].Key, 0);
                    if (v != 0)
                        parts.Add(RpgStatDefs[i].Label + " " + (v > 0 ? "+" : "") + v.ToString(CultureInfo.InvariantCulture));
                }
            }
            string arch = Str(item, "archetype", Str(item, "buildArchetype", ""));
            if (!string.IsNullOrWhiteSpace(arch))
                parts.Add("[" + arch.Trim().ToUpperInvariant() + "]");
            return string.Join(" · ", parts);
        }

        void DrawEquippedSlotCard(Game game, Rect r, string slotKey, string slotLabel, JObject item)
        {
            DrawRect(r, NativeUiTheme.SurfaceCard);
            if (item == null)
            {
                DrawBorder(r, NativeUiTheme.BorderSubtle, 1f);
                dimStyle.normal.textColor = NativeUiTheme.Secondary;
                GUI.Label(new Rect(r.x + 12f, r.y + 8f, r.width - 24f, 16f), slotLabel, dimStyle);
                dimStyle.normal.textColor = NativeUiTheme.InkDim;
                GUI.Label(new Rect(r.x + 12f, r.y + 34f, r.width - 24f, 36f),
                    "Empty slot — equip an item from your Gear Vault below.", dimStyle);
                return;
            }

            bool oneOfOne = Bool(item, "oneOfOne");
            Color rarCol = GearRarityColor(item);
            DrawBorder(r, rarCol, oneOfOne ? 1.5f : 1f);
            DrawRect(new Rect(r.x, r.y, 4f, r.height), rarCol);

            string itemName = (oneOfOne ? "★ " : "") + Str(item, "name", "Unnamed Gear");
            string rarity = Str(item, "rarity", oneOfOne ? "relic" : "common").ToUpperInvariant();
            double powerMult = NumDouble(item, "powerMult", 1.0);
            string pwrStr = "PWR " + Math.Round(powerMult * 100.0).ToString("0", CultureInfo.InvariantCulture) + "%";

            // Slot + Rarity + Power header
            dimStyle.normal.textColor = rarCol;
            GUI.Label(new Rect(r.x + 12f, r.y + 6f, r.width - 104f, 16f),
                slotLabel + "  ·  " + rarity + "  ·  " + pwrStr, dimStyle);

            if (GUI.Button(new Rect(r.xMax - 84f, r.y + 6f, 74f, 22f), "UNEQUIP", actionBtnStyle))
            {
                game.SendGear("unequip", new JObject { ["slot"] = slotKey });
                ShowStatus("Unequipping " + slotLabel + "...");
            }

            titleStyle.normal.textColor = oneOfOne ? rarCol : NativeUiTheme.InkBright;
            GUI.Label(new Rect(r.x + 12f, r.y + 24f, r.width - 24f, 20f), itemName, titleStyle);

            // Compact RPG stat chip line + archetype tag
            string statChips = FormatItemStatChips(item);
            float perkY = r.y + 46f;
            if (!string.IsNullOrEmpty(statChips))
            {
                dimStyle.normal.textColor = ParseHexOrDefault("#4cffb0", NativeUiTheme.Secondary);
                GUI.Label(new Rect(r.x + 12f, r.y + 45f, r.width - 24f, 17f), statChips, dimStyle);
                perkY = r.y + 64f;
            }

            string perks = FormatGearPerks(item["perks"]);
            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(r.x + 12f, perkY, r.width - 24f, r.yMax - perkY - 4f),
                string.IsNullOrEmpty(perks) ? "Standard chassis calibration" : perks, dimStyle);
        }

        void DrawBagItemCard(Game game, Rect r, JObject item, int pilotLevel)
        {
            bool oneOfOne = Bool(item, "oneOfOne");
            bool isStarter = Bool(item, "starter") || Bool(item, "hubStandard");
            Color rarCol = GearRarityColor(item);
            DrawRect(r, NativeUiTheme.SurfaceCard);
            DrawBorder(r, rarCol, oneOfOne ? 1.5f : 1f);
            DrawRect(new Rect(r.x, r.y, 4f, r.height), rarCol);

            string itemId = Str(item, "id");
            string itemName = (oneOfOne ? "★ " : "") + Str(item, "name", "Unnamed Gear");
            string slot = Str(item, "slot", "gear").ToUpperInvariant();
            string rarity = isStarter ? "HUB BASE" : Str(item, "rarity", oneOfOne ? "relic" : "common").ToUpperInvariant();
            int minLv = Math.Max(1, NumInt(item, "minLevel", 1));
            double powerMult = NumDouble(item, "powerMult", 1.0);
            string pwrStr = "PWR " + Math.Round(powerMult * 100.0).ToString("0", CultureInfo.InvariantCulture) + "%";
            bool meetsLevel = pilotLevel >= minLv;

            // Rarity pill
            Rect pill = new Rect(r.x + 12f, r.y + 8f, 84f, 18f);
            DrawRect(pill, NativeUiTheme.WithAlpha(rarCol, 0.18f));
            DrawBorder(pill, rarCol, 1f);
            badgeStyle.normal.textColor = rarCol;
            GUI.Label(pill, oneOfOne ? "1-OF-1" : rarity, badgeStyle);

            // Item name + slot + min level + power
            float textX = pill.xMax + 10f;
            float btnAreaW = 192f;
            float textW = Mathf.Max(140f, r.width - (textX - r.x) - btnAreaW);

            titleStyle.normal.textColor = oneOfOne ? rarCol : NativeUiTheme.InkBright;
            GUI.Label(new Rect(textX, r.y + 6f, textW, 20f), itemName, titleStyle);

            dimStyle.normal.textColor = meetsLevel ? NativeUiTheme.Secondary : NativeUiTheme.Danger;
            GUI.Label(new Rect(r.x + 12f, r.y + 32f, 84f, 16f), slot + " · LV " + minLv, dimStyle);

            string statChips = FormatItemStatChips(item);
            float subY = r.y + 28f;
            if (!string.IsNullOrEmpty(statChips))
            {
                dimStyle.normal.textColor = ParseHexOrDefault("#4cffb0", NativeUiTheme.Secondary);
                GUI.Label(new Rect(textX, r.y + 27f, textW, 17f), statChips, dimStyle);
                subY = r.y + 46f;
            }

            string perks = FormatGearPerks(item["perks"]);
            string subLine = pwrStr + (string.IsNullOrEmpty(perks) ? "" : "   |   " + perks);
            dimStyle.normal.textColor = NativeUiTheme.Ink;
            GUI.Label(new Rect(textX, subY, textW, r.yMax - subY - 4f), subLine, dimStyle);

            // Right buttons: EQUIP (disabled if pilotLevel < minLevel) + SALVAGE
            float bx = r.xMax - 180f;
            float by = r.y + (r.height - 28f) * 0.5f;
            bool prevEnabled = GUI.enabled;
            GUI.enabled = meetsLevel && !string.IsNullOrEmpty(itemId);
            string equipLabel = meetsLevel ? "EQUIP" : "REQ LV " + minLv;
            if (GUI.Button(new Rect(bx, by, 84f, 28f), equipLabel, meetsLevel ? accentBtnStyle : actionBtnStyle))
            {
                game.SendGear("equip", new JObject { ["itemId"] = itemId });
                ShowStatus("Equipping " + itemName + "...");
            }
            GUI.enabled = prevEnabled && !string.IsNullOrEmpty(itemId) && !isStarter;
            if (GUI.Button(new Rect(bx + 90f, by, 80f, 28f), isStarter ? "BASE" : "SALVAGE", dangerBtnStyle))
            {
                game.SendGear("salvage", new JObject { ["itemId"] = itemId });
                ShowStatus("Salvaging " + itemName + "...");
            }
            GUI.enabled = prevEnabled;
        }

        // ────────────────────────────────────────────────────────────────────────
        // TAB 0B: HEALING TREE (Nanite Repair Beam Mastery & 2-Branch Talents)
        // ────────────────────────────────────────────────────────────────────────
        sealed class HealingTalentEntry
        {
            public string Id;
            public string Name;
            public string Branch;
            public string Desc;
            public int ReqLevel;
            public bool Unlocked;
            public bool? ServerCanUnlock;
        }

        static readonly (string Id, string Name, string Branch, int ReqLevel, string Desc)[] DefaultHealingTalents =
        {
            ("nanite_surge", "Nanite Surge", "field_medic", 5,
                "Overcharges Nanite Repair Beam output (+18% heal output per tick)."),
            ("triage_shielding", "Triage Shielding", "field_medic", 15,
                "Critical triage boosts healing on allies below 45% hull/shields (+25% triage bonus)."),
            ("emergency_overheal", "Emergency Overheal", "field_medic", 30,
                "Excess nanite beam healing converts into temporary overshield reinforcement."),
            ("combat_mend", "Combat Mend", "support_tactician", 5,
                "Siphons active beam energy to self-mend your own hull & shields (+12% self-mend)."),
            ("aegis_link", "Aegis Link", "support_tactician", 15,
                "Extends Nanite Repair Beam lock-on reach (+20% beam range) & reduces heat buildup."),
            ("revival_pulse", "Revival Pulse", "support_tactician", 30,
                "Sustained repair beams emit a periodic squad pulse restoring nearby wingmen."),
        };

        void DrawHealingTreeTab(Game game, Rect area)
        {
            var h = game.HealingState;

            int level = Math.Max(1, NumInt(h, "level", 1));
            int maxLevel = Math.Max(1, NumInt(h, "maxLevel", 50));
            int xpInto = Math.Max(0, NumInt(h, "xpIntoLevel", NumInt(h, "xp", 0)));
            int xpForNext = Math.Max(0, NumInt(h, "xpForNext", NumInt(h, "nextXp", 0)));
            double pctRaw = NumDouble(h, "pct", -1.0);
            float xpRatio;
            if (level >= maxLevel)
                xpRatio = 1f;
            else if (pctRaw >= 0.0)
                xpRatio = Mathf.Clamp01((float)(pctRaw > 1.0 ? pctRaw / 100.0 : pctRaw));
            else
                xpRatio = xpForNext > 0 ? Mathf.Clamp01((float)xpInto / xpForNext) : 0f;

            var unlockedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (h?["unlocked"] is JArray unlArr)
            {
                for (int i = 0; i < unlArr.Count; i++)
                {
                    string id = unlArr[i]?.ToString();
                    if (!string.IsNullOrEmpty(id)) unlockedSet.Add(id);
                }
            }
            else if (h?["unlockedTalents"] is JArray unlArr2)
            {
                for (int i = 0; i < unlArr2.Count; i++)
                {
                    string id = unlArr2[i]?.ToString();
                    if (!string.IsNullOrEmpty(id)) unlockedSet.Add(id);
                }
            }

            int unspentPoints = NumInt(h, "availablePoints",
                NumInt(h, "unspentPoints",
                    NumInt(h, "talentPoints",
                        NumInt(h, "points", Math.Max(0, NumInt(h, "earnedPoints", 0) - unlockedSet.Count)))));

            Color emeraldCol = ParseHexOrDefault("#4cffb0", NativeUiTheme.Secondary);
            Color cyanCol = SolarisCyan;

            // Top Healing Mastery & Active Bonus Summary Card
            float topH = 128f;
            Rect topCard = new Rect(area.x, area.y, area.width, topH);
            GUI.Box(topCard, GUIContent.none, NativeMenuSkin.RoundedCard);
            NativeMenuSkin.Fill(new Rect(topCard.x + 2f, topCard.y + 8f, 3.5f, topCard.height - 16f), emeraldCol);

            float tx = topCard.x + 16f;
            float ty = topCard.y + 10f;
            float tw = topCard.width - 32f;

            titleStyle.normal.textColor = emeraldCol;
            GUI.Label(new Rect(tx, ty, 320f, 22f), "HEALING MASTERY  ·  LV " + level + " / " + maxLevel, titleStyle);

            // Unspent Talent Points pill
            string ptsLabel = "UNSPENT POINTS: " + unspentPoints.ToString(CultureInfo.InvariantCulture);
            Rect ptsPill = new Rect(topCard.xMax - 270f, ty - 1f, 166f, 24f);
            Color ptsCol = unspentPoints > 0 ? NativeUiTheme.Gold : NativeUiTheme.InkDim;
            DrawRect(ptsPill, NativeUiTheme.WithAlpha(ptsCol, 0.16f));
            DrawBorder(ptsPill, ptsCol, 1f);
            badgeStyle.normal.textColor = ptsCol;
            GUI.Label(ptsPill, ptsLabel, badgeStyle);

            if (GUI.Button(new Rect(topCard.xMax - 96f, ty - 1f, 82f, 24f), "REFRESH", actionBtnStyle))
            {
                game.SendHealing("snapshot");
                ShowStatus("Requested latest Healing Mastery & Talent Tree.");
            }
            ty += 28f;

            string xpBarText = level >= maxLevel
                ? "MAX HEALING MASTERY REACHED"
                : xpInto.ToString("N0", CultureInfo.InvariantCulture) + " / "
                    + (xpForNext > 0 ? xpForNext.ToString("N0", CultureInfo.InvariantCulture) : "—")
                    + " XP  (" + Mathf.RoundToInt(xpRatio * 100f) + "%)";
            DrawProgressBar(new Rect(tx, ty, tw, 20f), xpRatio, xpBarText);
            ty += 26f;

            dimStyle.normal.textColor = NativeUiTheme.Ink;
            GUI.Label(new Rect(tx, ty, tw, 18f),
                "Equip the Nanite Repair Beam (medbeam) at any Station Hangar to heal allies and earn Healing Mastery XP.",
                dimStyle);
            ty += 22f;

            // Active Healing Bonus Summary Strip
            string healOutStr = FormatHealingBonusPct(h, "healOutputPct", "healOutputMult", "healOutput");
            string triageStr = FormatHealingBonusPct(h, "triagePct", "triageMult", "triage");
            string rangeStr = FormatHealingBonusPct(h, "beamRangePct", "beamRangeMult", "beamRange");
            string selfMendStr = FormatHealingBonusPct(h, "selfMendPct", "selfMendMult", "selfMend");

            string bonusSummary = "ACTIVE HEALING BONUSES:   "
                + "Heal Output " + healOutStr
                + "   ·   Triage " + triageStr
                + "   ·   Beam Range " + rangeStr
                + "   ·   Self-Mend " + selfMendStr;
            Rect bonusStrip = new Rect(tx, ty, tw, 24f);
            DrawRect(bonusStrip, NativeUiTheme.SurfaceCard);
            DrawBorder(bonusStrip, NativeUiTheme.WithAlpha(emeraldCol, 0.45f), 1f);
            badgeStyle.normal.textColor = emeraldCol;
            GUI.Label(bonusStrip, bonusSummary, badgeStyle);

            // Build branch talent lists (preferring server catalog/talents if provided)
            var fieldMedic = new List<HealingTalentEntry>(3);
            var supportTac = new List<HealingTalentEntry>(3);
            PopulateHealingBranches(h, unlockedSet, fieldMedic, supportTac);

            // Scrollable 2-branch talent tree below
            Rect scrollArea = new Rect(area.x, topCard.yMax + 10f, area.width, area.yMax - topCard.yMax - 10f);
            float viewW = scrollArea.width - 18f;
            int maxRows = Math.Max(fieldMedic.Count, supportTac.Count);
            float cardH = 112f;
            float cardGap = 10f;
            float totalH = 38f + maxRows * (cardH + cardGap) + 16f;

            healingScroll = GUI.BeginScrollView(scrollArea, healingScroll, new Rect(0f, 0f, viewW, totalH));

            float colGap = 14f;
            float colW = (viewW - colGap) * 0.5f;

            // Left Branch Header: FIELD MEDIC
            Rect leftHdr = new Rect(0f, 0f, colW, 28f);
            GUI.Box(leftHdr, GUIContent.none, NativeMenuSkin.RoundedCard);
            NativeMenuSkin.Fill(new Rect(leftHdr.x + 2f, leftHdr.y + 4f, 3.5f, leftHdr.height - 8f), emeraldCol);
            titleStyle.normal.textColor = emeraldCol;
            GUI.Label(new Rect(leftHdr.x + 12f, leftHdr.y + 3f, leftHdr.width - 24f, 22f),
                "FIELD MEDIC  ·  RAW REPAIR & TRIAGE", titleStyle);

            // Right Branch Header: SUPPORT TACTICIAN
            Rect rightHdr = new Rect(colW + colGap, 0f, colW, 28f);
            GUI.Box(rightHdr, GUIContent.none, NativeMenuSkin.RoundedCard);
            NativeMenuSkin.Fill(new Rect(rightHdr.x + 2f, rightHdr.y + 4f, 3.5f, rightHdr.height - 8f), cyanCol);
            titleStyle.normal.textColor = cyanCol;
            GUI.Label(new Rect(rightHdr.x + 12f, rightHdr.y + 3f, rightHdr.width - 24f, 22f),
                "SUPPORT TACTICIAN  ·  SUSTAIN & RANGE", titleStyle);

            float cy = 36f;
            for (int i = 0; i < fieldMedic.Count; i++)
            {
                DrawHealingTalentCard(game, new Rect(0f, cy + i * (cardH + cardGap), colW, cardH),
                    fieldMedic[i], level, unspentPoints, emeraldCol);
            }
            for (int i = 0; i < supportTac.Count; i++)
            {
                DrawHealingTalentCard(game, new Rect(colW + colGap, cy + i * (cardH + cardGap), colW, cardH),
                    supportTac[i], level, unspentPoints, cyanCol);
            }

            GUI.EndScrollView();
        }

        void PopulateHealingBranches(JObject h, HashSet<string> unlockedSet,
            List<HealingTalentEntry> fieldMedic, List<HealingTalentEntry> supportTac)
        {
            JArray serverTalents = (h?["talents"] as JArray) ?? (h?["catalog"] as JArray) ?? (h?["tree"] as JArray);
            if (serverTalents != null && serverTalents.Count > 0)
            {
                for (int i = 0; i < serverTalents.Count; i++)
                {
                    if (!(serverTalents[i] is JObject t)) continue;
                    string id = Str(t, "id");
                    if (string.IsNullOrEmpty(id)) continue;
                    string branch = Str(t, "branch", "").Trim().ToLowerInvariant();
                    bool isUnlocked = Bool(t, "unlocked", unlockedSet.Contains(id));
                    bool? canUnlock = t["canUnlock"]?.Type == JTokenType.Boolean ? (bool?)((bool)t["canUnlock"]) : null;
                    var entry = new HealingTalentEntry
                    {
                        Id = id,
                        Name = Str(t, "name", id),
                        Branch = branch,
                        Desc = Str(t, "desc", Str(t, "description", "")),
                        ReqLevel = Math.Max(1, NumInt(t, "reqLevel", NumInt(t, "minLevel", NumInt(t, "unlockLevel", 1)))),
                        Unlocked = isUnlocked,
                        ServerCanUnlock = canUnlock,
                    };
                    if (branch.Contains("tactician") || branch.Contains("support"))
                        supportTac.Add(entry);
                    else
                        fieldMedic.Add(entry);
                }
                if (fieldMedic.Count > 0 || supportTac.Count > 0) return;
            }

            for (int i = 0; i < DefaultHealingTalents.Length; i++)
            {
                var def = DefaultHealingTalents[i];
                var entry = new HealingTalentEntry
                {
                    Id = def.Id,
                    Name = def.Name,
                    Branch = def.Branch,
                    Desc = def.Desc,
                    ReqLevel = def.ReqLevel,
                    Unlocked = unlockedSet.Contains(def.Id),
                };
                if (def.Branch == "support_tactician")
                    supportTac.Add(entry);
                else
                    fieldMedic.Add(entry);
            }
        }

        void DrawHealingTalentCard(Game game, Rect r, HealingTalentEntry t, int healingLevel, int unspentPoints, Color branchCol)
        {
            GUI.Box(r, GUIContent.none, NativeMenuSkin.RoundedCard);

            bool meetsLv = healingLevel >= t.ReqLevel;
            bool canUnlock = !t.Unlocked && (t.ServerCanUnlock.HasValue ? t.ServerCanUnlock.Value : (meetsLv && unspentPoints > 0));
            Color accent = t.Unlocked ? branchCol : (canUnlock ? NativeUiTheme.Gold : NativeUiTheme.BorderSubtle);
            NativeMenuSkin.Fill(new Rect(r.x + 2f, r.y + 8f, 3.5f, r.height - 16f), accent);

            float ix = r.x + 14f;
            float iw = r.width - 28f;

            // Talent Name
            titleStyle.normal.textColor = t.Unlocked ? branchCol : NativeUiTheme.InkBright;
            GUI.Label(new Rect(ix, r.y + 8f, iw - 104f, 22f), t.Name, titleStyle);

            // Status badge (UNLOCKED / REQ LV X)
            Rect statusPill = new Rect(r.xMax - 106f, r.y + 8f, 92f, 20f);
            Color pillCol = t.Unlocked ? branchCol : (meetsLv ? NativeUiTheme.Gold : NativeUiTheme.InkDim);
            DrawRect(statusPill, NativeUiTheme.WithAlpha(pillCol, 0.16f));
            DrawBorder(statusPill, pillCol, 1f);
            badgeStyle.normal.textColor = pillCol;
            GUI.Label(statusPill, t.Unlocked ? "UNLOCKED" : "REQ LV " + t.ReqLevel, badgeStyle);

            // Description
            dimStyle.normal.textColor = NativeUiTheme.Ink;
            GUI.Label(new Rect(ix, r.y + 34f, iw, 40f), t.Desc, dimStyle);

            // Bottom row: Unlock button or unlocked confirmation
            if (t.Unlocked)
            {
                dimStyle.normal.textColor = branchCol;
                GUI.Label(new Rect(ix, r.yMax - 26f, iw, 18f), "ACTIVE IN NANITE REPAIR BEAM", dimStyle);
            }
            else
            {
                string reqHint = !meetsLv
                    ? "Reach Healing Mastery Lv " + t.ReqLevel
                    : (unspentPoints <= 0 ? "Need 1 Talent Point" : "Ready to unlock (1 pt)");
                dimStyle.normal.textColor = canUnlock ? NativeUiTheme.Gold : NativeUiTheme.InkDim;
                GUI.Label(new Rect(ix, r.yMax - 27f, iw - 100f, 20f), reqHint, dimStyle);

                bool prevEnabled = GUI.enabled;
                GUI.enabled = canUnlock;
                if (GUI.Button(new Rect(r.xMax - 106f, r.yMax - 30f, 92f, 24f), "UNLOCK",
                    canUnlock ? accentBtnStyle : actionBtnStyle))
                {
                    game.SendHealing("unlock", new JObject { ["talentId"] = t.Id });
                    ShowStatus("Unlocking " + t.Name + "...");
                }
                GUI.enabled = prevEnabled;
            }
        }

        static string FormatHealingBonusPct(JObject h, string pctKey, string multKey, string altKey)
        {
            var bonuses = (h?["bonuses"] as JObject) ?? (h?["modifiers"] as JObject) ?? h;
            if (bonuses == null) return "+0%";

            if (bonuses[pctKey] != null && (bonuses[pctKey].Type == JTokenType.Integer || bonuses[pctKey].Type == JTokenType.Float))
            {
                int pct = (int)Math.Round((double)bonuses[pctKey]);
                return (pct >= 0 ? "+" : "") + pct.ToString(CultureInfo.InvariantCulture) + "%";
            }
            if (bonuses[multKey] != null && (bonuses[multKey].Type == JTokenType.Integer || bonuses[multKey].Type == JTokenType.Float))
            {
                double val = (double)bonuses[multKey];
                int pct = (int)Math.Round((val - 1.0) * 100.0);
                return (pct >= 0 ? "+" : "") + pct.ToString(CultureInfo.InvariantCulture) + "%";
            }
            if (bonuses[altKey] != null && (bonuses[altKey].Type == JTokenType.Integer || bonuses[altKey].Type == JTokenType.Float))
            {
                double val = (double)bonuses[altKey];
                int pct = Math.Abs(val) <= 2.0 ? (int)Math.Round(val * 100.0) : (int)Math.Round(val);
                return (pct >= 0 ? "+" : "") + pct.ToString(CultureInfo.InvariantCulture) + "%";
            }
            return "+0%";
        }

        static Color GearRarityColor(JObject item)
        {
            if (item == null) return ParseHexOrDefault("#a3a3a3", NativeUiTheme.InkDim);
            string rar = Str(item, "rarity").Trim().ToLowerInvariant();
            if (Bool(item, "oneOfOne") || rar == "unique" || rar == "relic" || rar == "mythic")
                return ParseHexOrDefault("#ff384c", NativeUiTheme.Danger);
            if (rar == "legendary" || rar == "ascended")
                return ParseHexOrDefault("#ff4db8", NativeUiTheme.Accent);
            string hex = Str(item, "color");
            if (!string.IsNullOrEmpty(hex))
                return ParseHexOrDefault(hex, NativeUiTheme.Ink);
            switch (rar)
            {
                case "uncommon": return ParseHexOrDefault("#4ccb65", NativeUiTheme.Secondary);
                case "rare": return ParseHexOrDefault("#549dff", NativeUiTheme.Secondary);
                case "epic":
                case "exotic":
                    return ParseHexOrDefault("#ffb85c", NativeUiTheme.Gold);
                default:
                    return ParseHexOrDefault("#a3a3a3", NativeUiTheme.InkDim);
            }
        }

        static string FormatMultPct(JObject mods, string key)
        {
            double val = NumDouble(mods, key, 1.0);
            if (val <= 0.0) val = 1.0;
            int pct = (int)Math.Round((val - 1.0) * 100.0);
            return (pct >= 0 ? "+" : "") + pct.ToString(CultureInfo.InvariantCulture) + "%";
        }

        static string FormatGearPerks(JToken perksTok)
        {
            if (!(perksTok is JArray arr) || arr.Count == 0) return "";
            var parts = new List<string>(arr.Count);
            for (int i = 0; i < arr.Count; i++)
            {
                if (!(arr[i] is JObject p)) continue;
                string name = Str(p, "name");
                string desc = Str(p, "desc");
                string unit = Str(p, "unit");
                var valTok = p["value"];
                if (!string.IsNullOrEmpty(name))
                {
                    if (valTok != null && (valTok.Type == JTokenType.Integer || valTok.Type == JTokenType.Float))
                    {
                        double v = (double)valTok;
                        string vStr = Math.Abs(v - Math.Round(v)) < 0.001
                            ? Math.Round(v).ToString("0", CultureInfo.InvariantCulture)
                            : v.ToString("0.#", CultureInfo.InvariantCulture);
                        parts.Add(name + " (+" + vStr + unit + ")");
                    }
                    else if (!string.IsNullOrEmpty(desc))
                        parts.Add(name + " — " + desc);
                    else
                        parts.Add(name);
                }
                else if (!string.IsNullOrEmpty(desc))
                {
                    parts.Add(desc);
                }
            }
            return string.Join("  ·  ", parts);
        }

        static string FormatUnlockedTiers(JToken tok)
        {
            if (tok is JArray arr && arr.Count > 0)
            {
                var list = new List<string>(arr.Count);
                for (int i = 0; i < arr.Count; i++)
                {
                    string s = arr[i]?.ToString();
                    if (!string.IsNullOrEmpty(s))
                        list.Add(CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.ToLowerInvariant()));
                }
                if (list.Count > 0) return string.Join(", ", list);
            }
            return "Common";
        }

        static string FormatNextGate(JToken tok)
        {
            if (tok == null || tok.Type == JTokenType.Null) return "All 6 Gates Unlocked";
            if (tok.Type == JTokenType.String) return (string)tok;
            if (tok is JObject o)
            {
                string name = Str(o, "name", Str(o, "sector"));
                int req = NumInt(o, "minLevel", NumInt(o, "level", 0));
                if (!string.IsNullOrEmpty(name))
                    return req > 0 ? name + " (Lv " + req + ")" : name;
            }
            return "";
        }

        // ────────────────────────────────────────────────────────────────────────
        // TAB 1: QUESTS (GW2 Wizard's Vault)
        // ────────────────────────────────────────────────────────────────────────
        void DrawQuestsTab(Game game, Rect area, long nowMs)
        {
            var q = game.Quests ?? NativeQuestState.Empty;

            // Top summary strip: Reset timers + Refresh
            Rect strip = new Rect(area.x, area.y, area.width, 36f);
            DrawRect(strip, NativeUiTheme.SurfaceMid);
            DrawBorder(strip, NativeUiTheme.BorderSubtle, 1f);

            string dailyReset = q.DailyResetAtMs > 0 ? FormatResetCountdown(q.DailyResetAtMs - nowMs) : "--:--";
            string weeklyReset = q.WeeklyResetAtMs > 0 ? FormatResetCountdown(q.WeeklyResetAtMs - nowMs) : "--:--";
            string resetInfo = "Daily Reset: " + dailyReset + "    |    Weekly Reset: " + weeklyReset;
            bodyStyle.normal.textColor = NativeUiTheme.Ink;
            GUI.Label(new Rect(strip.x + 12f, strip.y, strip.width - 110f, strip.height), resetInfo, bodyStyle);

            if (GUI.Button(new Rect(strip.xMax - 92f, strip.y + 6f, 82f, 24f), "REFRESH", actionBtnStyle))
            {
                game.SendQuest("snapshot");
                ShowStatus("Requested latest quest progress.");
            }

            Rect scrollArea = new Rect(area.x, strip.yMax + 10f, area.width, area.yMax - strip.yMax - 10f);
            float viewW = scrollArea.width - 18f;

            // Estimate content height
            float totalH = 34f + Math.Max(1, q.DailyQuests.Count) * 78f + 38f + Math.Max(1, q.WeeklyQuests.Count) * 78f + 24f;
            if (game.ActiveWorldEvent != null) totalH += 64f;

            questsScroll = GUI.BeginScrollView(scrollArea, questsScroll, new Rect(0f, 0f, viewW, totalH));
            float cy = 0f;

            // Active World Event quick banner if present
            if (game.ActiveWorldEvent != null)
            {
                cy += DrawActiveEventBanner(game, game.ActiveWorldEvent, viewW, cy) + 12f;
            }

            // Daily Quests
            GUI.Label(new Rect(0f, cy, viewW, 22f), "DAILY QUESTS (" + q.DailyQuests.Count + ")", sectionStyle);
            cy += 26f;
            if (q.DailyQuests.Count == 0)
            {
                DrawEmptyCard(new Rect(0f, cy, viewW, 56f), "No daily quests loaded yet. Click REFRESH or complete a sector action.");
                cy += 64f;
            }
            else
            {
                for (int i = 0; i < q.DailyQuests.Count; i++)
                {
                    DrawQuestCard(game, q.DailyQuests[i], new Rect(0f, cy, viewW, 70f));
                    cy += 76f;
                }
            }

            cy += 10f;
            // Weekly Quests
            GUI.Label(new Rect(0f, cy, viewW, 22f), "WEEKLY QUESTS (" + q.WeeklyQuests.Count + ")", sectionStyle);
            cy += 26f;
            if (q.WeeklyQuests.Count == 0)
            {
                DrawEmptyCard(new Rect(0f, cy, viewW, 56f), "No weekly quests loaded yet.");
            }
            else
            {
                for (int i = 0; i < q.WeeklyQuests.Count; i++)
                {
                    DrawQuestCard(game, q.WeeklyQuests[i], new Rect(0f, cy, viewW, 70f));
                    cy += 76f;
                }
            }

            GUI.EndScrollView();
        }

        float DrawActiveEventBanner(Game game, JObject ev, float w, float y)
        {
            string evId = Str(ev, "id");
            string name = Str(ev, "name", "Active Sector World Event");
            string status = Str(ev, "status", "active");
            string sector = Str(ev, "sector").ToUpperInvariant();
            Rect r = new Rect(0f, y, w, 52f);
            DrawRect(r, NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceSelected, 0.92f));
            DrawBorder(r, NativeUiTheme.Accent, 1f);
            DrawRect(new Rect(r.x, r.y, 4f, r.height), NativeUiTheme.Accent);

            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(r.x + 14f, r.y + 6f, w - 160f, 20f), "WORLD EVENT: " + name + " (" + sector + ")", titleStyle);
            dimStyle.normal.textColor = NativeUiTheme.Secondary;
            GUI.Label(new Rect(r.x + 14f, r.y + 26f, w - 160f, 18f), "Status: " + status.ToUpperInvariant(), dimStyle);

            if (!string.IsNullOrEmpty(evId) && string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase))
            {
                if (GUI.Button(new Rect(r.xMax - 126f, r.y + 12f, 114f, 28f), "CLAIM REWARD", accentBtnStyle))
                {
                    game.SendWorldEventClaim(evId);
                    ShowStatus("Claimed World Event rewards!");
                }
            }
            return r.height;
        }

        void DrawQuestCard(Game game, NativeQuestState.QuestEntry quest, Rect r)
        {
            DrawRect(r, NativeUiTheme.SurfaceCard);
            DrawBorder(r, quest.CanClaim ? NativeUiTheme.Accent : NativeUiTheme.BorderSubtle, 1f);
            DrawRect(new Rect(r.x, r.y, 3f, r.height), quest.CanClaim ? NativeUiTheme.Accent : NativeUiTheme.Secondary);

            float pad = 12f;
            float rightW = 124f;
            float leftW = r.width - pad * 2f - rightW - 10f;

            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(r.x + pad, r.y + 6f, leftW, 18f), quest.Title, NativeFonts.ForText(titleStyle, quest.Title));

            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(r.x + pad, r.y + 24f, leftW, 16f), quest.Description, NativeFonts.ForText(dimStyle, quest.Description));

            // Progress bar
            Rect bar = new Rect(r.x + pad, r.y + 44f, leftW - 150f, 16f);
            DrawProgressBar(bar, quest.ProgressRatio, quest.Progress + " / " + quest.Target);

            // Reward badge
            string rewardText = "+" + quest.RewardTokens + " Nova"
                + (quest.RewardCredits > 0 ? "  ·  +" + quest.RewardCredits.ToString("N0", CultureInfo.InvariantCulture) + " cr" : "");
            badgeStyle.normal.textColor = NativeUiTheme.Gold;
            GUI.Label(new Rect(bar.xMax + 8f, r.y + 44f, 142f, 16f), rewardText, badgeStyle);

            // Claim button / status
            Rect btnRect = new Rect(r.xMax - rightW - pad + 4f, r.y + 20f, rightW, 30f);
            if (quest.CanClaim)
            {
                if (GUI.Button(btnRect, "CLAIM", accentBtnStyle))
                {
                    game.SendQuest("claim", quest.Id);
                    ShowStatus("Claiming " + quest.Title + "...");
                }
            }
            else if (quest.Claimed)
            {
                DrawRect(btnRect, NativeUiTheme.WithAlpha(NativeUiTheme.Secondary, 0.12f));
                DrawBorder(btnRect, NativeUiTheme.WithAlpha(NativeUiTheme.Secondary, 0.50f), 1f);
                badgeStyle.normal.textColor = NativeUiTheme.Secondary;
                GUI.Label(btnRect, "CLAIMED", badgeStyle);
            }
            else
            {
                DrawRect(btnRect, NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceHi, 0.70f));
                DrawBorder(btnRect, NativeUiTheme.BorderSubtle, 1f);
                badgeStyle.normal.textColor = NativeUiTheme.InkDim;
                GUI.Label(btnRect, Mathf.RoundToInt(quest.ProgressRatio * 100f) + "%", badgeStyle);
            }
        }

        // ────────────────────────────────────────────────────────────────────────
        // TAB 2: NOVA SHOP & BOONS
        // ────────────────────────────────────────────────────────────────────────
        void DrawShopTab(Game game, Rect area, long nowMs)
        {
            var q = game.Quests ?? NativeQuestState.Empty;

            // Active Boons & Rotation Header
            Rect strip = new Rect(area.x, area.y, area.width, 36f);
            DrawRect(strip, NativeUiTheme.SurfaceMid);
            DrawBorder(strip, NativeUiTheme.BorderSubtle, 1f);

            string shopReset = q.ShopResetsAtMs > 0 ? FormatResetCountdown(q.ShopResetsAtMs - nowMs) : "--:--";
            string info = "Weekly Rotation Resets In: " + shopReset
                + "    |    Active Boons: " + CountActiveBoons(q, nowMs);
            bodyStyle.normal.textColor = NativeUiTheme.Ink;
            GUI.Label(new Rect(strip.x + 12f, strip.y, strip.width - 110f, strip.height), info, bodyStyle);

            if (GUI.Button(new Rect(strip.xMax - 92f, strip.y + 6f, 82f, 24f), "REFRESH", actionBtnStyle))
            {
                game.SendQuest("snapshot");
                ShowStatus("Refreshed Nova Shop catalog.");
            }

            Rect scrollArea = new Rect(area.x, strip.yMax + 10f, area.width, area.yMax - strip.yMax - 10f);
            float viewW = scrollArea.width - 18f;

            int cosCount = Math.Max(1, q.ShopCosmetics.Count);
            int boonCount = Math.Max(1, q.ShopBoons.Count);
            int consCount = Math.Max(1, q.ShopConsumables.Count);
            float totalH = (cosCount + boonCount + consCount) * 72f + 130f;

            shopScroll = GUI.BeginScrollView(scrollArea, shopScroll, new Rect(0f, 0f, viewW, totalH));
            float cy = 0f;

            // 1. Weekly Rotating Limited Cosmetics
            GUI.Label(new Rect(0f, cy, viewW, 22f), "WEEKLY ROTATING COSMETICS", sectionStyle);
            cy += 26f;
            if (q.ShopCosmetics.Count == 0)
            {
                DrawEmptyCard(new Rect(0f, cy, viewW, 54f), "No rotating cosmetics loaded yet.");
                cy += 62f;
            }
            else
            {
                for (int i = 0; i < q.ShopCosmetics.Count; i++)
                {
                    DrawCosmeticRow(game, q, q.ShopCosmetics[i], new Rect(0f, cy, viewW, 64f));
                    cy += 70f;
                }
            }

            cy += 10f;
            // 2. Timed Boons & Buffs
            GUI.Label(new Rect(0f, cy, viewW, 22f), "TIMED BOONS & BUFFS (30m)", sectionStyle);
            cy += 26f;
            if (q.ShopBoons.Count == 0)
            {
                DrawEmptyCard(new Rect(0f, cy, viewW, 54f), "No timed boons loaded yet.");
                cy += 62f;
            }
            else
            {
                for (int i = 0; i < q.ShopBoons.Count; i++)
                {
                    DrawBoonRow(game, q, q.ShopBoons[i], new Rect(0f, cy, viewW, 66f), nowMs);
                    cy += 72f;
                }
            }

            cy += 10f;
            // 3. Single-Use Consumables
            GUI.Label(new Rect(0f, cy, viewW, 22f), "SINGLE-USE CONSUMABLES", sectionStyle);
            cy += 26f;
            if (q.ShopConsumables.Count == 0)
            {
                DrawEmptyCard(new Rect(0f, cy, viewW, 54f), "No consumables loaded yet.");
            }
            else
            {
                for (int i = 0; i < q.ShopConsumables.Count; i++)
                {
                    DrawConsumableRow(game, q, q.ShopConsumables[i], new Rect(0f, cy, viewW, 64f));
                    cy += 70f;
                }
            }

            GUI.EndScrollView();
        }

        void DrawShopIcon(Rect row, string id, string fallback, Color tint)
        {
            if (Event.current.type != EventType.Repaint) return;

            // Cache only bundled assets, not arbitrary IDs from snapshots. A rotation
            // swap (including an unknown ID) always resolves the current row's ID.
            if (shopIcons == null)
            {
                shopIcons = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
                foreach (var icon in Resources.LoadAll<Texture2D>("NovaShop"))
                    shopIcons.Add(icon.name, icon);
            }

            Rect tile = new Rect(row.x + ShopIconInset, row.center.y - ShopIconSize * 0.5f,
                ShopIconSize, ShopIconSize);
            if (!string.IsNullOrEmpty(id) && shopIcons.TryGetValue(id, out var texture) && texture != null)
            {
                GUI.DrawTexture(tile, texture, ScaleMode.ScaleToFit, true);
                return;
            }

            DrawRect(tile, NativeUiTheme.WithAlpha(tint, 0.12f));
            DrawBorder(tile, NativeUiTheme.WithAlpha(tint, 0.50f), 1f);
            badgeStyle.normal.textColor = tint;
            GUI.Label(tile, fallback, badgeStyle);
        }

        void DrawCosmeticRow(Game game, NativeQuestState q, NativeQuestState.ShopItem item, Rect r)
        {
            bool owned = item.Owned || q.OwnsCosmetic(item.Id);
            DrawRect(r, NativeUiTheme.SurfaceCard);
            DrawBorder(r, owned ? NativeUiTheme.Secondary : NativeUiTheme.BorderSubtle, 1f);

            DrawShopIcon(r, item.Id, "STYLE", NativeUiTheme.Secondary);
            float textX = r.x + ShopTextInset;
            float textW = r.width - 170f - (ShopTextInset - ShopIconInset);
            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            string head = item.Name + (item.Limited ? "  [LIMITED]" : "");
            GUI.Label(new Rect(textX, r.y + 8f, textW, 20f), head, NativeFonts.ForText(titleStyle, head));
            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(textX, r.y + 30f, textW, 24f), item.Description, NativeFonts.ForText(dimStyle, item.Description));

            Rect btn = new Rect(r.xMax - 140f, r.y + 17f, 128f, 30f);
            if (owned)
            {
                DrawRect(btn, NativeUiTheme.WithAlpha(NativeUiTheme.Secondary, 0.16f));
                DrawBorder(btn, NativeUiTheme.Secondary, 1f);
                badgeStyle.normal.textColor = NativeUiTheme.Secondary;
                GUI.Label(btn, "OWNED", badgeStyle);
            }
            else
            {
                bool canAfford = q.NovaTokens >= item.Cost;
                GUI.enabled = canAfford;
                if (GUI.Button(btn, "BUY · " + item.Cost + " NOVA", canAfford ? accentBtnStyle : actionBtnStyle))
                {
                    game.SendQuest("buy", item.Id);
                    ShowStatus("Purchasing " + item.Name + "...");
                }
                GUI.enabled = true;
            }
        }

        void DrawBoonRow(Game game, NativeQuestState q, NativeQuestState.ShopItem item, Rect r, long nowMs)
        {
            int ownedCount = q.GetConsumableCount(item.Id);
            int activeRem = GetActiveBoonRemaining(q, item.Id, nowMs);

            DrawRect(r, NativeUiTheme.SurfaceCard);
            DrawBorder(r, activeRem > 0 ? NativeUiTheme.Gold : NativeUiTheme.BorderSubtle, 1f);

            DrawShopIcon(r, item.Id, "BOON", NativeUiTheme.Gold);
            float textX = r.x + ShopTextInset;
            float textW = r.width - 270f - (ShopTextInset - ShopIconInset);
            string head = item.Name + "   (Owned: " + ownedCount + ")";
            if (activeRem > 0) head += "   [ACTIVE " + FormatMmSs(activeRem) + "]";
            titleStyle.normal.textColor = activeRem > 0 ? NativeUiTheme.Gold : NativeUiTheme.InkBright;
            GUI.Label(new Rect(textX, r.y + 8f, textW, 20f), head, NativeFonts.ForText(titleStyle, head));

            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(textX, r.y + 30f, textW, 26f), item.Description, NativeFonts.ForText(dimStyle, item.Description));

            Rect buyBtn = new Rect(r.xMax - 252f, r.y + 18f, 114f, 30f);
            bool canAfford = q.NovaTokens >= item.Cost;
            GUI.enabled = canAfford;
            if (GUI.Button(buyBtn, "BUY · " + item.Cost + "N", actionBtnStyle))
            {
                game.SendQuest("buy", item.Id);
                ShowStatus("Purchased " + item.Name + ".");
            }
            GUI.enabled = true;

            Rect actBtn = new Rect(r.xMax - 130f, r.y + 18f, 118f, 30f);
            int mins = item.DurationSeconds > 0 ? Math.Max(1, item.DurationSeconds / 60) : 30;
            GUI.enabled = ownedCount > 0;
            if (GUI.Button(actBtn, "ACTIVATE (" + mins + "m)", ownedCount > 0 ? accentBtnStyle : actionBtnStyle))
            {
                game.SendQuest("activateBoon", item.Id);
                ShowStatus("Activated " + item.Name + "!");
            }
            GUI.enabled = true;
        }

        void DrawConsumableRow(Game game, NativeQuestState q, NativeQuestState.ShopItem item, Rect r)
        {
            int ownedCount = q.GetConsumableCount(item.Id);
            DrawRect(r, NativeUiTheme.SurfaceCard);
            DrawBorder(r, NativeUiTheme.BorderSubtle, 1f);

            DrawShopIcon(r, item.Id, "ITEM", NativeUiTheme.Accent);
            float textX = r.x + ShopTextInset;
            float textW = r.width - 244f - (ShopTextInset - ShopIconInset);
            string head = item.Name + "   (Owned: " + ownedCount + ")";
            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(textX, r.y + 8f, textW, 20f), head, NativeFonts.ForText(titleStyle, head));

            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(textX, r.y + 30f, textW, 24f), item.Description, NativeFonts.ForText(dimStyle, item.Description));

            Rect buyBtn = new Rect(r.xMax - 226f, r.y + 17f, 114f, 30f);
            bool canAfford = q.NovaTokens >= item.Cost;
            GUI.enabled = canAfford;
            if (GUI.Button(buyBtn, "BUY · " + item.Cost + "N", actionBtnStyle))
            {
                game.SendQuest("buy", item.Id);
                ShowStatus("Purchased " + item.Name + ".");
            }
            GUI.enabled = true;

            Rect useBtn = new Rect(r.xMax - 104f, r.y + 17f, 92f, 30f);
            GUI.enabled = ownedCount > 0;
            if (GUI.Button(useBtn, "USE", ownedCount > 0 ? accentBtnStyle : actionBtnStyle))
            {
                game.SendQuest("useItem", item.Id);
                ShowStatus("Used " + item.Name + "!");
            }
            GUI.enabled = true;
        }

        // ────────────────────────────────────────────────────────────────────────
        // TAB 3: GUILD
        // ────────────────────────────────────────────────────────────────────────
        void DrawGuildTab(Game game, Rect area)
        {
            var guild = game.Guild;
            if (!guild.HasGuild)
            {
                DrawNoGuildView(game, guild, area);
                return;
            }

            // Guild Banner
            Rect banner = new Rect(area.x, area.y, area.width, 62f);
            DrawRect(banner, NativeUiTheme.SurfaceMid);
            DrawBorder(banner, NativeUiTheme.BorderStrong, 1f);

            Color crestColor = ParseHexOrDefault(guild.CrestColor, NativeUiTheme.Secondary);
            DrawRect(new Rect(banner.x, banner.y, 6f, banner.height), crestColor);

            int onlineCount = 0;
            for (int i = 0; i < guild.Roster.Count; i++)
                if (guild.Roster[i].Online) onlineCount++;

            string bannerTitle = guild.TagPrefix + " " + guild.Name;
            headerStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(banner.x + 16f, banner.y + 6f, banner.width - 240f, 24f),
                bannerTitle, NativeFonts.ForText(headerStyle, bannerTitle));

            string meta = "Rank: " + (guild.SelfRank ?? "member").ToUpperInvariant()
                + "   ·   Members: " + guild.Roster.Count
                + "   ·   Online: " + onlineCount
                + "   ·   Vault: " + guild.Vault.Credits.ToString("N0", CultureInfo.InvariantCulture) + " cr";
            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(banner.x + 16f, banner.y + 34f, banner.width - 240f, 20f), meta, dimStyle);

            if (GUI.Button(new Rect(banner.xMax - 196f, banner.y + 18f, 84f, 26f), "REFRESH", actionBtnStyle))
            {
                game.SendGuild("snapshot");
                ShowStatus("Refreshed guild state.");
            }

            if (guild.IsLeader)
            {
                string disbandText = confirmDisband ? "CONFIRM?" : "DISBAND";
                if (GUI.Button(new Rect(banner.xMax - 104f, banner.y + 18f, 92f, 26f), disbandText, dangerBtnStyle))
                {
                    if (!confirmDisband)
                    {
                        confirmDisband = true;
                        ShowStatus("Click CONFIRM? to permanently disband the guild.");
                    }
                    else
                    {
                        confirmDisband = false;
                        game.SendGuild("disband");
                        ShowStatus("Disbanding guild...");
                    }
                }
            }
            else
            {
                if (GUI.Button(new Rect(banner.xMax - 104f, banner.y + 18f, 92f, 26f), "LEAVE", dangerBtnStyle))
                {
                    game.SendGuild("leave");
                    ShowStatus("Leaving guild...");
                }
            }

            // MOTD bar
            float y = banner.yMax + 8f;
            Rect motdRect = new Rect(area.x, y, area.width, 32f);
            DrawRect(motdRect, NativeUiTheme.SurfaceCard);
            DrawBorder(motdRect, NativeUiTheme.BorderSubtle, 1f);
            badgeStyle.normal.textColor = NativeUiTheme.AccentSoft;
            GUI.Label(new Rect(motdRect.x + 8f, motdRect.y, 48f, motdRect.height), "MOTD", badgeStyle);

            if (guild.CanEditMotd)
            {
                GUI.SetNextControlName("mmo_input_motd");
                motdDraft = GUI.TextField(new Rect(motdRect.x + 60f, motdRect.y + 4f, motdRect.width - 166f, 24f), motdDraft, 240, inputStyle);
                if (GUI.Button(new Rect(motdRect.xMax - 98f, motdRect.y + 4f, 90f, 24f), "SAVE MOTD", actionBtnStyle))
                {
                    game.SendGuild("motd", new JObject { ["motd"] = motdDraft });
                    ShowStatus("Updated guild MOTD.");
                }
            }
            else
            {
                string mText = string.IsNullOrEmpty(guild.Motd) ? "No message of the day set." : guild.Motd;
                bodyStyle.normal.textColor = NativeUiTheme.Ink;
                GUI.Label(new Rect(motdRect.x + 60f, motdRect.y, motdRect.width - 70f, motdRect.height),
                    mText, NativeFonts.ForText(bodyStyle, mText));
            }

            // Sub-tabs: Roster / Chat / Vault
            y = motdRect.yMax + 8f;
            float subW = (area.width - 12f) / 3f;
            if (GUI.Button(new Rect(area.x, y, subW, 26f), "ROSTER (" + guild.Roster.Count + ")",
                guildSubTab == GuildSubTab.Roster ? tabActiveStyle : tabBtnStyle))
                guildSubTab = GuildSubTab.Roster;
            if (GUI.Button(new Rect(area.x + subW + 6f, y, subW, 26f), "GUILD CHAT (" + guild.Chat.Count + ")",
                guildSubTab == GuildSubTab.Chat ? tabActiveStyle : tabBtnStyle))
                guildSubTab = GuildSubTab.Chat;
            if (GUI.Button(new Rect(area.x + (subW + 6f) * 2f, y, subW, 26f), "SHARED VAULT",
                guildSubTab == GuildSubTab.Vault ? tabActiveStyle : tabBtnStyle))
                guildSubTab = GuildSubTab.Vault;

            float hallSectionH = 128f;
            float subTop = y + 32f;
            float subH = Mathf.Max(110f, area.yMax - subTop - hallSectionH - 8f);
            Rect subArea = new Rect(area.x, subTop, area.width, subH);
            switch (guildSubTab)
            {
                case GuildSubTab.Roster: DrawGuildRoster(game, guild, subArea); break;
                case GuildSubTab.Chat: DrawGuildChat(game, guild, subArea); break;
                case GuildSubTab.Vault: DrawGuildVault(game, guild, subArea); break;
            }

            Rect hallArea = new Rect(area.x, subArea.yMax + 8f, area.width, Mathf.Max(116f, area.yMax - subArea.yMax - 8f));
            DrawGuildHallSubSection(game, guild, hallArea);
        }

        static readonly (string Id, string Name, string BuffLabel, int[] Costs)[] GuildHallFallback =
        {
            ("mining_bay", "Mining Bay", "Mining Yield", new[] { 5000, 15000, 40000 }),
            ("war_room", "War Room", "WvW XP & Boss DMG", new[] { 6000, 18000, 45000 }),
            ("anglers_dock", "Angler's Dock", "Fishing Luck", new[] { 5000, 15000, 40000 }),
            ("warp_beacon", "Warp Beacon", "Pilot XP Gain", new[] { 6000, 18000, 45000 }),
            ("loot_vault", "Loot Vault", "Rare Drop Luck", new[] { 7500, 20000, 50000 }),
        };

        void DrawGuildHallSubSection(Game game, NativeGuildState guild, Rect area)
        {
            DrawRect(area, NativeUiTheme.SurfaceMid);
            DrawBorder(area, NativeUiTheme.BorderStrong, 1f);
            DrawRect(new Rect(area.x, area.y, area.width, 2f), NativeUiTheme.Gold);

            JObject state = game.GuildHallState;
            JObject hall = state?["hall"] as JObject;
            JObject facilities = hall?["facilities"] as JObject ?? state?["buffs"]?["facilities"] as JObject;
            JObject buffs = state?["buffs"] as JObject;
            JObject catalog = state?["catalog"] as JObject;

            float pad = 8f;
            float y = area.y + 5f;
            float iw = area.width - pad * 2f;

            // Header + active guild-wide % buffs strip
            int prestige = NumInt(buffs, "prestige", NumInt(hall, "prestige", 0));
            GUI.Label(new Rect(area.x + pad, y, 220f, 18f), "GUILD HALL UPGRADES & BUFFS", sectionStyle);

            string buffSummary = "Mining " + FormatMultPct(buffs, "miningYieldMult")
                + " · WvW " + FormatMultPct(buffs, "wvwXpMult")
                + " · Boss " + FormatMultPct(buffs, "bossDamageMult")
                + " · Fish " + FormatMultPct(buffs, "fishingLuckMult")
                + " · XP " + FormatMultPct(buffs, "pilotXpMult")
                + " · Loot " + FormatMultPct(buffs, "rareDropLuckMult")
                + " · Prestige " + prestige;
            dimStyle.normal.textColor = NativeUiTheme.Gold;
            GUI.Label(new Rect(area.x + pad + 216f, y, iw - 284f, 18f), buffSummary, dimStyle);

            if (GUI.Button(new Rect(area.xMax - pad - 64f, y - 1f, 64f, 19f), "SYNC", actionBtnStyle))
                game.SendGuildHall("snapshot");

            y += 22f;

            // 5 facility cards side-by-side
            float gap = 6f;
            float cardW = (iw - gap * 4f) / 5f;
            float cardH = Mathf.Max(82f, area.yMax - y - 6f);

            for (int i = 0; i < GuildHallFallback.Length; i++)
            {
                var spec = GuildHallFallback[i];
                JObject catItem = catalog?[spec.Id] as JObject;
                string name = Str(catItem, "name", spec.Name);
                int tier = Mathf.Clamp(NumInt(facilities, spec.Id, 0), 0, 3);
                int nextCost = tier < 3 ? spec.Costs[tier] : 0;
                if (tier < 3 && catItem?["tiers"] is JArray tierArr && tier < tierArr.Count && tierArr[tier] is JObject nextTierObj)
                    nextCost = NumInt(nextTierObj, "cost", nextCost);

                Rect c = new Rect(area.x + pad + i * (cardW + gap), y, cardW, cardH);
                DrawRect(c, NativeUiTheme.SurfaceCard);
                DrawBorder(c, tier >= 3 ? NativeUiTheme.Gold : tier > 0 ? NativeUiTheme.Secondary : NativeUiTheme.BorderSubtle, 1f);

                titleStyle.normal.textColor = NativeUiTheme.InkBright;
                GUI.Label(new Rect(c.x + 6f, c.y + 4f, c.width - 12f, 18f), name, NativeFonts.ForText(titleStyle, name));

                badgeStyle.normal.textColor = tier >= 3 ? NativeUiTheme.Gold : NativeUiTheme.Secondary;
                GUI.Label(new Rect(c.x + 6f, c.y + 22f, c.width - 12f, 16f),
                    "TIER " + tier + " / 3  (+" + (tier * 5) + "%)", badgeStyle);

                dimStyle.normal.textColor = NativeUiTheme.InkDim;
                GUI.Label(new Rect(c.x + 6f, c.y + 38f, c.width - 12f, 16f), spec.BuffLabel, dimStyle);

                Rect btn = new Rect(c.x + 6f, c.yMax - 25f, c.width - 12f, 20f);
                if (tier >= 3)
                {
                    DrawRect(btn, NativeUiTheme.WithAlpha(NativeUiTheme.Gold, 0.16f));
                    DrawBorder(btn, NativeUiTheme.Gold, 1f);
                    badgeStyle.normal.textColor = NativeUiTheme.Gold;
                    GUI.Label(btn, "MAX TIER", badgeStyle);
                }
                else
                {
                    bool canAfford = guild.Vault.Credits >= nextCost;
                    string costLbl = "UPGRADE (" + (nextCost / 1000) + "k)";
                    bool prevEn = GUI.enabled;
                    GUI.enabled = guild.CanManageVault && canAfford;
                    if (GUI.Button(btn, costLbl, canAfford && guild.CanManageVault ? accentBtnStyle : actionBtnStyle))
                    {
                        game.SendGuildHall("upgrade", new JObject
                        {
                            ["facilityId"] = spec.Id,
                            ["upgradeId"] = spec.Id,
                            ["id"] = spec.Id,
                        });
                        ShowStatus("Upgrading " + name + " to Tier " + (tier + 1) + "...");
                    }
                    GUI.enabled = prevEn;
                }
            }
        }

        void DrawNoGuildView(Game game, NativeGuildState guild, Rect area)
        {
            float colW = (area.width - 14f) * 0.5f;

            // Left: Create Guild Form
            Rect left = new Rect(area.x, area.y, colW, area.height);
            DrawRect(left, NativeUiTheme.SurfaceCard);
            DrawBorder(left, NativeUiTheme.BorderSubtle, 1f);

            float pad = 14f;
            float y = left.y + 12f;
            float iw = left.width - pad * 2f;

            GUI.Label(new Rect(left.x + pad, y, iw, 22f), "FOUND A NEW GUILD", sectionStyle);
            y += 28f;

            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(left.x + pad, y, iw, 18f), "Guild Name (3–24 characters)", dimStyle);
            y += 20f;
            GUI.SetNextControlName("mmo_input_gname");
            createName = GUI.TextField(new Rect(left.x + pad, y, iw, 28f), createName, 24, inputStyle);
            y += 36f;

            GUI.Label(new Rect(left.x + pad, y, iw, 18f), "Guild Tag (2–5 uppercase letters/numbers)", dimStyle);
            y += 20f;
            GUI.SetNextControlName("mmo_input_gtag");
            createTag = GUI.TextField(new Rect(left.x + pad, y, 140f, 28f), createTag, 5, inputStyle).ToUpperInvariant();
            y += 38f;

            GUI.Label(new Rect(left.x + pad, y, iw, 18f), "Crest Color", dimStyle);
            y += 22f;
            for (int i = 0; i < CrestPresets.Length; i++)
            {
                Rect sw = new Rect(left.x + pad + i * 38f, y, 30f, 26f);
                DrawRect(sw, ParseHexOrDefault(CrestPresets[i], NativeUiTheme.Secondary));
                DrawBorder(sw, i == createCrestIndex ? NativeUiTheme.InkBright : NativeUiTheme.Backdrop, i == createCrestIndex ? 2f : 1f);
                if (GUI.Button(sw, "", GUIStyle.none))
                    createCrestIndex = i;
            }
            y += 42f;

            if (GUI.Button(new Rect(left.x + pad, y, iw, 34f), "CREATE GUILD (1,000 cr)", accentBtnStyle))
            {
                string cleanName = (createName ?? "").Trim();
                string cleanTag = (createTag ?? "").Trim().ToUpperInvariant();
                if (cleanName.Length < 3 || cleanTag.Length < 2)
                {
                    ShowStatus("Enter a guild name (3+ chars) and tag (2–5 chars).");
                }
                else
                {
                    game.SendGuild("create", new JObject
                    {
                        ["name"] = cleanName,
                        ["tag"] = cleanTag,
                        ["crestColor"] = CrestPresets[createCrestIndex],
                    });
                    ShowStatus("Founding guild [" + cleanTag + "] " + cleanName + "...");
                }
            }

            // Right: Pending Guild Invites
            Rect right = new Rect(left.xMax + 14f, area.y, colW, area.height);
            DrawRect(right, NativeUiTheme.SurfaceCard);
            DrawBorder(right, NativeUiTheme.BorderSubtle, 1f);

            float ry = right.y + 12f;
            GUI.Label(new Rect(right.x + pad, ry, right.width - pad * 2f - 84f, 22f),
                "PENDING INVITES (" + guild.Invites.Count + ")", sectionStyle);
            if (GUI.Button(new Rect(right.xMax - pad - 78f, ry - 2f, 78f, 24f), "REFRESH", actionBtnStyle))
            {
                game.SendGuild("snapshot");
            }
            ry += 30f;

            if (guild.Invites.Count == 0)
            {
                dimStyle.normal.textColor = NativeUiTheme.InkDim;
                GUI.Label(new Rect(right.x + pad, ry, right.width - pad * 2f, 40f),
                    "No pending guild invitations. Ask a guild officer to invite your callsign.", dimStyle);
            }
            else
            {
                for (int i = 0; i < guild.Invites.Count; i++)
                {
                    var inv = guild.Invites[i];
                    Rect card = new Rect(right.x + pad, ry, right.width - pad * 2f, 64f);
                    DrawRect(card, NativeUiTheme.SurfaceHi);
                    DrawBorder(card, ParseHexOrDefault(inv.CrestColor, NativeUiTheme.Secondary), 1f);

                    string invTitle = "[" + inv.GuildTag + "] " + inv.GuildName;
                    titleStyle.normal.textColor = NativeUiTheme.InkBright;
                    GUI.Label(new Rect(card.x + 10f, card.y + 6f, card.width - 20f, 20f),
                        invTitle, NativeFonts.ForText(titleStyle, invTitle));
                    dimStyle.normal.textColor = NativeUiTheme.InkDim;
                    GUI.Label(new Rect(card.x + 10f, card.y + 24f, card.width - 150f, 18f),
                        "Invited by " + (string.IsNullOrEmpty(inv.InvitedByCallsign) ? inv.InvitedBy : inv.InvitedByCallsign), dimStyle);

                    if (GUI.Button(new Rect(card.xMax - 146f, card.y + 32f, 68f, 24f), "ACCEPT", accentBtnStyle))
                    {
                        game.SendGuild("accept", new JObject { ["guildId"] = inv.GuildId });
                        ShowStatus("Accepting invite to " + inv.GuildName + "...");
                    }
                    if (GUI.Button(new Rect(card.xMax - 74f, card.y + 32f, 68f, 24f), "DECLINE", dangerBtnStyle))
                    {
                        game.SendGuild("decline", new JObject { ["guildId"] = inv.GuildId });
                        ShowStatus("Declined guild invite.");
                    }
                    ry += 72f;
                }
            }
        }

        void DrawGuildRoster(Game game, NativeGuildState guild, Rect area)
        {
            float y = area.y;
            if (guild.CanInvite)
            {
                Rect invBar = new Rect(area.x, y, area.width, 32f);
                DrawRect(invBar, NativeUiTheme.SurfaceCard);
                DrawBorder(invBar, NativeUiTheme.BorderSubtle, 1f);
                dimStyle.normal.textColor = NativeUiTheme.InkDim;
                GUI.Label(new Rect(invBar.x + 10f, invBar.y, 92f, invBar.height), "Invite Pilot:", dimStyle);
                GUI.SetNextControlName("mmo_input_invite");
                inviteDraft = GUI.TextField(new Rect(invBar.x + 102f, invBar.y + 4f, invBar.width - 206f, 24f), inviteDraft, 32, inputStyle);
                if (GUI.Button(new Rect(invBar.xMax - 96f, invBar.y + 4f, 88f, 24f), "INVITE", accentBtnStyle))
                {
                    string target = (inviteDraft ?? "").Trim();
                    if (target.Length > 0)
                    {
                        game.SendGuild("invite", new JObject
                        {
                            ["callsign"] = target,
                            ["targetCallsign"] = target,
                        });
                        inviteDraft = "";
                        ShowStatus("Sent guild invite to " + target + ".");
                    }
                }
                y = invBar.yMax + 8f;
            }

            Rect listArea = new Rect(area.x, y, area.width, area.yMax - y);
            float viewW = listArea.width - 18f;
            float totalH = Math.Max(48f, guild.Roster.Count * 40f);
            guildScroll = GUI.BeginScrollView(listArea, guildScroll, new Rect(0f, 0f, viewW, totalH));

            for (int i = 0; i < guild.Roster.Count; i++)
            {
                var m = guild.Roster[i];
                Rect row = new Rect(0f, i * 40f, viewW, 34f);
                DrawRect(row, NativeUiTheme.SurfaceCard);
                DrawBorder(row, NativeUiTheme.BorderSubtle, 1f);

                // Online status dot
                DrawRect(new Rect(row.x + 10f, row.y + 12f, 10f, 10f),
                    m.Online ? NativeUiTheme.FromHex(0x3df5a7) : NativeUiTheme.InkDim);

                string cs = string.IsNullOrEmpty(m.Callsign) ? m.PilotId : m.Callsign;
                titleStyle.normal.textColor = NativeUiTheme.InkBright;
                GUI.Label(new Rect(row.x + 28f, row.y, 220f, row.height), cs, NativeFonts.ForText(titleStyle, cs));

                string rankLabel = (m.Rank ?? "member").ToUpperInvariant();
                badgeStyle.normal.textColor = rankLabel == "LEADER" ? NativeUiTheme.Gold
                    : rankLabel == "OFFICER" ? NativeUiTheme.Secondary : NativeUiTheme.InkDim;
                GUI.Label(new Rect(row.x + 252f, row.y, 90f, row.height), rankLabel, badgeStyle);

                bool isSelf = string.Equals(m.PilotId, game.PilotId, StringComparison.OrdinalIgnoreCase);
                if (!isSelf && guild.CanInvite && !string.Equals(m.Rank, "leader", StringComparison.OrdinalIgnoreCase))
                {
                    float bx = row.xMax - 8f;
                    if (guild.IsLeader || !string.Equals(m.Rank, "officer", StringComparison.OrdinalIgnoreCase))
                    {
                        bx -= 60f;
                        if (GUI.Button(new Rect(bx, row.y + 5f, 56f, 24f), "KICK", dangerBtnStyle))
                        {
                            game.SendGuild("kick", new JObject { ["targetPilotId"] = m.PilotId });
                            ShowStatus("Kicked " + cs + ".");
                        }
                    }
                    if (guild.IsLeader && string.Equals(m.Rank, "officer", StringComparison.OrdinalIgnoreCase))
                    {
                        bx -= 74f;
                        if (GUI.Button(new Rect(bx, row.y + 5f, 70f, 24f), "DEMOTE", actionBtnStyle))
                        {
                            game.SendGuild("demote", new JObject { ["targetPilotId"] = m.PilotId });
                            ShowStatus("Demoted " + cs + ".");
                        }
                    }
                    if (guild.IsLeader && string.Equals(m.Rank, "member", StringComparison.OrdinalIgnoreCase))
                    {
                        bx -= 78f;
                        if (GUI.Button(new Rect(bx, row.y + 5f, 74f, 24f), "PROMOTE", actionBtnStyle))
                        {
                            game.SendGuild("promote", new JObject { ["targetPilotId"] = m.PilotId });
                            ShowStatus("Promoted " + cs + " to Officer.");
                        }
                    }
                }
            }

            GUI.EndScrollView();
        }

        void DrawGuildChat(Game game, NativeGuildState guild, Rect area)
        {
            Rect feedArea = new Rect(area.x, area.y, area.width, area.height - 40f);
            DrawRect(feedArea, NativeUiTheme.InputBg);
            DrawBorder(feedArea, NativeUiTheme.BorderSubtle, 1f);

            float viewW = feedArea.width - 22f;
            float totalH = Math.Max(feedArea.height - 8f, guild.Chat.Count * 24f + 12f);
            chatScroll = GUI.BeginScrollView(new Rect(feedArea.x + 4f, feedArea.y + 4f, feedArea.width - 8f, feedArea.height - 8f),
                chatScroll, new Rect(0f, 0f, viewW, totalH));

            if (guild.Chat.Count == 0)
            {
                dimStyle.normal.textColor = NativeUiTheme.InkDim;
                GUI.Label(new Rect(8f, 8f, viewW - 16f, 24f), "No guild messages yet. Say hello to your crew!", dimStyle);
            }
            else
            {
                float cy = 4f;
                for (int i = 0; i < guild.Chat.Count; i++)
                {
                    var msg = guild.Chat[i];
                    string line = "[" + (msg.Rank ?? "member").ToUpperInvariant() + "] " + msg.Callsign + ": " + msg.Text;
                    bodyStyle.normal.textColor = NativeUiTheme.Ink;
                    GUI.Label(new Rect(6f, cy, viewW - 12f, 22f), line, NativeFonts.ForText(bodyStyle, line));
                    cy += 24f;
                }
            }
            GUI.EndScrollView();

            Rect inputBar = new Rect(area.x, area.yMax - 32f, area.width, 32f);
            GUI.SetNextControlName("mmo_input_gchat");
            chatDraft = GUI.TextField(new Rect(inputBar.x, inputBar.y + 2f, inputBar.width - 96f, 28f), chatDraft, 300, inputStyle);

            bool submitEnter = Event.current != null
                && Event.current.type == EventType.KeyDown
                && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter)
                && GUI.GetNameOfFocusedControl() == "mmo_input_gchat";

            if (submitEnter || GUI.Button(new Rect(inputBar.xMax - 88f, inputBar.y + 2f, 88f, 28f), "SEND", accentBtnStyle))
            {
                string clean = (chatDraft ?? "").Trim();
                if (clean.Length > 0)
                {
                    game.SendGuild("chat", new JObject { ["text"] = clean });
                    chatDraft = "";
                    chatScroll.y = float.MaxValue;
                }
                if (submitEnter) Event.current.Use();
            }
        }

        void DrawGuildVault(Game game, NativeGuildState guild, Rect area)
        {
            // Credits header + Deposit/Withdraw controls
            Rect creditBar = new Rect(area.x, area.y, area.width, 40f);
            DrawRect(creditBar, NativeUiTheme.SurfaceCard);
            DrawBorder(creditBar, NativeUiTheme.Gold, 1f);

            string balText = "VAULT CREDITS: " + guild.Vault.Credits.ToString("N0", CultureInfo.InvariantCulture) + " cr";
            titleStyle.normal.textColor = NativeUiTheme.Gold;
            GUI.Label(new Rect(creditBar.x + 12f, creditBar.y, 240f, creditBar.height), balText, titleStyle);

            GUI.SetNextControlName("mmo_input_vaultamt");
            vaultAmountDraft = GUI.TextField(new Rect(creditBar.xMax - 310f, creditBar.y + 6f, 104f, 28f), vaultAmountDraft, 9, inputStyle);

            if (GUI.Button(new Rect(creditBar.xMax - 198f, creditBar.y + 6f, 92f, 28f), "DEPOSIT", accentBtnStyle))
            {
                if (int.TryParse(vaultAmountDraft, out int amt) && amt > 0)
                {
                    game.SendGuild("depositCredits", new JObject { ["amount"] = amt });
                    ShowStatus("Depositing " + amt.ToString("N0", CultureInfo.InvariantCulture) + " cr...");
                }
            }

            GUI.enabled = guild.CanManageVault;
            if (GUI.Button(new Rect(creditBar.xMax - 100f, creditBar.y + 6f, 92f, 28f), "WITHDRAW", actionBtnStyle))
            {
                if (int.TryParse(vaultAmountDraft, out int amt) && amt > 0)
                {
                    game.SendGuild("withdrawCredits", new JObject { ["amount"] = amt });
                    ShowStatus("Withdrawing " + amt.ToString("N0", CultureInfo.InvariantCulture) + " cr...");
                }
            }
            GUI.enabled = true;

            float colW = (area.width - 12f) * 0.5f;
            float bodyY = creditBar.yMax + 10f;
            float bodyH = area.yMax - bodyY;

            // Left: Vault Items
            Rect itemsRect = new Rect(area.x, bodyY, colW, bodyH);
            DrawRect(itemsRect, NativeUiTheme.SurfaceCard);
            DrawBorder(itemsRect, NativeUiTheme.BorderSubtle, 1f);
            GUI.Label(new Rect(itemsRect.x + 10f, itemsRect.y + 8f, colW - 20f, 20f),
                "VAULT ITEMS (" + guild.Vault.Items.Count + ")", sectionStyle);

            float iy = itemsRect.y + 32f;
            if (guild.Vault.Items.Count == 0)
            {
                dimStyle.normal.textColor = NativeUiTheme.InkDim;
                GUI.Label(new Rect(itemsRect.x + 10f, iy, colW - 20f, 24f), "Vault item storage is empty.", dimStyle);
            }
            else
            {
                int maxItems = Math.Min(guild.Vault.Items.Count, (int)((bodyH - 36f) / 30f));
                for (int i = 0; i < maxItems; i++)
                {
                    var it = guild.Vault.Items[i];
                    string itemLabel = it.Name + " x" + it.Qty;
                    bodyStyle.normal.textColor = NativeUiTheme.Ink;
                    GUI.Label(new Rect(itemsRect.x + 10f, iy, colW - 110f, 24f), itemLabel, NativeFonts.ForText(bodyStyle, itemLabel));
                    if (guild.CanManageVault && GUI.Button(new Rect(itemsRect.xMax - 92f, iy, 82f, 22f), "TAKE 1", actionBtnStyle))
                    {
                        game.SendGuild("withdrawItem", new JObject { ["itemId"] = it.ItemId, ["qty"] = 1 });
                        ShowStatus("Withdrew 1x " + it.Name + ".");
                    }
                    iy += 28f;
                }
            }

            // Right: Recent Vault Ledger
            Rect ledgerRect = new Rect(itemsRect.xMax + 12f, bodyY, colW, bodyH);
            DrawRect(ledgerRect, NativeUiTheme.SurfaceCard);
            DrawBorder(ledgerRect, NativeUiTheme.BorderSubtle, 1f);
            GUI.Label(new Rect(ledgerRect.x + 10f, ledgerRect.y + 8f, colW - 20f, 20f), "RECENT LEDGER", sectionStyle);

            float ly = ledgerRect.y + 32f;
            if (guild.Vault.Ledger.Count == 0)
            {
                dimStyle.normal.textColor = NativeUiTheme.InkDim;
                GUI.Label(new Rect(ledgerRect.x + 10f, ly, colW - 20f, 24f), "No vault transactions recorded.", dimStyle);
            }
            else
            {
                int maxRows = Math.Min(guild.Vault.Ledger.Count, (int)((bodyH - 36f) / 22f));
                for (int i = 0; i < maxRows; i++)
                {
                    var entry = guild.Vault.Ledger[guild.Vault.Ledger.Count - 1 - i];
                    string desc = entry.Callsign + " " + entry.Action
                        + (entry.Amount > 0 ? " " + entry.Amount.ToString("N0", CultureInfo.InvariantCulture) + " cr"
                            : !string.IsNullOrEmpty(entry.ItemName) ? " " + entry.Qty + "x " + entry.ItemName : "");
                    dimStyle.normal.textColor = NativeUiTheme.InkDim;
                    GUI.Label(new Rect(ledgerRect.x + 10f, ly, colW - 20f, 20f), desc, NativeFonts.ForText(dimStyle, desc));
                    ly += 22f;
                }
            }
        }

        // ────────────────────────────────────────────────────────────────────────
        // TAB 4: CONTRACTS (NPC Faction Contracts, Hauling Jobs, Player Bounties)
        // ────────────────────────────────────────────────────────────────────────
        void DrawContractsTab(Game game, Rect area, long nowMs)
        {
            JObject root = game.ContractsBoard;
            JObject board = root?["board"] as JObject ?? root;

            var npcContracts = board?["npcContracts"] as JArray;
            var myNpcContracts = board?["myNpcContracts"] as JArray;
            var haulingContracts = board?["haulingContracts"] as JArray;
            var bounties = board?["bounties"] as JArray;

            // Top sub-tabs + Refresh
            float subW = (area.width - 110f - 12f) / 3f;
            int npcCount = npcContracts != null ? npcContracts.Count : 0;
            int haulCount = haulingContracts != null ? haulingContracts.Count : 0;
            int bountyCount = bounties != null ? bounties.Count : 0;

            if (GUI.Button(new Rect(area.x, area.y, subW, 28f), "FACTION (" + npcCount + ")",
                contractsSubTab == ContractsSubTab.Faction ? tabActiveStyle : tabBtnStyle))
                contractsSubTab = ContractsSubTab.Faction;
            if (GUI.Button(new Rect(area.x + subW + 6f, area.y, subW, 28f), "HAULING (" + haulCount + ")",
                contractsSubTab == ContractsSubTab.Hauling ? tabActiveStyle : tabBtnStyle))
                contractsSubTab = ContractsSubTab.Hauling;
            if (GUI.Button(new Rect(area.x + (subW + 6f) * 2f, area.y, subW, 28f), "BOUNTIES (" + bountyCount + ")",
                contractsSubTab == ContractsSubTab.Bounties ? tabActiveStyle : tabBtnStyle))
                contractsSubTab = ContractsSubTab.Bounties;

            if (GUI.Button(new Rect(area.xMax - 98f, area.y, 98f, 28f), "REFRESH", actionBtnStyle))
            {
                game.SendContract("snapshot");
                ShowStatus("Requested latest Contract Board.");
            }

            Rect body = new Rect(area.x, area.y + 36f, area.width, area.height - 36f);
            switch (contractsSubTab)
            {
                case ContractsSubTab.Faction:
                    DrawNpcContractsView(game, board, npcContracts, myNpcContracts, body, nowMs);
                    break;
                case ContractsSubTab.Hauling:
                    DrawHaulingContractsView(game, haulingContracts, body);
                    break;
                case ContractsSubTab.Bounties:
                    DrawBountiesView(game, bounties, body);
                    break;
            }
        }

        void DrawNpcContractsView(Game game, JObject board, JArray available, JArray mine, Rect area, long nowMs)
        {
            // Rotation timer strip
            Rect strip = new Rect(area.x, area.y, area.width, 30f);
            DrawRect(strip, NativeUiTheme.SurfaceMid);
            DrawBorder(strip, NativeUiTheme.BorderSubtle, 1f);
            long nextRefresh = NumLong(board, "nextNpcRefreshAt");
            string refreshText = nextRefresh > 0 ? FormatResetCountdown(nextRefresh - nowMs) : "--:--";
            int activeMine = mine != null ? mine.Count : 0;
            bodyStyle.normal.textColor = NativeUiTheme.Ink;
            GUI.Label(new Rect(strip.x + 12f, strip.y, strip.width - 24f, strip.height),
                "Active Faction Contracts: " + activeMine + " / 6    |    Board Rotation: " + refreshText, bodyStyle);

            Rect scrollArea = new Rect(area.x, strip.yMax + 8f, area.width, area.yMax - strip.yMax - 8f);
            float viewW = scrollArea.width - 18f;

            // Index player's accepted contracts by contractId/templateId
            var myById = new Dictionary<string, JObject>(StringComparer.Ordinal);
            if (mine != null)
            {
                for (int i = 0; i < mine.Count; i++)
                {
                    if (mine[i] is JObject mo)
                    {
                        string cid = Str(mo, "contractId", Str(mo, "id"));
                        if (!string.IsNullOrEmpty(cid)) myById[cid] = mo;
                        string tid = Str(mo, "templateId");
                        if (!string.IsNullOrEmpty(tid) && !myById.ContainsKey(tid)) myById[tid] = mo;
                    }
                }
            }

            int availCount = available != null ? available.Count : 0;
            float totalH = Math.Max(scrollArea.height, (activeMine > 0 ? 30f + activeMine * 82f + 16f : 0f) + 30f + Math.Max(1, availCount) * 82f + 16f);
            contractsScroll = GUI.BeginScrollView(scrollArea, contractsScroll, new Rect(0f, 0f, viewW, totalH));
            float cy = 0f;

            if (mine != null && mine.Count > 0)
            {
                GUI.Label(new Rect(0f, cy, viewW, 22f), "YOUR ACTIVE CONTRACTS (" + mine.Count + ")", sectionStyle);
                cy += 26f;
                for (int i = 0; i < mine.Count; i++)
                {
                    if (mine[i] is JObject mo)
                    {
                        DrawNpcContractCard(game, mo, true, new Rect(0f, cy, viewW, 74f));
                        cy += 80f;
                    }
                }
                cy += 10f;
            }

            GUI.Label(new Rect(0f, cy, viewW, 22f), "HUB FACTION BOARD (" + availCount + ")", sectionStyle);
            cy += 26f;
            if (available == null || available.Count == 0)
            {
                DrawEmptyCard(new Rect(0f, cy, viewW, 56f), "No faction contracts loaded yet. Click REFRESH to sync with the Hub Contract Board.");
            }
            else
            {
                for (int i = 0; i < available.Count; i++)
                {
                    if (available[i] is JObject co)
                    {
                        string cid = Str(co, "id", Str(co, "contractId", Str(co, "templateId")));
                        bool already = !string.IsNullOrEmpty(cid) && myById.ContainsKey(cid);
                        DrawNpcContractCard(game, already ? myById[cid] : co, already, new Rect(0f, cy, viewW, 74f));
                        cy += 80f;
                    }
                }
            }

            GUI.EndScrollView();
        }

        void DrawNpcContractCard(Game game, JObject c, bool accepted, Rect r)
        {
            string id = Str(c, "contractId", Str(c, "id", Str(c, "templateId")));
            string title = Str(c, "title", "Faction Contract");
            string desc = Str(c, "description", "");
            string faction = Str(c, "factionName", Str(c, "factionId", "Hub Faction"));
            string sector = Str(c, "sector", "hub").ToUpperInvariant();
            string status = Str(c, "status", accepted ? "active" : "open");
            int qty = Math.Max(1, NumInt(c, "qty", 1));
            int progress = Math.Max(0, NumInt(c, "progress", 0));

            JObject rewards = c["rewards"] as JObject;
            int rewCr = NumInt(rewards, "credits", NumInt(c, "rewardCredits", 0));
            int rewNova = NumInt(rewards, "novaTokens", 0);
            int rewRep = NumInt(rewards, "rep", 0);

            bool readyTurnIn = accepted && progress >= qty && !string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase);

            DrawRect(r, NativeUiTheme.SurfaceCard);
            DrawBorder(r, readyTurnIn ? NativeUiTheme.Gold : accepted ? NativeUiTheme.Secondary : NativeUiTheme.BorderSubtle, 1f);
            DrawRect(new Rect(r.x, r.y, 3f, r.height), readyTurnIn ? NativeUiTheme.Gold : accepted ? NativeUiTheme.Secondary : NativeUiTheme.Accent);

            float pad = 12f;
            float rightW = 112f;
            float leftW = r.width - pad * 2f - rightW - 10f;

            string head = title + "   [" + faction + " · " + sector + "]";
            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(r.x + pad, r.y + 6f, leftW, 18f), head, NativeFonts.ForText(titleStyle, head));

            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(r.x + pad, r.y + 24f, leftW, 16f), desc, NativeFonts.ForText(dimStyle, desc));

            if (accepted)
            {
                Rect bar = new Rect(r.x + pad, r.y + 46f, Mathf.Min(210f, leftW * 0.48f), 16f);
                DrawProgressBar(bar, Mathf.Clamp01((float)progress / qty), progress + " / " + qty);

                string rewLine = "+" + rewCr.ToString("N0", CultureInfo.InvariantCulture) + " cr"
                    + (rewNova > 0 ? " · +" + rewNova + "N" : "")
                    + (rewRep > 0 ? " · +" + rewRep + " Rep" : "");
                badgeStyle.normal.textColor = NativeUiTheme.Gold;
                GUI.Label(new Rect(bar.xMax + 8f, r.y + 46f, leftW - bar.width - 8f, 16f), rewLine, badgeStyle);
            }
            else
            {
                string rewLine = "Reward: +" + rewCr.ToString("N0", CultureInfo.InvariantCulture) + " cr"
                    + (rewNova > 0 ? "  ·  +" + rewNova + " Nova" : "")
                    + (rewRep > 0 ? "  ·  +" + rewRep + " Rep" : "");
                badgeStyle.normal.textColor = NativeUiTheme.Gold;
                GUI.Label(new Rect(r.x + pad, r.y + 46f, leftW, 16f), rewLine, badgeStyle);
            }

            Rect btn = new Rect(r.xMax - rightW - pad + 4f, r.y + 21f, rightW, 30f);
            if (!accepted)
            {
                if (GUI.Button(btn, "ACCEPT", accentBtnStyle))
                {
                    game.SendContract("accept", new JObject { ["id"] = id, ["contractId"] = id });
                    ShowStatus("Accepted contract: " + title);
                }
            }
            else if (readyTurnIn)
            {
                if (GUI.Button(btn, "TURN IN", accentBtnStyle))
                {
                    game.SendContract("complete", new JObject { ["id"] = id, ["contractId"] = id });
                    ShowStatus("Completing contract: " + title);
                }
            }
            else if (string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase))
            {
                DrawRect(btn, NativeUiTheme.WithAlpha(NativeUiTheme.Secondary, 0.14f));
                DrawBorder(btn, NativeUiTheme.Secondary, 1f);
                badgeStyle.normal.textColor = NativeUiTheme.Secondary;
                GUI.Label(btn, "COMPLETED", badgeStyle);
            }
            else
            {
                if (GUI.Button(btn, "ABANDON", dangerBtnStyle))
                {
                    game.SendContract("abandon", new JObject { ["id"] = id, ["contractId"] = id });
                    ShowStatus("Abandoned contract: " + title);
                }
            }
        }

        void DrawHaulingContractsView(Game game, JArray hauling, Rect area)
        {
            float viewW = area.width - 18f;
            int count = hauling != null ? hauling.Count : 0;
            float totalH = Math.Max(area.height, 30f + Math.Max(1, count) * 76f + 16f);

            contractsScroll = GUI.BeginScrollView(area, contractsScroll, new Rect(0f, 0f, viewW, totalH));
            float cy = 0f;
            GUI.Label(new Rect(0f, cy, viewW, 22f), "PLAYER HAULING JOBS (" + count + ")", sectionStyle);
            cy += 26f;

            if (hauling == null || hauling.Count == 0)
            {
                DrawEmptyCard(new Rect(0f, cy, viewW, 60f), "No player hauling jobs posted right now. Pilots can post ore/cargo delivery jobs with escrowed rewards.");
            }
            else
            {
                for (int i = 0; i < hauling.Count; i++)
                {
                    if (!(hauling[i] is JObject h)) continue;
                    string id = Str(h, "id");
                    string item = Str(h, "item", "cargo");
                    int qty = NumInt(h, "qty", 1);
                    int reward = NumInt(h, "rewardCredits", 0);
                    string poster = Str(h, "posterName", Str(h, "posterId", "Pilot"));
                    string posterId = Str(h, "posterId");
                    string acceptedBy = Str(h, "acceptedBy");
                    string status = Str(h, "status", "open");
                    long remMs = NumLong(h, "remainingMs");

                    Rect card = new Rect(0f, cy, viewW, 68f);
                    DrawRect(card, NativeUiTheme.SurfaceCard);
                    DrawBorder(card, NativeUiTheme.BorderSubtle, 1f);
                    DrawRect(new Rect(card.x, card.y, 3f, card.height), NativeUiTheme.Secondary);

                    string head = "Haul " + qty + "x " + item.ToUpperInvariant() + "   ·   " + reward.ToString("N0", CultureInfo.InvariantCulture) + " cr";
                    titleStyle.normal.textColor = NativeUiTheme.InkBright;
                    GUI.Label(new Rect(card.x + 12f, card.y + 8f, card.width - 140f, 20f), head, NativeFonts.ForText(titleStyle, head));

                    string sub = "Posted by " + poster + "  ·  Status: " + status.ToUpperInvariant()
                        + (remMs > 0 ? "  ·  Expires: " + FormatResetCountdown(remMs) : "");
                    dimStyle.normal.textColor = NativeUiTheme.InkDim;
                    GUI.Label(new Rect(card.x + 12f, card.y + 32f, card.width - 140f, 20f), sub, NativeFonts.ForText(dimStyle, sub));

                    Rect btn = new Rect(card.xMax - 114f, card.y + 19f, 102f, 30f);
                    bool isPoster = string.Equals(posterId, game.PilotId, StringComparison.OrdinalIgnoreCase);
                    bool isCarrier = string.Equals(acceptedBy, game.PilotId, StringComparison.OrdinalIgnoreCase);
                    if (status == "open" && !isPoster)
                    {
                        if (GUI.Button(btn, "ACCEPT", accentBtnStyle))
                        {
                            game.SendContract("accept", new JObject { ["id"] = id, ["contractId"] = id, ["kind"] = "hauling" });
                            ShowStatus("Accepted hauling job for " + qty + "x " + item + ".");
                        }
                    }
                    else if (status == "accepted" && isCarrier)
                    {
                        if (GUI.Button(btn, "DELIVER", accentBtnStyle))
                        {
                            game.SendContract("complete", new JObject { ["id"] = id, ["contractId"] = id, ["kind"] = "hauling" });
                            ShowStatus("Delivering hauling contract...");
                        }
                    }
                    else if (status == "open" && isPoster)
                    {
                        if (GUI.Button(btn, "CANCEL", dangerBtnStyle))
                        {
                            game.SendContract("cancel", new JObject { ["id"] = id, ["contractId"] = id, ["kind"] = "hauling" });
                            ShowStatus("Cancelled hauling job.");
                        }
                    }
                    else
                    {
                        DrawRect(btn, NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceHi, 0.7f));
                        DrawBorder(btn, NativeUiTheme.BorderSubtle, 1f);
                        badgeStyle.normal.textColor = NativeUiTheme.InkDim;
                        GUI.Label(btn, status.ToUpperInvariant(), badgeStyle);
                    }
                    cy += 74f;
                }
            }
            GUI.EndScrollView();
        }

        void DrawBountiesView(Game game, JArray bounties, Rect area)
        {
            // Top "Post Bounty" quick form
            Rect form = new Rect(area.x, area.y, area.width, 86f);
            DrawRect(form, NativeUiTheme.SurfaceCard);
            DrawBorder(form, NativeUiTheme.Danger, 1f);
            DrawRect(new Rect(form.x, form.y, 4f, form.height), NativeUiTheme.Danger);

            GUI.Label(new Rect(form.x + 14f, form.y + 6f, form.width - 28f, 20f), "POST PLAYER BOUNTY (ESCROWED CREDITS)", sectionStyle);

            float fy = form.y + 30f;
            float col1 = 190f;
            float col2 = 120f;
            float btnW = 124f;
            float col3 = form.width - 28f - col1 - col2 - btnW - 24f;

            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(form.x + 14f, fy, col1, 16f), "Target Pilot ID / Callsign", dimStyle);
            GUI.Label(new Rect(form.x + 14f + col1 + 8f, fy, col2, 16f), "Reward (cr)", dimStyle);
            GUI.Label(new Rect(form.x + 14f + col1 + col2 + 16f, fy, col3, 16f), "Reason (optional)", dimStyle);

            fy += 18f;
            GUI.SetNextControlName("mmo_input_bounty_target");
            bountyTargetDraft = GUI.TextField(new Rect(form.x + 14f, fy, col1, 26f), bountyTargetDraft, 36, inputStyle);

            GUI.SetNextControlName("mmo_input_bounty_reward");
            bountyRewardDraft = GUI.TextField(new Rect(form.x + 14f + col1 + 8f, fy, col2, 26f), bountyRewardDraft, 10, inputStyle);

            GUI.SetNextControlName("mmo_input_bounty_reason");
            bountyReasonDraft = GUI.TextField(new Rect(form.x + 14f + col1 + col2 + 16f, fy, col3, 26f), bountyReasonDraft, 80, inputStyle);

            if (GUI.Button(new Rect(form.xMax - btnW - 12f, fy, btnW, 26f), "POST BOUNTY", accentBtnStyle))
            {
                string tgt = (bountyTargetDraft ?? "").Trim();
                if (string.IsNullOrEmpty(tgt))
                {
                    ShowStatus("Enter a target pilot ID or callsign.");
                }
                else if (!int.TryParse(bountyRewardDraft, out int rew) || rew < 100)
                {
                    ShowStatus("Enter a valid bounty reward (at least 100 cr).");
                }
                else
                {
                    game.SendContract("postBounty", new JObject
                    {
                        ["targetPilotId"] = tgt,
                        ["targetName"] = tgt,
                        ["rewardCredits"] = rew,
                        ["reason"] = (bountyReasonDraft ?? "").Trim(),
                    });
                    bountyTargetDraft = "";
                    bountyReasonDraft = "";
                    ShowStatus("Posted " + rew.ToString("N0", CultureInfo.InvariantCulture) + " cr bounty on " + tgt + ".");
                }
            }

            Rect listArea = new Rect(area.x, form.yMax + 10f, area.width, area.yMax - form.yMax - 10f);
            float viewW = listArea.width - 18f;
            int count = bounties != null ? bounties.Count : 0;
            float totalH = Math.Max(listArea.height, 28f + Math.Max(1, count) * 70f + 12f);

            contractsScroll = GUI.BeginScrollView(listArea, contractsScroll, new Rect(0f, 0f, viewW, totalH));
            float cy = 0f;
            GUI.Label(new Rect(0f, cy, viewW, 22f), "ACTIVE BOUNTY BOARD (" + count + ")", sectionStyle);
            cy += 26f;

            if (bounties == null || bounties.Count == 0)
            {
                DrawEmptyCard(new Rect(0f, cy, viewW, 56f), "No active player bounties. Use the form above to place an escrowed bounty.");
            }
            else
            {
                for (int i = 0; i < bounties.Count; i++)
                {
                    if (!(bounties[i] is JObject b)) continue;
                    string id = Str(b, "id");
                    string targetName = Str(b, "targetName", Str(b, "targetPilotId", "Wanted Pilot"));
                    string posterId = Str(b, "posterId");
                    string posterName = Str(b, "posterName", posterId);
                    string reason = Str(b, "reason", "Wanted dead or disabled");
                    string status = Str(b, "status", "open");
                    int reward = NumInt(b, "rewardCredits", 0);

                    Rect card = new Rect(0f, cy, viewW, 62f);
                    DrawRect(card, NativeUiTheme.SurfaceCard);
                    DrawBorder(card, NativeUiTheme.Danger, 1f);
                    DrawRect(new Rect(card.x, card.y, 3f, card.height), NativeUiTheme.Danger);

                    string head = "WANTED: " + targetName + "   ·   " + reward.ToString("N0", CultureInfo.InvariantCulture) + " cr";
                    titleStyle.normal.textColor = NativeUiTheme.Gold;
                    GUI.Label(new Rect(card.x + 12f, card.y + 6f, card.width - 130f, 20f), head, NativeFonts.ForText(titleStyle, head));

                    string sub = "Posted by " + posterName + (string.IsNullOrEmpty(reason) ? "" : "  ·  \"" + reason + "\"");
                    dimStyle.normal.textColor = NativeUiTheme.InkDim;
                    GUI.Label(new Rect(card.x + 12f, card.y + 30f, card.width - 130f, 20f), sub, NativeFonts.ForText(dimStyle, sub));

                    Rect btn = new Rect(card.xMax - 104f, card.y + 17f, 92f, 28f);
                    if (status == "open" && string.Equals(posterId, game.PilotId, StringComparison.OrdinalIgnoreCase))
                    {
                        if (GUI.Button(btn, "CANCEL", dangerBtnStyle))
                        {
                            game.SendContract("cancel", new JObject { ["id"] = id, ["bountyId"] = id, ["kind"] = "bounty" });
                            ShowStatus("Cancelled bounty on " + targetName + ".");
                        }
                    }
                    else
                    {
                        DrawRect(btn, NativeUiTheme.WithAlpha(NativeUiTheme.Danger, 0.14f));
                        DrawBorder(btn, NativeUiTheme.Danger, 1f);
                        badgeStyle.normal.textColor = NativeUiTheme.Danger;
                        GUI.Label(btn, status.ToUpperInvariant(), badgeStyle);
                    }
                    cy += 68f;
                }
            }
            GUI.EndScrollView();
        }

        // ────────────────────────────────────────────────────────────────────────
        // TAB 5: ROLES & T2 (Tier-2 Specialized Hulls + Co-op Support Modules)
        // ────────────────────────────────────────────────────────────────────────
        sealed class T2HullSpec
        {
            public string Id, Name, Role, Blurb, Perks, Recipe;
            public int Hp, Sh, Spd, Cargo, Energy;
            public float Turn;
        }

        sealed class SupportModSpec
        {
            public string Id, Name, Role, Kind, Target, Effect, Recipe;
            public int Range, EnergyPerSec;
        }

        static readonly T2HullSpec[] FallbackT2Hulls =
        {
            new T2HullSpec
            {
                Id = "valkyrie_logi", Name = "Valkyrie Logi", Role = "LOGISTICS",
                Blurb = "Dedicated fleet logistics cruiser. Projects long-range shield and hull nanite beams.",
                Hp = 1050, Sh = 820, Spd = 68, Turn = 2.05f, Cargo = 110, Energy = 140,
                Perks = "+35% Shield Transfer · +35% Hull Repair · +30% Support Range · -20% Support Energy",
                Recipe = "18,500 cr · Eng Lv 35 · 60 Plate, 32 Lens, 24 Circuitry, 4 Lattice, 2 Core",
            },
            new T2HullSpec
            {
                Id = "spectre_recon", Name = "Spectre Recon", Role = "RECON",
                Blurb = "Electronic warfare hunter. Amplifies fleet focus-fire with enhanced Target Painters.",
                Hp = 620, Sh = 440, Spd = 96, Turn = 3.15f, Cargo = 70, Energy = 125,
                Perks = "+25% Target Painter · +40% Lock Speed · +35% Cloak Duration · -30% Signature",
                Recipe = "17,500 cr · Eng Lv 35 · 40 Plate, 36 Lens, 30 Circuitry, 4 Lattice, 2 Core",
            },
            new T2HullSpec
            {
                Id = "titan_barge", Name = "Titan Barge", Role = "INDUSTRIAL",
                Blurb = "Heavy fleet industrial flagship. Expands ore holds and broadcasts Fleet Mining Links.",
                Hp = 1450, Sh = 680, Spd = 52, Turn = 1.45f, Cargo = 360, Energy = 130,
                Perks = "+35% Mining Yield · +25% Fishing Yield · +80m Aura Radius · +50% Cargo Bonus",
                Recipe = "16,000 cr · Eng Lv 30 · 90 Plate, 24 Lens, 16 Charge, 3 Lattice, 1 Core",
            },
        };

        static readonly SupportModSpec[] FallbackSupportMods =
        {
            new SupportModSpec
            {
                Id = "shield_transfer", Name = "Shield Transfer (Logistics Shield Beam)", Role = "LOGISTICS",
                Kind = "BEAM", Target = "ALLY", Range = 260, EnergyPerSec = 18,
                Effect = "Channels +48 shield/s into a friendly hull.",
                Recipe = "4,200 cr · Eng Lv 20 · 16 Lens, 12 Circuitry, 8 Qubite",
            },
            new SupportModSpec
            {
                Id = "hull_nanite_beam", Name = "Hull Nanite Beam (Logistics Repair)", Role = "LOGISTICS",
                Kind = "BEAM", Target = "ALLY", Range = 240, EnergyPerSec = 20,
                Effect = "Streams repair nanites restoring +42 hull/s to an allied ship.",
                Recipe = "4,500 cr · Eng Lv 22 · 20 Plate, 14 Circuitry, 8 Qubite",
            },
            new SupportModSpec
            {
                Id = "target_painter", Name = "Target Painter", Role = "RECON",
                Kind = "BEAM", Target = "ENEMY", Range = 340, EnergyPerSec = 12,
                Effect = "Paints a hostile target for 6s, increasing all incoming fleet damage by +20%.",
                Recipe = "3,800 cr · Eng Lv 20 · 18 Lens, 16 Circuitry, 12 Pyrene",
            },
            new SupportModSpec
            {
                Id = "fleet_mining_link", Name = "Fleet Mining Link", Role = "INDUSTRIAL",
                Kind = "AURA", Target = "ALLY FLEET", Range = 300, EnergyPerSec = 8,
                Effect = "Broadcasts a +20% mining & fishing yield aura to nearby fleet allies.",
                Recipe = "4,000 cr · Eng Lv 18 · 18 Plate, 12 Lens, 10 Circuitry, 10 Pyrene",
            },
        };

        void DrawRolesTab(Game game, Rect area)
        {
            Rect strip = new Rect(area.x, area.y, area.width, 32f);
            DrawRect(strip, NativeUiTheme.SurfaceMid);
            DrawBorder(strip, NativeUiTheme.BorderSubtle, 1f);
            bodyStyle.normal.textColor = NativeUiTheme.Ink;
            GUI.Label(new Rect(strip.x + 12f, strip.y, strip.width - 116f, strip.height),
                "Co-op Fleet Roles: Logistics · Recon · Industrial  —  Tier-2 Hulls & Support Modules", bodyStyle);
            if (GUI.Button(new Rect(strip.xMax - 98f, strip.y + 4f, 88f, 24f), "REFRESH", actionBtnStyle))
            {
                game.SendRolesRequest();
                ShowStatus("Synced T2 Roles & Support Module catalog.");
            }

            Rect scrollArea = new Rect(area.x, strip.yMax + 8f, area.width, area.yMax - strip.yMax - 8f);
            float viewW = scrollArea.width - 18f;

            var hulls = ParseT2Hulls(game.RolesCatalog);
            var mods = ParseSupportMods(game.RolesCatalog);
            float totalH = 28f + hulls.Count * 116f + 36f + mods.Count * 86f + 16f;

            rolesScroll = GUI.BeginScrollView(scrollArea, rolesScroll, new Rect(0f, 0f, viewW, totalH));
            float cy = 0f;

            GUI.Label(new Rect(0f, cy, viewW, 22f), "TIER-2 SPECIALIZED HULLS (" + hulls.Count + ")", sectionStyle);
            cy += 26f;

            for (int i = 0; i < hulls.Count; i++)
            {
                var h = hulls[i];
                Color roleColor = RoleAccentColor(h.Role);
                Rect card = new Rect(0f, cy, viewW, 108f);
                DrawRect(card, NativeUiTheme.SurfaceCard);
                DrawBorder(card, NativeUiTheme.WithAlpha(roleColor, 0.75f), 1f);
                DrawRect(new Rect(card.x, card.y, 4f, card.height), roleColor);

                // Header + role pill
                titleStyle.normal.textColor = NativeUiTheme.InkBright;
                GUI.Label(new Rect(card.x + 14f, card.y + 6f, card.width - 160f, 20f),
                    h.Name + "   [TIER 2]", titleStyle);

                Rect pill = new Rect(card.xMax - 122f, card.y + 6f, 110f, 20f);
                DrawRect(pill, NativeUiTheme.WithAlpha(roleColor, 0.18f));
                DrawBorder(pill, roleColor, 1f);
                badgeStyle.normal.textColor = roleColor;
                GUI.Label(pill, h.Role, badgeStyle);

                dimStyle.normal.textColor = NativeUiTheme.Ink;
                GUI.Label(new Rect(card.x + 14f, card.y + 27f, card.width - 28f, 18f), h.Blurb, dimStyle);

                string statsLine = "HP " + h.Hp + "   ·   SH " + h.Sh + "   ·   SPD " + h.Spd
                    + "   ·   TURN " + h.Turn.ToString("0.00", CultureInfo.InvariantCulture)
                    + "   ·   CARGO " + h.Cargo + "   ·   ENG " + h.Energy;
                badgeStyle.normal.textColor = NativeUiTheme.Secondary;
                GUI.Label(new Rect(card.x + 14f, card.y + 47f, card.width - 28f, 18f), statsLine, bodyStyle);

                dimStyle.normal.textColor = roleColor;
                GUI.Label(new Rect(card.x + 14f, card.y + 66f, card.width - 28f, 18f), "Perks: " + h.Perks, dimStyle);

                dimStyle.normal.textColor = NativeUiTheme.Gold;
                GUI.Label(new Rect(card.x + 14f, card.y + 84f, card.width - 28f, 18f), "Craft: " + h.Recipe, dimStyle);

                cy += 116f;
            }

            cy += 8f;
            GUI.Label(new Rect(0f, cy, viewW, 22f), "CO-OP SUPPORT MODULES (" + mods.Count + ")", sectionStyle);
            cy += 26f;

            for (int i = 0; i < mods.Count; i++)
            {
                var m = mods[i];
                Color roleColor = RoleAccentColor(m.Role);
                Rect card = new Rect(0f, cy, viewW, 78f);
                DrawRect(card, NativeUiTheme.SurfaceCard);
                DrawBorder(card, NativeUiTheme.BorderSubtle, 1f);
                DrawRect(new Rect(card.x, card.y, 4f, card.height), roleColor);

                titleStyle.normal.textColor = NativeUiTheme.InkBright;
                GUI.Label(new Rect(card.x + 14f, card.y + 6f, card.width - 210f, 20f), m.Name, titleStyle);

                Rect tagPill = new Rect(card.xMax - 196f, card.y + 6f, 184f, 20f);
                DrawRect(tagPill, NativeUiTheme.WithAlpha(roleColor, 0.16f));
                DrawBorder(tagPill, roleColor, 1f);
                badgeStyle.normal.textColor = roleColor;
                GUI.Label(tagPill, m.Role + " · " + m.Kind + " (" + m.Target + ")", badgeStyle);

                bodyStyle.normal.textColor = NativeUiTheme.Ink;
                GUI.Label(new Rect(card.x + 14f, card.y + 28f, card.width - 28f, 18f),
                    m.Effect + "   [Range " + m.Range + "m · " + m.EnergyPerSec + " E/s]", bodyStyle);

                dimStyle.normal.textColor = NativeUiTheme.Gold;
                GUI.Label(new Rect(card.x + 14f, card.y + 50f, card.width - 28f, 18f), "Craft: " + m.Recipe, dimStyle);

                cy += 84f;
            }

            GUI.EndScrollView();
        }

        static List<T2HullSpec> ParseT2Hulls(JObject catalog)
        {
            var token = catalog?["t2Hulls"] ?? catalog?["hulls"];
            if (token == null) return new List<T2HullSpec>(FallbackT2Hulls);

            var list = new List<T2HullSpec>();
            if (token is JObject obj)
            {
                foreach (var prop in obj.Properties())
                    if (prop.Value is JObject h) list.Add(BuildHullSpec(prop.Name, h));
            }
            else if (token is JArray arr)
            {
                for (int i = 0; i < arr.Count; i++)
                    if (arr[i] is JObject h) list.Add(BuildHullSpec(Str(h, "id"), h));
            }
            return list.Count > 0 ? list : new List<T2HullSpec>(FallbackT2Hulls);
        }

        static T2HullSpec BuildHullSpec(string key, JObject h)
        {
            var st = h["stats"] as JObject;
            var bonuses = h["roleBonuses"] as JObject;
            var rec = h["recipe"] as JObject;
            return new T2HullSpec
            {
                Id = Str(h, "id", key),
                Name = Str(h, "name", key),
                Role = Str(h, "role", "general").ToUpperInvariant(),
                Blurb = Str(h, "blurb", ""),
                Hp = NumInt(st, "hp", 800),
                Sh = NumInt(st, "sh", 500),
                Spd = NumInt(st, "spd", 70),
                Turn = (float)NumDouble(st, "turn", 2.0),
                Cargo = NumInt(st, "cargo", 100),
                Energy = NumInt(st, "energy", 120),
                Perks = FormatBonuses(bonuses),
                Recipe = FormatRecipe(rec),
            };
        }

        static List<SupportModSpec> ParseSupportMods(JObject catalog)
        {
            var token = catalog?["supportModules"] ?? catalog?["modules"];
            if (token == null) return new List<SupportModSpec>(FallbackSupportMods);

            var list = new List<SupportModSpec>();
            if (token is JObject obj)
            {
                foreach (var prop in obj.Properties())
                    if (prop.Value is JObject m) list.Add(BuildModSpec(prop.Name, m));
            }
            else if (token is JArray arr)
            {
                for (int i = 0; i < arr.Count; i++)
                    if (arr[i] is JObject m) list.Add(BuildModSpec(Str(m, "id"), m));
            }
            return list.Count > 0 ? list : new List<SupportModSpec>(FallbackSupportMods);
        }

        static SupportModSpec BuildModSpec(string key, JObject m)
        {
            return new SupportModSpec
            {
                Id = Str(m, "id", key),
                Name = Str(m, "name", key),
                Role = Str(m, "role", "support").ToUpperInvariant(),
                Kind = Str(m, "kind", "beam").ToUpperInvariant(),
                Target = Str(m, "targetTeam", "ally").ToUpperInvariant(),
                Range = NumInt(m, "range", 250),
                EnergyPerSec = NumInt(m, "energyPerSec", 15),
                Effect = Str(m, "blurb", "Fleet co-op support module."),
                Recipe = FormatRecipe(m["recipe"] as JObject),
            };
        }

        static string FormatBonuses(JObject b)
        {
            if (b == null) return "Specialized fleet bonuses";
            var parts = new List<string>();
            foreach (var p in b.Properties())
            {
                double val = p.Value.Type == JTokenType.Float || p.Value.Type == JTokenType.Integer ? (double)p.Value : 0;
                parts.Add(p.Name + ": " + val.ToString("0.##", CultureInfo.InvariantCulture));
            }
            return parts.Count > 0 ? string.Join(" · ", parts) : "Specialized fleet bonuses";
        }

        static string FormatRecipe(JObject r)
        {
            if (r == null) return "Station Engineering";
            int cr = NumInt(r, "credits", 0);
            int eng = NumInt(r, "engLevel", 0);
            var parts = new List<string>();
            if (cr > 0) parts.Add(cr.ToString("N0", CultureInfo.InvariantCulture) + " cr");
            if (eng > 0) parts.Add("Eng Lv " + eng);
            if (r["materials"] is JObject mats)
            {
                var matParts = new List<string>();
                foreach (var p in mats.Properties())
                    matParts.Add(p.Value + " " + p.Name);
                if (matParts.Count > 0) parts.Add(string.Join(", ", matParts));
            }
            return string.Join(" · ", parts);
        }

        static Color RoleAccentColor(string role)
        {
            if (string.Equals(role, "LOGISTICS", StringComparison.OrdinalIgnoreCase)) return NativeUiTheme.Secondary;
            if (string.Equals(role, "RECON", StringComparison.OrdinalIgnoreCase)) return NativeUiTheme.Accent;
            if (string.Equals(role, "INDUSTRIAL", StringComparison.OrdinalIgnoreCase)) return NativeUiTheme.Gold;
            return NativeUiTheme.AccentSoft;
        }

        // ────────────────────────────────────────────────────────────────────────
        // TAB 6: HUB SOCIAL (Multi-Channel Chat, Pilot Inspect, Direct Trade)
        // ────────────────────────────────────────────────────────────────────────
        void DrawHubSocialTab(Game game, Rect area)
        {
            float leftW = Mathf.Floor(area.width * 0.50f) - 6f;
            float rightW = area.width - leftW - 12f;

            // Left column: Multi-Channel Chat
            Rect chatCol = new Rect(area.x, area.y, leftW, area.height);
            DrawHubMultiChat(game, chatCol);

            // Right column: Pilot Inspect (top) + Active Direct Trade (bottom)
            float inspectH = Mathf.Floor(area.height * 0.49f) - 4f;
            float tradeH = area.height - inspectH - 8f;
            DrawPilotInspectCard(game, new Rect(chatCol.xMax + 12f, area.y, rightW, inspectH));
            DrawDirectTradePanel(game, new Rect(chatCol.xMax + 12f, area.y + inspectH + 8f, rightW, tradeH));
        }

        void DrawHubMultiChat(Game game, Rect area)
        {
            DrawRect(area, NativeUiTheme.SurfaceCard);
            DrawBorder(area, NativeUiTheme.BorderSubtle, 1f);

            float pad = 10f;
            float y = area.y + 8f;
            float iw = area.width - pad * 2f;

            GUI.Label(new Rect(area.x + pad, y, iw, 20f), "MULTI-CHANNEL HUB CHAT", sectionStyle);
            y += 24f;

            // Channel tabs: Global, Sector, Guild, Trade
            float chW = (iw - 12f) / SocialChannels.Length;
            for (int i = 0; i < SocialChannels.Length; i++)
            {
                string label = SocialChannels[i].ToUpperInvariant();
                if (GUI.Button(new Rect(area.x + pad + i * (chW + 4f), y, chW, 24f), label,
                    activeChatChannelIndex == i ? tabActiveStyle : tabBtnStyle))
                    activeChatChannelIndex = i;
            }
            y += 30f;

            string activeCh = SocialChannels[activeChatChannelIndex];
            Rect feedRect = new Rect(area.x + pad, y, iw, area.yMax - y - 42f);
            DrawRect(feedRect, NativeUiTheme.InputBg);
            DrawBorder(feedRect, NativeUiTheme.BorderSubtle, 1f);

            var filtered = new List<JObject>();
            for (int i = 0; i < game.MmoChatLog.Count; i++)
            {
                var msg = game.MmoChatLog[i];
                string ch = Str(msg, "channel", "global").ToLowerInvariant();
                if (ch == activeCh) filtered.Add(msg);
            }

            float viewW = feedRect.width - 20f;
            float totalH = Math.Max(feedRect.height - 8f, filtered.Count * 22f + 10f);
            hubChatScroll = GUI.BeginScrollView(
                new Rect(feedRect.x + 4f, feedRect.y + 4f, feedRect.width - 8f, feedRect.height - 8f),
                hubChatScroll, new Rect(0f, 0f, viewW, totalH));

            if (filtered.Count == 0)
            {
                dimStyle.normal.textColor = NativeUiTheme.InkDim;
                GUI.Label(new Rect(6f, 6f, viewW - 12f, 24f),
                    "No messages in #" + activeCh + " yet.", dimStyle);
            }
            else
            {
                float cy = 4f;
                for (int i = 0; i < filtered.Count; i++)
                {
                    var msg = filtered[i];
                    string tag = Str(msg, "guildTag");
                    string sender = Str(msg, "senderName", Str(msg, "callsign", Str(msg, "senderId", "Pilot")));
                    string text = Str(msg, "text");
                    string line = (string.IsNullOrEmpty(tag) ? "" : "[" + tag + "] ") + sender + ": " + text;
                    bodyStyle.normal.textColor = activeCh == "trade" ? NativeUiTheme.Gold
                        : activeCh == "guild" ? NativeUiTheme.Secondary : NativeUiTheme.Ink;
                    GUI.Label(new Rect(6f, cy, viewW - 12f, 20f), line, NativeFonts.ForText(bodyStyle, line));
                    cy += 22f;
                }
            }
            GUI.EndScrollView();

            Rect inputBar = new Rect(area.x + pad, area.yMax - 34f, iw, 28f);
            GUI.SetNextControlName("mmo_input_hubchat");
            hubChatDraft = GUI.TextField(new Rect(inputBar.x, inputBar.y, iw - 80f, 26f), hubChatDraft, 240, inputStyle);

            bool submitEnter = Event.current != null
                && Event.current.type == EventType.KeyDown
                && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter)
                && GUI.GetNameOfFocusedControl() == "mmo_input_hubchat";

            if (submitEnter || GUI.Button(new Rect(inputBar.xMax - 74f, inputBar.y, 74f, 26f), "SEND", accentBtnStyle))
            {
                string clean = (hubChatDraft ?? "").Trim();
                if (clean.Length > 0)
                {
                    game.SendMmoChat(activeCh, clean);
                    hubChatDraft = "";
                    hubChatScroll.y = float.MaxValue;
                }
                if (submitEnter) Event.current.Use();
            }
        }

        void DrawPilotInspectCard(Game game, Rect area)
        {
            DrawRect(area, NativeUiTheme.SurfaceCard);
            DrawBorder(area, NativeUiTheme.BorderSubtle, 1f);

            float pad = 10f;
            float y = area.y + 8f;
            float iw = area.width - pad * 2f;

            GUI.Label(new Rect(area.x + pad, y, iw, 20f), "PILOT INSPECT", sectionStyle);
            y += 24f;

            GUI.SetNextControlName("mmo_input_inspect");
            inspectDraft = GUI.TextField(new Rect(area.x + pad, y, iw - 86f, 26f), inspectDraft, 36, inputStyle);
            if (GUI.Button(new Rect(area.xMax - pad - 80f, y, 80f, 26f), "INSPECT", accentBtnStyle))
            {
                string tgt = (inspectDraft ?? "").Trim();
                if (tgt.Length > 0)
                {
                    game.SendInspect(tgt);
                    ShowStatus("Inspecting pilot " + tgt + "...");
                }
            }
            y += 32f;

            JObject raw = game.InspectedPilot;
            JObject card = raw?["card"] as JObject ?? raw?["pilot"] as JObject ?? raw;
            if (card == null || (card["callsign"] == null && card["displayName"] == null))
            {
                dimStyle.normal.textColor = NativeUiTheme.InkDim;
                GUI.Label(new Rect(area.x + pad, y, iw, 40f),
                    "Enter a pilot callsign or ID above to inspect their ship loadout, skills, stats, and active boons.", dimStyle);
                return;
            }

            string disp = Str(card, "displayName", Str(card, "callsign", "Pilot"));
            string title = Str(card, "title", "Pilot");
            string sector = Str(card, "sector", "hub").ToUpperInvariant();
            string status = Str(card, "status", "online").ToUpperInvariant();
            string pid = Str(card, "pilotId", Str(card, "callsign"));

            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(area.x + pad, y, iw - 74f, 20f), disp + "  ·  " + title, NativeFonts.ForText(titleStyle, disp));
            if (!string.IsNullOrEmpty(pid) && GUI.Button(new Rect(area.xMax - pad - 68f, y - 1f, 68f, 22f), "TRADE", actionBtnStyle))
            {
                game.SendDirectTrade("propose", new JObject { ["targetPilotId"] = pid, ["toPilotId"] = pid });
                ShowStatus("Proposed direct trade with " + disp + ".");
            }
            y += 22f;

            var ship = card["ship"] as JObject;
            string hull = Str(ship, "hullId", "fighter").ToUpperInvariant();
            string role = Str(ship, "role", "general").ToUpperInvariant();
            int tier = NumInt(ship, "tier", 1);
            dimStyle.normal.textColor = NativeUiTheme.Secondary;
            GUI.Label(new Rect(area.x + pad, y, iw, 18f),
                "Sector: " + sector + " (" + status + ")   ·   Ship: " + hull + " (T" + tier + " " + role + ")", dimStyle);
            y += 20f;

            var skills = card["skills"] as JObject;
            int totalLv = NumInt(skills, "totalLevel", 6);
            string skLine = "Total Lv " + totalLv
                + "  |  Min " + NumInt(skills, "mining", 1)
                + " · Sal " + NumInt(skills, "salvage", 1)
                + " · Cmb " + NumInt(skills, "combat", 1)
                + " · Eng " + NumInt(skills, "engineering", 1)
                + " · Fsh " + NumInt(skills, "fishing", 1);
            bodyStyle.normal.textColor = NativeUiTheme.Ink;
            GUI.Label(new Rect(area.x + pad, y, iw, 18f), skLine, bodyStyle);
            y += 20f;

            var stats = card["stats"] as JObject;
            string stLine = "Kills: " + NumInt(stats, "kills", 0)
                + "  ·  Deaths: " + NumInt(stats, "deaths", 0)
                + "  ·  KDR: " + NumDouble(stats, "kdr", 0).ToString("0.00", CultureInfo.InvariantCulture)
                + "  ·  Hours: " + NumDouble(stats, "playHours", 0).ToString("0.0", CultureInfo.InvariantCulture);
            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(area.x + pad, y, iw, 18f), stLine, dimStyle);
        }

        void DrawDirectTradePanel(Game game, Rect area)
        {
            DrawRect(area, NativeUiTheme.SurfaceCard);
            DrawBorder(area, NativeUiTheme.BorderStrong, 1f);

            float pad = 10f;
            float y = area.y + 8f;
            float iw = area.width - pad * 2f;

            GUI.Label(new Rect(area.x + pad, y, iw, 20f), "DIRECT PILOT TRADE", sectionStyle);
            y += 24f;

            JObject raw = game.DirectTradeState;
            JObject trade = raw?["trade"] as JObject ?? raw;
            string status = Str(trade, "status");
            bool isOpen = trade != null && string.Equals(status, "open", StringComparison.OrdinalIgnoreCase);

            if (!isOpen)
            {
                if (!string.IsNullOrEmpty(status))
                {
                    badgeStyle.normal.textColor = status == "completed" ? NativeUiTheme.Secondary : NativeUiTheme.Gold;
                    GUI.Label(new Rect(area.x + pad, y, iw, 18f), "Last Trade: " + status.ToUpperInvariant(), badgeStyle);
                    y += 22f;
                }
                dimStyle.normal.textColor = NativeUiTheme.InkDim;
                GUI.Label(new Rect(area.x + pad, y, iw, 18f), "Propose atomic credit/item trade with a pilot:", dimStyle);
                y += 20f;

                GUI.SetNextControlName("mmo_input_trade_target");
                tradeTargetDraft = GUI.TextField(new Rect(area.x + pad, y, iw - 96f, 26f), tradeTargetDraft, 36, inputStyle);
                if (GUI.Button(new Rect(area.xMax - pad - 90f, y, 90f, 26f), "PROPOSE", accentBtnStyle))
                {
                    string tgt = (tradeTargetDraft ?? "").Trim();
                    if (tgt.Length > 0)
                    {
                        game.SendDirectTrade("propose", new JObject { ["targetPilotId"] = tgt, ["toPilotId"] = tgt });
                        tradeTargetDraft = "";
                        ShowStatus("Proposed direct trade with " + tgt + ".");
                    }
                }
                return;
            }

            string tradeId = Str(trade, "id");
            var pilots = trade["pilots"] as JArray;
            var sides = trade["sides"] as JObject;
            string pA = pilots != null && pilots.Count > 0 ? (string)pilots[0] : (game.PilotId ?? "You");
            string pB = pilots != null && pilots.Count > 1 ? (string)pilots[1] : "Partner";
            string selfId = string.Equals(pB, game.PilotId, StringComparison.OrdinalIgnoreCase) ? pB : pA;
            string otherId = selfId == pA ? pB : pA;

            var mySide = sides?[selfId] as JObject;
            var otherSide = sides?[otherId] as JObject;

            int myCr = NumInt(mySide?["offer"] as JObject, "credits", 0);
            int otherCr = NumInt(otherSide?["offer"] as JObject, "credits", 0);
            bool myLocked = Bool(mySide, "locked");
            bool myConfirmed = Bool(mySide, "confirmed");
            bool otherLocked = Bool(otherSide, "locked");
            bool otherConfirmed = Bool(otherSide, "confirmed");

            // Side-by-side summary
            float halfW = (iw - 8f) * 0.5f;
            Rect myBox = new Rect(area.x + pad, y, halfW, 56f);
            DrawRect(myBox, NativeUiTheme.SurfaceMid);
            DrawBorder(myBox, myLocked ? NativeUiTheme.Secondary : NativeUiTheme.BorderSubtle, 1f);
            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(myBox.x + 8f, myBox.y + 4f, myBox.width - 16f, 18f), "YOUR OFFER", titleStyle);
            bodyStyle.normal.textColor = NativeUiTheme.Gold;
            GUI.Label(new Rect(myBox.x + 8f, myBox.y + 22f, myBox.width - 16f, 16f),
                myCr.ToString("N0", CultureInfo.InvariantCulture) + " cr", bodyStyle);
            dimStyle.normal.textColor = myConfirmed ? NativeUiTheme.Secondary : myLocked ? NativeUiTheme.Gold : NativeUiTheme.InkDim;
            GUI.Label(new Rect(myBox.x + 8f, myBox.y + 38f, myBox.width - 16f, 16f),
                myConfirmed ? "CONFIRMED" : myLocked ? "LOCKED" : "UNLOCKED", dimStyle);

            Rect othBox = new Rect(myBox.xMax + 8f, y, halfW, 56f);
            DrawRect(othBox, NativeUiTheme.SurfaceMid);
            DrawBorder(othBox, otherLocked ? NativeUiTheme.Secondary : NativeUiTheme.BorderSubtle, 1f);
            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(othBox.x + 8f, othBox.y + 4f, othBox.width - 16f, 18f), otherId, titleStyle);
            bodyStyle.normal.textColor = NativeUiTheme.Gold;
            GUI.Label(new Rect(othBox.x + 8f, othBox.y + 22f, othBox.width - 16f, 16f),
                otherCr.ToString("N0", CultureInfo.InvariantCulture) + " cr", bodyStyle);
            dimStyle.normal.textColor = otherConfirmed ? NativeUiTheme.Secondary : otherLocked ? NativeUiTheme.Gold : NativeUiTheme.InkDim;
            GUI.Label(new Rect(othBox.x + 8f, othBox.y + 38f, othBox.width - 16f, 16f),
                otherConfirmed ? "CONFIRMED" : otherLocked ? "LOCKED" : "UNLOCKED", dimStyle);

            y += 62f;

            // Credit offer input + Set Offer
            GUI.SetNextControlName("mmo_input_trade_cr");
            tradeCreditsDraft = GUI.TextField(new Rect(area.x + pad, y, iw - 102f, 24f), tradeCreditsDraft, 10, inputStyle);
            if (GUI.Button(new Rect(area.xMax - pad - 96f, y, 96f, 24f), "SET CREDITS", actionBtnStyle))
            {
                if (int.TryParse(tradeCreditsDraft, out int cr) && cr >= 0)
                {
                    game.SendDirectTrade("offer", new JObject
                    {
                        ["tradeId"] = tradeId,
                        ["credits"] = cr,
                        ["offer"] = new JObject { ["credits"] = cr },
                    });
                    ShowStatus("Updated trade offer to " + cr.ToString("N0", CultureInfo.InvariantCulture) + " cr.");
                }
            }
            y += 30f;

            // Lock / Confirm / Cancel buttons
            float bW = (iw - 12f) / 3f;
            if (GUI.Button(new Rect(area.x + pad, y, bW, 26f), myLocked ? "UNLOCK" : "LOCK", actionBtnStyle))
            {
                game.SendDirectTrade("lock", new JObject { ["tradeId"] = tradeId });
                ShowStatus(myLocked ? "Unlocked trade offer." : "Locked trade offer.");
            }
            GUI.enabled = myLocked && otherLocked && !myConfirmed;
            if (GUI.Button(new Rect(area.x + pad + bW + 6f, y, bW, 26f), "CONFIRM",
                (myLocked && otherLocked && !myConfirmed) ? accentBtnStyle : actionBtnStyle))
            {
                game.SendDirectTrade("confirm", new JObject { ["tradeId"] = tradeId });
                ShowStatus("Confirmed trade!");
            }
            GUI.enabled = true;
            if (GUI.Button(new Rect(area.x + pad + (bW + 6f) * 2f, y, bW, 26f), "CANCEL", dangerBtnStyle))
            {
                game.SendDirectTrade("cancel", new JObject { ["tradeId"] = tradeId });
                ShowStatus("Cancelled direct trade.");
            }
        }

        // ────────────────────────────────────────────────────────────────────────
        // TAB 7: WARFRONT (WvW "The Crucible" — 2-Team Auto-Balanced PvPvE)
        // ────────────────────────────────────────────────────────────────────────
        static readonly (string Id, string Name, string TypeLabel, int Pts)[] FallbackCrucibleObjectives =
        {
            ("north_bastion", "North Bastion", "Keep", 15),
            ("central_spire", "Central Spire", "Grand Keep", 25),
            ("south_citadel", "South Citadel", "Keep", 15),
            ("alpha_refinery", "Alpha Refinery", "Supply Depot", 8),
            ("beta_relay", "Beta Relay", "Supply Depot", 8),
        };

        void DrawWarfrontTab(Game game, Rect area)
        {
            JObject wvw = game.WvwState;
            JObject scores = wvw?["scores"] as JObject;
            JObject pilot = wvw?["pilot"] as JObject;
            JArray objectives = wvw?["objectives"] as JArray;
            JArray convoys = wvw?["convoys"] as JArray;
            JArray rewardTrack = wvw?["rewardTrack"] as JArray;

            int solScore = NumInt(scores, "solaris", 0);
            int obsScore = NumInt(scores, "obsidian", 0);
            int totalScore = Math.Max(1, solScore + obsScore);
            float solRatio = (solScore == 0 && obsScore == 0) ? 0.5f : Mathf.Clamp01((float)solScore / totalScore);

            string myTeam = Str(pilot, "faction", Str(pilot, "team", "")).ToLowerInvariant();
            int myXp = NumInt(pilot, "warfrontXp", NumInt(pilot, "trackXp", NumInt(pilot, "xp", NumInt(pilot, "score", 0))));
            bool inCrucible = string.Equals(game.Sector, "crucible", StringComparison.OrdinalIgnoreCase);

            // Top Warfront Scoreboard & Deploy Header
            float topH = 112f;
            Rect topCard = new Rect(area.x, area.y, area.width, topH);
            DrawRect(topCard, NativeUiTheme.SurfaceMid);
            DrawBorder(topCard, NativeUiTheme.BorderStrong, 1f);
            DrawRect(new Rect(topCard.x, topCard.y, topCard.width * 0.5f, 3f), SolarisCyan);
            DrawRect(new Rect(topCard.x + topCard.width * 0.5f, topCard.y, topCard.width * 0.5f, 3f), ObsidianMagenta);

            float ty = topCard.y + 8f;
            float tx = topCard.x + 14f;
            float tw = topCard.width - 28f;

            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(tx, ty, 380f, 20f), "THE CRUCIBLE · 2-TEAM AUTO-BALANCED WARFRONT", titleStyle);

            if (GUI.Button(new Rect(topCard.xMax - 94f, ty - 1f, 80f, 24f), "REFRESH", actionBtnStyle))
            {
                game.SendWvw("snapshot");
                ShowStatus("Synced Warfront skirmish state.");
            }
            ty += 24f;

            // Team labels + scores
            titleStyle.normal.textColor = SolarisCyan;
            GUI.Label(new Rect(tx, ty, tw * 0.5f, 18f),
                "SOLARIS VANGUARD: " + solScore.ToString("N0", CultureInfo.InvariantCulture) + " pts", titleStyle);
            titleStyle.alignment = TextAnchor.MiddleRight;
            titleStyle.normal.textColor = ObsidianMagenta;
            GUI.Label(new Rect(tx + tw * 0.5f, ty, tw * 0.5f, 18f),
                "OBSIDIAN SYNDICATE: " + obsScore.ToString("N0", CultureInfo.InvariantCulture) + " pts", titleStyle);
            titleStyle.alignment = TextAnchor.MiddleLeft;
            ty += 21f;

            // Split skirmish score bar
            Rect bar = new Rect(tx, ty, tw, 16f);
            DrawRect(bar, NativeUiTheme.CockpitTrack);
            DrawRect(new Rect(bar.x, bar.y, bar.width * solRatio, bar.height), SolarisCyan);
            DrawRect(new Rect(bar.x + bar.width * solRatio, bar.y, bar.width * (1f - solRatio), bar.height), ObsidianMagenta);
            DrawBorder(bar, NativeUiTheme.Border, 1f);
            badgeStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(bar, Mathf.RoundToInt(solRatio * 100f) + "%  VS  " + Mathf.RoundToInt((1f - solRatio) * 100f) + "%", badgeStyle);
            ty += 22f;

            // Pilot assigned team + note (independent of Guilds)
            Color myTeamCol = myTeam == "solaris" ? SolarisCyan : myTeam == "obsidian" ? ObsidianMagenta : NativeUiTheme.Gold;
            string myTeamLabel = myTeam == "solaris" ? "SOLARIS VANGUARD"
                : myTeam == "obsidian" ? "OBSIDIAN SYNDICATE"
                : "AUTO-ASSIGNED ON DEPLOY";
            int convoyCount = convoys != null ? convoys.Count : 0;
            dimStyle.normal.textColor = myTeamCol;
            GUI.Label(new Rect(tx, ty, 320f, 18f), "YOUR TEAM: " + myTeamLabel + "   ·   Track XP: " + myXp.ToString("N0", CultureInfo.InvariantCulture), dimStyle);
            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(tx + 324f, ty, tw - 324f, 18f),
                "Independent of Guilds  ·  Active Supply Convoys: " + convoyCount, dimStyle);

            // Scrollable body: 5 Capturable Objectives + 10-Tier Reward Track
            Rect scrollArea = new Rect(area.x, topCard.yMax + 10f, area.width, area.yMax - topCard.yMax - 10f);
            float viewW = scrollArea.width - 18f;

            int trackCount = rewardTrack != null && rewardTrack.Count > 0 ? rewardTrack.Count : 10;
            float objSectionH = 26f + 86f + 12f;
            float trackSectionH = 26f + trackCount * 56f + 16f;
            warfrontScroll = GUI.BeginScrollView(scrollArea, warfrontScroll, new Rect(0f, 0f, viewW, objSectionH + trackSectionH));
            float cy = 0f;

            GUI.Label(new Rect(0f, cy, viewW, 22f), "CAPTURABLE WARFRONT OBJECTIVES (5)", sectionStyle);
            cy += 26f;

            float objGap = 6f;
            float objW = (viewW - objGap * 4f) / 5f;
            for (int i = 0; i < FallbackCrucibleObjectives.Length; i++)
            {
                var fb = FallbackCrucibleObjectives[i];
                JObject liveObj = FindById(objectives, fb.Id);
                string oName = Str(liveObj, "name", fb.Name);
                string oType = Str(liveObj, "typeLabel", fb.TypeLabel);
                string owner = Str(liveObj, "ownerFaction", Str(liveObj, "owner", Str(liveObj, "faction", "neutral"))).ToLowerInvariant();
                int pts = NumInt(liveObj, "ptsPerTick", fb.Pts);
                double progVal = NumDouble(liveObj, "captureProgress", NumDouble(liveObj, "progress", 0.0));
                float capRatio = Mathf.Clamp01((float)(progVal > 1.0 ? progVal / 100.0 : progVal));

                Color oCol = owner == "solaris" ? SolarisCyan : owner == "obsidian" ? ObsidianMagenta : NativeUiTheme.BorderStrong;
                string ownerLbl = owner == "solaris" ? "SOLARIS" : owner == "obsidian" ? "OBSIDIAN" : "NEUTRAL";

                Rect oc = new Rect(i * (objW + objGap), cy, objW, 82f);
                DrawRect(oc, NativeUiTheme.SurfaceCard);
                DrawBorder(oc, oCol, 1f);
                DrawRect(new Rect(oc.x, oc.y, oc.width, 3f), oCol);

                titleStyle.normal.textColor = NativeUiTheme.InkBright;
                GUI.Label(new Rect(oc.x + 6f, oc.y + 6f, oc.width - 12f, 18f), oName, NativeFonts.ForText(titleStyle, oName));
                dimStyle.normal.textColor = NativeUiTheme.InkDim;
                GUI.Label(new Rect(oc.x + 6f, oc.y + 24f, oc.width - 12f, 15f), oType + " · +" + pts + "/tick", dimStyle);

                badgeStyle.normal.textColor = oCol;
                GUI.Label(new Rect(oc.x + 6f, oc.y + 40f, oc.width - 12f, 16f), ownerLbl, badgeStyle);

                Rect pBar = new Rect(oc.x + 6f, oc.y + 60f, oc.width - 12f, 14f);
                DrawRect(pBar, NativeUiTheme.CockpitTrack);
                if (capRatio > 0.001f)
                    DrawRect(new Rect(pBar.x, pBar.y, pBar.width * capRatio, pBar.height), oCol);
                DrawBorder(pBar, NativeUiTheme.BorderSubtle, 1f);
                badgeStyle.normal.textColor = NativeUiTheme.InkBright;
                GUI.Label(pBar, Mathf.RoundToInt(capRatio * 100f) + "%", badgeStyle);
            }
            cy += 94f;

            // 10-Tier Personal Warfront Reward Track
            GUI.Label(new Rect(0f, cy, viewW, 22f), "PERSONAL WARFRONT REWARD TRACK (10 TIERS)", sectionStyle);
            cy += 26f;

            var claimedSet = new HashSet<int>();
            if (pilot?["claimedTiers"] is JArray claimedArr)
            {
                for (int i = 0; i < claimedArr.Count; i++)
                    if (claimedArr[i]?.Type == JTokenType.Integer) claimedSet.Add((int)(long)claimedArr[i]);
            }

            for (int i = 0; i < trackCount; i++)
            {
                JObject tObj = (rewardTrack != null && i < rewardTrack.Count) ? rewardTrack[i] as JObject : null;
                int tier = NumInt(tObj, "tier", i + 1);
                int xpReq = NumInt(tObj, "xpRequired", tier * 400);
                string label = Str(tObj, "label", "Warfront Tier " + tier + " Cache");
                int cr = NumInt(tObj, "credits", tier * 1500);
                int nova = NumInt(tObj, "novaTokens", tier + 1);
                string titleRew = Str(tObj, "title");
                JObject gearBox = tObj?["gearBox"] as JObject;
                bool claimed = Bool(tObj, "claimed") || claimedSet.Contains(tier);
                bool unlocked = Bool(tObj, "unlocked") || myXp >= xpReq;

                Rect row = new Rect(0f, cy, viewW, 50f);
                DrawRect(row, NativeUiTheme.SurfaceCard);
                DrawBorder(row, unlocked && !claimed ? NativeUiTheme.Gold : claimed ? NativeUiTheme.Secondary : NativeUiTheme.BorderSubtle, 1f);
                DrawRect(new Rect(row.x, row.y, 4f, row.height), unlocked && !claimed ? NativeUiTheme.Gold : claimed ? NativeUiTheme.Secondary : NativeUiTheme.Border);

                Rect tierPill = new Rect(row.x + 10f, row.y + 13f, 64f, 24f);
                DrawRect(tierPill, NativeUiTheme.WithAlpha(NativeUiTheme.Secondary, 0.16f));
                DrawBorder(tierPill, NativeUiTheme.Secondary, 1f);
                badgeStyle.normal.textColor = NativeUiTheme.InkBright;
                GUI.Label(tierPill, "TIER " + tier, badgeStyle);

                float midX = tierPill.xMax + 10f;
                float midW = row.width - (midX - row.x) - 120f;
                titleStyle.normal.textColor = NativeUiTheme.InkBright;
                GUI.Label(new Rect(midX, row.y + 5f, midW, 18f), label + "   (" + xpReq.ToString("N0", CultureInfo.InvariantCulture) + " XP)", titleStyle);

                string rewSummary = "+" + cr.ToString("N0", CultureInfo.InvariantCulture) + " cr  ·  +" + nova + " Nova"
                    + (gearBox != null ? "  ·  " + Str(gearBox, "label", "Warfront Gear Box") : "")
                    + (!string.IsNullOrEmpty(titleRew) ? "  ·  Title: \"" + titleRew + "\"" : "");
                dimStyle.normal.textColor = NativeUiTheme.Gold;
                GUI.Label(new Rect(midX, row.y + 25f, midW, 18f), rewSummary, dimStyle);

                Rect btn = new Rect(row.xMax - 106f, row.y + 11f, 96f, 28f);
                if (claimed)
                {
                    DrawRect(btn, NativeUiTheme.WithAlpha(NativeUiTheme.Secondary, 0.14f));
                    DrawBorder(btn, NativeUiTheme.Secondary, 1f);
                    badgeStyle.normal.textColor = NativeUiTheme.Secondary;
                    GUI.Label(btn, "CLAIMED", badgeStyle);
                }
                else
                {
                    bool prevEn = GUI.enabled;
                    GUI.enabled = unlocked;
                    if (GUI.Button(btn, unlocked ? "CLAIM" : "LOCKED", unlocked ? accentBtnStyle : actionBtnStyle))
                    {
                        game.SendWvw("claimTrack", new JObject { ["tier"] = tier });
                        ShowStatus("Claiming Warfront Tier " + tier + " reward...");
                    }
                    GUI.enabled = prevEn;
                }
                cy += 56f;
            }

            GUI.EndScrollView();
        }

        // ────────────────────────────────────────────────────────────────────────
        // TAB 8: STRIKES & RAID (Group Finder / LFG + Active Encounter + Lockouts)
        // ────────────────────────────────────────────────────────────────────────
        static readonly (string Id, string Name, string Kind, int MinLv, string Players, string Loot, string Desc)[] FallbackInstances =
        {
            ("strike_reactor", "Reactor Breach", "STRIKE", 25, "3-5", "Rare+", "Stabilize the orbital cooling ring and defeat the Core Overlord."),
            ("strike_velvet_maw", "Velvet Maw", "STRIKE", 40, "3-5", "Exotic+", "Dive into the bioluminescent nebula trench and hunt the Void Kraken."),
            ("strike_sovereign_vault", "Sovereign Vault", "STRIKE", 50, "3-5", "Exotic+", "Breach the Sovereign treasury, survive the Laser Gauntlet, and defeat the Warden Construct."),
            ("raid_sovereign_eclipse", "Eclipse of the Sovereign", "FLAGSHIP RAID", 55, "8-10", "Ascended", "3-wing weekly-locked flagship raid against the Sovereign armada."),
        };

        void DrawStrikesTab(Game game, Rect area)
        {
            JObject data = game.InstancesState;
            string weekKey = Str(data, "weekKey", "Weekly");
            JToken catalogTok = data?["catalog"];
            JArray listings = data?["listings"] as JArray;
            JObject activeInst = data?["activeInstance"] as JObject;
            JToken lockoutsTok = data?["lockouts"];

            // Top Role Selector & Refresh Bar
            Rect topBar = new Rect(area.x, area.y, area.width, 36f);
            DrawRect(topBar, NativeUiTheme.SurfaceMid);
            DrawBorder(topBar, NativeUiTheme.BorderSubtle, 1f);

            dimStyle.normal.textColor = NativeUiTheme.Secondary;
            GUI.Label(new Rect(topBar.x + 10f, topBar.y, 92f, topBar.height), "YOUR ROLE:", dimStyle);

            float rx = topBar.x + 102f;
            for (int i = 0; i < InstanceRoleLabels.Length; i++)
            {
                if (GUI.Button(new Rect(rx, topBar.y + 5f, 92f, 26f), InstanceRoleLabels[i],
                    selectedInstanceRoleIdx == i ? tabActiveStyle : tabBtnStyle))
                    selectedInstanceRoleIdx = i;
                rx += 98f;
            }

            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(rx + 8f, topBar.y, topBar.xMax - rx - 106f, topBar.height), "Reset Week: " + weekKey, dimStyle);

            if (GUI.Button(new Rect(topBar.xMax - 92f, topBar.y + 5f, 84f, 26f), "REFRESH", actionBtnStyle))
            {
                game.SendInstances("list");
                ShowStatus("Synced Strikes & Raid Group Finder.");
            }

            float bodyTop = topBar.yMax + 8f;

            // Active Instance Boss Banner (if currently in a Strike/Raid encounter)
            if (activeInst != null)
            {
                Rect bossCard = new Rect(area.x, bodyTop, area.width, 102f);
                DrawRect(bossCard, NativeUiTheme.SurfaceCard);
                DrawBorder(bossCard, NativeUiTheme.Gold, 1.5f);
                DrawRect(new Rect(bossCard.x, bossCard.y, bossCard.width, 3f), NativeUiTheme.Gold);

                string instId = Str(activeInst, "id", Str(activeInst, "instanceId"));
                string instName = Str(activeInst, "catalogName", Str(activeInst, "title", Str(activeInst, "name", "Active Encounter")));
                JObject enc = activeInst["encounter"] as JObject ?? activeInst["currentEncounter"] as JObject ?? activeInst["boss"] as JObject ?? activeInst;
                string bossName = Str(enc, "bossName", Str(enc, "name", instName));
                double hp = Math.Max(0.0, NumDouble(enc, "hp", 0.0));
                double maxHp = Math.Max(1.0, NumDouble(enc, "maxHp", NumDouble(enc, "baseHp", 10000.0)));
                int phase = Math.Max(1, NumInt(enc, "phase", 1));
                float hpRatio = Mathf.Clamp01((float)(hp / maxHp));

                titleStyle.normal.textColor = NativeUiTheme.Gold;
                GUI.Label(new Rect(bossCard.x + 12f, bossCard.y + 8f, bossCard.width - 250f, 20f),
                    "ACTIVE INSTANCE: " + instName.ToUpperInvariant() + "  ·  " + bossName + " (PHASE " + phase + ")", titleStyle);

                if (GUI.Button(new Rect(bossCard.xMax - 232f, bossCard.y + 8f, 134f, 26f), "ENGAGE / STRIKE", accentBtnStyle))
                {
                    game.SendInstances("attack", new JObject
                    {
                        ["instanceId"] = instId,
                        ["role"] = InstanceRoles[selectedInstanceRoleIdx],
                    });
                    ShowStatus("Engaging " + bossName + "!");
                }
                if (GUI.Button(new Rect(bossCard.xMax - 92f, bossCard.y + 8f, 82f, 26f), "LEAVE", dangerBtnStyle))
                {
                    game.SendInstances("leave", new JObject { ["instanceId"] = instId });
                    ShowStatus("Leaving active instance...");
                }

                Rect hpBar = new Rect(bossCard.x + 12f, bossCard.y + 40f, bossCard.width - 24f, 20f);
                string hpText = "BOSS HP: " + Math.Round(hp).ToString("N0", CultureInfo.InvariantCulture)
                    + " / " + Math.Round(maxHp).ToString("N0", CultureInfo.InvariantCulture)
                    + " (" + Mathf.RoundToInt(hpRatio * 100f) + "%)";
                DrawProgressBar(hpBar, hpRatio, hpText);

                int members = activeInst["members"] is JArray mArr ? mArr.Count : 1;
                dimStyle.normal.textColor = NativeUiTheme.Ink;
                GUI.Label(new Rect(bossCard.x + 12f, bossCard.y + 70f, bossCard.width - 232f, 20f),
                    "Fleet Size: " + members + " pilot(s)  ·  Selected Role: " + InstanceRoleLabels[selectedInstanceRoleIdx], dimStyle);

                bool inStrikeArena = string.Equals(game.Sector, "strike", StringComparison.OrdinalIgnoreCase);
                Rect warpBtn = new Rect(bossCard.xMax - 210f, bossCard.y + 66f, 198f, 28f);
                DrawRect(warpBtn, NativeUiTheme.WithAlpha(NativeUiTheme.Gold, 0.24f));
                DrawBorder(warpBtn, NativeUiTheme.Gold, 1.5f);
                if (GUI.Button(warpBtn, inStrikeArena ? "IN 3D ARENA ✓" : "WARP TO 3D ARENA →", accentBtnStyle))
                {
                    game.SendInstances("deploy", new JObject
                    {
                        ["instanceId"] = instId,
                        ["action"] = "deploy",
                    });
                    ShowStatus("Warping to 3D Strike Arena (" + instName + ")...");
                    Close();
                }

                bodyTop = bossCard.yMax + 8f;
            }

            // Scrollable LFG Listings + Strikes/Raid Catalog
            Rect scrollArea = new Rect(area.x, bodyTop, area.width, area.yMax - bodyTop);
            float viewW = scrollArea.width - 18f;
            int listCount = listings != null ? listings.Count : 0;
            float totalH = 26f + FallbackInstances.Length * 84f + 34f + Math.Max(1, listCount) * 76f + 20f;

            strikesScroll = GUI.BeginScrollView(scrollArea, strikesScroll, new Rect(0f, 0f, viewW, totalH));
            float cy = 0f;

            // Catalog: 3 Strikes + Flagship Raid
            GUI.Label(new Rect(0f, cy, viewW, 22f), "PVE STRIKES & FLAGSHIP RAID CATALOG", sectionStyle);
            cy += 26f;

            for (int i = 0; i < FallbackInstances.Length; i++)
            {
                var fb = FallbackInstances[i];
                JObject catObj = catalogTok is JObject co ? co[fb.Id] as JObject
                    : catalogTok is JArray ca ? FindById(ca, fb.Id) : null;
                string name = Str(catObj, "name", fb.Name);
                string desc = Str(catObj, "description", fb.Desc);
                int minLv = NumInt(catObj, "minLevel", fb.MinLv);
                string recPlayers = Str(catObj, "recommendedPlayers", fb.Players);
                string lootTier = Str(catObj, "guaranteedLootTier", fb.Loot).ToUpperInvariant();
                bool isRaid = string.Equals(Str(catObj, "type", fb.Kind), "raid", StringComparison.OrdinalIgnoreCase) || fb.Kind == "FLAGSHIP RAID";

                Rect c = new Rect(0f, cy, viewW, 78f);
                DrawRect(c, NativeUiTheme.SurfaceCard);
                DrawBorder(c, isRaid ? NativeUiTheme.Gold : NativeUiTheme.Secondary, 1f);
                DrawRect(new Rect(c.x, c.y, 4f, c.height), isRaid ? NativeUiTheme.Gold : NativeUiTheme.Secondary);

                float textW = c.width - 150f;
                titleStyle.normal.textColor = isRaid ? NativeUiTheme.Gold : NativeUiTheme.InkBright;
                GUI.Label(new Rect(c.x + 12f, c.y + 6f, textW, 20f),
                    name + "   [" + (isRaid ? "FLAGSHIP RAID" : "STRIKE") + " · LV " + minLv + "+ · " + recPlayers + "P · " + lootTier + "]",
                    NativeFonts.ForText(titleStyle, name));

                dimStyle.normal.textColor = NativeUiTheme.InkDim;
                GUI.Label(new Rect(c.x + 12f, c.y + 27f, textW, 20f), desc, NativeFonts.ForText(dimStyle, desc));

                // Weekly Raid wing lockout badges
                if (isRaid)
                {
                    var raidLock = lockoutsTok is JObject lo ? (lo[fb.Id] as JObject ?? lo) : null;
                    var lockArr = lockoutsTok as JArray;
                    float wx = c.x + 12f;
                    for (int w = 1; w <= 3; w++)
                    {
                        bool cleared = IsWingLocked(raidLock, w);
                        if (!cleared && lockArr != null)
                        {
                            for (int li = 0; li < lockArr.Count; li++)
                            {
                                string s = lockArr[li]?.ToString() ?? "";
                                if (s.IndexOf("wing" + w, StringComparison.OrdinalIgnoreCase) >= 0
                                    || (lockArr[li] is JObject lObj && NumInt(lObj, "wing", 0) == w))
                                { cleared = true; break; }
                            }
                        }
                        Rect wBadge = new Rect(wx, c.y + 50f, 108f, 20f);
                        Color wCol = cleared ? NativeUiTheme.Danger : NativeUiTheme.Secondary;
                        DrawRect(wBadge, NativeUiTheme.WithAlpha(wCol, 0.16f));
                        DrawBorder(wBadge, wCol, 1f);
                        badgeStyle.normal.textColor = wCol;
                        GUI.Label(wBadge, "WING " + w + ": " + (cleared ? "LOCKED" : "OPEN"), badgeStyle);
                        wx += 114f;
                    }
                }
                else
                {
                    dimStyle.normal.textColor = NativeUiTheme.Secondary;
                    GUI.Label(new Rect(c.x + 12f, c.y + 50f, textW, 18f), "Repeatable Strike · No Weekly Lockout", dimStyle);
                }

                if (GUI.Button(new Rect(c.xMax - 126f, c.y + 23f, 114f, 30f), "CREATE LFG", accentBtnStyle))
                {
                    game.SendInstances("create", new JObject
                    {
                        ["catalogId"] = fb.Id,
                        ["role"] = InstanceRoles[selectedInstanceRoleIdx],
                    });
                    ShowStatus("Created LFG listing for " + name + " (" + InstanceRoleLabels[selectedInstanceRoleIdx] + ").");
                }
                cy += 84f;
            }

            cy += 8f;
            GUI.Label(new Rect(0f, cy, viewW, 22f), "ACTIVE GROUP FINDER (LFG) LISTINGS (" + listCount + ")", sectionStyle);
            cy += 26f;

            if (listings == null || listings.Count == 0)
            {
                DrawEmptyCard(new Rect(0f, cy, viewW, 56f),
                    "No open LFG groups right now. Click CREATE LFG on any Strike or Raid above to start a squad!");
            }
            else
            {
                for (int i = 0; i < listings.Count; i++)
                {
                    if (!(listings[i] is JObject lfg)) continue;
                    string listingId = Str(lfg, "id", Str(lfg, "listingId"));
                    string instName = Str(lfg, "instanceName", Str(lfg, "name", Str(lfg, "instanceId", "Strike Group")));
                    string leader = Str(lfg, "leaderName", Str(lfg, "leaderId", "Leader"));
                    string leaderId = Str(lfg, "leaderId");
                    int maxP = Math.Max(1, NumInt(lfg, "maxPlayers", 5));
                    var members = lfg["members"] as JArray;
                    int curP = members != null ? members.Count : NumInt(lfg, "memberCount", 1);

                    bool inGroup = false;
                    bool isReady = false;
                    if (members != null)
                    {
                        for (int m = 0; m < members.Count; m++)
                        {
                            if (members[m] is JObject mo && string.Equals(Str(mo, "pilotId", Str(mo, "id")), game.PilotId, StringComparison.OrdinalIgnoreCase))
                            {
                                inGroup = true;
                                isReady = Bool(mo, "ready");
                                break;
                            }
                        }
                    }
                    bool isLeader = string.Equals(leaderId, game.PilotId, StringComparison.OrdinalIgnoreCase);

                    Rect row = new Rect(0f, cy, viewW, 68f);
                    DrawRect(row, NativeUiTheme.SurfaceCard);
                    DrawBorder(row, inGroup ? NativeUiTheme.Gold : NativeUiTheme.BorderSubtle, 1f);
                    DrawRect(new Rect(row.x, row.y, 3f, row.height), inGroup ? NativeUiTheme.Gold : NativeUiTheme.Accent);

                    titleStyle.normal.textColor = NativeUiTheme.InkBright;
                    GUI.Label(new Rect(row.x + 12f, row.y + 8f, row.width - 310f, 20f),
                        instName + "   ·   " + curP + " / " + maxP + " Pilots", NativeFonts.ForText(titleStyle, instName));

                    dimStyle.normal.textColor = NativeUiTheme.InkDim;
                    GUI.Label(new Rect(row.x + 12f, row.y + 32f, row.width - 310f, 20f),
                        "Leader: " + leader + (inGroup ? (isReady ? "   ·   STATUS: READY" : "   ·   STATUS: NOT READY") : ""), dimStyle);

                    float bx = row.xMax - 10f;
                    if (inGroup)
                    {
                        bx -= 74f;
                        if (GUI.Button(new Rect(bx, row.y + 19f, 74f, 30f), "LEAVE", dangerBtnStyle))
                        {
                            game.SendInstances("leave", new JObject { ["instanceId"] = listingId });
                            ShowStatus("Left LFG group.");
                        }
                        if (isLeader)
                        {
                            bx -= 82f;
                            if (GUI.Button(new Rect(bx, row.y + 19f, 76f, 30f), "START", accentBtnStyle))
                            {
                                game.SendInstances("start", new JObject { ["instanceId"] = listingId });
                                ShowStatus("Launching " + instName + "!");
                            }
                        }
                        bx -= 88f;
                        if (GUI.Button(new Rect(bx, row.y + 19f, 82f, 30f), isReady ? "UNREADY" : "READY", actionBtnStyle))
                        {
                            game.SendInstances("ready", new JObject { ["instanceId"] = listingId, ["ready"] = !isReady });
                            ShowStatus(isReady ? "Marked not ready." : "Marked READY!");
                        }
                    }
                    else
                    {
                        bx -= 96f;
                        if (GUI.Button(new Rect(bx, row.y + 19f, 96f, 30f), "JOIN", accentBtnStyle))
                        {
                            game.SendInstances("join", new JObject
                            {
                                ["instanceId"] = listingId,
                                ["role"] = InstanceRoles[selectedInstanceRoleIdx],
                            });
                            ShowStatus("Joining " + instName + " as " + InstanceRoleLabels[selectedInstanceRoleIdx] + "...");
                        }
                    }
                    cy += 74f;
                }
            }

            GUI.EndScrollView();
        }

        static bool IsWingLocked(JObject lockouts, int wing)
        {
            if (lockouts == null) return false;
            var wTok = lockouts["wing" + wing] ?? lockouts[wing.ToString(CultureInfo.InvariantCulture)] ?? lockouts["wings"];
            if (wTok == null) return false;
            if (wTok.Type == JTokenType.Boolean) return (bool)wTok;
            if (wTok is JArray arr)
            {
                for (int i = 0; i < arr.Count; i++)
                {
                    if (arr[i]?.Type == JTokenType.Integer && (int)(long)arr[i] == wing) return true;
                    if (arr[i]?.Type == JTokenType.String && string.Equals((string)arr[i], "wing" + wing, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            return false;
        }

        // ────────────────────────────────────────────────────────────────────────
        // TAB 9: GEAR MARKET (Rolled Gear Player Exchange)
        // ────────────────────────────────────────────────────────────────────────
        void SendFilteredGearBrowse(Game game)
        {
            var extra = new JObject();
            if (!string.IsNullOrEmpty(ExchangeSlotFilters[exSlotFilterIdx]))
                extra["slot"] = ExchangeSlotFilters[exSlotFilterIdx];
            if (!string.IsNullOrEmpty(ExchangeRarityFilters[exRarityFilterIdx]))
                extra["rarity"] = ExchangeRarityFilters[exRarityFilterIdx];
            game.SendGearExchange("browse", extra);
        }

        void DrawGearMarketTab(Game game, Rect area)
        {
            // Filter bar
            Rect filterBar = new Rect(area.x, area.y, area.width, 36f);
            DrawRect(filterBar, NativeUiTheme.SurfaceMid);
            DrawBorder(filterBar, NativeUiTheme.BorderSubtle, 1f);

            float fx = filterBar.x + 10f;
            dimStyle.normal.textColor = NativeUiTheme.Secondary;
            GUI.Label(new Rect(fx, filterBar.y, 40f, filterBar.height), "SLOT:", dimStyle);
            fx += 42f;
            if (GUI.Button(new Rect(fx, filterBar.y + 5f, 126f, 26f), ExchangeSlotLabels[exSlotFilterIdx], actionBtnStyle))
            {
                exSlotFilterIdx = (exSlotFilterIdx + 1) % ExchangeSlotLabels.Length;
                SendFilteredGearBrowse(game);
            }
            fx += 136f;

            GUI.Label(new Rect(fx, filterBar.y, 56f, filterBar.height), "RARITY:", dimStyle);
            fx += 58f;
            if (GUI.Button(new Rect(fx, filterBar.y + 5f, 134f, 26f), ExchangeRarityLabels[exRarityFilterIdx], actionBtnStyle))
            {
                exRarityFilterIdx = (exRarityFilterIdx + 1) % ExchangeRarityLabels.Length;
                SendFilteredGearBrowse(game);
            }
            fx += 144f;

            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(fx, filterBar.y, filterBar.xMax - fx - 104f, filterBar.height),
                "Uncommon+ & God-Roll Gear · 5% Market Fee · 48h Listings", dimStyle);

            if (GUI.Button(new Rect(filterBar.xMax - 94f, filterBar.y + 5f, 86f, 26f), "REFRESH", actionBtnStyle))
            {
                SendFilteredGearBrowse(game);
                ShowStatus("Refreshed Rolled Gear Exchange listings.");
            }

            // Scrollable Market Listings + Quick "List from Gear Bag"
            Rect scrollArea = new Rect(area.x, filterBar.yMax + 8f, area.width, area.yMax - filterBar.yMax - 8f);
            float viewW = scrollArea.width - 18f;

            var listings = game.GearExchangeListings;
            var filtered = new List<JObject>();
            string slotF = ExchangeSlotFilters[exSlotFilterIdx];
            string rarF = ExchangeRarityFilters[exRarityFilterIdx];
            if (listings != null)
            {
                for (int i = 0; i < listings.Count; i++)
                {
                    if (!(listings[i] is JObject lo)) continue;
                    var item = lo["item"] as JObject ?? lo;
                    if (!string.IsNullOrEmpty(slotF) && !string.Equals(Str(item, "slot"), slotF, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!string.IsNullOrEmpty(rarF) && !string.Equals(Str(item, "rarity"), rarF, StringComparison.OrdinalIgnoreCase))
                        continue;
                    filtered.Add(lo);
                }
            }

            var bag = game.GearState?["inventory"] as JArray;
            int bagCount = bag != null ? bag.Count : 0;
            float totalH = 26f + Math.Max(1, filtered.Count) * 80f + 74f + Math.Max(1, bagCount) * 66f + 20f;

            marketScroll = GUI.BeginScrollView(scrollArea, marketScroll, new Rect(0f, 0f, viewW, totalH));
            float cy = 0f;

            GUI.Label(new Rect(0f, cy, viewW, 22f), "ACTIVE GEAR EXCHANGE LISTINGS (" + filtered.Count + ")", sectionStyle);
            cy += 26f;

            if (filtered.Count == 0)
            {
                DrawEmptyCard(new Rect(0f, cy, viewW, 56f),
                    "No rolled gear listings match your filters. List your Uncommon+ drops below or clear filters.");
                cy += 64f;
            }
            else
            {
                for (int i = 0; i < filtered.Count; i++)
                {
                    var lo = filtered[i];
                    var item = lo["item"] as JObject ?? lo;
                    string listingId = Str(lo, "id", Str(lo, "listingId"));
                    string sellerId = Str(lo, "sellerId");
                    string sellerName = Str(lo, "sellerName", sellerId);
                    int price = NumInt(lo, "priceCredits", NumInt(lo, "price", 0));
                    bool isMine = !string.IsNullOrEmpty(sellerId) && string.Equals(sellerId, game.PilotId, StringComparison.OrdinalIgnoreCase);

                    bool oneOfOne = Bool(item, "oneOfOne");
                    Color rarCol = GearRarityColor(item);
                    string itemName = (oneOfOne ? "★ " : "") + Str(item, "name", "Rolled Gear");
                    string slot = Str(item, "slot", "gear").ToUpperInvariant();
                    string rarity = Str(item, "rarity", "rare").ToUpperInvariant();
                    string perks = FormatGearPerks(item["perks"]);

                    Rect r = new Rect(0f, cy, viewW, 74f);
                    DrawRect(r, NativeUiTheme.SurfaceCard);
                    DrawBorder(r, rarCol, oneOfOne ? 1.5f : 1f);
                    DrawRect(new Rect(r.x, r.y, 4f, r.height), rarCol);

                    Rect pill = new Rect(r.x + 12f, r.y + 8f, 84f, 18f);
                    DrawRect(pill, NativeUiTheme.WithAlpha(rarCol, 0.18f));
                    DrawBorder(pill, rarCol, 1f);
                    badgeStyle.normal.textColor = rarCol;
                    GUI.Label(pill, oneOfOne ? "1-OF-1" : rarity, badgeStyle);

                    dimStyle.normal.textColor = NativeUiTheme.Secondary;
                    GUI.Label(new Rect(r.x + 12f, r.y + 30f, 84f, 16f), slot, dimStyle);

                    float textX = pill.xMax + 10f;
                    float textW = Mathf.Max(140f, r.width - (textX - r.x) - 210f);
                    titleStyle.normal.textColor = oneOfOne ? rarCol : NativeUiTheme.InkBright;
                    GUI.Label(new Rect(textX, r.y + 6f, textW, 20f), itemName, NativeFonts.ForText(titleStyle, itemName));

                    dimStyle.normal.textColor = NativeUiTheme.Ink;
                    GUI.Label(new Rect(textX, r.y + 26f, textW, 22f),
                        string.IsNullOrEmpty(perks) ? "Rolled chassis module" : perks, dimStyle);

                    dimStyle.normal.textColor = NativeUiTheme.InkDim;
                    GUI.Label(new Rect(textX, r.y + 49f, textW, 18f), "Seller: " + (string.IsNullOrEmpty(sellerName) ? "Pilot" : sellerName), dimStyle);

                    titleStyle.alignment = TextAnchor.MiddleRight;
                    titleStyle.normal.textColor = NativeUiTheme.Gold;
                    GUI.Label(new Rect(r.xMax - 200f, r.y + 8f, 188f, 20f),
                        price.ToString("N0", CultureInfo.InvariantCulture) + " cr", titleStyle);
                    titleStyle.alignment = TextAnchor.MiddleLeft;

                    Rect btn = new Rect(r.xMax - 110f, r.y + 34f, 98f, 28f);
                    if (isMine)
                    {
                        if (GUI.Button(btn, "CANCEL", dangerBtnStyle))
                        {
                            game.SendGearExchange("cancel", new JObject { ["listingId"] = listingId });
                            ShowStatus("Cancelling listing for " + itemName + "...");
                        }
                    }
                    else
                    {
                        if (GUI.Button(btn, "BUY", accentBtnStyle))
                        {
                            game.SendGearExchange("buy", new JObject { ["listingId"] = listingId });
                            ShowStatus("Purchasing " + itemName + " for " + price.ToString("N0", CultureInfo.InvariantCulture) + " cr...");
                        }
                    }
                    cy += 80f;
                }
            }

            cy += 10f;

            // Quick "List from Gear Bag" section
            Rect listHeader = new Rect(0f, cy, viewW, 34f);
            DrawRect(listHeader, NativeUiTheme.SurfaceMid);
            DrawBorder(listHeader, NativeUiTheme.BorderSubtle, 1f);
            GUI.Label(new Rect(10f, cy, 240f, 34f), "LIST FROM GEAR BAG", sectionStyle);
            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(viewW - 258f, cy, 124f, 34f), "Listing Price (cr):", dimStyle);
            GUI.SetNextControlName("mmo_input_ex_price");
            exPriceDraft = GUI.TextField(new Rect(viewW - 130f, cy + 5f, 120f, 24f), exPriceDraft, 10, inputStyle);
            cy += 40f;

            if (bag == null || bag.Count == 0)
            {
                DrawEmptyCard(new Rect(0f, cy, viewW, 52f), "Your Gear Bag is empty. Unequip or loot Uncommon+ gear to list on the Exchange.");
            }
            else
            {
                for (int i = 0; i < bag.Count; i++)
                {
                    if (!(bag[i] is JObject item)) continue;
                    string itemId = Str(item, "id");
                    string itemName = Str(item, "name", "Gear Item");
                    string rarity = Str(item, "rarity", "common");
                    string slot = Str(item, "slot", "gear").ToUpperInvariant();
                    bool listable = !string.Equals(rarity, "common", StringComparison.OrdinalIgnoreCase);
                    Color rarCol = GearRarityColor(item);

                    Rect row = new Rect(0f, cy, viewW, 58f);
                    DrawRect(row, NativeUiTheme.SurfaceCard);
                    DrawBorder(row, rarCol, 1f);
                    DrawRect(new Rect(row.x, row.y, 4f, row.height), rarCol);

                    titleStyle.normal.textColor = NativeUiTheme.InkBright;
                    GUI.Label(new Rect(row.x + 12f, row.y + 6f, row.width - 140f, 20f),
                        itemName + "   [" + rarity.ToUpperInvariant() + " · " + slot + "]", NativeFonts.ForText(titleStyle, itemName));

                    string perks = FormatGearPerks(item["perks"]);
                    dimStyle.normal.textColor = NativeUiTheme.InkDim;
                    GUI.Label(new Rect(row.x + 12f, row.y + 28f, row.width - 140f, 20f),
                        string.IsNullOrEmpty(perks) ? (listable ? "Ready to list on Exchange" : "Common items cannot be listed") : perks, dimStyle);

                    bool prevEn = GUI.enabled;
                    GUI.enabled = listable && !string.IsNullOrEmpty(itemId);
                    if (GUI.Button(new Rect(row.xMax - 108f, row.y + 15f, 96f, 28f), listable ? "LIST" : "COMMON", listable ? accentBtnStyle : actionBtnStyle))
                    {
                        if (int.TryParse(exPriceDraft, out int pVal) && pVal >= 100)
                        {
                            game.SendGearExchange("list", new JObject
                            {
                                ["itemId"] = itemId,
                                ["priceCredits"] = pVal,
                                ["price"] = pVal,
                            });
                            ShowStatus("Listing " + itemName + " for " + pVal.ToString("N0", CultureInfo.InvariantCulture) + " cr...");
                        }
                        else
                        {
                            ShowStatus("Enter a valid listing price (100+ cr).");
                        }
                    }
                    GUI.enabled = prevEn;
                    cy += 64f;
                }
            }

            GUI.EndScrollView();
        }

        // ────────────────────────────────────────────────────────────────────────
        // TAB 10: LADDER (Seasonal MMO Leaderboards · YYYY-Q#)
        // ────────────────────────────────────────────────────────────────────────
        void DrawLadderTab(Game game, Rect area)
        {
            JObject lb = game.MmoLeaderboardState;
            DateTime utc = DateTime.UtcNow;
            string defaultSeason = utc.Year + "-Q" + (((utc.Month - 1) / 3) + 1);
            string seasonKey = Str(lb, "seasonKey", defaultSeason);
            JObject categories = lb?["categories"] as JObject;
            JObject rewardTitles = lb?["rewardTitles"] as JObject;

            // Header bar: Season Key + Refresh
            Rect head = new Rect(area.x, area.y, area.width, 34f);
            DrawRect(head, NativeUiTheme.SurfaceMid);
            DrawBorder(head, NativeUiTheme.Gold, 1f);
            titleStyle.normal.textColor = NativeUiTheme.Gold;
            GUI.Label(new Rect(head.x + 12f, head.y, 360f, head.height),
                "SEASONAL LEADERBOARDS  ·  SEASON " + seasonKey, titleStyle);
            if (GUI.Button(new Rect(head.xMax - 94f, head.y + 4f, 86f, 26f), "REFRESH", actionBtnStyle))
            {
                game.SendMmoLeaderboardRequest();
                ShowStatus("Synced Season " + seasonKey + " leaderboards.");
            }

            // Category sub-tab switcher (5 categories)
            float subY = head.yMax + 8f;
            float gap = 5f;
            float subW = (area.width - gap * 4f) / 5f;
            for (int i = 0; i < LadderCategories.Length; i++)
            {
                if (GUI.Button(new Rect(area.x + i * (subW + gap), subY, subW, 26f), LadderCategories[i].Label,
                    selectedLadderIdx == i ? tabActiveStyle : tabBtnStyle))
                    selectedLadderIdx = i;
            }

            string catKey = LadderCategories[selectedLadderIdx].Key;
            string catLabel = LadderCategories[selectedLadderIdx].Label;

            // Reward Titles strip
            float stripY = subY + 32f;
            JObject catTitles = rewardTitles?[catKey] as JObject;
            string tRank1 = Str(catTitles, "rank1", "Season Champion");
            string tTop3 = Str(catTitles, "top3", "Season Elite");
            string tTop10 = Str(catTitles, "top10", "Season Veteran");
            Rect titleStrip = new Rect(area.x, stripY, area.width, 24f);
            DrawRect(titleStrip, NativeUiTheme.SurfaceCard);
            DrawBorder(titleStrip, NativeUiTheme.BorderSubtle, 1f);
            badgeStyle.normal.textColor = NativeUiTheme.Gold;
            GUI.Label(titleStrip,
                "SEASON REWARD TITLES   |   #1: " + tRank1 + "   ·   TOP 3: " + tTop3 + "   ·   TOP 10: " + tTop10,
                badgeStyle);

            // Ranked entries list
            Rect listArea = new Rect(area.x, titleStrip.yMax + 8f, area.width, area.yMax - titleStrip.yMax - 8f);
            float viewW = listArea.width - 18f;
            var entries = categories?[catKey] as JArray;
            int count = entries != null ? entries.Count : 0;
            float totalH = Math.Max(listArea.height, 26f + Math.Max(1, count) * 42f + 16f);

            ladderScroll = GUI.BeginScrollView(listArea, ladderScroll, new Rect(0f, 0f, viewW, totalH));
            float cy = 0f;
            GUI.Label(new Rect(0f, cy, viewW, 22f), catLabel + " RANKINGS (" + count + ")", sectionStyle);
            cy += 26f;

            if (entries == null || entries.Count == 0)
            {
                DrawEmptyCard(new Rect(0f, cy, viewW, 56f),
                    "No ranked entries recorded yet for " + catLabel + " in Season " + seasonKey + ".");
            }
            else
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    if (!(entries[i] is JObject rowObj)) continue;
                    int rank = NumInt(rowObj, "rank", i + 1);
                    string name = Str(rowObj, "displayName", Str(rowObj, "name", Str(rowObj, "callsign", Str(rowObj, "guildName", Str(rowObj, "entryId", Str(rowObj, "id", "Pilot"))))));
                    int score = NumInt(rowObj, "score", NumInt(rowObj, "value", 0));
                    string rTitle = Str(rowObj, "rewardTitle", Str(rowObj, "title", rank == 1 ? tRank1 : rank <= 3 ? tTop3 : rank <= 10 ? tTop10 : ""));

                    Color rankCol = rank == 1 ? NativeUiTheme.Gold : rank <= 3 ? NativeUiTheme.Accent : rank <= 10 ? NativeUiTheme.Secondary : NativeUiTheme.InkDim;
                    Rect row = new Rect(0f, cy, viewW, 36f);
                    DrawRect(row, NativeUiTheme.SurfaceCard);
                    DrawBorder(row, rank <= 3 ? rankCol : NativeUiTheme.BorderSubtle, 1f);
                    DrawRect(new Rect(row.x, row.y, 4f, row.height), rankCol);

                    titleStyle.normal.textColor = rankCol;
                    GUI.Label(new Rect(row.x + 12f, row.y, 52f, row.height), "#" + rank, titleStyle);

                    titleStyle.normal.textColor = NativeUiTheme.InkBright;
                    GUI.Label(new Rect(row.x + 68f, row.y, viewW - 340f, row.height), name, NativeFonts.ForText(titleStyle, name));

                    if (!string.IsNullOrEmpty(rTitle))
                    {
                        Rect tPill = new Rect(row.xMax - 266f, row.y + 7f, 148f, 22f);
                        DrawRect(tPill, NativeUiTheme.WithAlpha(rankCol, 0.14f));
                        DrawBorder(tPill, rankCol, 1f);
                        badgeStyle.normal.textColor = rankCol;
                        GUI.Label(tPill, rTitle, NativeFonts.ForText(badgeStyle, rTitle));
                    }

                    titleStyle.alignment = TextAnchor.MiddleRight;
                    titleStyle.normal.textColor = NativeUiTheme.Gold;
                    GUI.Label(new Rect(row.xMax - 114f, row.y, 102f, row.height),
                        score.ToString("N0", CultureInfo.InvariantCulture), titleStyle);
                    titleStyle.alignment = TextAnchor.MiddleLeft;
                    cy += 42f;
                }
            }

            GUI.EndScrollView();
        }

        static JObject FindById(JArray arr, string id)
        {
            if (arr == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < arr.Count; i++)
            {
                if (arr[i] is JObject o && string.Equals(Str(o, "id"), id, StringComparison.OrdinalIgnoreCase))
                    return o;
            }
            return null;
        }

        static float GetUiScale()
        {
            float f = NativeUiTheme.UiScale;
            return float.IsNaN(f) || float.IsInfinity(f) ? 1f : Mathf.Clamp(f, 0.75f, 1.6f);
        }

        static int NumInt(JObject o, string k, int fallback = 0)
        {
            var t = o?[k];
            if (t == null) return fallback;
            if (t.Type == JTokenType.Integer) return (int)(long)t;
            if (t.Type == JTokenType.Float) return (int)Math.Round((double)t);
            return fallback;
        }

        static long NumLong(JObject o, string k, long fallback = 0)
        {
            var t = o?[k];
            if (t == null) return fallback;
            if (t.Type == JTokenType.Integer) return (long)t;
            if (t.Type == JTokenType.Float) return (long)Math.Round((double)t);
            return fallback;
        }

        static double NumDouble(JObject o, string k, double fallback = 0)
        {
            var t = o?[k];
            if (t == null) return fallback;
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) return (double)t;
            return fallback;
        }

        static bool Bool(JObject o, string k, bool fallback = false)
        {
            var t = o?[k];
            return t != null && t.Type == JTokenType.Boolean ? (bool)t : fallback;
        }

        // ────────────────────────────────────────────────────────────────────────
        // HELPERS
        // ────────────────────────────────────────────────────────────────────────
        void DrawProgressBar(Rect rect, float ratio, string label)
        {
            ratio = Mathf.Clamp01(ratio);
            DrawRect(rect, NativeUiTheme.CockpitTrack);
            if (ratio > 0.001f)
            {
                GUI.DrawTextureWithTexCoords(
                    new Rect(rect.x, rect.y, rect.width * ratio, rect.height),
                    gradientTex,
                    new Rect(0f, 0f, ratio, 1f));
            }
            DrawBorder(rect, NativeUiTheme.Border, 1f);
            badgeStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(rect, label, badgeStyle);
        }

        void SelectPillar(Game game, MmoPillar pillar)
        {
            activePillar = pillar;
            MainTab target = pillar == MmoPillar.Pilot ? lastPilotTab
                : pillar == MmoPillar.BioLab ? lastBioTab
                : pillar == MmoPillar.Pvp ? lastPvpTab
                : pillar == MmoPillar.Activities ? lastActivitiesTab
                : lastCommunityTab;
            SelectTab(game, target);
        }

        void DrawSubPill(Game game, ref float x, float y, float w, float h, float gap, string label, MainTab tab)
        {
            if (GUI.Button(new Rect(x, y, w, h), label, activeTab == tab ? tabActiveStyle : tabBtnStyle))
                SelectTab(game, tab);
            x += w + gap;
        }

        void SelectTab(Game game, MainTab tab)
        {
            activeTab = tab;
            switch (tab)
            {
                case MainTab.Gear:
                    activePillar = MmoPillar.Pilot;
                    lastPilotTab = tab;
                    game?.SendGear("snapshot");
                    game?.SendProgressionRequest();
                    break;
                case MainTab.Healing:
                    activePillar = MmoPillar.Pilot;
                    lastPilotTab = tab;
                    game?.SendHealing("snapshot");
                    break;
                case MainTab.Roles:
                    activePillar = MmoPillar.Pilot;
                    lastPilotTab = tab;
                    if (game != null && game.RolesCatalog == null) game.SendRolesRequest();
                    break;
                case MainTab.Botany:
                case MainTab.Cooking:
                case MainTab.Skimming:
                    activePillar = MmoPillar.BioLab;
                    lastBioTab = tab;
                    if (Open && tab == MainTab.Botany) ResetGreenhouse();
                    if (Open) game?.SendBio("snapshot"); // SetOpen requests it when opening.
                    break;
                case MainTab.RankedPvp:
                    activePillar = MmoPillar.Pvp;
                    lastPvpTab = tab;
                    game?.SendBio("snapshot");
                    break;
                case MainTab.Warfront:
                    activePillar = MmoPillar.Pvp;
                    lastPvpTab = tab;
                    game?.SendWvw("snapshot");
                    break;
                case MainTab.Ladder:
                    activePillar = MmoPillar.Pvp;
                    lastPvpTab = tab;
                    game?.SendMmoLeaderboardRequest();
                    break;
                case MainTab.Quests:
                    activePillar = MmoPillar.Activities;
                    lastActivitiesTab = tab;
                    game?.SendQuest("snapshot");
                    break;
                case MainTab.Strikes:
                    activePillar = MmoPillar.Activities;
                    lastActivitiesTab = tab;
                    game?.SendInstances("list");
                    break;
                case MainTab.Shop:
                    activePillar = MmoPillar.Activities;
                    lastActivitiesTab = tab;
                    game?.SendQuest("snapshot");
                    break;
                case MainTab.Contracts:
                    activePillar = MmoPillar.Activities;
                    lastActivitiesTab = tab;
                    game?.SendContract("snapshot");
                    break;
                case MainTab.Guild:
                    activePillar = MmoPillar.Community;
                    lastCommunityTab = tab;
                    game?.SendGuild("snapshot");
                    game?.SendGuildHall("snapshot");
                    break;
                case MainTab.Market:
                    activePillar = MmoPillar.Community;
                    lastCommunityTab = tab;
                    if (game != null) SendFilteredGearBrowse(game);
                    break;
                case MainTab.Social:
                    activePillar = MmoPillar.Community;
                    lastCommunityTab = tab;
                    break;
            }
        }

        void DrawEmptyCard(Rect r, string message)
        {
            GUI.Box(r, GUIContent.none, NativeMenuSkin.RoundedCard);
            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(r.x + 14f, r.y + 8f, r.width - 28f, r.height - 16f), message, dimStyle);
        }

        static int CountActiveBoons(NativeQuestState q, long nowMs)
        {
            int count = 0;
            for (int i = 0; i < q.ActiveBoons.Count; i++)
            {
                var b = q.ActiveBoons[i];
                if ((b.ExpiresAtMs > 0 ? b.GetRemainingSeconds(nowMs) : b.RemainingSeconds) > 0) count++;
            }
            return count;
        }

        static int GetActiveBoonRemaining(NativeQuestState q, string boonId, long nowMs)
        {
            for (int i = 0; i < q.ActiveBoons.Count; i++)
            {
                var b = q.ActiveBoons[i];
                if (string.Equals(b.Id, boonId, StringComparison.Ordinal))
                    return b.ExpiresAtMs > 0 ? b.GetRemainingSeconds(nowMs) : b.RemainingSeconds;
            }
            return 0;
        }

        static string FormatMmSs(int totalSeconds)
        {
            if (totalSeconds < 0) totalSeconds = 0;
            int mins = totalSeconds / 60;
            int secs = totalSeconds % 60;
            return mins.ToString("00", CultureInfo.InvariantCulture) + ":" + secs.ToString("00", CultureInfo.InvariantCulture);
        }

        static string FormatResetCountdown(long diffMs)
        {
            if (diffMs <= 0) return "00:00";
            long totalSec = (diffMs + 999L) / 1000L;
            long days = totalSec / 86400L;
            long hrs = (totalSec % 86400L) / 3600L;
            long mins = (totalSec % 3600L) / 60L;
            long secs = totalSec % 60L;
            if (days > 0) return days + "d " + hrs.ToString("00", CultureInfo.InvariantCulture) + "h";
            return hrs.ToString("00", CultureInfo.InvariantCulture) + ":" + mins.ToString("00", CultureInfo.InvariantCulture) + ":" + secs.ToString("00", CultureInfo.InvariantCulture);
        }

        static Color ParseHexOrDefault(string hex, Color fallback)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out var c))
                return c;
            return fallback;
        }

        static string Str(JObject o, string k, string fallback = "")
        {
            var t = o?[k];
            return t != null && t.Type == JTokenType.String ? (string)t : fallback;
        }

        static Texture2D MakeSolid(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply(false, true);
            return t;
        }

        static void DestroyTex(ref Texture2D tex)
        {
            if (tex != null) Destroy(tex);
            tex = null;
        }

        void DrawRect(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, whiteTex);
            GUI.color = prev;
        }

        void DrawBorder(Rect r, Color c, float t)
        {
            DrawRect(new Rect(r.x, r.y, r.width, t), c);
            DrawRect(new Rect(r.x, r.yMax - t, r.width, t), c);
            DrawRect(new Rect(r.x, r.y, t, r.height), c);
            DrawRect(new Rect(r.xMax - t, r.y, t, r.height), c);
        }
    }
}
