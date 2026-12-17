using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // Interactive Dark-Synthwave Galaxy Star Map (Hub, jump-gate graph,
    // security rings, live pilot counts, pulsing World Event beacons, YOU ARE HERE,
    // and BFS shortest-route highlighting). Toggled via [M] in NativeApp.
    public sealed class NativeStarMap : MonoBehaviour
    {
        public NativeApp App;
        public bool Open { get; private set; }

        sealed class SectorNode
        {
            public string Id;
            public string Name;
            public string LevelRange;
            public string Subtitle;
            public string Description;
            public Vector3 Coords;
            public Vector2 MapUv; // normalized 0..1 layout position (projected from 3D coords)
            public float Security;
            public string SecurityBand;
            public bool Pvp;
            public bool Safe;
            public string Threat;
            public string[] Resources;
            public string[] Gates;
        }

        static readonly SectorNode[] DefaultSectors =
        {
            new SectorNode
            {
                Id = "hub",
                Name = "The Hub",
                LevelRange = "SAFE ZONE",
                Subtitle = "Central Station & Trade Concourse",
                Description = "Every trip starts and ends at the station here. Unload into your vault, refine, craft, trade and choose a gate.",
                Coords = new Vector3(0f, 0f, 0f),
                MapUv = new Vector2(0.50f, 0.39f),
                Security = 1.0f,
                SecurityBand = "high",
                Pvp = false,
                Safe = true,
                Threat = "none",
                Resources = new[] { "Station Vault", "Refinery", "Contracts", "Trade Hub" },
                Gates = new[] { "quarry", "haven", "abyss", "drift", "foundry", "reach", "rim", "gravlab", "greenhouse" },
            },
            new SectorNode
            {
                Id = "greenhouse",
                Name = "Greenhouse",
                LevelRange = "PRIVATE",
                Subtitle = "Botany",
                Description = "Fly through the green gate at the Hub. Approach the berth within 65 m to auto-dock. Return via the Bio-Lab console.",
                MapUv = new Vector2(0.36f, 0.64f),
                Security = 1f,
                SecurityBand = "high",
                Safe = true,
                Threat = "none",
                Resources = new[] { "Four growing pods", "Reservoir" },
                Gates = new[] { "hub" },
            },
            new SectorNode
            {
                Id = "quarry",
                Name = "Haven",
                LevelRange = "MINING T1–T3",
                Subtitle = "Mining Sanctuary",
                Description = "Fly through the Grand Gate to mine, fish and skim gas in peace. The Gravity Test Range gate is below this gate on the Hub side.",
                MapUv = new Vector2(0.08f, 0.04f),
                Security = 1f,
                SecurityBand = "high",
                Safe = true,
                Threat = "none",
                Resources = new[] { "Ore", "Cloud Fish", "Ion Vapor", "H2O", "Nitrogen" },
                Gates = new[] { "hub" },
            },
            new SectorNode
            {
                Id = "gravlab",
                Name = "Gravity Test Range",
                LevelRange = "ALL LEVELS",
                Subtitle = "Flight training",
                Description = "Take the violet gate below Haven. Dodge drones, fly through Meridian’s lit bay or mine a moon to shift its pull. No loot or XP.",
                MapUv = new Vector2(0.08f, 0.34f),
                Security = 1f,
                SecurityBand = "high",
                Safe = false,
                Threat = "low",
                Resources = new[] { "Asteroid belt", "Derelict carrier", "Drifting wrecks" },
                Gates = new[] { "hub" },
            },
            new SectorNode
            {
                Id = "haven",
                Name = "Solara Belt",
                LevelRange = "Lv 1-10",
                Subtitle = "Starter Belt",
                Description = "Practice flying, mining and fishing in the warm light of the beginner belt.",
                Coords = new Vector3(-42f, 12f, -28f),
                MapUv = new Vector2(0.50f, 0.04f),
                Security = 0.9f,
                SecurityBand = "high",
                Pvp = false,
                Safe = true,
                Threat = "none",
                Resources = new[] { "Ferrite", "Lumen", "Calm Cloud Fish", "Ion Vapor", "H2O", "Nitrogen" },
                Gates = new[] { "hub" },
            },
            new SectorNode
            {
                Id = "abyss",
                Name = "Velvet Abyss",
                LevelRange = "Lv 10-20",
                Subtitle = "Synthwave Nebula Fishing Sanctuary",
                Description = "Luminous violet-teal cloud sanctuary teeming with rare and legendary astral fish (+75% rarity bonus).",
                Coords = new Vector3(-16f, 38f, -64f),
                MapUv = new Vector2(0.92f, 0.04f),
                Security = 0.8f,
                SecurityBand = "high",
                Pvp = false,
                Safe = true,
                Threat = "low",
                Resources = new[] { "Lumen", "Cloud Koi", "Velvet Manta", "Synth Leviathan", "Velvet Mist" },
                Gates = new[] { "hub", "haven", "drift" },
            },
            new SectorNode
            {
                Id = "drift",
                Name = "The Drift",
                LevelRange = "Lv 20-30",
                Subtitle = "Contested Wreckage & Mid-Tier Belt",
                Description = "Scavenger corridor patrolled by raiders. Steady Pyrene veins, pirate salvage and data-hack nodes.",
                Coords = new Vector3(46f, -8f, -32f),
                MapUv = new Vector2(0.92f, 0.39f),
                Security = 0.5f,
                SecurityBand = "medium",
                Pvp = false,
                Safe = false,
                Threat = "medium",
                Resources = new[] { "Ferrite", "Lumen", "Pyrene", "Scrap", "Circuitry", "Amber Plasma" },
                Gates = new[] { "hub" },
            },
            new SectorNode
            {
                Id = "foundry",
                Name = "The Foundry",
                LevelRange = "Lv 30-40",
                Subtitle = "Dense Industrial Ore Belt",
                Description = "Scorched industrial extraction zone rich in Pyrene (+60%) and Qubite (+40%) veins under medium pirate pressure.",
                Coords = new Vector3(74f, 14f, 24f),
                MapUv = new Vector2(0.92f, 0.82f),
                Security = 0.4f,
                SecurityBand = "low",
                Pvp = false,
                Safe = false,
                Threat = "medium",
                Resources = new[] { "Ferrite (1.25x)", "Pyrene (1.6x)", "Qubite (1.4x)", "Solar Gas" },
                Gates = new[] { "hub", "drift", "reach" },
            },
            new SectorNode
            {
                Id = "reach",
                Name = "Shattered Reach",
                LevelRange = "Lv 40-50",
                Subtitle = "Derelict Capital Graveyard",
                Description = "Broken dreadnought hulks packed with high-tier salvage (+75%) and encrypted vaults (+2 hack tier). High-threat PvE frontier.",
                Coords = new Vector3(68f, -32f, 72f),
                MapUv = new Vector2(0.58f, 0.82f),
                Security = 0.2f,
                SecurityBand = "high-threat",
                Pvp = false,
                Safe = false,
                Threat = "extreme",
                Resources = new[] { "Scrap", "Circuitry", "Pirate Core", "Hunter Core", "Aether Fume" },
                Gates = new[] { "hub", "foundry", "rim" },
            },
            new SectorNode
            {
                Id = "rim",
                Name = "Black Rim",
                LevelRange = "Lv 50-60",
                Subtitle = "PvE Endgame Qubite Expanse",
                Description = "Elite Hunter patrols guard Qubite and Prismatic seams. This is a PvE sector. You keep your cargo if your ship is destroyed.",
                Coords = new Vector3(18f, -24f, 58f),
                MapUv = new Vector2(0.08f, 0.64f),
                Security = 0.1f,
                SecurityBand = "endgame",
                Pvp = false,
                Safe = false,
                Threat = "endgame",
                Resources = new[] { "Pyrene", "Qubite", "Prismatic Qubite", "Hunter Core", "Void Condensate" },
                Gates = new[] { "hub" },
            },
        };

        const string CrucibleNodeId = "crucible";
        static readonly Color SolarisCyan = new Color(0.235f, 0.941f, 1f, 1f);     // #3cf0ff
        static readonly Color ObsidianMagenta = new Color(1f, 0.302f, 0.722f, 1f); // #ff4db8

        string selectedSectorId = "hub";
        string selectionPilot;
        int selectionGeneration = -1;
        Vector2 detailsScroll, listScroll;
        bool revealSector;
        float lastListHeight;
        const float SectorRow = 34f;

        int SectorIndex => selectedSectorId == CrucibleNodeId ? DefaultSectors.Length
            : Math.Max(0, Array.FindIndex(DefaultSectors, s => s.Id == selectedSectorId));

        void SelectSector(string id)
        {
            selectedSectorId = id;
            detailsScroll = Vector2.zero;
            revealSector = true;
        }

        public void Navigate(Keyboard keyboard, Gamepad pad, MenuPadPulse pulse)
        {
            if (!Open) return;
            int index = SectorIndex;
            int count = DefaultSectors.Length + 1;
            bool previous = (keyboard?.upArrowKey.wasPressedThisFrame ?? false)
                || (keyboard?.leftArrowKey.wasPressedThisFrame ?? false) || (pad != null && (pulse.Up || pulse.Left));
            bool next = (keyboard?.downArrowKey.wasPressedThisFrame ?? false)
                || (keyboard?.rightArrowKey.wasPressedThisFrame ?? false) || (pad != null && (pulse.Down || pulse.Right));
            if (previous != next)
            {
                index = (index + (previous ? count - 1 : 1)) % count;
                SelectSector(index == DefaultSectors.Length ? CrucibleNodeId : DefaultSectors[index].Id);
            }
            if ((keyboard?.pageUpKey.wasPressedThisFrame ?? false) || (pad?.leftShoulder.wasPressedThisFrame ?? false))
                detailsScroll.y = Mathf.Max(0, detailsScroll.y - 128f);
            if ((keyboard?.pageDownKey.wasPressedThisFrame ?? false) || (pad?.rightShoulder.wasPressedThisFrame ?? false))
                detailsScroll.y += 128f;
        }

        // Cached optional NativeUiTheme.UiScale reflection
        static bool uiScaleChecked;
        static PropertyInfo uiScaleProp;

        // Reusable textures & styles
        Texture2D whiteTex;
        Texture2D circleTex;
        Texture2D ringTex;
        Texture2D gradientTex;
        Texture2D btnNormalTex;
        Texture2D btnHoverTex;
        int themeRev = -1;

        GUIStyle headerStyle;
        GUIStyle sectionStyle;
        GUIStyle titleStyle;
        GUIStyle bodyStyle;
        GUIStyle dimStyle;
        GUIStyle badgeStyle;
        GUIStyle nodeNameStyle;
        GUIStyle nodeSubStyle;
        GUIStyle actionBtnStyle;

        public void SetOpen(bool open, Game game = null)
        {
            if (Open == open) return;
            Open = open;
            if (Open && game != null)
            {
                if (selectionGeneration != game.Generation || selectionPilot != game.PilotId)
                {
                    selectionGeneration = game.Generation;
                    selectionPilot = game.PilotId;
                    SelectSector(FindSector(NormalizeSectorId(game.Sector))?.Id ?? "hub");
                }
                revealSector = true;
                game.SendStarMapRequest();
                game.SendMetaEventRequest();
                game.SendWvw("snapshot");
                if (game.PilotProgression == null)
                    game.SendProgressionRequest();
            }
        }

        public void Close() => SetOpen(false);

        void EnsureResources()
        {
            if (whiteTex == null) whiteTex = MakeSolid(Color.white);
            if (circleTex == null) circleTex = MakeCircleTexture(64, false);
            if (ringTex == null) ringTex = MakeCircleTexture(64, true);

            if (gradientTex != null && themeRev == NativeUiTheme.Revision && headerStyle != null)
                return;

            themeRev = NativeUiTheme.Revision;
            DestroyTex(ref gradientTex);
            DestroyTex(ref btnNormalTex);
            DestroyTex(ref btnHoverTex);

            gradientTex = new Texture2D(64, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            gradientTex.wrapMode = TextureWrapMode.Clamp;
            for (int x = 0; x < 64; x++)
                gradientTex.SetPixel(x, 0, Color.Lerp(NativeUiTheme.Secondary, NativeUiTheme.Accent, x / 63f));
            gradientTex.Apply(false, true);

            btnNormalTex = MakeSolid(NativeUiTheme.SurfaceHi);
            btnHoverTex = MakeSolid(NativeUiTheme.SurfaceHover);

            headerStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 18,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);
            headerStyle.normal.textColor = NativeUiTheme.InkBright;

            sectionStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);
            sectionStyle.normal.textColor = NativeUiTheme.Secondary;

            titleStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);
            titleStyle.normal.textColor = NativeUiTheme.InkBright;

            bodyStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.UpperLeft,
                wordWrap = true,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraRegular);
            bodyStyle.normal.textColor = NativeUiTheme.Ink;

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
                fontSize = 10,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(3, 3, 0, 0),
            }, NativeFonts.Face.OxaniumSemiBold);

            nodeNameStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.UpperCenter,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);
            nodeNameStyle.normal.textColor = NativeUiTheme.InkBright;

            nodeSubStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                alignment = TextAnchor.UpperCenter,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraRegular);
            nodeSubStyle.normal.textColor = NativeUiTheme.InkDim;

            actionBtnStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.button)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(8, 8, 3, 3),
            }, NativeFonts.Face.OxaniumSemiBold);
            actionBtnStyle.normal.background = btnNormalTex;
            actionBtnStyle.hover.background = btnHoverTex;
            actionBtnStyle.active.background = btnHoverTex;
            actionBtnStyle.normal.textColor = NativeUiTheme.InkBright;
            actionBtnStyle.hover.textColor = NativeUiTheme.Secondary;
            actionBtnStyle.active.textColor = NativeUiTheme.Secondary;
        }

        void OnDestroy()
        {
            DestroyTex(ref whiteTex);
            DestroyTex(ref circleTex);
            DestroyTex(ref ringTex);
            DestroyTex(ref gradientTex);
            DestroyTex(ref btnNormalTex);
            DestroyTex(ref btnHoverTex);
        }

        void OnGUI()
        {
            if (!Open) return;

            if (!App) App = GetComponent<NativeApp>();
            var host = App;
            var game = host?.CurrentGame;
            if (host == null || game == null || !game.Welcomed || game.Fatal)
            {
                Close();
                return;
            }

            EnsureResources();
            GUI.depth = -22;

            // Prefer the requested scale. In short windows use a sector list,
            // not an off-screen fixed canvas with an unreachable Close button.
            float scale = Mathf.Min(GetUiScale(), Mathf.Min(Screen.width / 580f, Screen.height / 320f));
            float virtualW = Screen.width / scale;
            float virtualH = Screen.height / scale;
            Matrix4x4 prevMatrix = GUI.matrix;
            if (Mathf.Abs(scale - 1f) > 0.001f)
                GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            try
            {
                // Dimmed fullscreen backdrop
                DrawRect(new Rect(0f, 0f, virtualW, virtualH), NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, 0.80f));

                float panelW = Mathf.Min(virtualW - 20f, Mathf.Clamp(virtualW * .9f, 860f, 1120f));
                float panelH = Mathf.Min(virtualH - 20f, Mathf.Clamp(virtualH * .9f, 580f, 720f));
                bool compact = panelW < 850f || panelH < 530f;
                Rect panel = new Rect((virtualW - panelW) * 0.5f, (virtualH - panelH) * 0.5f, panelW, panelH);

                // Outer glow + surface + border + top gradient strip
                DrawRect(new Rect(panel.x - 2f, panel.y - 2f, panel.width + 4f, panel.height + 4f),
                    NativeUiTheme.WithAlpha(NativeUiTheme.Secondary, 0.24f));
                DrawRect(panel, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, 0.97f));
                DrawBorder(panel, NativeUiTheme.BorderStrong, 1.5f);
                GUI.DrawTexture(new Rect(panel.x, panel.y, panel.width, 3f), gradientTex);

                float pad = 16f;
                float y = panel.y + 12f;

                // Header
                GUI.Label(new Rect(panel.x + pad, y, panelW - 340f, 26f),
                    compact ? "STAR MAP" : "GALAXY STAR MAP · JUMP-GATE NETWORK", headerStyle);

                int pilotLv = Math.Max(1, ReadInt(game.PilotProgression, "level", 1));
                Rect lvPill = new Rect(panel.xMax - pad - 294f, y + 1f, 100f, 24f);
                DrawRect(lvPill, NativeUiTheme.WithAlpha(EndgameMagenta, 0.18f));
                DrawBorder(lvPill, EndgameMagenta, 1f);
                badgeStyle.normal.textColor = NativeUiTheme.InkBright;
                GUI.Label(lvPill, "PILOT LV " + pilotLv, badgeStyle);

                if (GUI.Button(new Rect(panel.xMax - pad - 186f, y + 1f, 92f, 26f), "REFRESH", actionBtnStyle))
                {
                    game.SendStarMapRequest();
                    game.SendMetaEventRequest();
                    game.SendWvw("snapshot");
                }

                if (GUI.Button(new Rect(panel.xMax - pad - 86f, y + 1f, 86f, 26f), "CLOSE", actionBtnStyle))
                {
                    Close();
                    return;
                }

                y += 31f;
                dimStyle.normal.textColor = NativeUiTheme.Ink;
                GUI.Label(new Rect(panel.x + pad, y, panelW - 2f * pad, 20f),
                    "Arrows / D-pad   Sector     ·     PgUp / PgDn or LB / RB   Details     ·     Esc / B   Back", dimStyle);
                y += 22f;

                // Main split: Left Star Map canvas, Right Sector Details & Route Sidebar
                float sideW = compact ? Mathf.Min(panelW - 230f, 390f) : Mathf.Clamp(panel.width * .34f, 315f, 360f);
                float mapW = panel.width - pad * 2f - sideW - 12f;
                float bodyH = panel.yMax - y - pad;

                Rect mapRect = new Rect(panel.x + pad, y, mapW, bodyH);
                Rect sideRect = new Rect(mapRect.xMax + 12f, y, sideW, bodyH);

                string currentSector = NormalizeSectorId(game.Sector);
                var playerCounts = BuildPlayerCounts(game);
                var worldEvents = BuildWorldEventMap(game);
                var metaEvents = BuildMetaEventMap(game);
                var route = selectedSectorId == CrucibleNodeId ? null : ComputeShortestRoute(currentSector, selectedSectorId);

                if (compact) DrawSectorList(mapRect, currentSector);
                else DrawStarMapCanvas(game, mapRect, currentSector, playerCounts, worldEvents, metaEvents, route);

                bool gardenLocator = ShowGardenLocator(game.World, selectedSectorId);
                float detailsHeight = Mathf.Max(gardenLocator ? 636f : 536f, sideRect.height);
                float scrollWidth = detailsHeight > sideRect.height ? 20f : 0f;
                var content = new Rect(0, 0, sideRect.width - scrollWidth, detailsHeight);
                detailsScroll = GUI.BeginScrollView(sideRect, detailsScroll, content);
                try { DrawSectorSidebar(game, content, currentSector, playerCounts, worldEvents, metaEvents, route); }
                finally { GUI.EndScrollView(); }
            }
            finally
            {
                GUI.matrix = prevMatrix;
            }
        }

        void DrawSectorList(Rect rect, string currentSector)
        {
            int count = DefaultSectors.Length + 1;
            float width = rect.width - (count * SectorRow > rect.height ? 20f : 0f);
            if (revealSector || lastListHeight != rect.height)
            {
                lastListHeight = rect.height;
                float top = SectorIndex * SectorRow;
                listScroll.y = NativePanelLayout.KeepVisible(listScroll.y, top, top + SectorRow, rect.height);
                revealSector = false;
            }
            listScroll = GUI.BeginScrollView(rect, listScroll, new Rect(0, 0, width, count * SectorRow));
            try
            {
                for (int i = 0; i < count; i++)
                {
                    var node = i == DefaultSectors.Length ? null : DefaultSectors[i];
                    string id = node?.Id ?? CrucibleNodeId;
                    string name = node?.Name ?? "The Crucible";
                    var row = new Rect(0, i * SectorRow, width, SectorRow - 3f);
                    if (GUI.Button(row, name, actionBtnStyle)) SelectSector(id);
                    if (id == selectedSectorId) DrawBorder(row, NativeUiTheme.Secondary, 2f);
                    if (id == currentSector) DrawRect(new Rect(row.x + 4f, row.y + 6f, 3f, 18f), NativeUiTheme.Gold);
                }
            }
            finally { GUI.EndScrollView(); }
        }

        void DrawStarMapCanvas(
            Game game,
            Rect mapRect,
            string currentSector,
            Dictionary<string, int> playerCounts,
            Dictionary<string, string> worldEvents,
            Dictionary<string, JObject> metaEvents,
            List<string> route)
        {
            DrawRect(mapRect, NativeUiTheme.InputBg);
            DrawBorder(mapRect, NativeUiTheme.Border, 1f);

            // Subtle synthwave coordinate grid
            Color gridCol = NativeUiTheme.WithAlpha(NativeUiTheme.BorderSubtle, 0.35f);
            for (int gx = 1; gx < 8; gx++)
            {
                float x = mapRect.x + mapRect.width * (gx / 8f);
                DrawRect(new Rect(x, mapRect.y, 1f, mapRect.height), gridCol);
            }
            for (int gy = 1; gy < 6; gy++)
            {
                float y = mapRect.y + mapRect.height * (gy / 6f);
                DrawRect(new Rect(mapRect.x, y, mapRect.width, 1f), gridCol);
            }

            // Subtle decorative stars
            for (int i = 0; i < 28; i++)
            {
                float sx = mapRect.x + ((i * 197 + 43) % 997) / 997f * mapRect.width;
                float sy = mapRect.y + ((i * 313 + 71) % 991) / 991f * mapRect.height;
                float sz = (i % 3 == 0) ? 2.5f : 1.5f;
                float alpha = 0.16f + 0.18f * Mathf.Sin(Time.realtimeSinceStartup * 1.4f + i * 1.7f);
                DrawRect(new Rect(sx, sy, sz, sz), NativeUiTheme.WithAlpha(NativeUiTheme.InkBright, alpha));
            }

            // Compute screen positions for all connected sectors.
            var positions = new Dictionary<string, Vector2>(StringComparer.Ordinal);
            float padX = 58f;
            float padY = 54f;
            float usableW = Mathf.Max(120f, mapRect.width - padX * 2f);
            float usableH = Mathf.Max(120f, mapRect.height - padY * 2f);
            for (int i = 0; i < DefaultSectors.Length; i++)
            {
                var s = DefaultSectors[i];
                positions[s.Id] = new Vector2(
                    mapRect.x + padX + s.MapUv.x * usableW,
                    mapRect.y + padY + s.MapUv.y * usableH);
            }

            // Build route edge lookup
            var routeEdges = new HashSet<string>(StringComparer.Ordinal);
            if (route != null && route.Count > 1)
            {
                for (int i = 0; i < route.Count - 1; i++)
                {
                    routeEdges.Add(EdgeKey(route[i], route[i + 1]));
                }
            }

            // Draw jump-gate edges (glowing base + highlighted route)
            var drawnEdges = new HashSet<string>(StringComparer.Ordinal);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.realtimeSinceStartup * 3.6f);
            for (int i = 0; i < DefaultSectors.Length; i++)
            {
                var s = DefaultSectors[i];
                Vector2 a = positions[s.Id];
                for (int g = 0; g < s.Gates.Length; g++)
                {
                    string targetId = s.Gates[g];
                    string key = EdgeKey(s.Id, targetId);
                    if (!drawnEdges.Add(key) || !positions.TryGetValue(targetId, out Vector2 b)) continue;

                    bool onRoute = routeEdges.Contains(key);
                    if (onRoute)
                    {
                        DrawLine(a, b, 6.5f, NativeUiTheme.WithAlpha(NativeUiTheme.Secondary, 0.25f + 0.20f * pulse));
                        DrawLine(a, b, 2.5f, Color.Lerp(NativeUiTheme.Secondary, NativeUiTheme.Accent, 0.35f + 0.35f * pulse));
                    }
                    else
                    {
                        DrawLine(a, b, 4.0f, NativeUiTheme.WithAlpha(NativeUiTheme.BorderStrong, 0.18f));
                        DrawLine(a, b, 1.5f, NativeUiTheme.WithAlpha(NativeUiTheme.BorderStrong, 0.62f));
                    }
                }
            }

            // Draw all sector nodes.
            for (int i = 0; i < DefaultSectors.Length; i++)
            {
                var s = DefaultSectors[i];
                Vector2 p = positions[s.Id];
                bool isHere = string.Equals(s.Id, currentSector, StringComparison.Ordinal);
                bool isSel = string.Equals(s.Id, selectedSectorId, StringComparison.Ordinal);
                bool hasEvent = worldEvents.ContainsKey(s.Id);
                metaEvents.TryGetValue(s.Id, out JObject metaObj);
                int metaStage = metaObj != null ? ReadInt(metaObj, "stage", 0) : 0;
                bool hasMetaActive = metaObj != null && metaStage >= 1 && metaStage <= 3;
                bool hasMetaBoss = hasMetaActive && (metaStage >= 3 || metaObj["boss"] is JObject);
                int players = playerCounts.TryGetValue(s.Id, out int cnt) ? cnt : 0;

                Color secColor = SecurityRingColor(s);
                float nodeR = s.Id == "hub" ? 20f : 16f;

                // Pulsing gold/magenta World Boss ring (takes priority over standard event ring)
                if (hasMetaBoss)
                {
                    float bossR = nodeR + 12f + 6f * pulse;
                    Color bossRingCol = Color.Lerp(NativeUiTheme.Gold, ObsidianMagenta, pulse);
                    DrawCircle(p, bossR, ringTex, NativeUiTheme.WithAlpha(bossRingCol, 0.55f + 0.40f * pulse));
                    DrawCircle(p, nodeR + 7f + 2f * pulse, ringTex, NativeUiTheme.WithAlpha(NativeUiTheme.Gold, 0.85f));
                }
                else if (hasMetaActive || hasEvent)
                {
                    float evR = nodeR + 10f + 5f * pulse;
                    Color ringCol = hasMetaActive ? NativeUiTheme.Gold : NativeUiTheme.Accent;
                    DrawCircle(p, evR, ringTex, NativeUiTheme.WithAlpha(ringCol, 0.45f + 0.45f * pulse));
                }

                // "YOU ARE HERE" beacon ring
                if (isHere)
                {
                    float hereR = nodeR + 6f + 3f * Mathf.Sin(Time.realtimeSinceStartup * 4.5f);
                    DrawCircle(p, hereR, ringTex, NativeUiTheme.WithAlpha(NativeUiTheme.Secondary, 0.90f));
                }

                // Selection outer halo
                if (isSel)
                {
                    DrawCircle(p, nodeR + 4f, circleTex, NativeUiTheme.WithAlpha(NativeUiTheme.InkBright, 0.18f));
                    DrawCircle(p, nodeR + 4f, ringTex, NativeUiTheme.InkBright);
                }

                // Node body + security-color ring
                DrawCircle(p, nodeR, circleTex, NativeUiTheme.SurfaceHi);
                DrawCircle(p, nodeR, ringTex, secColor);
                DrawCircle(p, nodeR * 0.45f, circleTex, NativeUiTheme.WithAlpha(secColor, 0.85f));

                // Click hitbox
                Rect hit = new Rect(p.x - nodeR - 10f, p.y - nodeR - 10f, (nodeR + 10f) * 2f, (nodeR + 10f) * 2f);
                if (GUI.Button(hit, "", GUIStyle.none))
                    SelectSector(s.Id);

                // Live player count badge (top-right of node)
                if (players > 0 || isHere)
                {
                    int displayPlayers = Mathf.Max(players, isHere ? 1 : 0);
                    Rect pBadge = new Rect(p.x + nodeR - 4f, p.y - nodeR - 6f, 34f, 16f);
                    DrawRect(pBadge, NativeUiTheme.Surface);
                    DrawBorder(pBadge, NativeUiTheme.Secondary, 1f);
                    badgeStyle.normal.textColor = NativeUiTheme.Secondary;
                    GUI.Label(pBadge, displayPlayers + "P", badgeStyle);
                }

                // Pulsing Meta-Event / World Boss / World Event tag (top-left of node)
                if (hasMetaBoss)
                {
                    Rect evBadge = new Rect(p.x - nodeR - 58f, p.y - nodeR - 6f, 68f, 16f);
                    Color bossCol = Color.Lerp(NativeUiTheme.Gold, ObsidianMagenta, pulse * 0.5f);
                    DrawRect(evBadge, NativeUiTheme.WithAlpha(bossCol, 0.30f));
                    DrawBorder(evBadge, bossCol, 1f);
                    badgeStyle.normal.textColor = NativeUiTheme.Gold;
                    GUI.Label(evBadge, "WORLD BOSS", badgeStyle);
                }
                else if (hasMetaActive)
                {
                    Rect evBadge = new Rect(p.x - nodeR - 46f, p.y - nodeR - 6f, 54f, 16f);
                    DrawRect(evBadge, NativeUiTheme.WithAlpha(NativeUiTheme.Gold, 0.24f));
                    DrawBorder(evBadge, NativeUiTheme.Gold, 1f);
                    badgeStyle.normal.textColor = NativeUiTheme.Gold;
                    GUI.Label(evBadge, "META S" + metaStage, badgeStyle);
                }
                else if (hasEvent)
                {
                    Rect evBadge = new Rect(p.x - nodeR - 34f, p.y - nodeR - 6f, 42f, 16f);
                    DrawRect(evBadge, NativeUiTheme.WithAlpha(NativeUiTheme.Accent, 0.28f));
                    DrawBorder(evBadge, NativeUiTheme.Accent, 1f);
                    badgeStyle.normal.textColor = NativeUiTheme.Accent;
                    GUI.Label(evBadge, "EVENT", badgeStyle);
                }

                // "YOU ARE HERE" pill above node
                if (isHere)
                {
                    Rect herePill = new Rect(p.x - 48f, p.y - nodeR - 25f, 96f, 16f);
                    DrawRect(herePill, NativeUiTheme.WithAlpha(NativeUiTheme.Secondary, 0.24f));
                    DrawBorder(herePill, NativeUiTheme.Secondary, 1f);
                    badgeStyle.normal.textColor = NativeUiTheme.InkBright;
                    GUI.Label(herePill, "YOU ARE HERE", badgeStyle);
                }

                // Sector Name & Level Range below node
                nodeNameStyle.normal.textColor = isSel ? NativeUiTheme.InkBright : NativeUiTheme.Ink;
                GUI.Label(new Rect(p.x - 68f, p.y + nodeR + 4f, 136f, 16f), s.Name, nodeNameStyle);
                nodeSubStyle.normal.textColor = secColor;
                GUI.Label(new Rect(p.x - 68f, p.y + nodeR + 19f, 136f, 14f), s.LevelRange, nodeSubStyle);
            }

            // Special Warfront Node Card: The Crucible (2-Team Auto-Balanced PvPvE)
            DrawCrucibleBeaconCard(game, mapRect, pulse);

            // Legend bar along bottom of map
            Rect leg = new Rect(mapRect.x + 10f, mapRect.yMax - 28f, mapRect.width - 20f, 20f);
            DrawRect(leg, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, 0.85f));
            DrawBorder(leg, NativeUiTheme.BorderSubtle, 1f);
            float lx = leg.x + 10f;
            lx = DrawLegendDot(lx, leg.y + 4f, NativeUiTheme.Secondary, "PVE SAFE");
            lx = DrawLegendDot(lx, leg.y + 4f, NativeUiTheme.Gold, "CONTESTED / BOSS");
            lx = DrawLegendDot(lx, leg.y + 4f, EndgameMagenta, "ENDGAME");
            DrawLegendDot(lx, leg.y + 4f, NativeUiTheme.Accent, "WARFRONT / EVENT");
        }

        void DrawCrucibleBeaconCard(Game game, Rect mapRect, float pulse)
        {
            Rect card = new Rect(mapRect.x + 12f, mapRect.yMax - 122f, Mathf.Min(236f, mapRect.width * 0.42f), 86f);
            bool isSel = string.Equals(selectedSectorId, CrucibleNodeId, StringComparison.Ordinal);

            Color borderCol = isSel
                ? NativeUiTheme.InkBright
                : Color.Lerp(SolarisCyan, ObsidianMagenta, pulse);
            DrawRect(new Rect(card.x - 1f, card.y - 1f, card.width + 2f, card.height + 2f),
                NativeUiTheme.WithAlpha(borderCol, isSel ? 0.35f : 0.22f));
            DrawRect(card, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, 0.94f));
            DrawBorder(card, borderCol, isSel ? 1.5f : 1f);
            DrawRect(new Rect(card.x, card.y, card.width * 0.5f, 3f), SolarisCyan);
            DrawRect(new Rect(card.x + card.width * 0.5f, card.y, card.width * 0.5f, 3f), ObsidianMagenta);

            // Beacon dot + title
            DrawCircle(new Vector2(card.x + 15f, card.y + 18f), 6f + 1.5f * pulse, ringTex, borderCol);
            DrawCircle(new Vector2(card.x + 15f, card.y + 18f), 4f, circleTex, ObsidianMagenta);

            nodeNameStyle.alignment = TextAnchor.MiddleLeft;
            nodeNameStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(card.x + 26f, card.y + 7f, card.width - 34f, 16f), "THE CRUCIBLE · WARFRONT", nodeNameStyle);
            nodeNameStyle.alignment = TextAnchor.UpperCenter;

            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(card.x + 10f, card.y + 24f, card.width - 20f, 14f), "2-Team Auto-Balanced PvPvE", dimStyle);

            // Live Solaris vs Obsidian scores
            var scores = game?.WvwState?["scores"] as JObject;
            int solScore = ReadInt(scores, "solaris", 0);
            int obsScore = ReadInt(scores, "obsidian", 0);
            int total = Math.Max(1, solScore + obsScore);
            float solRatio = (solScore == 0 && obsScore == 0) ? 0.5f : Mathf.Clamp01((float)solScore / total);

            Rect bar = new Rect(card.x + 10f, card.y + 42f, card.width - 20f, 12f);
            DrawRect(bar, NativeUiTheme.CockpitTrack);
            DrawRect(new Rect(bar.x, bar.y, bar.width * solRatio, bar.height), SolarisCyan);
            DrawRect(new Rect(bar.x + bar.width * solRatio, bar.y, bar.width * (1f - solRatio), bar.height), ObsidianMagenta);
            DrawBorder(bar, NativeUiTheme.Border, 1f);

            dimStyle.normal.textColor = SolarisCyan;
            GUI.Label(new Rect(card.x + 10f, card.y + 58f, (card.width - 20f) * 0.5f, 18f),
                "SOLARIS " + solScore.ToString("N0", CultureInfo.InvariantCulture), dimStyle);

            badgeStyle.normal.textColor = ObsidianMagenta;
            GUI.Label(new Rect(card.x + 10f + (card.width - 20f) * 0.5f, card.y + 58f, (card.width - 20f) * 0.5f, 18f),
                "OBSIDIAN " + obsScore.ToString("N0", CultureInfo.InvariantCulture), badgeStyle);

            if (GUI.Button(card, "", GUIStyle.none))
                SelectSector(CrucibleNodeId);
        }

        float DrawLegendDot(float x, float y, Color c, string label)
        {
            DrawCircle(new Vector2(x + 6f, y + 6f), 5f, circleTex, c);
            dimStyle.normal.textColor = NativeUiTheme.Ink;
            float w = label.Length * 6.5f + 16f;
            GUI.Label(new Rect(x + 15f, y - 1f, w, 15f), label, dimStyle);
            return x + w + 18f;
        }

        static bool ShowGardenLocator(World world, string selected) => world != null && world.Ready
            && world.HasGateOrbit && (selected == "hub" || selected == "greenhouse");

        // Top-down Hub-local inset, not a change to the inter-sector topology.
        public static Vector2 GardenMapPoint(V3 gate, Vector2 center, float metersToPixels) =>
            center + new Vector2((float)gate.X, (float)-gate.Z) * metersToPixels;

        void DrawGardenLocator(V3 gate, Rect box)
        {
            DrawRect(box, NativeUiTheme.SurfaceMid);
            DrawBorder(box, NativeUiTheme.BorderSubtle, 1f);
            var center = new Vector2(box.x + 47f, box.center.y);
            const float scale = 33f / 1860f;
            Color green = SectorGateVisual.GreenhouseBeacon;
            DrawCircle(center, 33f, ringTex, NativeUiTheme.Border);
            DrawCircle(center, 3f, circleTex, NativeUiTheme.InkBright);
            DrawCircle(GardenMapPoint(gate, center, scale), 5f, circleTex, green);
            bodyStyle.normal.textColor = green;
            GUI.Label(new Rect(box.x + 94f, box.y + 16f, box.width - 98f, 28f), "HUB · GREENHOUSE GATE", bodyStyle);
            dimStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(box.x + 94f, box.y + 51f, box.width - 98f, 22f),
                "Altitude " + Math.Round(gate.Y) + " m", dimStyle);
        }

        void DrawSectorSidebar(
            Game game,
            Rect side,
            string currentSector,
            Dictionary<string, int> playerCounts,
            Dictionary<string, string> worldEvents,
            Dictionary<string, JObject> metaEvents,
            List<string> route)
        {
            DrawRect(side, NativeUiTheme.SurfaceCard);
            DrawBorder(side, NativeUiTheme.BorderSubtle, 1f);

            if (string.Equals(selectedSectorId, CrucibleNodeId, StringComparison.Ordinal))
            {
                DrawCrucibleSidebar(game, side);
                return;
            }

            var sel = FindSector(selectedSectorId) ?? DefaultSectors[0];
            Color secColor = SecurityRingColor(sel);

            float pad = 14f;
            float y = side.y + 12f;
            float iw = side.width - pad * 2f;

            // Top accent bar
            DrawRect(new Rect(side.x, side.y, side.width, 3f), secColor);

            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(side.x + pad, y, iw, 22f), sel.Name.ToUpperInvariant(), titleStyle);
            y += 22f;

            dimStyle.normal.textColor = secColor;
            GUI.Label(new Rect(side.x + pad, y, iw, 18f), sel.LevelRange + "  ·  " + sel.Subtitle, dimStyle);
            y += 24f;

            // Security & Live Players pills
            string secLabel = sel.Id == "gravlab" ? "PVE TRAINING · NO PVP"
                : sel.SecurityBand == "endgame"
                ? "PVE ENDGAME (LV 50-60)"
                : sel.Safe
                    ? "PVE SAFE · SEC " + sel.Security.ToString("0.0", CultureInfo.InvariantCulture)
                    : "PVE CONTESTED · SEC " + sel.Security.ToString("0.0", CultureInfo.InvariantCulture);

            Rect secPill = new Rect(side.x + pad, y, iw * 0.62f, 22f);
            DrawRect(secPill, NativeUiTheme.WithAlpha(secColor, 0.16f));
            DrawBorder(secPill, secColor, 1f);
            badgeStyle.normal.textColor = secColor;
            GUI.Label(secPill, secLabel, badgeStyle);

            int pCount = playerCounts.TryGetValue(sel.Id, out int pc) ? pc : 0;
            if (sel.Id == currentSector && pCount == 0) pCount = 1;
            Rect plyPill = new Rect(secPill.xMax + 6f, y, iw - secPill.width - 6f, 22f);
            DrawRect(plyPill, NativeUiTheme.WithAlpha(NativeUiTheme.Secondary, 0.14f));
            DrawBorder(plyPill, NativeUiTheme.Secondary, 1f);
            badgeStyle.normal.textColor = NativeUiTheme.Secondary;
            GUI.Label(plyPill, sel.Id == "greenhouse" ? "PRIVATE" : pCount + " PILOTS", badgeStyle);
            y += 30f;

            // Shortest Jump-Gate Route from current sector
            GUI.Label(new Rect(side.x + pad, y, iw, 18f), "JUMP-GATE ROUTE", sectionStyle);
            y += 20f;

            Rect routeBox = new Rect(side.x + pad, y, iw, 94f);
            DrawRect(routeBox, NativeUiTheme.SurfaceMid);
            DrawBorder(routeBox, NativeUiTheme.BorderSubtle, 1f);

            float ry = routeBox.y + 8f;
            if (sel.Id == currentSector)
            {
                badgeStyle.normal.textColor = NativeUiTheme.Secondary;
                GUI.Label(new Rect(routeBox.x + 8f, ry, routeBox.width - 16f, 20f), "YOU ARE CURRENTLY IN THIS SECTOR", badgeStyle);
            }
            else if (route == null || route.Count < 2)
            {
                dimStyle.normal.textColor = NativeUiTheme.InkDim;
                GUI.Label(new Rect(routeBox.x + 8f, ry, routeBox.width - 16f, 24f), "No jump-gate route available.", dimStyle);
            }
            else
            {
                int hops = route.Count - 1;
                badgeStyle.normal.textColor = NativeUiTheme.Secondary;
                GUI.Label(new Rect(routeBox.x + 8f, ry, routeBox.width - 16f, 18f),
                    "SHORTEST ROUTE: " + hops + (hops == 1 ? " JUMP" : " JUMPS"), badgeStyle);
                ry += 22f;

                var stepNames = new List<string>(route.Count);
                for (int i = 0; i < route.Count; i++)
                {
                    var node = FindSector(route[i]);
                    stepNames.Add(node != null ? node.Name : route[i].ToUpperInvariant());
                }
                string chain = string.Join("  →  ", stepNames);
                bodyStyle.normal.textColor = NativeUiTheme.InkBright;
                GUI.Label(new Rect(routeBox.x + 10f, ry, routeBox.width - 20f, Mathf.Max(20f, routeBox.yMax - ry - 6f)),
                    chain, NativeFonts.ForText(bodyStyle, chain));
            }

            y = routeBox.yMax + 10f;
            if (ShowGardenLocator(game.World, sel.Id))
            {
                DrawGardenLocator(game.World.GardenGatePosition, new Rect(side.x + pad, y, iw, 90f));
                y += 100f;
            }

            // Description
            bodyStyle.normal.textColor = NativeUiTheme.Ink;
            GUI.Label(new Rect(side.x + pad, y, iw, 64f), sel.Description, bodyStyle);
            y += 68f;

            // Ores & Resources
            GUI.Label(new Rect(side.x + pad, y, iw, 18f), "RESOURCES & ACTIVITIES", sectionStyle);
            y += 20f;
            string resText = sel.Resources != null && sel.Resources.Length > 0
                ? string.Join("  ·  ", sel.Resources)
                : "Station Services";
            bodyStyle.normal.textColor = NativeUiTheme.Gold;
            float resourceHeight = Mathf.Max(36f, bodyStyle.CalcHeight(new GUIContent(resText), iw));
            GUI.Label(new Rect(side.x + pad, y, iw, resourceHeight), resText, bodyStyle);
            y += resourceHeight + 4f;

            // Active Meta-Event / World Event box
            GUI.Label(new Rect(side.x + pad, y, iw, 18f), sel.Id == "greenhouse" ? "FIND SEEDS"
                : sel.Id == "gravlab" ? "FLIGHT CONTROLS" : "SECTOR META & WORLD EVENTS", sectionStyle);
            y += 20f;
            if (sel.Id == "greenhouse")
            {
                bodyStyle.normal.textColor = NativeUiTheme.InkBright;
                GUI.Label(new Rect(side.x + pad, y, iw, 44f), "Search wrecks and mine asteroid cores. Try Haven first.", bodyStyle);
                y += 48f;
            }
            else if (sel.Id == "gravlab")
            {
                string key = App.InputCardHint("engine");
                string controls = "[" + key + "] Coast or restart engines. GRAV shows the pull relative to your ship.";
                bodyStyle.normal.textColor = NativeUiTheme.InkBright;
                GUI.Label(new Rect(side.x + pad, y, iw, 44f), controls, NativeFonts.ForText(bodyStyle, controls));
                y += 48f;
            }
            else if (metaEvents.TryGetValue(sel.Id, out JObject metaObj) && ReadInt(metaObj, "stage", 0) >= 1 && ReadInt(metaObj, "stage", 0) <= 3)
            {
                int st = ReadInt(metaObj, "stage", 1);
                string mName = (string)metaObj["name"] ?? "Sector Meta-Event";
                var mBoss = metaObj["boss"] as JObject;
                bool isBoss = st >= 3 || mBoss != null;
                Color mCol = isBoss ? NativeUiTheme.Gold : NativeUiTheme.Secondary;
                Rect evBox = new Rect(side.x + pad, y, iw, 48f);
                DrawRect(evBox, NativeUiTheme.WithAlpha(mCol, 0.16f));
                DrawBorder(evBox, mCol, 1f);
                string line1 = isBoss
                    ? "WORLD BOSS · PHASE " + Math.Max(1, ReadInt(mBoss, "phase", 1))
                    : "META STAGE " + st + "/3";
                string line2 = isBoss && mBoss != null
                    ? ((string)mBoss["name"] ?? mName) + " (" + ReadInt(mBoss, "hp", 0) + "/" + Math.Max(1, ReadInt(mBoss, "maxHp", 100)) + ")"
                    : mName + " · " + ReadInt(metaObj, "progress", 0) + "/" + Math.Max(1, ReadInt(metaObj, "target", 100));
                badgeStyle.normal.textColor = mCol;
                GUI.Label(new Rect(evBox.x + 6f, evBox.y + 4f, evBox.width - 12f, 18f), line1, badgeStyle);
                dimStyle.normal.textColor = NativeUiTheme.InkBright;
                GUI.Label(new Rect(evBox.x + 8f, evBox.y + 22f, evBox.width - 16f, 20f), line2, NativeFonts.ForText(dimStyle, line2));
                y += 54f;
            }
            else if (worldEvents.TryGetValue(sel.Id, out string evName))
            {
                Rect evBox = new Rect(side.x + pad, y, iw, 38f);
                DrawRect(evBox, NativeUiTheme.WithAlpha(NativeUiTheme.Accent, 0.18f));
                DrawBorder(evBox, NativeUiTheme.Accent, 1f);
                badgeStyle.normal.textColor = NativeUiTheme.Accent;
                GUI.Label(evBox, "ACTIVE: " + evName, NativeFonts.ForText(badgeStyle, evName));
                y += 46f;
            }
            else
            {
                dimStyle.normal.textColor = NativeUiTheme.InkDim;
                GUI.Label(new Rect(side.x + pad, y, iw, 20f), "No active meta or world events detected.", dimStyle);
                y += 26f;
            }

        }

        void DrawCrucibleSidebar(Game game, Rect side)
        {
            float pad = 14f;
            float y = side.y + 12f;
            float iw = side.width - pad * 2f;

            DrawRect(new Rect(side.x, side.y, side.width * 0.5f, 3f), SolarisCyan);
            DrawRect(new Rect(side.x + side.width * 0.5f, side.y, side.width * 0.5f, 3f), ObsidianMagenta);

            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(side.x + pad, y, iw, 22f), "THE CRUCIBLE", titleStyle);
            y += 22f;

            dimStyle.normal.textColor = ObsidianMagenta;
            GUI.Label(new Rect(side.x + pad, y, iw, 18f), "WvW WARFRONT · 2-TEAM AUTO-BALANCED", dimStyle);
            y += 24f;

            bodyStyle.normal.textColor = NativeUiTheme.Ink;
            GUI.Label(new Rect(side.x + pad, y, iw, 64f),
                "Persistent PvPvE frontier where Solaris Vanguard and Obsidian Syndicate battle for Keeps, Supply Depots, and the Central Spire. Teams are auto-balanced and separate from Guilds.",
                bodyStyle);
            y += 70f;

            var wvw = game?.WvwState;
            var scores = wvw?["scores"] as JObject;
            int solScore = ReadInt(scores, "solaris", 0);
            int obsScore = ReadInt(scores, "obsidian", 0);
            int total = Math.Max(1, solScore + obsScore);
            float solRatio = (solScore == 0 && obsScore == 0) ? 0.5f : Mathf.Clamp01((float)solScore / total);

            GUI.Label(new Rect(side.x + pad, y, iw, 18f), "LIVE SKIRMISH SCORE", sectionStyle);
            y += 22f;

            Rect sBar = new Rect(side.x + pad, y, iw, 16f);
            DrawRect(sBar, NativeUiTheme.CockpitTrack);
            DrawRect(new Rect(sBar.x, sBar.y, sBar.width * solRatio, sBar.height), SolarisCyan);
            DrawRect(new Rect(sBar.x + sBar.width * solRatio, sBar.y, sBar.width * (1f - solRatio), sBar.height), ObsidianMagenta);
            DrawBorder(sBar, NativeUiTheme.Border, 1f);
            y += 22f;

            dimStyle.normal.textColor = SolarisCyan;
            GUI.Label(new Rect(side.x + pad, y, iw * 0.5f, 18f),
                "Solaris: " + solScore.ToString("N0", CultureInfo.InvariantCulture), dimStyle);
            dimStyle.normal.textColor = ObsidianMagenta;
            GUI.Label(new Rect(side.x + pad + iw * 0.5f, y, iw * 0.5f, 18f),
                "Obsidian: " + obsScore.ToString("N0", CultureInfo.InvariantCulture), dimStyle);
            y += 26f;

            var pilot = wvw?["pilot"] as JObject;
            string myTeam = (string)pilot?["faction"] ?? (string)pilot?["team"] ?? "unassigned";
            Color teamCol = myTeam == "solaris" ? SolarisCyan : myTeam == "obsidian" ? ObsidianMagenta : NativeUiTheme.Gold;
            string teamLabel = myTeam == "solaris" ? "SOLARIS VANGUARD"
                : myTeam == "obsidian" ? "OBSIDIAN SYNDICATE"
                : "AUTO-ASSIGN ON DEPLOY";

            Rect teamBox = new Rect(side.x + pad, y, iw, 34f);
            DrawRect(teamBox, NativeUiTheme.WithAlpha(teamCol, 0.16f));
            DrawBorder(teamBox, teamCol, 1f);
            badgeStyle.normal.textColor = teamCol;
            GUI.Label(teamBox, "YOUR TEAM: " + teamLabel, badgeStyle);
            y += 44f;

            if (GUI.Button(new Rect(side.x + pad, y, iw, 32f), "DEPLOY TO CRUCIBLE", actionBtnStyle))
            {
                game?.SendWvw("enter");
            }
            y += 40f;

            dimStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(side.x + pad, y, iw, 36f),
                "Open [G] → WARFRONT for full objective status, convoys, and your 10-tier Warfront Reward Track.", dimStyle);
        }

        static Dictionary<string, JObject> BuildMetaEventMap(Game game)
        {
            var map = new Dictionary<string, JObject>(StringComparer.Ordinal);
            if (game?.GlobalMetaEvents is JObject globalObj)
            {
                var src = globalObj["sectors"] as JObject ?? globalObj;
                foreach (var prop in src.Properties())
                {
                    if (prop.Value is JObject mo)
                    {
                        string sec = NormalizeSectorId(prop.Name);
                        if (!string.IsNullOrEmpty(sec)) map[sec] = mo;
                    }
                }
            }
            if (game?.MetaEventState is JObject curMeta)
            {
                string sec = NormalizeSectorId((string)curMeta["sectorId"] ?? (string)curMeta["sector"] ?? game.Sector);
                if (!string.IsNullOrEmpty(sec)) map[sec] = curMeta;
            }
            return map;
        }

        static Dictionary<string, int> BuildPlayerCounts(Game game)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            JObject data = game?.StarMapData;
            if (data != null)
            {
                var sectorsTok = data["nodes"] ?? data["sectors"];
                if (sectorsTok is JArray arr)
                {
                    for (int i = 0; i < arr.Count; i++)
                    {
                        if (arr[i] is JObject so)
                        {
                            string id = NormalizeSectorId((string)so["id"]);
                            if (string.IsNullOrEmpty(id)) continue;
                            int n = ReadInt(so, "pilots", ReadInt(so, "players", ReadInt(so, "playerCount", ReadInt(so, "online", 0))));
                            if (n > 0) counts[id] = n;
                        }
                    }
                }
                else if (sectorsTok is JObject obj)
                {
                    foreach (var p in obj.Properties())
                    {
                        if (p.Value is JObject so)
                        {
                            string id = NormalizeSectorId(p.Name);
                            int n = ReadInt(so, "pilots", ReadInt(so, "players", ReadInt(so, "playerCount", ReadInt(so, "online", 0))));
                            if (n > 0) counts[id] = n;
                        }
                    }
                }
                if (data["playerCounts"] is JObject pcObj)
                {
                    foreach (var p in pcObj.Properties())
                    {
                        string id = NormalizeSectorId(p.Name);
                        if (p.Value.Type == JTokenType.Integer)
                            counts[id] = Math.Max(0, (int)(long)p.Value);
                    }
                }
            }

            string cur = NormalizeSectorId(game?.Sector);
            if (!string.IsNullOrEmpty(cur) && !counts.ContainsKey(cur) && game != null)
            {
                int localCount = 0;
                foreach (var kv in game.Ships)
                    if (kv.Value.Human == true) localCount++;
                counts[cur] = Math.Max(1, localCount);
            }
            // Never display a global pilot count for a private instance.
            counts["greenhouse"] = cur == "greenhouse" ? 1 : 0;
            return counts;
        }

        static Dictionary<string, string> BuildWorldEventMap(Game game)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (game?.ActiveWorldEvent != null)
            {
                string sec = NormalizeSectorId((string)game.ActiveWorldEvent["sector"]);
                string name = (string)game.ActiveWorldEvent["name"] ?? "Active World Event";
                if (!string.IsNullOrEmpty(sec))
                    map[sec] = name;
            }
            JObject data = game?.StarMapData;
            var evList = data?["worldEvents"] as JArray ?? data?["events"] as JArray;
            if (evList != null)
            {
                for (int i = 0; i < evList.Count; i++)
                {
                    if (evList[i] is JObject ev)
                    {
                        string sec = NormalizeSectorId((string)ev["sector"]);
                        string name = (string)ev["title"] ?? (string)ev["name"] ?? "Active World Event";
                        if (!string.IsNullOrEmpty(sec)) map[sec] = name;
                    }
                }
            }
            var nodeArr = data?["nodes"] as JArray ?? data?["sectors"] as JArray;
            if (nodeArr != null)
            {
                for (int i = 0; i < nodeArr.Count; i++)
                {
                    if (nodeArr[i] is JObject so)
                    {
                        string sec = NormalizeSectorId((string)so["id"]);
                        if (so["worldEvent"] is JObject we)
                        {
                            string name = (string)we["title"] ?? (string)we["name"] ?? "Active World Event";
                            if (!string.IsNullOrEmpty(sec)) map[sec] = name;
                        }
                        else if (so["events"] is JArray secEvs && secEvs.Count > 0 && secEvs[0] is JObject firstEv)
                        {
                            string name = (string)firstEv["title"] ?? (string)firstEv["name"] ?? "Active World Event";
                            if (!string.IsNullOrEmpty(sec)) map[sec] = name;
                        }
                    }
                }
            }
            return map;
        }

        static List<string> ComputeShortestRoute(string fromId, string toId)
        {
            if (string.IsNullOrEmpty(fromId) || string.IsNullOrEmpty(toId)) return null;
            if (FindSector(fromId) == null || FindSector(toId) == null) return null;
            if (fromId == toId) return new List<string> { fromId };

            var visited = new HashSet<string>(StringComparer.Ordinal) { fromId };
            var parent = new Dictionary<string, string>(StringComparer.Ordinal);
            var queue = new Queue<string>();
            queue.Enqueue(fromId);

            while (queue.Count > 0)
            {
                string cur = queue.Dequeue();
                var node = FindSector(cur);
                if (node == null) continue;
                for (int i = 0; i < node.Gates.Length; i++)
                {
                    string next = node.Gates[i];
                    if (!visited.Add(next)) continue;
                    parent[next] = cur;
                    if (next == toId)
                    {
                        var path = new List<string>();
                        string step = toId;
                        while (step != null)
                        {
                            path.Add(step);
                            parent.TryGetValue(step, out step);
                        }
                        path.Reverse();
                        return path;
                    }
                    queue.Enqueue(next);
                }
            }
            return null;
        }

        static SectorNode FindSector(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < DefaultSectors.Length; i++)
                if (string.Equals(DefaultSectors[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return DefaultSectors[i];
            return null;
        }

        static string NormalizeSectorId(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "hub";
            string lower = raw.Trim().ToLowerInvariant();
            return FindSector(lower) != null ? lower : "hub";
        }

        static string EdgeKey(string a, string b) =>
            string.CompareOrdinal(a, b) <= 0 ? a + "|" + b : b + "|" + a;

        static readonly Color EndgameMagenta = new Color(1f, 0.302f, 0.722f, 1f); // #ff4db8

        static Color SecurityRingColor(SectorNode s)
        {
            if (s.Id == "greenhouse") return SectorGateVisual.GreenhouseBeacon;
            if (s.Id == "gravlab") return SectorGateVisual.GravityBeacon;
            if (s.SecurityBand == "endgame" || s.Id == "rim") return EndgameMagenta;
            if (s.Pvp) return NativeUiTheme.Danger;
            if (s.Safe) return NativeUiTheme.Secondary;
            return NativeUiTheme.Gold;
        }

        static int ReadInt(JObject o, string k, int fallback = 0)
        {
            var t = o?[k];
            if (t == null) return fallback;
            if (t.Type == JTokenType.Integer) return (int)(long)t;
            if (t.Type == JTokenType.Float) return (int)Math.Round((double)t);
            return fallback;
        }

        static float GetUiScale()
        {
            if (!uiScaleChecked)
            {
                uiScaleChecked = true;
                uiScaleProp = typeof(NativeUiTheme).GetProperty("UiScale", BindingFlags.Public | BindingFlags.Static);
            }
            if (uiScaleProp != null)
            {
                try
                {
                    object val = uiScaleProp.GetValue(null);
                    if (val is float f && !float.IsNaN(f) && !float.IsInfinity(f))
                        return Mathf.Clamp(f, 0.75f, 1.6f);
                }
                catch (Exception) { }
            }
            return 1f;
        }

        void DrawLine(Vector2 a, Vector2 b, float thickness, Color c)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.5f) return;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;

            Matrix4x4 prevM = GUI.matrix;
            Color prevC = GUI.color;
            GUIUtility.RotateAroundPivot(angle, a);
            GUI.color = c;
            GUI.DrawTexture(new Rect(a.x, a.y - thickness * 0.5f, len, thickness), whiteTex);
            GUI.color = prevC;
            GUI.matrix = prevM;
        }

        void DrawCircle(Vector2 center, float radius, Texture2D tex, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), tex);
            GUI.color = prev;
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

        static Texture2D MakeSolid(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply(false, true);
            return t;
        }

        static Texture2D MakeCircleTexture(int size, bool ringOnly)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            t.wrapMode = TextureWrapMode.Clamp;
            float half = (size - 1) * 0.5f;
            float outer = half - 1f;
            float inner = outer - 4.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a;
                    if (ringOnly)
                    {
                        float outA = Mathf.Clamp01(outer + 1f - dist);
                        float inA = Mathf.Clamp01(dist - inner);
                        a = Mathf.Min(outA, inA);
                    }
                    else
                    {
                        a = Mathf.Clamp01(outer + 1f - dist);
                    }
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            t.Apply(false, true);
            return t;
        }

        static void DestroyTex(ref Texture2D tex)
        {
            if (tex != null) Destroy(tex);
            tex = null;
        }
    }
}
