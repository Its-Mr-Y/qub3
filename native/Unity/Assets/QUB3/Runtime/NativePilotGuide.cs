using System;
using UnityEngine;

namespace Qub3.UnityClient
{
    // First-time-docked Flight Deck & Station Directory modal.
    // Highlights every docked station tab ([1]-[6]), [G] MMO Hub, and [M] Star Map
    // with one-click OPEN -> navigation. Managed and rendered by NativePilotGuide.
    public sealed class NativeDockGuide
    {
        public const string PrefKey = "qub3.native.dockGuide.v1";

        sealed class DirectoryEntry
        {
            public string Hotkey;
            public string Title;
            public string Summary;
            public int StationPage; // >= 0 for station tab, -1 for MMO Hub, -2 for Star Map
            public Color BadgeColor;
        }

        static readonly DirectoryEntry[] Entries =
        {
            new DirectoryEntry
            {
                Hotkey = "[1]",
                Title = "Flight Deck",
                Summary = "Pilot overview, active ship projects, pinned Exchange orders, & guides.",
                StationPage = 0,
                BadgeColor = new Color(0.24f, 0.94f, 1.00f, 1f),
            },
            new DirectoryEntry
            {
                Hotkey = "[2]",
                Title = "Workshop",
                Summary = "Craft hulls, weapons & rigs; fit modules; refine ore; load fishing bait.",
                StationPage = 2,
                BadgeColor = new Color(0.24f, 0.94f, 1.00f, 1f),
            },
            new DirectoryEntry
            {
                Hotkey = "[3]",
                Title = "Hangar",
                Summary = "Switch ships, preview/equip paints, tester liveries, trails & upgrades.",
                StationPage = 1,
                BadgeColor = new Color(0.24f, 0.94f, 1.00f, 1f),
            },
            new DirectoryEntry
            {
                Hotkey = "[4]",
                Title = "Vault",
                Summary = "Storage vault, identify mineral canisters, & plot Drift wrecks.",
                StationPage = 3,
                BadgeColor = new Color(0.24f, 0.94f, 1.00f, 1f),
            },
            new DirectoryEntry
            {
                Hotkey = "[5]",
                Title = "Exchange",
                Summary = "Player commodity & ore market (buy/sell orders).",
                StationPage = 4,
                BadgeColor = new Color(1.00f, 0.72f, 0.36f, 1f),
            },
            new DirectoryEntry
            {
                Hotkey = "[6]",
                Title = "Skills",
                Summary = "7 Skill Masteries, perks, & your 36-species Creature Collection.",
                StationPage = 5,
                BadgeColor = new Color(0.79f, 0.56f, 1.00f, 1f),
            },
            new DirectoryEntry
            {
                Hotkey = "[G]",
                Title = "Galactic Command",
                Summary = "4 pillars: <b>Pilot</b> (Gear & Level, T2 Roles), <b>Activities</b> (Quests, Nova Shop, Contracts), <b>Endgame</b> (Warfront, Strikes/Raid, Ladder), <b>Community</b> (Guild & Hall, Gear Market, Hub Social).",
                StationPage = -1,
                BadgeColor = new Color(1.00f, 0.30f, 0.72f, 1f),
            },
            new DirectoryEntry
            {
                Hotkey = "[M]",
                Title = "Star Map",
                Summary = "Live 7-sector map, World Boss beacons, pilot counts & jump routes.",
                StationPage = -2,
                BadgeColor = new Color(1.00f, 0.30f, 0.72f, 1f),
            },
        };

        public bool Open { get; private set; }
        Vector2 scroll;

        public void Show()
        {
            Open = true;
            scroll = Vector2.zero;
        }

        public void Dismiss(bool markSeen = true)
        {
            Open = false;
            if (markSeen)
            {
                PlayerPrefs.SetInt(PrefKey, 1);
                PlayerPrefs.Save();
            }
        }

        public static bool HasSeen() => PlayerPrefs.GetInt(PrefKey, 0) != 0;

        public void Draw(
            float sw,
            float sh,
            NativeApp app,
            GUIStyle titleStyle,
            GUIStyle subStyle,
            GUIStyle entryTitleStyle,
            GUIStyle entryBodyStyle,
            GUIStyle hotkeyStyle,
            Action openPilotBriefing)
        {
            if (!Open) return;

            // Dim backdrop; consume stray backdrop clicks AFTER drawing buttons so modal controls always respond.
            NativeMenuSkin.Fill(new Rect(0f, 0f, sw, sh), NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, 0.78f));

            float panelW = Mathf.Clamp(sw - 48f, 440f, 820f);
            float panelH = Mathf.Clamp(sh - 48f, 380f, 650f);
            Rect panel = new Rect(
                Mathf.Round((sw - panelW) * 0.5f),
                Mathf.Round((sh - panelH) * 0.5f),
                panelW,
                panelH);

            GUI.Box(panel, GUIContent.none, NativeMenuSkin.RoundedPanel);
            float inset = Mathf.Min(12f, panel.width * 0.25f);
            NativeMenuSkin.Fill(new Rect(panel.x + inset, panel.y + 1f, Mathf.Max(0f, panel.width - inset * 2f), 2.5f), NativeUiTheme.Secondary);

            float pad = 20f;
            float innerW = panel.width - pad * 2f;
            float x = panel.x + pad;
            float y = panel.y + 16f;

            // Header
            GUI.Label(new Rect(x, y, innerW - 100f, 16f), "QUB3  /  HUB STATION DIRECTORY", NativeMenuSkin.Eyebrow);
            if (GUI.Button(new Rect(panel.xMax - pad - 76f, y - 2f, 76f, 26f), "ESC ×", NativeMenuSkin.PillButton))
            {
                Dismiss(true);
                app?.ResetOverlayInputFromGuide();
                return;
            }
            y += 18f;

            GUI.Label(new Rect(x, y, innerW, 28f), "Flight Deck & Station Directory", titleStyle);
            y += 28f;

            GUI.Label(
                new Rect(x, y, innerW, 20f),
                "Docked on a Hub disc — use hotkeys or click OPEN to jump straight into any service.",
                subStyle);
            y += 26f;

            NativeMenuSkin.DrawSectionHeader(new Rect(x, y, innerW, 20f), "STATION TABS & GALAXY SCREENS", NativeUiTheme.Secondary);
            y += 26f;

            float footerH = 48f;
            float listH = Mathf.Max(140f, panel.yMax - y - footerH - 12f);
            Rect listArea = new Rect(x, y, innerW, listH);

            GUILayout.BeginArea(listArea);
            scroll = GUILayout.BeginScrollView(
                scroll,
                false,
                false,
                GUIStyle.none,
                NativeMenuSkin.Skin.verticalScrollbar,
                GUILayout.Width(innerW),
                GUILayout.Height(listH));

            bool docked = app != null && app.CurrentGame != null && app.CurrentGame.Docked;
            int jumpTarget = int.MinValue;

            for (int i = 0; i < Entries.Length; i++)
            {
                var entry = Entries[i];
                GUILayout.BeginHorizontal(NativeMenuSkin.RoundedCard, GUILayout.ExpandWidth(true));

                // Hotkey badge
                var prevColor = GUI.color;
                GUI.color = entry.BadgeColor;
                GUILayout.Label(entry.Hotkey, hotkeyStyle, GUILayout.Width(44f), GUILayout.Height(30f));
                GUI.color = prevColor;

                GUILayout.Space(8f);

                // Title + description
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                GUILayout.Label(entry.Title, entryTitleStyle);
                GUILayout.Label(entry.Summary, entryBodyStyle);
                GUILayout.EndVertical();

                GUILayout.Space(10f);

                // Action button
                bool canOpen = entry.StationPage < 0 || entry.StationPage == 5 || docked;
                bool prevEnabled = GUI.enabled;
                GUI.enabled = prevEnabled && canOpen;
                if (GUILayout.Button("OPEN →", NativeMenuSkin.Secondary, GUILayout.Width(86f), GUILayout.Height(32f)))
                    jumpTarget = entry.StationPage;
                GUI.enabled = prevEnabled;

                GUILayout.EndHorizontal();
                GUILayout.Space(6f);
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();

            // Divider above footer
            float footerY = panel.yMax - footerH - 6f;
            NativeMenuSkin.Fill(new Rect(x, footerY, innerW, 1f), NativeUiTheme.BorderSubtle);

            float btnY = footerY + 10f;
            GUI.Label(
                new Rect(x, btnY + 6f, Mathf.Max(120f, innerW - 260f), 22f),
                "Re-open anytime from Flight Deck → Station & Tab Guide.",
                subStyle);

            if (openPilotBriefing != null)
            {
                if (GUI.Button(new Rect(panel.xMax - pad - 246f, btnY, 128f, 34f), "Pilot Briefing", NativeMenuSkin.Secondary))
                {
                    Dismiss(true);
                    openPilotBriefing();
                    return;
                }
            }

            if (GUI.Button(new Rect(panel.xMax - pad - 110f, btnY, 110f, 34f), "Got It", NativeMenuSkin.Primary(false)))
            {
                Dismiss(true);
                app?.ResetOverlayInputFromGuide();
                return;
            }

            if (jumpTarget != int.MinValue)
            {
                Dismiss(true);
                if (app != null)
                {
                    if (jumpTarget >= 0) app.OpenDockedStationPage(jumpTarget);
                    else if (jumpTarget == -1) app.OpenMmoFromGuide();
                    else if (jumpTarget == -2) app.OpenStarMapFromGuide();
                }
                return;
            }

            if (Event.current != null && (Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseUp))
                Event.current.Use();
        }
    }

    // Short 5-step interactive Pilot Briefing + First-Time-Docked Station Directory host.
    // Matches NativeMenuSkin 9-slice dark-synthwave visuals and scales cleanly with NativeUiTheme.UiScale.
    public sealed class NativePilotGuide : MonoBehaviour
    {
        public const string PilotGuidePrefKey = "qub3.native.pilotGuide.v2";

        public NativeApp App;
        public readonly NativeDockGuide DockGuide = new NativeDockGuide();

        public bool BriefingOpen { get; private set; }
        public bool DockGuideOpen => DockGuide.Open;
        public bool Open => BriefingOpen || DockGuide.Open;
        public bool ChecklistActive { get; private set; }

        int step;
        bool wasDocked;
        bool briefingAutoChecked;
        bool dockAutoChecked;

        // Live interactive hands-on Hub checklist progress
        bool ckMoved;
        bool ckViewToggled;
        bool ckStarMap;
        bool ckMmoHub;
        bool ckDocked;
        bool ckInitCockpitSet;
        bool ckInitCockpit;
        float ckAllDoneAt = -1f;

        int stylesRevision = -1;
        GUIStyle modalTitleStyle;
        GUIStyle modalSubStyle;
        GUIStyle stepTitleStyle;
        GUIStyle stepBodyStyle;
        GUIStyle bulletStyle;
        GUIStyle keyBadgeStyle;
        GUIStyle progressStyle;
        GUIStyle entryTitleStyle;
        GUIStyle entryBodyStyle;
        GUIStyle hotkeyStyle;

        sealed class GuideStep
        {
            public string PillLabel;
            public string SectionTag;
            public string Title;
            public string Lead;
            public string[] Highlights;
            public string[] KeyHints;
            public Color AccentColor;
        }

        static readonly GuideStep[] Steps =
        {
            new GuideStep
            {
                PillLabel = "1 · Flight",
                SectionTag = "STEP 1 — FLIGHT & MOVING HUB PADS",
                Title = "Flight & Moving Hub Pads",
                Lead = "Master thruster control and touch down on any of the 6 orbiting Hub discs to access station services.",
                Highlights = new[]
                {
                    "<b>W / S</b> adjusts throttle, <b>Q / E</b> rolls your hull, <b>Shift</b> fires boost, and <b>X</b> engages air brake.",
                    "Press <b>V</b> to toggle between first-person cockpit and chase camera.",
                    "Press <b>N</b> to lower landing gear and approach any of the <b>6 orbiting Hub discs</b> below 45 m/s to dock.",
                    "Weapons stay <b>safely locked in The Hub</b> so you can fly, dock, and trade in peace."
                },
                KeyHints = new[] { "W/S Throttle", "Q/E Roll", "Shift Boost", "X Brake", "V View", "N Gear" },
                AccentColor = new Color(0.24f, 0.94f, 1.00f, 1f),
            },
            new GuideStep
            {
                PillLabel = "2 · Gates",
                SectionTag = "STEP 2 — PILOT LEVEL 1–60 & 6 PVE-SAFE GATES",
                Title = "Pilot Level 1–60 & 6 PvE-Safe Gates",
                Lead = "Every activity grows your Pilot Level, and every open-world sector gate is PvE-safe.",
                Highlights = new[]
                {
                    "<b>Everything grants Pilot XP</b>: combat, mining, fishing, salvage, racing, public events, and quests.",
                    "Press <b>M</b> anytime to open the interactive <b>7-sector Star Map</b> with live pilot counts and route plotting.",
                    "Progress from <b>Haven (Lv 1–10)</b> through <b>Black Rim (Lv 50–60)</b> — all 6 outer gates are <b>PvE-safe with zero cargo loss</b>.",
                    "Check World Boss beacons directly on the Star Map before jumping through a gate."
                },
                KeyHints = new[] { "M Star Map", "Lv 1–60 XP", "6 PvE-Safe Gates", "Zero Cargo Loss" },
                AccentColor = new Color(0.45f, 0.88f, 1.00f, 1f),
            },
            new GuideStep
            {
                PillLabel = "3 · Gear",
                SectionTag = "STEP 3 — TIERED & GOD-ROLL GEAR (G → PILOT)",
                Title = "Tiered & God-Roll Gear",
                Lead = "Hunt build-defining drops across a bounded GW2-style power curve — no endless treadmill.",
                Highlights = new[]
                {
                    "Open <b>G → Pilot</b> to inspect your equipped loadout, Pilot Level, and T2 role specialization.",
                    "Enemies, World Bosses, salvage wrecks, and rare catches drop <b>Common → Ascended</b> gear with build-defining perks.",
                    "Chase <b>sector-boss Uniques</b> and ultra-rare <b>1-of-1 Server Relics</b> that stand out across the galaxy.",
                    "Equip upgrades immediately or <b>salvage extras</b> for Credits and <b>Nova Tokens</b>."
                },
                KeyHints = new[] { "G → Pilot", "Common → Ascended", "Boss Uniques", "1-of-1 Relics" },
                AccentColor = new Color(1.00f, 0.72f, 0.36f, 1f),
            },
            new GuideStep
            {
                PillLabel = "4 · Endgame",
                SectionTag = "STEP 4 — WORLD BOSSES, STRIKES/RAID & WARFRONT (G → ENDGAME)",
                Title = "World Bosses, Strikes/Raid & Warfront",
                Lead = "Team up for escalating sector battles, instanced boss runs, or opt-in team Warfront action.",
                Highlights = new[]
                {
                    "Join 3-stage public <b>Meta-Events & World Bosses</b> in any gate — no party required to earn full credit.",
                    "Open <b>G → Endgame</b> to queue for <b>3–5p Strikes</b> and the <b>8–10p Raid</b> for pinnacle rewards.",
                    "Enter <b>The Crucible</b>: a 2-team auto-balanced Warfront (separate from Guilds) with a <b>10-tier personal reward track</b>.",
                    "Track your standings and seasonal milestones right inside the Endgame pillar."
                },
                KeyHints = new[] { "G → Endgame", "3-Stage Bosses", "3–5p Strikes / 8–10p Raid", "The Crucible" },
                AccentColor = new Color(1.00f, 0.30f, 0.72f, 1f),
            },
            new GuideStep
            {
                PillLabel = "5 · Social",
                SectionTag = "STEP 5 — QUESTS, GUILDS, MARKET & DOCK HOTKEYS",
                Title = "Quests, Guilds, Market & Dock Hotkeys",
                Lead = "Play your way with daily rewards, player guilds, open-market gear trading, and instant dock hotkeys.",
                Highlights = new[]
                {
                    "Complete play-your-way Daily & Weekly <b>Quests</b> (<b>G → Activities</b>) for <b>Nova Tokens</b> & <b>30-min Boons</b>.",
                    "Join or found a <b>[TAG] Guild</b> (<b>G → Community</b>) with a shared <b>Guild Vault</b> and <b>Guild Hall buffs</b>.",
                    "Buy and sell god-roll drops with other pilots on the <b>Gear Market</b>.",
                    "When docked, press <b>[1]–[6]</b> for Station tabs, <b>[G]</b> for Galactic Command, and <b>[M]</b> for Star Map!"
                },
                KeyHints = new[] { "[1]–[6] Station", "[G] Command", "[M] Star Map", "Quests & Guilds" },
                AccentColor = new Color(0.79f, 0.56f, 1.00f, 1f),
            },
        };

        public static bool HasSeenBriefing() => PlayerPrefs.GetInt(PilotGuidePrefKey, 0) != 0;

        public void ResetSessionTracking()
        {
            wasDocked = false;
            briefingAutoChecked = false;
            dockAutoChecked = false;
            BriefingOpen = false;
            ChecklistActive = false;
            ckMoved = ckViewToggled = ckStarMap = ckMmoHub = ckDocked = false;
            ckInitCockpitSet = false;
            ckAllDoneAt = -1f;
            DockGuide.Dismiss(false);
        }

        public void StartInteractiveChecklist()
        {
            ChecklistActive = true;
            ckAllDoneAt = -1f;
            if (App != null)
            {
                ckInitCockpitSet = true;
                ckInitCockpit = App.IsCockpitView;
            }
        }

        public void OpenBriefing(int startStep = 0)
        {
            DockGuide.Dismiss(false);
            step = Mathf.Clamp(startStep, 0, Steps.Length - 1);
            BriefingOpen = true;
        }

        public void OpenDockDirectory()
        {
            BriefingOpen = false;
            DockGuide.Show();
        }

        public void DismissBriefing(bool markSeen = true)
        {
            BriefingOpen = false;
            if (markSeen)
            {
                PlayerPrefs.SetInt(PilotGuidePrefKey, 1);
                PlayerPrefs.Save();
            }
        }

        public void DismissCurrent()
        {
            if (BriefingOpen) DismissBriefing(true);
            else if (DockGuide.Open) DockGuide.Dismiss(true);
        }

        public void CloseAll()
        {
            BriefingOpen = false;
            DockGuide.Dismiss(false);
        }

        // Called each frame from NativeApp.Update() when game is active.
        // Handles first-arrival briefing auto-open and first-dock directory auto-open.
        // Strictly suppressed during SmokeMode.
        public void TickTriggers(bool smokeMode, bool canAutoOpenBriefing, bool docked, bool canAutoOpenDock)
        {
            if (smokeMode)
            {
                wasDocked = docked;
                return;
            }

            if (!briefingAutoChecked && canAutoOpenBriefing && !Open)
            {
                briefingAutoChecked = true;
                if (!HasSeenBriefing())
                {
                    OpenBriefing(0);
                    wasDocked = docked;
                    return;
                }
            }

            bool dockedTransition = !wasDocked && docked;
            wasDocked = docked;

            if (dockedTransition && !dockAutoChecked && canAutoOpenDock && !Open)
            {
                dockAutoChecked = true;
                if (!NativeDockGuide.HasSeen())
                    OpenDockDirectory();
            }

            if (ChecklistActive && App != null && App.CurrentGame != null && App.CurrentGame.Playing)
            {
                var g = App.CurrentGame;
                if (g.Docked) ckDocked = true;
                if (App.IsStarMapOpen) ckStarMap = true;
                if (App.IsMmoPanelOpen) ckMmoHub = true;
                if (!ckInitCockpitSet)
                {
                    ckInitCockpitSet = true;
                    ckInitCockpit = App.IsCockpitView;
                }
                else if (App.IsCockpitView != ckInitCockpit)
                {
                    ckViewToggled = true;
                }
                if (!ckMoved && g.LocalAlive && !g.Docked && g.Predictor != null && g.Predictor.State.Velocity.Length > 6f)
                    ckMoved = true;

                if (ckMoved && ckViewToggled && ckStarMap && ckMmoHub && ckDocked)
                {
                    if (ckAllDoneAt < 0f) ckAllDoneAt = Time.unscaledTime;
                    else if (Time.unscaledTime - ckAllDoneAt > 6f) ChecklistActive = false;
                }
            }
        }

        void EnsureStyles()
        {
            int rev = NativeUiTheme.Revision;
            if (stylesRevision == rev && modalTitleStyle != null) return;
            stylesRevision = rev;

            modalTitleStyle = NativeFonts.Apply(new GUIStyle(NativeMenuSkin.Heading)
            {
                fontSize = 22,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);
            modalTitleStyle.normal.textColor = NativeUiTheme.InkBright;

            modalSubStyle = NativeFonts.Apply(new GUIStyle(NativeMenuSkin.Note)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraRegular);
            modalSubStyle.normal.textColor = NativeUiTheme.InkDim;

            stepTitleStyle = NativeFonts.Apply(new GUIStyle(NativeMenuSkin.Heading)
            {
                fontSize = 20,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);
            stepTitleStyle.normal.textColor = NativeUiTheme.InkBright;

            stepBodyStyle = NativeFonts.Apply(new GUIStyle(NativeMenuSkin.Skin.label)
            {
                fontSize = 13,
                richText = true,
                wordWrap = true,
                alignment = TextAnchor.UpperLeft,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraRegular);
            stepBodyStyle.normal.textColor = NativeUiTheme.Ink;

            bulletStyle = NativeFonts.Apply(new GUIStyle(NativeMenuSkin.Skin.label)
            {
                fontSize = 13,
                richText = true,
                wordWrap = true,
                alignment = TextAnchor.UpperLeft,
                padding = new RectOffset(0, 0, 2, 2),
            }, NativeFonts.Face.ChakraRegular);
            bulletStyle.normal.textColor = NativeUiTheme.Ink;

            keyBadgeStyle = NativeFonts.Apply(new GUIStyle(NativeMenuSkin.PillActive)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(10, 10, 4, 4),
            }, NativeFonts.Face.OxaniumSemiBold);

            progressStyle = NativeFonts.Apply(new GUIStyle(NativeMenuSkin.Eyebrow)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleRight,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);
            progressStyle.normal.textColor = NativeUiTheme.Secondary;

            entryTitleStyle = NativeFonts.Apply(new GUIStyle(NativeMenuSkin.Heading)
            {
                fontSize = 14,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);
            entryTitleStyle.normal.textColor = NativeUiTheme.InkBright;

            entryBodyStyle = NativeFonts.Apply(new GUIStyle(NativeMenuSkin.Note)
            {
                fontSize = 12,
                richText = true,
                wordWrap = true,
                alignment = TextAnchor.UpperLeft,
                padding = new RectOffset(0, 0, 1, 0),
            }, NativeFonts.Face.ChakraRegular);
            entryBodyStyle.normal.textColor = NativeUiTheme.Ink;

            hotkeyStyle = NativeFonts.Apply(new GUIStyle(NativeMenuSkin.PillActive)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(4, 4, 4, 4),
            }, NativeFonts.Face.OxaniumExtraBold);
        }

        void OnGUI()
        {
            if (!Open && !ChecklistActive) return;

            var prevMatrix = GUI.matrix;
            var prevSkin = GUI.skin;
            var prevColor = GUI.color;
            var prevDepth = GUI.depth;
            GUI.depth = Open ? -250 : -80;

            float uiScale = Mathf.Clamp(NativeUiTheme.UiScale, 0.75f, 1.5f);
            if (Mathf.Abs(uiScale - 1f) > 0.001f)
                GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1f)) * prevMatrix;

            float sw = Screen.width / uiScale;
            float sh = Screen.height / uiScale;

            try
            {
                GUI.skin = NativeMenuSkin.Skin;
                EnsureStyles();

                if (BriefingOpen)
                    DrawBriefing(sw, sh);
                else if (DockGuide.Open)
                    DockGuide.Draw(
                        sw,
                        sh,
                        App,
                        modalTitleStyle,
                        modalSubStyle,
                        entryTitleStyle,
                        entryBodyStyle,
                        hotkeyStyle,
                        () => OpenBriefing(0));
                else if (ChecklistActive && App != null && !App.IsOverlayOpen && App.CurrentGame != null && App.CurrentGame.Playing)
                    DrawInteractiveChecklist(sw, sh);
            }
            finally
            {
                GUI.depth = prevDepth;
                GUI.color = prevColor;
                GUI.skin = prevSkin;
                GUI.matrix = prevMatrix;
            }
        }

        void DrawInteractiveChecklist(float sw, float sh)
        {
            float cardW = 286f;
            float cardH = 216f;
            Rect card = new Rect(sw - cardW - 18f, 118f, cardW, cardH);
            GUI.Box(card, GUIContent.none, NativeMenuSkin.RoundedPanel);
            NativeMenuSkin.Fill(new Rect(card.x + 10f, card.y + 1f, card.width - 20f, 2f), NativeUiTheme.Secondary);

            float x = card.x + 12f;
            float y = card.y + 10f;
            float w = card.width - 24f;

            int doneCount = (ckMoved ? 1 : 0) + (ckViewToggled ? 1 : 0) + (ckStarMap ? 1 : 0) + (ckMmoHub ? 1 : 0) + (ckDocked ? 1 : 0);
            GUI.Label(new Rect(x, y, w - 34f, 16f), $"INTERACTIVE TUTORIAL ({doneCount}/5)", NativeMenuSkin.Eyebrow);
            if (GUI.Button(new Rect(card.xMax - 36f, y - 2f, 24f, 20f), "×", NativeMenuSkin.PillButton))
            {
                ChecklistActive = false;
                return;
            }
            y += 22f;

            DrawChecklistRow(x, ref y, w, ckMoved, "Fly & Boost (W / Shift)");
            DrawChecklistRow(x, ref y, w, ckViewToggled, "Toggle Cockpit View (V)");
            DrawChecklistRow(x, ref y, w, ckStarMap, "Open Star Map (M)");
            DrawChecklistRow(x, ref y, w, ckMmoHub, "Open Galactic Command (G)");
            DrawChecklistRow(x, ref y, w, ckDocked, "Dock on a Hub Disc (N)");

            y += 6f;
            bool canFlightTut = App != null && App.CurrentGame != null && App.CurrentGame.TutorialSupported && App.CurrentGame.Sector != "tut";
            if (canFlightTut)
            {
                if (GUI.Button(new Rect(x, card.yMax - 36f, w, 26f), "LAUNCH FLIGHT TUTORIAL →", NativeMenuSkin.Primary(false)))
                {
                    ChecklistActive = false;
                    App.StartFlightTutorialFromGuide();
                }
            }
            else if (doneCount == 5)
            {
                GUI.Label(new Rect(x, card.yMax - 32f, w, 22f), "All steps complete — fly safe, Pilot!", modalSubStyle);
            }
        }

        void DrawChecklistRow(float x, ref float y, float w, bool done, string label)
        {
            var prev = GUI.color;
            GUI.color = done ? new Color(0.37f, 1.0f, 0.78f, 1f) : NativeUiTheme.Ink;
            GUI.Label(new Rect(x, y, w, 22f), (done ? "✓  " : "○  ") + label, entryBodyStyle);
            GUI.color = prev;
            y += 24f;
        }

        void DrawBriefing(float sw, float sh)
        {
            // Dim backdrop; consume stray backdrop clicks AFTER drawing buttons so modal controls always respond.
            NativeMenuSkin.Fill(new Rect(0f, 0f, sw, sh), NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, 0.78f));

            float panelW = Mathf.Clamp(sw - 48f, 440f, 760f);
            float panelH = Mathf.Clamp(sh - 48f, 380f, 540f);
            Rect panel = new Rect(
                Mathf.Round((sw - panelW) * 0.5f),
                Mathf.Round((sh - panelH) * 0.5f),
                panelW,
                panelH);

            var current = Steps[Mathf.Clamp(step, 0, Steps.Length - 1)];

            GUI.Box(panel, GUIContent.none, NativeMenuSkin.RoundedPanel);
            float inset = Mathf.Min(12f, panel.width * 0.25f);
            NativeMenuSkin.Fill(new Rect(panel.x + inset, panel.y + 1f, Mathf.Max(0f, panel.width - inset * 2f), 2.5f), current.AccentColor);

            float pad = 22f;
            float innerW = panel.width - pad * 2f;
            float x = panel.x + pad;
            float y = panel.y + 16f;

            // Header row
            GUI.Label(new Rect(x, y, innerW - 90f, 16f), "QUB3  /  INTERACTIVE PILOT BRIEFING", NativeMenuSkin.Eyebrow);
            GUI.Label(new Rect(panel.xMax - pad - 80f, y - 2f, 80f, 18f), (step + 1) + " / " + Steps.Length, progressStyle);
            y += 18f;

            GUI.Label(new Rect(x, y, innerW, 28f), "Welcome to The Hub, Pilot", modalTitleStyle);
            y += 32f;

            // Step selector pills
            float pillGap = 6f;
            float pillW = Mathf.Floor((innerW - pillGap * (Steps.Length - 1)) / Steps.Length);
            for (int i = 0; i < Steps.Length; i++)
            {
                Rect pillRect = new Rect(x + i * (pillW + pillGap), y, pillW, 26f);
                var pillStyle = i == step ? NativeMenuSkin.PillActive : NativeMenuSkin.PillButton;
                if (GUI.Button(pillRect, Steps[i].PillLabel, pillStyle))
                    step = i;
            }
            y += 32f;

            // Thin progress bar
            Rect barBg = new Rect(x, y, innerW, 4f);
            NativeMenuSkin.Fill(barBg, NativeUiTheme.WithAlpha(NativeUiTheme.Border, 0.55f));
            float fillW = innerW * ((step + 1f) / Steps.Length);
            NativeMenuSkin.Fill(new Rect(x, y, fillW, 4f), current.AccentColor);
            y += 14f;

            // Main step card
            float footerH = 54f;
            float cardH = Mathf.Max(180f, panel.yMax - y - footerH - 12f);
            Rect cardRect = new Rect(x, y, innerW, cardH);
            GUI.Box(cardRect, GUIContent.none, NativeMenuSkin.RoundedCard);

            float cx = cardRect.x + 18f;
            float cy = cardRect.y + 14f;
            float cw = cardRect.width - 36f;

            NativeMenuSkin.DrawSectionHeader(new Rect(cx, cy, cw, 20f), current.SectionTag, current.AccentColor);
            cy += 26f;

            GUI.Label(new Rect(cx, cy, cw, 28f), current.Title, stepTitleStyle);
            cy += 30f;

            GUI.Label(new Rect(cx, cy, cw, 34f), current.Lead, stepBodyStyle);
            cy += 36f;

            // Highlights list
            float keysReserve = 42f;
            float bulletsAreaH = Mathf.Max(80f, cardRect.yMax - cy - keysReserve - 10f);
            GUILayout.BeginArea(new Rect(cx, cy, cw, bulletsAreaH));
            for (int i = 0; i < current.Highlights.Length; i++)
            {
                GUILayout.BeginHorizontal();
                var oldCol = GUI.color;
                GUI.color = current.AccentColor;
                GUILayout.Label("▸", bulletStyle, GUILayout.Width(16f));
                GUI.color = oldCol;
                GUILayout.Label(current.Highlights[i], bulletStyle, GUILayout.ExpandWidth(true));
                GUILayout.EndHorizontal();
                GUILayout.Space(4f);
            }
            GUILayout.EndArea();

            // Keycap hints row + per-step interactive "Try It Now" action button at bottom of card
            float keyY = cardRect.yMax - 36f;
            string tryLabel = step == 0
                ? "PLAY FLIGHT TUTORIAL →"
                : step == 1
                    ? "OPEN STAR MAP [M] →"
                    : step == 2
                        ? "OPEN PILOT & GEAR [G] →"
                        : step == 3
                            ? "OPEN ENDGAME [G] →"
                            : "STATION DIRECTORY →";
            float tryW = 192f;
            float keyMaxX = cardRect.xMax - 18f - tryW - 10f;
            float keyX = cx;
            for (int i = 0; i < current.KeyHints.Length; i++)
            {
                string hint = current.KeyHints[i];
                Vector2 sz = keyBadgeStyle.CalcSize(new GUIContent(hint));
                float kw = Mathf.Min(sz.x + 6f, keyMaxX - keyX);
                if (kw < 36f) break;
                GUI.Label(new Rect(keyX, keyY, kw, 24f), hint, keyBadgeStyle);
                keyX += kw + 6f;
            }

            if (GUI.Button(new Rect(cardRect.xMax - 18f - tryW, keyY - 2f, tryW, 28f), tryLabel, NativeMenuSkin.Secondary))
            {
                DismissBriefing(true);
                if (step == 0)
                {
                    if (App == null || !App.StartFlightTutorialFromGuide())
                    {
                        StartInteractiveChecklist();
                        App?.ResetOverlayInputFromGuide();
                    }
                }
                else if (step == 1) App?.OpenStarMapFromGuide();
                else if (step == 2 || step == 3) App?.OpenMmoFromGuide();
                else OpenDockDirectory();
                return;
            }

            // Footer buttons
            float footerY = panel.yMax - footerH;
            NativeMenuSkin.Fill(new Rect(x, footerY, innerW, 1f), NativeUiTheme.BorderSubtle);
            float btnY = footerY + 10f;

            if (GUI.Button(new Rect(x, btnY, 84f, 34f), "SKIP", NativeMenuSkin.Button(false)))
            {
                DismissBriefing(true);
                App?.ResetOverlayInputFromGuide();
                return;
            }

            if (step > 0)
            {
                if (GUI.Button(new Rect(x + 92f, btnY, 92f, 34f), "← BACK", NativeMenuSkin.Secondary))
                {
                    step--;
                    return;
                }
            }

            bool lastStep = step >= Steps.Length - 1;
            string nextLabel = lastStep ? "START CHECKLIST!" : "NEXT →";
            float nextW = lastStep ? 156f : 114f;
            float checklistBtnW = 162f;
            if (!lastStep)
            {
                if (GUI.Button(new Rect(panel.xMax - pad - nextW - checklistBtnW - 8f, btnY, checklistBtnW, 34f), "HANDS-ON CHECKLIST", NativeMenuSkin.Secondary))
                {
                    DismissBriefing(true);
                    StartInteractiveChecklist();
                    App?.ResetOverlayInputFromGuide();
                    return;
                }
            }

            if (GUI.Button(new Rect(panel.xMax - pad - nextW, btnY, nextW, 34f), nextLabel, NativeMenuSkin.Primary(false)))
            {
                if (lastStep)
                {
                    DismissBriefing(true);
                    StartInteractiveChecklist();
                    App?.ResetOverlayInputFromGuide();
                }
                else
                {
                    step++;
                }
                return;
            }

            if (Event.current != null && (Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseUp))
                Event.current.Use();
        }
    }
}
