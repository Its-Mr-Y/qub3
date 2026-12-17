using System;
using UnityEngine;

namespace Qub3.UnityClient
{
    // First-time-docked Flight Deck & Station Directory modal.
    // NativeApp handles these physical shortcuts after the guide closes, not via flight bindings.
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
                Summary = "Craft, equip and refine. Hub Market: buy supplies or sell fish and materials to Dockbot.",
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
                Summary = "Buy and sell with other pilots. Compare their orders with Dockbot’s prices.",
                StationPage = 4,
                BadgeColor = new Color(1.00f, 0.72f, 0.36f, 1f),
            },
            new DirectoryEntry
            {
                Hotkey = "[6]",
                Title = "Skills",
                Summary = "Career skills, perks and your Creature Collection under Fishing.",
                StationPage = 5,
                BadgeColor = new Color(0.79f, 0.56f, 1.00f, 1f),
            },
            new DirectoryEntry
            {
                Hotkey = "[G]",
                Title = "Galactic Command",
                Summary = "Pilot & Gear, Activities, Social & Guild, Bio-Lab [J] and PvP Hub [L].",
                StationPage = -1,
                BadgeColor = new Color(1.00f, 0.30f, 0.72f, 1f),
            },
            new DirectoryEntry
            {
                Hotkey = "[M]",
                Title = "Star Map",
                Summary = "Pilot counts, World Boss beacons and jump-gate routes.",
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

            var game = app?.CurrentGame;
            bool playing = game != null && game.Welcomed && game.Playing && !game.Fatal;
            bool docked = game?.Docked == true;
            // All six OPEN buttons use OpenDockedStationPage, including Skills.
            bool stationReady = docked && game.Station?.Supported == true && app.Services != null
                && app.FlightControlsReady && game.LocalAlive;
            string status = stationReady ? "Choose OPEN now or use the shortcuts after closing this guide."
                : docked ? "Station tabs unavailable. Shortcuts work after closing this guide."
                : "Dock at the Hub for tabs 1–6. Use shortcuts after closing this guide.";
            GUI.Label(new Rect(x, y, innerW, 20f), status, subStyle);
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
                bool canOpen = playing && (entry.StationPage < 0 || stationReady);
                string action = canOpen ? "OPEN →" : playing && !docked ? "DOCK FIRST" : "LOCKED";
                bool prevEnabled = GUI.enabled;
                GUI.enabled = prevEnabled && canOpen;
                if (GUILayout.Button(action, NativeMenuSkin.Secondary, GUILayout.Width(108f), GUILayout.Height(34f)))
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
                new Rect(x, btnY, innerW - 260f, 34f),
                "Docked: [1] Flight Deck → Station & Tab Guide",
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
        Vector2 briefingScroll;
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

        // Only the flight step has per-pilot text. Keep it local to this guide instance.
        readonly GuideStep[] Steps =
        {
            new GuideStep
            {
                PillLabel = "1 · Flight",
                SectionTag = "STEP 1 — FLIGHT & MOVING HUB PADS",
                Title = "Flight & Moving Hub Pads",
                Lead = "Use these controls in flight. Change bindings in Settings → Controls.",
                Highlights = new string[4],
                KeyHints = new string[6],
                AccentColor = new Color(0.24f, 0.94f, 1.00f, 1f),
            },
            new GuideStep
            {
                PillLabel = "2 · Gates",
                SectionTag = "STEP 2 — PILOT LEVEL & GATES",
                Title = "Pilot Level 1–60 & Jump Gates",
                Lead = "Choose a destination on the Star Map to check its level range and jump-gate route.",
                Highlights = new[]
                {
                    "<b>Earn Pilot XP</b> from combat, mining, fishing, salvage, racing, public events, and quests.",
                    "After closing the guide, press <b>M</b> to open the <b>Star Map</b> for live pilot counts and routes.",
                    "Progress from <b>Solara Belt (Lv 1–10)</b> to <b>Black Rim (Lv 50–60)</b>. These six PvE sectors let you <b>keep your cargo on death</b>.",
                    "Check World Boss beacons directly on the Star Map before jumping through a gate."
                },
                KeyHints = new[] { "M Star Map", "Lv 1–60 XP", "Jump Routes", "Boss Beacons" },
                AccentColor = new Color(0.45f, 0.88f, 1.00f, 1f),
            },
            new GuideStep
            {
                PillLabel = "3 · Gear",
                SectionTag = "STEP 3 — PILOT & GEAR",
                Title = "Tiered & God-Roll Gear",
                Lead = "Hunt build-defining drops across a bounded GW2-style power curve — no endless treadmill.",
                Highlights = new[]
                {
                    "In <b>Galactic Command [G] → Pilot & Gear</b>, check your loadout in <b>Gear & Stats</b> and specialization in <b>Roles & T2</b>.",
                    "Enemies, World Bosses, salvage wrecks, and rare catches drop <b>Common → Ascended</b> gear with build-defining perks.",
                    "Chase <b>sector-boss Uniques</b> and ultra-rare <b>1-of-1 Server Relics</b> that stand out across the galaxy.",
                    "Equip upgrades immediately or <b>salvage extras</b> for Credits and <b>Nova Tokens</b>."
                },
                KeyHints = new[] { "G → Pilot & Gear", "Common → Ascended", "Boss Uniques", "1-of-1 Relics" },
                AccentColor = new Color(1.00f, 0.72f, 0.36f, 1f),
            },
            new GuideStep
            {
                PillLabel = "4 · Endgame",
                SectionTag = "STEP 4 — ENDGAME ACTIVITIES",
                Title = "World Bosses, Strikes/Raid & Warfront",
                Lead = "Team up for escalating sector battles, instanced boss runs, or opt-in team Warfront action.",
                Highlights = new[]
                {
                    "Find public <b>Meta-Events & World Bosses</b> on the Star Map.",
                    "In <b>Galactic Command [G] → Activities → Strikes & Raid</b>, find group runs and rewards.",
                    "Choose <b>PvP Hub → Warfront</b> to enter <b>The Crucible</b>, a two-team battle separate from Guilds.",
                    "Track your standings in <b>PvP Hub → Ladder</b>."
                },
                KeyHints = new[] { "G → Activities", "L → PvP Hub", "Warfront", "Ladder" },
                AccentColor = new Color(1.00f, 0.30f, 0.72f, 1f),
            },
            new GuideStep
            {
                PillLabel = "5 · Social",
                SectionTag = "STEP 5 — SOCIAL & DOCK SHORTCUTS",
                Title = "Quests, Guilds, Market & Dock Hotkeys",
                Lead = "Docked: [2] Workshop → Hub Market for instant trades with Dockbot. [5] Exchange for player orders.",
                Highlights = new[]
                {
                    "Complete play-your-way Daily & Weekly <b>Quests</b> (<b>G → Activities</b>) for <b>Nova Tokens</b> & <b>30-min Boons</b>.",
                    "Join or found a <b>[TAG] Guild</b> (<b>G → Social & Guild → Guild & Hall</b>) with a shared <b>Guild Vault</b> and <b>Guild Hall buffs</b>.",
                    "Buy and sell god-roll drops with other pilots in <b>Social & Guild → Gear Market</b>.",
                    "After closing the guide: <b>[G]</b> Galactic Command, <b>[M]</b> Star Map. Docked: <b>[1]–[6]</b> station tabs, <b>[V]</b> PvP Hub."
                },
                KeyHints = new[] { "[1]–[6] Station", "[G] Command", "[M] Star Map", "Quests & Guilds" },
                AccentColor = new Color(0.79f, 0.56f, 1.00f, 1f),
            },
        };

        // Match the HUD's active device, including swapped sticks and controller chords.
        // Restore modifier sides that the compact HUD omits. Never substitute a default.
        string FlightHint(string action)
        {
            string key = App?.InputCardHint(action);
            if (key == "Shift" || key == "Ctrl") key = App.CockpitKey(action);
            if (string.IsNullOrEmpty(key) || key == "—" || key == "UNBOUND") return "Unbound";
            // These physical shortcuts take the opening frame before flight dispatch.
            if (key == "Esc" || key == "G" || key == "M" || key == "J" || key == "L")
                return key + " (shortcut conflict)";
            return key.Length > 16 ? key.Replace("+", " + ") : key;
        }

        void RefreshFlightHints()
        {
            var flight = Steps[0];
            string up = FlightHint("thrUp"), down = FlightHint("thrDown");
            string left = FlightHint("rollL"), right = FlightHint("rollR");
            string boost = FlightHint("boost"), brake = FlightHint("brake");
            string view = FlightHint("pov"), gear = FlightHint("gear");
            flight.Highlights[0] = $"Throttle: up <b>{up}</b>, down <b>{down}</b>. Roll: left <b>{left}</b>, right <b>{right}</b>.";
            flight.Highlights[1] = $"Boost: <b>{boost}</b>. Air brake: <b>{brake}</b> (hold). Cockpit / chase view: <b>{view}</b>.";
            flight.Highlights[2] = $"Landing gear: <b>{gear}</b>. Approach a Hub disc from above, level with the deck, gear down and below 45 m/s relative to the disc.";
            flight.Highlights[3] = "To lift off, close services and raise gear. Dock shortcuts <b>[F]</b>, <b>[1]–[6]</b> and <b>[V]</b> take priority.";
            flight.KeyHints[0] = $"{up}/{down} Throttle";
            flight.KeyHints[1] = $"{left}/{right} Roll";
            flight.KeyHints[2] = boost + " Boost";
            flight.KeyHints[3] = brake + " Brake";
            flight.KeyHints[4] = view + " View";
            flight.KeyHints[5] = gear + " Gear";
        }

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
            // Resume partial progress, but give a replay of a finished checklist a fresh start.
            if (ckAllDoneAt >= 0f)
                ckMoved = ckViewToggled = ckStarMap = ckMmoHub = ckDocked = false;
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
            briefingScroll = Vector2.zero;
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
                wordWrap = true,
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
            if ((!Open && !ChecklistActive) || Screen.width <= 0 || Screen.height <= 0) return;

            var prevMatrix = GUI.matrix;
            var prevSkin = GUI.skin;
            var prevColor = GUI.color;
            var prevDepth = GUI.depth;
            GUI.depth = Open ? -250 : -80;

            float uiScale = Mathf.Clamp(NativeUiTheme.UiScale, 0.75f, 1.5f);
            // Keep all five pills and the four footer actions reachable at high UI scale.
            uiScale = Mathf.Min(uiScale, Mathf.Min(Screen.width / 600f, Screen.height / 400f));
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

        bool TutorialAvailable => App?.CurrentGame?.TutorialSupported == true && App.CurrentGame.Sector != "tut";

        void DrawInteractiveChecklist(float sw, float sh)
        {
            float cardW = 286f;
            float w = cardW - 24f;
            float RowHeight(string text) => Mathf.Max(24f,
                NativeFonts.ForText(entryBodyStyle, text).CalcHeight(new GUIContent(text), w - 20f) + 4f);
            string move = $"Fly above 6 m/s ({FlightHint("thrUp")}) · Boost ({FlightHint("boost")})";
            string view = $"Switch view in flight ({FlightHint("pov")})";
            string dock = $"Dock at Hub · Gear ({FlightHint("gear")})";
            float moveH = RowHeight(move), viewH = RowHeight(view), dockH = RowHeight(dock);
            float cardH = 32f + moveH + viewH + 2 * 24f + dockH + 64f;
            Rect card = new Rect(sw - cardW - 18f, Mathf.Min(118f, sh - cardH - 12f), cardW, cardH);

            GUI.Box(card, GUIContent.none, NativeMenuSkin.RoundedPanel);
            NativeMenuSkin.Fill(new Rect(card.x + 10f, card.y + 1f, card.width - 20f, 2f), NativeUiTheme.Secondary);

            float x = card.x + 12f;
            float y = card.y + 10f;

            int doneCount = (ckMoved ? 1 : 0) + (ckViewToggled ? 1 : 0) + (ckStarMap ? 1 : 0) + (ckMmoHub ? 1 : 0) + (ckDocked ? 1 : 0);
            GUI.Label(new Rect(x, y, w - 34f, 16f), $"INTERACTIVE TUTORIAL ({doneCount}/5)", NativeMenuSkin.Eyebrow);
            if (GUI.Button(new Rect(card.xMax - 44f, y - 3f, 32f, 24f), "×", NativeMenuSkin.PillButton))
            {
                ChecklistActive = false;
                return;
            }
            y += 22f;

            DrawChecklistRow(x, ref y, w, ckMoved, move, moveH);
            DrawChecklistRow(x, ref y, w, ckViewToggled, view, viewH);
            DrawChecklistRow(x, ref y, w, ckStarMap, "Open Star Map (M)");
            DrawChecklistRow(x, ref y, w, ckMmoHub, "Open Galactic Command (G)");
            DrawChecklistRow(x, ref y, w, ckDocked, dock, dockH);

            if (TutorialAvailable)
            {
                if (GUI.Button(new Rect(x, card.yMax - 40f, w, 34f), "LAUNCH FLIGHT TUTORIAL →", NativeMenuSkin.Primary(false))
                    && App.StartFlightTutorialFromGuide())
                    ChecklistActive = false;
            }
            else if (doneCount == 5)
            {
                GUI.Label(new Rect(x, card.yMax - 32f, w, 22f), "All steps complete — fly safe, Pilot!", modalSubStyle);
            }
        }

        void DrawChecklistRow(float x, ref float y, float w, bool done, string label, float height = 24f)
        {
            var prev = GUI.color;
            GUI.color = done ? new Color(0.37f, 1.0f, 0.78f, 1f) : NativeUiTheme.Ink;
            string mark = done ? "✓" : "○";
            GUI.Label(new Rect(x, y, 18f, height), mark, NativeFonts.ForText(entryBodyStyle, mark));
            GUI.Label(new Rect(x + 20f, y, w - 20f, height), label, NativeFonts.ForText(entryBodyStyle, label));
            GUI.color = prev;
            y += height;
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

            var current = Steps[step];
            GUI.Box(panel, GUIContent.none, NativeMenuSkin.RoundedPanel);
            float inset = Mathf.Min(12f, panel.width * 0.25f);
            NativeMenuSkin.Fill(new Rect(panel.x + inset, panel.y + 1f, Mathf.Max(0f, panel.width - inset * 2f), 2.5f), current.AccentColor);

            float pad = 22f;
            float innerW = panel.width - pad * 2f;
            float x = panel.x + pad;
            float y = panel.y + 16f;

            // Header row
            GUI.Label(new Rect(x, y, innerW - 150f, 16f), "QUB3  /  INTERACTIVE PILOT BRIEFING", NativeMenuSkin.Eyebrow);
            GUI.Label(new Rect(panel.xMax - pad - 140f, y - 2f, 140f, 18f), "ESC CLOSE  ·  " + (step + 1) + " / " + Steps.Length, progressStyle);
            y += 18f;

            string heading = App?.CurrentGame?.Sector == "hub" ? "Welcome to The Hub, Pilot" : "Pilot Briefing";
            GUI.Label(new Rect(x, y, innerW, 28f), heading, modalTitleStyle);
            y += 32f;

            // Step selector pills
            float pillGap = 6f;
            float pillW = Mathf.Floor((innerW - pillGap * (Steps.Length - 1)) / Steps.Length);
            for (int i = 0; i < Steps.Length; i++)
            {
                Rect pillRect = new Rect(x + i * (pillW + pillGap), y, pillW, 26f);
                var pillStyle = i == step ? NativeMenuSkin.PillActive : NativeMenuSkin.PillButton;
                if (GUI.Button(pillRect, Steps[i].PillLabel, pillStyle))
                {
                    step = i;
                    briefingScroll = Vector2.zero;
                    return;
                }
            }
            y += 32f;

            if (step == 0) RefreshFlightHints();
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

            // Long bindings, wrapped titles and short windows share a scrollable body.
            // Keep the action and step navigation outside it, always in reach.
            GUILayout.BeginArea(new Rect(cx, cy, cw, cardRect.yMax - cy - 48f));
            briefingScroll = GUILayout.BeginScrollView(briefingScroll, false, false,
                GUIStyle.none, NativeMenuSkin.Skin.verticalScrollbar);
            GUILayout.Label(current.Title, stepTitleStyle);
            GUILayout.Label(current.Lead, NativeFonts.ForText(stepBodyStyle, current.Lead));
            GUILayout.Space(6f);
            foreach (string text in current.Highlights)
            {
                GUILayout.BeginHorizontal();
                var oldCol = GUI.color;
                GUI.color = current.AccentColor;
                GUILayout.Label("▸", NativeFonts.ForText(bulletStyle, "▸"), GUILayout.Width(16f));
                GUI.color = oldCol;
                GUILayout.Label(text, NativeFonts.ForText(bulletStyle, text), GUILayout.ExpandWidth(true));
                GUILayout.EndHorizontal();
                GUILayout.Space(4f);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();

            // Keycap hints row + per-step interactive "Try It Now" action button at bottom of card
            float keyY = cardRect.yMax - 38f;
            string tryLabel = step == 0
                ? (TutorialAvailable ? "PLAY FLIGHT TUTORIAL →" : null)
                : step == 1
                    ? "OPEN STAR MAP [M] →"
                    : step == 2
                        ? "OPEN PILOT & GEAR →"
                        : step == 3
                            ? "OPEN COMMAND [G] →"
                            : "STATION DIRECTORY →";
            float tryW = tryLabel == null ? 0f : 192f;
            float keyMaxX = cardRect.xMax - 18f - tryW - 10f;
            float keyX = cx;
            for (int i = 0; i < current.KeyHints.Length; i++)
            {
                string hint = current.KeyHints[i];
                var style = NativeFonts.ForText(keyBadgeStyle, hint);
                float kw = style.CalcSize(new GUIContent(hint)).x + 6f;
                if (keyX + kw > keyMaxX) continue; // Never show a partial key; full hints are in the body.
                GUI.Label(new Rect(keyX, keyY, kw, 24f), hint, style);
                keyX += kw + 6f;
            }

            if (tryLabel != null && GUI.Button(new Rect(cardRect.xMax - 18f - tryW, keyY - 4f, tryW, 34f), tryLabel, NativeMenuSkin.Secondary))
            {
                DismissBriefing(true);
                if (step == 0)
                {
                    if (!App.StartFlightTutorialFromGuide())
                    {
                        StartInteractiveChecklist();
                        App?.ResetOverlayInputFromGuide();
                    }
                }
                else if (step == 1) App?.OpenStarMapFromGuide();
                else if (step == 2) App?.OpenPilotGearFromMenu();
                else if (step == 3) App?.OpenMmoFromGuide();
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
                    briefingScroll = Vector2.zero;
                    return;
                }
            }

            bool lastStep = step >= Steps.Length - 1;
            string nextLabel = lastStep ? "START CHECKLIST!" : "NEXT →";
            float nextW = lastStep ? 180f : 114f;
            float checklistBtnW = 180f;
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
                    briefingScroll = Vector2.zero;
                }
                return;
            }

            if (Event.current != null && (Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseUp))
                Event.current.Use();
        }
    }
}
